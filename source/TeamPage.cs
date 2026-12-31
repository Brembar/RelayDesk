using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using static RelayDesk.View;
namespace RelayDesk;

internal partial class Desk{
    void TeamPage(StackPanel form){
        var p=project;var prefs=p.Sharing;
        form.Children.Add(Dock(T("Team workspace",22,Ink,true),right:Row(
            B("Agent packs",()=>OpenHub("Exchange"),"soft"),B("Extensions",()=>OpenHub("Extensions"),"soft").M(7))));
        if(state.Hardware.Private){
            form.Children.Add(T("Team folders are paused in Private mode. Turn it off in Compute to connect.",14,Gold).M(0,14));
            return;
        }
        var status=T("",13,Soft);
        var body=Stack();form.Children.Add(status.M(0,10,0,13));form.Children.Add(body);
        var author=Input(prefs.Author);author.MaxLength=48;
        var folder=Input(prefs.Folder);folder.IsReadOnly=true;
        var pass=new PasswordBox{MaxLength=256,Background=C("0A1719"),BorderBrush=C(Line),Foreground=C(Ink),CaretBrush=C(Mint),Padding=new(10,8,10,8)};
        var items=new List<TeamPost>();int skipped=0;
        TeamRoom? session=null;bool busy=false,closed=false;
        bool Live()=>!closed&&!closing&&project==p&&!state.Hardware.Private&&InSettings&&hubName=="Team";
        form.Unloaded+=(_,_)=>{closed=true;pass.Clear();if(!busy)session?.Dispose();};
        void Notify(string message,string color=Soft){status.Text=message;status.Foreground=C(color);}
        async Task Work(string message,Func<Task> act){
            if(busy||!Live())return;
            try{
                busy=true;body.IsEnabled=false;Notify(message,Mint);await act();
            }catch(Exception ex){if(Live())Notify(ex.Message,Gold);}
            finally{busy=false;body.IsEnabled=true;if(!Live())session?.Dispose();}
        }
        int tab=0;string filter="";int shown=20;
        void Show(params UIElement[] parts){
            body.Children.Clear();foreach(var x in parts)body.Children.Add(x);
        }
        void LoadedRoom(){
            Notify((session==null?"Encrypted copy opened":$"Posting as {prefs.Author}   ·   {folder.Text}")+
                $"   /   {items.Count} items"+(skipped>0?$"   /   Skipped {skipped} unreadable or invalid files":""),skipped>0?Gold:Mint);
            ListView();
        }
        async Task Reload(){
            var data=await Task.Run(session!.ReadPosts);
            if(!Live())return;
            (items,skipped)=data;LoadedRoom();
        }
        void Unlock(bool create)=>_=Work("Opening team folder…",async ()=>{
            string alias=author.Text.Trim(),path=folder.Text;
            if(!ExchangePack.Clean(alias,48,false))throw new ArgumentException("Enter a display name.");
            if(path=="")throw new ArgumentException("Choose the team folder.");
            if(create&&!Ask("Create an encrypted team in this folder?\n\n"+path+"\n\nStore the passphrase separately. It cannot be recovered.")){
                Notify("No room created.");return;
            }
            var password=pass.Password;pass.Clear();
            session=await Task.Run(()=>TeamRoom.Connect(path,password,create));
            if(!Live())return;
            prefs.Author=alias;prefs.Folder=path;Save();
            try{await Reload();}catch{session.Dispose();session=null;throw;}
        });
        void OpenCopy(){
            var dialog=new OpenFileDialog{Filter="Encrypted team copy|*.rdboard",CheckFileExists=true};
            if(dialog.ShowDialog(this)!=true)return;
            var file=dialog.FileName;var password=pass.Password;pass.Clear();
            _=Work("Opening encrypted copy…",async ()=>{
                items=await Task.Run(()=>TeamRoom.Import(file,password));if(Live())LoadedRoom();
            });
        }
        void Welcome(){
            Notify("Share selected tasks, updates and agents through an encrypted folder. Sync when you choose.");
            var browse=B("Browse",()=>{
                var picker=new OpenFolderDialog{Title="Choose a dedicated team folder",Multiselect=false};
                if(picker.ShowDialog(this)==true)folder.Text=picker.FolderName;
            },"soft");
            var actions=new WrapPanel();
            actions.Children.Add(B("Open team",()=>Unlock(false),"main").M(0,0,7,7));
            actions.Children.Add(B("Create team",()=>Unlock(true),"soft").M(0,0,7,7));
            actions.Children.Add(B("Open encrypted copy",OpenCopy).M(0,0,7,7));
            if(prefs.Folder!="")actions.Children.Add(B("Forget folder",()=>{
                prefs.Folder="";folder.Text="";Save();Notify("Folder unlinked. Shared files remain in place.");
            }).M(0,0,0,7));
            var setup=Stack(T("Connect a shared folder",16,Ink,true,7),
                T("Use a dedicated folder accessible to everyone. Keep files on this device if your sync provider offers online-only storage.",13,Soft,false,14),
                Label("Your display name"),author,Label("Team folder").M(0,10,0,6),Dock(folder,right:browse.M(8)),
                Label("Passphrase   ·   At least 14 characters").M(0,10,0,6),pass,actions.M(0,15),
                T("Send the passphrase separately. Team members can read and publish all posts. Names are self-reported. Leaving this page locks the room.",12,Soft));
            Show(Box(setup,"132829",18,12,Line),T("What you can share",17,Ink,true).M(0,20,0,10));
            foreach(var spec in new[]{("Task board","Review changes before applying them. Diverging edits can be kept as separate tasks.",Mint),
                ("Agent market","Exchange role instructions without account credentials, permissions or tool access.",Blue),
                ("Discussion","Post decisions and reply to any item. Turn a note into an editable draft.",Gold)}){
                body.Children.Add(Box(Stack(T(spec.Item1,14,spec.Item3,true,4),T(spec.Item2,13,Soft)),"102223",13,11,Line).M(0,0,0,8));
            }
        }
        void ExportCopy(){
            var dialog=new SaveFileDialog{Filter="Encrypted team copy|*.rdboard",DefaultExt=".rdboard",AddExtension=true,FileName="RelayDesk-team.rdboard"};
            if(dialog.ShowDialog(this)!=true)return;
            var file=dialog.FileName;
            if(File.Exists(file)){Notify("Choose a new filename. Existing files are kept.",Gold);return;}
            var password=pass.Password;pass.Clear();
            _=Work("Encrypting the copy…",async ()=>{
                await Task.Run(()=>TeamRoom.Export(file,password,items));if(Live()){ListView();Notify("Encrypted copy saved.",Mint);}
            });
        }
        void ExportForm(){
            Notify("Export a separate copy");
            if(pass.Parent is Panel parent)parent.Children.Remove(pass);
            pass.Clear();
            Show(Box(Stack(T($"Include all {items.Count} loaded posts",17,Ink,true,8),
                T("Anyone with this copy and its new passphrase can review posts and import selected items.",13,Soft,false,15),
                Label("New passphrase   ·   At least 14 characters"),pass,
                Row(B("Save encrypted copy",ExportCopy,"main"),B("Back",()=>{pass.Clear();LoadedRoom();}).M(5)).M(0,13)),"132829",17,12,Line));
        }
        void Post(TeamPost item,Job? link=null){
            if(!Live()||session==null||!Ask($"Publish “{item.Title}” as {item.Author}?\n\nEveryone with access to this team can read the displayed text. Check it for secrets first."))return;
            _=Work("Publishing encrypted post…",async ()=>{
                await Task.Run(()=>session.Publish(item));
                if(link!=null&&p.Tasks.Contains(link)&&link.Name.Trim()==item.Title&&link.Brief==item.Text&&link.Stage==item.Stage&&link.Category==item.Category){
                    item.Link(p,link);Save();
                }
                if(!Live())return;
                filter="";tab=item.Kind=="Agent"?2:item.Kind=="Note"?3:1;
                items.Insert(0,item);ListView();Notify("Published. Sync to check for other members’ revisions.",Mint);
            });
        }
        void PreviewPublish(TeamPost item,Job? link=null){
            item.Validate();Notify("Review before publishing");
            var head=item.Kind=="Task"?item.Category+"   /   "+item.Stage:item.Kind;
            Show(Box(Stack(T(head,13,Mint,true,8),T(item.Title,18,Ink,true,9),T(item.Text==""?"No brief supplied":item.Text,14,Soft,false,17),
                T("Only this post, your display name, the time and revision links will be shared.",12,Gold,false,13),
                Row(B("Publish",()=>Post(item,link),"main"),B("Back",LoadedRoom).M(5))),"132829",18,12,Line));
        }
        void ShareTask(){
            var pick=Pick(p.Tasks,p.Tasks.Contains(job)?job:p.Tasks[0]);pick.DisplayMemberPath=nameof(Job.Name);
            Notify("Share a board task");
            Show(Box(Stack(Label("Select a local task"),pick,T("Only title, brief, category and stage are included.",13,Soft).M(0,9),
                Row(B("Preview",()=>Guard(()=>{
                    var task=(Job)pick.SelectedItem;
                    var saved=prefs.Links.Values.FirstOrDefault(l=>l.JobId==task.Id);
                    var previous=items.FirstOrDefault(i=>i.Id==saved?.Revision&&i.Kind=="Task");
                    if(previous!=null&&items.Any(i=>i.Parent==previous.Id&&i.Kind=="Task")&&!Ask("Another revision exists. Publish a separate revision for review?"))return;
                    PreviewPublish(TeamPost.Card(prefs.Author,task,previous),task);
                }),"main"),B("Back",LoadedRoom).M(6)).M(0,16)),"132829",16,12,Line));
        }
        void OfferAgent(){
            var pick=Pick(p.Roster,current);
            Notify("Publish to the agent market");
            Show(Box(Stack(Label("Choose an agent"),pick,T("Only the agent’s name and role are included. Review the instructions carefully.",13,Soft).M(0,9),
                Row(B("Preview",()=>Guard(()=>PreviewPublish(TeamPost.AgentPost(prefs.Author,(Agent)pick.SelectedItem))),"main"),
                    B("Back",LoadedRoom).M(6)).M(0,16)),"132829",16,12,Line));
        }
        void Note(TeamPost? parent=null){
            var title=Input(parent?.Title??"");title.MaxLength=100;
            var text=Input("",155);text.MaxLength=8000;
            Notify(parent==null?"Post an update":"Reply to "+parent.Author);
            Show(Box(Stack(Label("Title"),title,Label("Your message").M(0,12,0,7),text,
                Row(B("Publish",()=>Guard(()=>Post(TeamPost.New(prefs.Author,"Note",title.Text,text.Text.Trim(),parent:parent))),"main"),
                    B("Back",LoadedRoom).M(5)).M(0,16)),"132829",16,12,Line));
        }
        void Review(TeamPost item){
            Notify("Review shared text before bringing it into your project.");
            var fields=Stack(T(item.Kind+"   /   "+item.Author+"   ·   "+item.When.LocalDateTime.ToString("g"),12,Mint,true,6),
                T(item.Title,19,Ink,true,9),T(item.Text==""?"No brief supplied":item.Text,14,Ink,false,14));
            var actions=new WrapPanel();
            void Add(string title,Action click,string style="soft")=>actions.Children.Add(B(title,()=>Guard(click),style).M(0,0,7,6));
            void Applied(){
                Log(p,"Team import   /   "+item.Title);Save();RenderTasks();ListView();Notify("Added to "+p.Name+".",Mint);
            }
            bool used=prefs.Applied.Contains(item.Id);
            if(item.Kind=="Task"){
                fields.Children.Add(T(item.Category+"   /   "+item.Stage,13,Mint,true,10));
                var existing=item.Bound(p);
                if(existing!=null){
                    var safe=item.CanApply(p);
                    fields.Children.Add(Box(Stack(T("Local copy   ·   "+existing.Stage,12,Blue,true,5),
                        T(existing.Name,15,Ink,true,5),T(existing.Brief,13,Soft)),"0D1C1E",13).M(0,0,0,12));
                    if(safe)Add("Apply revision",()=>{
                        if(!Ask("Replace the local title, brief, category and stage with this revision?"))return;
                        item.Apply(p,current.Id,true);Applied();
                    },"main");
                    else if(!used)fields.Children.Add(T("The task changed, is running or belongs to another revision. Keep both copies to compare.",13,Gold,false,10));
                }
                if(!used)Add(existing==null?"Add to board":"Keep both",()=>{item.Apply(p,current.Id,false);Applied();},existing==null?"main":"soft");
            }
            if(item.Kind=="Agent"&&!used){
                var host=Pick(state.Profiles,state.Profiles.FirstOrDefault(HardwareConfig.IsLocal)??state.Profiles[0]);
                fields.Children.Add(Label("Local assignment"));fields.Children.Add(host);
                fields.Children.Add(T("Starts outside Team mode with cloud, file, desktop and terminal permissions off.",13,Soft).M(0,8,0,13));
                Add("Add agent",()=>{item.Recruit(p,(Profile)host.SelectedItem);Applied();},"main");
            }
            if(item.Kind=="Note")Add("Open as draft",()=>DraftSkill(new Recipe{Name=item.Title,Body=item.Text}),"main");
            if(used)fields.Children.Add(T("Already shared or imported",13,Mint,false,10));
            if(session!=null)Add("Reply",()=>Note(item));
            Add("Back",LoadedRoom,"");
            fields.Children.Add(actions);Show(Box(fields,"132829",16,12,Line));
            var related=items.Where(i=>i.Thread==item.Thread&&i.Id!=item.Id).ToList();
            if(related.Count>0)body.Children.Add(T("Discussion and revisions",16,Ink,true).M(0,18,0,10));
            foreach(var other in related)
                body.Children.Add(Box(Dock(Stack(T(other.Author+"   /   "+other.Kind,13,Mint,true,5),Clip(other.Text,13,Soft)),right:B("View",()=>Review(other))),"102223",12).M(0,0,0,7));
        }
        void ListView(){
            var top=new WrapPanel();
            void ActionButton(string name,Action click,string style="soft")=>top.Children.Add(B(name,()=>Guard(click),style).M(0,0,7,7));
            if(session!=null){
                ActionButton("Sync now",()=>_=Work("Reading shared posts…",Reload),"main");
                ActionButton("Share task",ShareTask);ActionButton("Publish agent",OfferAgent);ActionButton("Post update",()=>Note());
            }
            if(items.Count>0)ActionButton("Export copy",ExportForm);
            ActionButton("Lock",()=>OpenHub("Team"),"");
            string[] labels=["All","Tasks","Agent market","Updates"];
            var tabs=new WrapPanel();
            for(int index=0;index<labels.Length;index++){
                int n=index;
                tabs.Children.Add(B(labels[n],()=>{tab=n;filter="";shown=20;ListView();},n==tab?"active":"").M(0,0,5,5));
            }
            var search=Input(filter);var cards=Stack();
            void Draw(){
                cards.Children.Clear();
                var matches=items.Where(i=>(tab==0||i.Kind==new[]{"","Task","Agent","Note"}[tab])&&
                    (i.Author+" "+i.Title+" "+i.Text).Contains(filter,StringComparison.OrdinalIgnoreCase)).ToList();
                foreach(var i in matches.Take(shown)){
                    var title=Clip(i.Title,15,Ink,true);
                    var info=Clip(i.Author+"   ·   "+i.When.LocalDateTime.ToString("dd MMM HH:mm")+"   /   "+i.Kind+
                        (i.Kind=="Task"?"   ·   "+i.Stage:"")+(prefs.Applied.Contains(i.Id)?"    ✓":""),12,i.Kind=="Agent"?Blue:Mint);
                    int count=items.Count(x=>x.Parent==i.Id);
                    var action=B(count>0?$"Review  ·  {count} replies":"Review",()=>Review(i),"soft");
                    cards.Children.Add(Box(Dock(Stack(title,info.M(0,4),Clip(i.Text,13,Soft).M(0,6)),Badge(i.Author,i.Kind=="Agent"?1:0).M(0,0,12),action.M(8)),"132829",13,12,Line).M(0,0,0,8));
                }
                if(matches.Count>shown)cards.Children.Add(B("More posts",()=>{shown+=20;Draw();},"soft"));
                if(matches.Count==0)cards.Children.Add(Box(T(filter!=""?"No matching posts.":tab==2?"Use Publish agent to list your first role.":"Nothing here yet. Share a task, publish a role or post a team update.",14,Soft),"102223",18,12,Line));
            }
            search.TextChanged+=(_,_)=>{filter=search.Text.Trim();shown=20;Draw();};
            Show(top,tabs.M(0,10),Dock(search,left:T("Search",13,Soft).M(0,0,12)).M(0,6,0,13),cards);
            Draw();
        }
        Welcome();
    }
}
