using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using static RelayDesk.View;
namespace RelayDesk;

internal partial class Desk {
    CancellationTokenSource? developerStop;
    GitReview? developerExample;
    void DeveloperPage(StackPanel form) {
        var p=project;var agent=current;var d=p.Developer??=new();
        var root=p.Files.Root;
        GitReview? review=App.Testing?developerExample:null;
        ProjectStorage Access(){
            if(project!=p||current!=agent||!agent.FilesAllowed||!agent.TerminalAllowed||root!=p.Files.Root||p.Files.Scope(agent.Id)!="")
                throw new IOException("Use an agent with Files, Terminal and full project folder access.");
            return p.Files.ForAgent(p.Id,agent.Id);
        }
        var note=T(review==null?"Review a trusted repository or select projects to build. Nothing runs automatically.":"Review the staged patch below.",13,Soft);
        var body=Stack();var tabs=new WrapPanel();
        var stop=B("Stop",()=>developerStop?.Cancel(),"warn");stop.Visibility=Visibility.Collapsed;
        var location=Clip(string.IsNullOrWhiteSpace(root)?"Select a project folder under Files":root,13,Soft);
        if(App.Testing&&review!=null)location.Text="Local review fixture   /   Desktop client";
        form.Children.Add(Dock(Stack(T("Developer Studio",23,Ink,true,4),location),right:Row(stop.M(0,0,6),B("Files",()=>OpenHub("Files"),"soft").M(0,0,6),B("Agent access",()=>Settings("Agents",edit:agent),"soft"))).M(0,3,0,14));
        int page=0;string[] labels=["Source control","Pull request","Release pipeline"];
        form.Children.Add(tabs);form.Children.Add(note.M(0,10,0,14));form.Children.Add(body);
        var draft=Input("",235);var branch=Input("");var message=Input("");message.MaxLength=120;
        var target=Input(d.BaseBranch);
        var buildLog=Input("",170);buildLog.IsReadOnly=true;
        var localRun=(CancellationTokenSource?)null;
        form.Unloaded+=(_,_)=>localRun?.Cancel();
        void Say(string value,string color=Soft){note.Text=value;note.Foreground=C(color);}
        void Record(string value) {
            d.History??=[];d.History.Insert(0,$"{DateTime.Now:dd MMM HH:mm}   /   {value}");
            d.History=d.History.Take(15).ToList();Log(p,value);Save();
        }
        void Report(string line){
            if(string.IsNullOrWhiteSpace(line))return;
            string all=buildLog.Text+line+"\n";buildLog.Text=all[Math.Max(0,all.Length-44000)..];buildLog.ScrollToEnd();
        }
        async void Run(string label,Func<DeveloperSession,CancellationToken,Task> action) {
            if(developerStop!=null){Say("Another developer operation is finishing.",Gold);return;}
            using var source=new CancellationTokenSource();
            try {
                var session=new DeveloperSession(Access(),source.Token);
                developerStop=localRun=source;
                body.IsEnabled=tabs.IsEnabled=false;stop.Visibility=Visibility.Visible;Say(label+"…",Mint);
                await action(session,source.Token);
            }catch(Exception e){
                var reason=e is OperationCanceledException?"Stopped or timed out. Check local files before retrying.":e.Message;
                Say(reason,Gold);if(page==2)Report(reason);
            }finally{
                developerStop=localRun=null;body.IsEnabled=tabs.IsEnabled=true;stop.Visibility=Visibility.Collapsed;
                Draw();
            }
        }
        void RefreshGit(){
            if(!Ask("Inspect this trusted local repository?\n\n"+root+"\n\nGit reads status, local branches and diffs, and writes tree objects. Configured tools or filters may run with your Windows permissions."))return;
            review=null;Run("Reading repository",async(s,t)=>{review=await s.Review();Say("Loaded "+review.Branch+"   /   "+review.Head[..8],Mint);});
        }
        void Commit(){
            if(review is not {CanCommit:true} snapshot)return;
            string title=message.Text.Trim();
            if(!Ask($"Commit exactly the displayed staged patch in {root}?\n\n{snapshot.Branch}  ·  {snapshot.Head[..8]}\nTree  {snapshot.Tree}\n\n{title}\n\nConfigured Git hooks can run as you. No push."))return;
            review=null;
            Run("Rechecking staged patch",async(s,t)=>{
                var id=await s.Commit(snapshot,title);
                Record("Local commit "+id);message.Clear();Say("Created "+id+". Refresh to inspect the repository.",Mint);
            });
        }
        void Branch(){
            if(review is not {} snapshot)return;
            string name=branch.Text.Trim();
            if(!Ask($"Create local branch {name} at {snapshot.Head} in {root}?\nNo checkout or push."))return;
            Run("Creating branch",async(s,t)=>{await s.NewBranch(snapshot,name);Record("Created local branch "+name);branch.Clear();review=await s.Review();Say("Branch created. Current checkout is unchanged.",Mint);});
        }
        void Prepare(){
            if(review is not {} snapshot)return;
            var name=target.Text.Trim();
            Run("Preparing local draft",async(s,t)=>{draft.Text=await s.Draft(snapshot,name);d.BaseBranch=name;Save();Say("Draft ready. Check the contents before sharing.",Mint);});
        }
        void Choose(bool app){
            Guard(()=>{
                var storage=Access();
                var chooser=new Microsoft.Win32.OpenFileDialog{InitialDirectory=storage.Root,Filter="C# project (*.csproj)|*.csproj"};
                if(chooser.ShowDialog(this)!=true)return;
                string rel=Path.GetRelativePath(storage.Root,chooser.FileName);storage.Resolve(rel);
                if(app)d.AppProject=rel;else d.TestProject=rel;
                Save();Draw();
            });
        }
        void Release(){
            string app=d.AppProject,tests=d.TestProject;
            if(string.IsNullOrEmpty(app)||string.IsNullOrEmpty(tests)){Say("Select both projects first.",Gold);return;}
            if(!Ask($"Run this trusted .NET pipeline under {root}?\n\n1. Build {app}\n2. Test {tests}\n3. Publish {app} and package a ZIP if every test passes\n\nRelease configuration, no restore. Build targets and tests run as your Windows user, can change files and access the network. Saving the package requires separate approval."))return;
            buildLog.Clear();
            Run("Running local pipeline",async(s,t)=>{
                var work=Directory.CreateTempSubdirectory("RelayRelease-");
                try{
                    int passed=await s.Package(app,tests,work.FullName,Report);
                    string archive=Path.Combine(work.FullName,"release.zip");
                    var info=await Task.Run(()=>DeveloperSession.Archive(Path.Combine(work.FullName,"publish"),archive,t),t);
                    Report($"04    Package  /  {info.Files} files\nSHA-256  {info.Digest}");
                    Record($"Package verified  ·  {passed} passed  ·  {info.Files} files");
                    Say("Package passed. No deployment saved.",Mint);
                    t.ThrowIfCancellationRequested();Access();
                    if(!Ask($"{passed} tests passed. {info.Files} files packaged.\n\nSHA-256 {info.Digest}\n\nChoose a local folder to save the release? Cancel discards the temporary ZIP."))return;
                    var chooser=new Microsoft.Win32.OpenFolderDialog{Title="Choose a local release folder"};
                    if(chooser.ShowDialog(this)!=true)return;
                    string file=Path.Combine(ProjectStorage.LocalRoot(chooser.FolderName),$"Release-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
                    if(!Ask("Write this verified package to a new file?\n\n"+file+"\n\nNo files will be replaced or launched."))return;
                    Access();t.ThrowIfCancellationRequested();await DeveloperSession.Deploy(archive,info.Digest,file,t);
                    Record("Saved release "+Path.GetFileName(file));Report(file);Say("Saved "+file,Mint);
                } finally {try{work.Delete(true);}catch{Report("Temporary folder retained at "+work.FullName);}}
            });
        }
        TextBox Code(string content,int height){
            var text=Input(content,height);text.IsReadOnly=true;text.FontFamily=new FontFamily("Consolas");text.FontSize=13;
            text.TextWrapping=TextWrapping.NoWrap;text.HorizontalScrollBarVisibility=ScrollBarVisibility.Auto;return text;
        }
        FrameworkElement Panel(string title,UIElement element)=>Box(Stack(T(title,14,Ink,true,9),element),"112728",14,10,Line);
        bool staged=true;
        void Draw(){
            foreach(var input in new[]{message,branch,draft,target,buildLog})
                if(input.Parent is Panel oldPanel)oldPanel.Children.Remove(input);
            tabs.Children.Clear();body.Children.Clear();
            for(int i=0;i<labels.Length;i++){int k=i;tabs.Children.Add(B(labels[k],()=>{page=k;Draw();},i==page?"active":"").M(0,0,7));}
            if(page<2){
                var summary=review==null?"No repository loaded":review.Branch+"    /    "+review.Head[..8];
                body.Children.Add(Dock(Clip(summary,16,Ink,true),Glyph("\uE8A5",17,Mint).M(0,0,9),B(review==null?"Review repository":"Refresh",RefreshGit,"soft")).M(0,0,0,12));
            }
            if(page==0){
                if(review==null){
                    body.Children.Add(Panel("Local Git review",T("Choose an existing Git root with at least one commit. Stage the text files you want to commit in your Git client. Review the complete staged patch here before confirming a local commit.",14,Soft)));
                    return;
                }
                var snap=review;
                var sidebar=Stack(Panel("Working tree",Code(snap.Status==""?"Clean":snap.Status,115)),
                    Panel("Local branches",Stack(Code(snap.Branches,90),Label("New branch at this commit").M(0,12),branch,B("Create branch",Branch,"soft").M(0,9))).M(0,12));
                sidebar.Width=256;
                var commit=B("Commit locally",Commit,"main");commit.IsEnabled=staged&&snap.CanCommit;
                var code=staged?snap.Staged:snap.Changes;
                var patch=Stack(Row(B("Staged",()=>{staged=true;Draw();},staged?"active":""),B("Unstaged",()=>{staged=false;Draw();},staged?"":"active").M(6)),
                    Code(code.Length==0?"No changes in this view.":code,244).M(0,8,0,13),Label("Commit title"),Dock(message,right:commit.M(9)),
                    T("The staged patch and HEAD are checked again before Git runs.",12,Soft).M(0,9));
                body.Children.Add(Dock(Box(patch,"112728",14,10,Line),sidebar.M(0,0,12)));
            }else if(page==1){
                var generate=B("Prepare draft",Prepare,"main");generate.IsEnabled=review!=null;
                body.Children.Add(Panel("Pull request draft",Stack(T("Compare the loaded commit with a local base branch. Review the Markdown before copying or saving. Nothing is uploaded.",13,Soft,false,12),
                    Label("Base branch"),Dock(target,right:generate.M(8)),draft.M(0,13,0,10),
                    Row(B("Copy Markdown",()=>Copy(draft.Text),"soft"),B("Save draft",()=>SaveFile(draft.Text,"pull-request.md"),"soft").M(8)))));
            }else{
                var stages=new UniformGrid{Rows=1,Columns=4};int n=0;
                foreach(string name in new[]{"Build","Test","Package","Local delivery"})stages.Children.Add(Box(Row(T($"0{++n}",13,Mint,true).M(0,0,9),T(name,14,Ink,true)),"1B3534",12,8).M(0,0,7));
                body.Children.Add(stages);
                body.Children.Add(Panel(".NET  /  Release",Stack(HardwareFields(("Application",B(d.AppProject==""?"Choose .csproj":ShortText(d.AppProject,43),()=>Choose(true),"soft")),("Tests",B(d.TestProject==""?"Choose .csproj":ShortText(d.TestProject,43),()=>Choose(false),"soft"))),
                    T("Requires restored dependencies and a passing TRX report. Delivery writes a new ZIP to a folder you approve.",13,Soft).M(0,12,0,12),
                    B("Review and run",Release,"main"),Label("Local log  /  cleared when you leave").M(0,15),buildLog)).M(0,12));
                if(d.History?.Count>0)body.Children.Add(Panel("Recent activity",T(string.Join("\n",d.History.Take(5)),13,Soft)).M(0,12));
            }
        }
        Draw();
    }
}
