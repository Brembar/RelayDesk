using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using static RelayDesk.View;
namespace RelayDesk;

internal sealed record TimePoint(string Label,DateTimeOffset At,string Token){
    public override string ToString()=>At.LocalDateTime.ToString("dd MMM yyyy   HH:mm:ss")+"    /    "+Label;
}

// A point is a view of existing, verified checkpoints. It never implies that
// every project file was captured, nor authorises deletion of later files.
internal sealed class TimeIndex{
    readonly List<ProjectVersion> versions;
    internal readonly List<TimePoint> Points=[];
    internal TimeIndex(IEnumerable<ProjectVersion> source){
        versions=source.OrderByDescending(v=>v.Time).ThenByDescending(v=>v.Token,StringComparer.Ordinal).ToList();
        var seen=new HashSet<string>();
        foreach(var item in versions){
            bool folder=item.Reason.StartsWith("Folder snapshot",StringComparison.Ordinal);
            if(folder&&!seen.Add(item.Time.LocalDateTime.ToString("yyyy-MM-dd")+item.Reason))continue;
            var label=folder?"Folder snapshot":item.Reason+"   /   "+item.Path;
            Points.Add(new(label,item.Time,item.Token));
        }
    }
    internal List<ProjectVersion> At(TimePoint point){
        var start=versions.FindIndex(v=>v.Token==point.Token);
        if(start<0)throw new InvalidOperationException("Reload the timeline before selecting this point.");
        return versions.Skip(start).DistinctBy(v=>v.Path,StringComparer.OrdinalIgnoreCase).ToList();
    }
}

internal sealed record TimeChange(ProjectVersion Version,byte[]? Expected,byte[] Target){
    internal string Path=>Version.Path;
    internal bool Unchanged=>Expected!=null&&Target.AsSpan().SequenceEqual(Expected);
    internal string Status=>Unchanged?"Already matches":Expected==null?"Recreate missing file":"Replace current text";
    internal string Diff(){
        string from=Expected==null?"":ProjectStorage.Decode(Expected),to=ProjectStorage.Decode(Target);
        if(Expected==null&&Target.Length==0)return "Create an empty file.";
        if(Expected!=null&&from==to&&!Unchanged)return "Only the UTF-8 byte order mark differs.";
        return ProjectStorage.Diff(from,to);
    }
    internal static TimeChange Review(ProjectStorage store,ProjectVersion version)=>new(version,store.Read(version.Path,true),store.RestoreBytes(version));
    internal static void Apply(ProjectStorage store,IReadOnlyList<TimeChange> changes,Action<string> applied){
        if(changes.Count<1||changes.Count>24||changes.Select(c=>c.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=changes.Count)
            throw new InvalidOperationException("Select up to 24 distinct files per review.");
        // Verify the complete batch before writing. Commit also checks each path
        // immediately before replacement and records a fresh checkpoint.
        foreach(var item in changes){
            var fresh=Review(store,item.Version);
            if(item.Unchanged||!item.Target.AsSpan().SequenceEqual(fresh.Target)||
                (item.Expected==null?fresh.Expected!=null:fresh.Expected==null||!item.Expected.AsSpan().SequenceEqual(fresh.Expected)))
                throw new IOException(item.Path+" changed since review. Reload before restoring.");
        }
        foreach(var item in changes){
            if(store.Commit(item.Path,item.Expected,item.Target,"Time travel"))applied(item.Path);
        }
    }
}

internal partial class Desk{
    void TimelinePage(StackPanel form){
        var p=project;
        var panic=B("Emergency stop",()=>Guard(()=>{Panic();OpenHub("Timeline");}),"warn");
        var header=Row(B("Files",()=>OpenHub("Files"),"soft"),panic.M(8));
        form.Children.Add(Dock(T("Time travel",22,Ink,true),right:header));
        form.Children.Add(T("Choose a point in time. Review the last known version of each file and restore only the changes you select.",14,Soft).M(0,8,0,15));
        if(!current.FilesAllowed||p.Files.Root==""){
            var instruction=current.FilesAllowed?"Choose a project folder in Files to start recording text checkpoints.":"The active agent has no project file access. Review permissions in Settings.";
            form.Children.Add(Box(Stack(T("Set up recovery",17,Ink,true,6),T(instruction,13,Soft,false,15),
                B(current.FilesAllowed?"Choose folder":"Agent settings",()=>Guard(()=>{
                    if(!current.FilesAllowed)Settings("Agents",edit:current);
                    else if(SelectFileRoot())OpenHub("Timeline");
                }),"soft")),"102324",18,12,Line));
            form.Children.Add(T("Emergency stop pauses queued work and requests cancellation. It leaves your files in place for review.",12,Soft).M(0,13));return;
        }
        var store=FileProject();
        var status=T("",13,Soft);var body=Stack();
        var capture=B("Snapshot text files",()=>{},"main");
        var reload=B("Refresh",()=>OpenHub("Timeline"),"soft");
        form.Children.Add(Box(Stack(Dock(Clip(store.Root,13,Ink,true),right:Row(reload,capture.M(8))),
            T("Snapshots can include up to 1,000 supported UTF-8 files, 1 MB each and 32 MB total. Binary files, later additions and untracked edits are outside this recovery view.",12,Soft).M(0,7)),"102324",13,10,Line));
        form.Children.Add(status.M(0,12,0,10));form.Children.Add(body);
        CancellationTokenSource? busy=null;
        bool Available()=>ReferenceEquals(p,project)&&!closing;
        void Info(string text,string shade=Soft){status.Text=text;status.Foreground=C(shade);}
        void Display(TimeIndex history){
            body.Children.Clear();
            if(history.Points.Count==0){
                body.Children.Add(Box(Stack(T("No checkpoints yet",17,Ink,true,6),
                    T("Take a snapshot before changing files in another editor. RelayDesk records its own reviewed text saves automatically.",13,Soft)),"142D2C",18,12,Line));return;
            }
            var picker=Pick(history.Points,history.Points[0]);
            var filter=Input("");filter.MaxLength=180;
            var summary=Clip("",12,Mint,true);var rows=Stack();var preview=Stack();
            var basket=new Dictionary<string,TimeChange>(StringComparer.OrdinalIgnoreCase);
            var action=B("Restore selected",()=>{},"main");
            var basketList=Stack();
            var feedback=T("",13,Gold);
            var columns=new Grid();
            columns.ColumnDefinitions.Add(new(){Width=new(.38,GridUnitType.Star)});
            columns.ColumnDefinitions.Add(new(){Width=new(.62,GridUnitType.Star)});
            var left=Stack(Label("Find a checkpointed file"),filter,rows.M(0,6));
            var right=Box(preview,"102123",14,12,Line).M(14);Grid.SetColumn(right,1);right.VerticalAlignment=VerticalAlignment.Top;
            columns.Children.Add(left);columns.Children.Add(right);
            body.Children.Add(Dock(Label("Recovery point"),right:summary));
            body.Children.Add(picker.M(0,3,0,12));body.Children.Add(columns);
            body.Children.Add(feedback.M(0,8));body.Children.Add(basketList.M(0,8));
            var files=new List<ProjectVersion>();int page=0;
            void Basket(){
                basketList.Children.Clear();action.IsEnabled=basket.Count>0;
                var buttons=Row(B("Clear",()=>{basket.Clear();ResetPreview();Basket();Rows();}),action.M(6));
                basketList.Children.Add(Dock(T($"Selected for recovery   ·   {basket.Count} / 24",14,Ink,true),right:buttons));
                foreach(var entry in basket.Values)
                    basketList.Children.Add(Dock(Clip(entry.Path+"    /    "+entry.Status,13,Soft),right:B("Remove",()=>{basket.Remove(entry.Path);ResetPreview();Basket();Rows();})));
            }
            void ResetPreview(){
                preview.Children.Clear();
                preview.Children.Add(T("Compare with disk",16,Ink,true,8));
                preview.Children.Add(T("Choose a file on the left for a line-by-line comparison. The minus lines are current text. The plus lines are recovered text.",13,Soft,false,9));
                preview.Children.Add(T("Only reviewed files can be selected. Existing files get a checkpoint before replacement.",13,Mint));
            }
            void Review(ProjectVersion version){
                preview.Children.Clear();feedback.Text="";
                try{
                    RequireSameFiles(store);
                    var change=TimeChange.Review(store,version);
                    preview.Children.Add(T(version.Path,15,Ink,true,4));
                    preview.Children.Add(T($"{version.Time.LocalDateTime:g}    /    {change.Status}",12,change.Unchanged?Mint:Gold,false,10));
                    if(change.Unchanged){basket.Remove(change.Path);Rows();Basket();return;}
                    var diff=CodePreview(change.Diff(),202);
                    preview.Children.Add(diff);
                    bool included=basket.ContainsKey(change.Path);
                    preview.Children.Add(B(included?"Remove from selection":"Select for recovery",()=>{
                        if(included)basket.Remove(change.Path);
                        else if(basket.Count<24)basket[change.Path]=change;
                        else{feedback.Text="Finish this group of 24 files before selecting another.";return;}
                        Basket();Rows();ResetPreview();
                    },included?"soft":"active").M(0,10));
                }catch(Exception ex){
                    basket.Remove(version.Path);Rows();Basket();
                    preview.Children.Add(T("Cannot restore this version",15,Gold,true,7));preview.Children.Add(T(ex.Message,13,Soft));
                }
            }
            void Rows(){
                rows.Children.Clear();
                var list=files.Where(x=>x.Path.Contains(filter.Text.Trim(),StringComparison.OrdinalIgnoreCase)).ToList();
                var pages=Math.Max(1,(list.Count+5)/6);page=Math.Clamp(page,0,pages-1);
                summary.Text=$"{history.Points.Count:N0} points    /    {files.Count:N0} known files";
                foreach(var item in list.Skip(page*6).Take(6)){
                    var chosen=basket.ContainsKey(item.Path);
                    var title=Clip((chosen?"✓  ":"")+item.Path,13,chosen?Mint:Ink,true);
                    var button=B(Stack(title,Clip(item.Time.LocalDateTime.ToString("dd MMM   HH:mm:ss"),11,Soft).M(0,2)),()=>Review(item),chosen?"active":"soft",item.Path);
                    button.HorizontalContentAlignment=HorizontalAlignment.Stretch;rows.Children.Add(button.M(0,0,0,4));
                }
                if(list.Count==0)rows.Children.Add(T("No matching files.",13,Soft));
                if(pages>1){
                    var nav=Row();if(page>0)nav.Children.Add(B("Back",()=>{page--;Rows();}));
                    nav.Children.Add(T($"{page+1} / {pages}",12,Soft).M(6,0,6));
                    if(page+1<pages)nav.Children.Add(B("Next",()=>{page++;Rows();}));rows.Children.Add(nav);
                }
            }
            void Choose(){
                if(picker.SelectedItem is not TimePoint point)return;
                files=history.At(point);page=0;basket.Clear();feedback.Text="";filter.Text="";
                ResetPreview();Basket();Rows();
            }
            picker.SelectionChanged+=(_,_)=>Choose();filter.TextChanged+=(_,_)=>{page=0;Rows();};Choose();
            action.AddHandler(Button.ClickEvent,new RoutedEventHandler(async (_,_)=>{
                if(busy!=null||basket.Count==0)return;
                var selected=basket.Values.ToList();var completed=new List<string>();
                try{
                    RequireSameFiles(store);
                    if(AllTasks.Any(j=>j.Running!=null))throw new InvalidOperationException("Stop running work or wait for it to finish before recovery.");
                    if(!Ask("Restore these files under "+store.Root+"?\n\n"+string.Join("\n",selected.Select(x=>x.Path+"   ·   "+x.Status))+
                        "\n\nEach file is checked again before writing. A conflict stops the batch. Earlier replacements keep their checkpoints."))return;
                    RequireSameFiles(store);
                    if(AllTasks.Any(j=>j.Running!=null))throw new InvalidOperationException("Work resumed. Pause it before restoring.");
                    TimeChange.Apply(store,selected,completed.Add);
                    Log(p,$"Time travel    /    Restored {completed.Count} files");Save();
                    await Load(false,$"Restored {completed.Count} files. Other files were left in place.");
                }catch(Exception ex){
                    feedback.Text=$"Recovery stopped. Confirmed {completed.Count} completed files. "+ex.Message+" Check disk and refresh before retrying.";
                    action.IsEnabled=false;
                }
            }),true);
        }

        async Task Load(bool snapshot,string message=""){
            if(busy!=null)return;
            using var source=new CancellationTokenSource();
            busy=source;body.IsEnabled=reload.IsEnabled=false;capture.Content="Cancel";
            try{
                RequireSameFiles(store);
                Info(snapshot?"Saving text checkpoints…":"Reading checkpoint history…");
                var token=source.Token;
                if(snapshot){
                    var result=await Task.Run(()=>store.Snapshot(token),token);
                    message=$"{result.Count:N0} files saved   ·   {result.Bytes/1_000_000d:N2} MB   ·   {result.Skipped:N0} skipped"+(result.AtLimit?"   ·   Limit reached":"");
                }
                var history=await Task.Run(()=>new TimeIndex(store.Versions().Select(x=>{token.ThrowIfCancellationRequested();return x;})),token);
                if(!Available()||token.IsCancellationRequested)return;
                RequireSameFiles(store);Display(history);Info(message,Mint);
            }catch(OperationCanceledException){Info("Stopped. Completed checkpoints remain available. Refresh to review them.",Gold);}
            catch(Exception ex){Info(ex.Message,Gold);}
            finally{busy=null;capture.Content="Snapshot text files";body.IsEnabled=reload.IsEnabled=true;}
        }
        capture.AddHandler(Button.ClickEvent,new RoutedEventHandler(async (_,_)=>{
            if(busy!=null){busy.Cancel();return;}
            if(Ask("Save supported text files from this folder to local app data?\n\n"+store.Root+"\n\nCheckpoints are readable on your Windows account. Keep sensitive files outside the folder."))await Load(true);
        }),true);
        form.Unloaded+=(_,_)=>busy?.Cancel();
        _=Load(false);
    }

    async Task CheckKnowledge(Action<bool,string> check){
        var fixture=State.Fresh();var p=fixture.ActiveProject;
        var task=p.Tasks[0];task.Name="Map revision";task.Entries.Add(new(){AgentId=p.Roster[1].Id,Author="Builder",Text="Keep the lighting"});
        p.Roster[1].ManagerId=p.Roster[0].Id;
        p.Missions.Add(new(){Kind="Meeting",Goal="Review the level",Work=[new(){Title="Review",JobId=task.Id,AgentId=p.Roster[1].Id}]});
        var card=new AtlasCard{Title="Keep fog",Body="Preserve the morning pass",Kind="Decision"};
        p.Atlas.Cards.Add(card);
        p.Atlas.Cards.Add(new(){Title="References",Kind="Folder",Relative="Scenes",Scope="allowed"});
        p.Atlas.Connect(card.Key,"task-"+task.Id,"Addresses");
        var clone=State.Read(JsonSerializer.Serialize(fixture)).ActiveProject;
        var graph=new AtlasIndex(clone,"allowed");
        check(graph.Edges[card.Key].Any(e=>e.Manual!=null&&e.Node.Task?.Id==task.Id)&&graph.Nodes["task-"+task.Id].Match("lighting"),"Graph preserves links and searches conversation text");
        check(graph.Edges["agent-"+p.Roster[1].Id].Any(e=>e.Label=="Reports to")&&graph.Edges["task-"+task.Id].Any(e=>e.Label=="Contributor"),"Graph infers reporting lines and collaborators");
        check(graph.Edges["mission-"+clone.Missions.Single().Id].Any(e=>e.Node.Task?.Id==task.Id)&&graph.Edges["agent-"+p.Roster[1].Id].Any(e=>e.Node.Kind=="Meeting"),"Graph links meeting participants to task history");
        check(graph.Nodes.Values.Any(n=>n.Kind=="Folder")&&!new AtlasIndex(clone,"different").Nodes.Values.Any(n=>n.Kind=="Folder"),"Graph isolates project file references by scope");
        bool duplicate=false;try{clone.Atlas.Connect("task-"+task.Id,card.Key,"Another");}catch(InvalidOperationException){duplicate=true;}
        clone.Atlas.Remove(card.Key);check(duplicate&&clone.Atlas.Links.Count==0&&clone.Tasks.Count==1,"Graph prevents duplicate links and safely unpins");
        await Task.Run(()=>{
            var root=Directory.CreateDirectory(Path.GetFullPath("recovery-test-"+Guid.NewGuid().ToString("N"))).FullName;
            try{
                var source=Directory.CreateDirectory(Path.Combine(root,"sample")).FullName;
                var store=new ProjectStorage(source,p.Id,Path.Combine(root,"local"));
                var a=Path.Combine(source,"code.cs");var b=Path.Combine(source,"lighting.ini");
                File.WriteAllText(a,"first");File.WriteAllText(b,"warm");store.Snapshot(default);
                File.WriteAllText(a,"second");File.WriteAllText(b,"cool");
                var index=new TimeIndex(store.Versions());var files=index.At(index.Points.Single());
                var plan=files.Select(x=>TimeChange.Review(store,x)).OrderBy(x=>x.Path).ToList();
                check(plan.Count==2&&plan[0].Diff().Contains("+ first")&&plan[0].Diff().Contains("- second"),"Timeline groups folder captures and compares disk with checkpoint");
                File.WriteAllText(b,"new edit");
                bool stale=false;try{TimeChange.Apply(store,plan,_=>{});}catch(IOException){stale=true;}
                check(stale&&File.ReadAllText(a)=="second"&&File.ReadAllText(b)=="new edit","Timeline rejects a stale batch before the first write");
                var applied=new List<string>();
                using(var held=File.Open(a,FileMode.Open,FileAccess.Read,FileShare.Read)){
                    var release=new Thread(()=>{Thread.Sleep(80);held.Dispose();}){IsBackground=true};
                    release.Start();
                    try{TimeChange.Apply(store,[plan[0]],applied.Add);}
                    finally{release.Join();}
                }
                check(File.ReadAllText(a)=="first"&&applied.Count==1,"Recovery survives a short Windows file lock without duplicate writes");
                check(applied.SequenceEqual(new[]{"code.cs"})&&File.ReadAllText(a)=="first"&&File.ReadAllText(b)=="new edit","Selective recovery preserves unselected edits");
                var before=store.Versions().Single(x=>x.Reason=="Before Time travel");
                TimeChange.Apply(store,[TimeChange.Review(store,before)],applied.Add);
                check(File.ReadAllText(a)=="second","Recovery keeps the replaced text available to undo");
                File.WriteAllText(Path.Combine(store.Archive,before.Hash+".blob"),"modified");
                bool bad=false;try{TimeChange.Review(store,before);}catch(IOException){bad=true;}
                check(bad,"Timeline refuses corrupted backup contents");
            }finally{
                if(Directory.GetParent(root)?.FullName==Path.GetFullPath(".").TrimEnd(Path.DirectorySeparatorChar)&&Path.GetFileName(root).StartsWith("recovery-test-",StringComparison.Ordinal))
                    Directory.Delete(root,true);
            }
        });
    }
}
