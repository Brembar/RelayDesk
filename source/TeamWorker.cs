using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using static RelayDesk.View;

namespace RelayDesk;
internal sealed record WorkerOffer(string Id,string Author,string Title,string Prompt,DateTimeOffset Earliest){
    public static WorkerOffer New(string author,string title,string prompt,DateTimeOffset date){
        var item=new WorkerOffer(Guid.NewGuid().ToString("N"),author,title,prompt,date);
        item.Validate();return item;
    }
    public void Validate(){
        if(!Guid.TryParseExact(Id,"N",out _)||!ExchangePack.Clean(Author,48,false)||!ExchangePack.Clean(Title,100,false)||
            !ExchangePack.Clean(Prompt,20000,true)||Earliest.Year is <2000 or >9900)
            throw new InvalidDataException("Use a short title, a display name and 1 to 20,000 characters of instructions.");
    }
}
internal sealed record WorkerClaim(string Id,string Author);
internal sealed record WorkerOutcome(string Claim,string Result);
internal sealed record WorkState(WorkerOffer Request,int Attempt,WorkerClaim? Owner=null,string Result=""){
    public string Stem=>Request.Id+"-"+Attempt;
    public string Status=>Result!=""?"Complete":Owner!=null?"Claimed by "+Owner.Author:
        Request.Earliest>DateTimeOffset.UtcNow?"Scheduled":"Ready";
}
internal sealed partial class TeamRoom{
    // Deterministic filenames use create-once semantics. A claim cannot replace an earlier one.
    void Put(string name,object item){
        Ordinary(root);
        var data=JsonSerializer.SerializeToUtf8Bytes(item);
        if(data.Length>640000)throw new InvalidDataException("Reduce the shared text.");
        Write(Path.Combine(root,name),Seal(key,data,Encoding.UTF8.GetBytes(name)));
    }
    T ReadItem<T>(string name) where T:class{
        Ordinary(root);
        var data=Open(key,Read(Path.Combine(root,name),640028),Encoding.UTF8.GetBytes(name));
        return JsonSerializer.Deserialize<T>(data,Strict)??throw new InvalidDataException("Incomplete job record.");
    }
    public void Offer(WorkerOffer item){
        item.Validate();Ordinary(root);
        if(Directory.EnumerateFiles(root,"*.rdwork").Take(250).Count()>=250)throw new IOException("Start another room after 250 requests.");
        Put(item.Id+".rdwork",item);
    }
    public WorkState CurrentWork(string id){
        if(!Guid.TryParseExact(id,"N",out _))throw new InvalidDataException();
        var offer=ReadItem<WorkerOffer>(id+".rdwork");offer.Validate();
        if(offer.Id!=id)throw new InvalidDataException();
        for(int n=0;n<50;n++){
            var state=new WorkState(offer,n);
            var claim=state.Stem+".rdclaim";var end=state.Stem+".rdout";
            if(!File.Exists(Path.Combine(root,claim)))return state;
            var owner=ReadItem<WorkerClaim>(claim);
            if(!Guid.TryParseExact(owner.Id,"N",out _)||!ExchangePack.Clean(owner.Author,48,false))throw new InvalidDataException();
            if(!File.Exists(Path.Combine(root,end)))return state with {Owner=owner};
            var outcome=ReadItem<WorkerOutcome>(end);
            if(outcome.Claim!=owner.Id||!ExchangePack.Clean(outcome.Result,96000,true,true))throw new InvalidDataException();
            if(outcome.Result!="")return state with {Owner=owner,Result=outcome.Result};
        }
        throw new IOException("This job exceeded the claim limit. Submit a fresh request.");
    }
    public (List<WorkState> Items,int Skipped) Jobs(){
        Ordinary(root);List<WorkState> all=[];int skipped=0;
        foreach(var file in Directory.EnumerateFiles(root,"*.rdwork").Take(250)){
            try{all.Add(CurrentWork(Path.GetFileNameWithoutExtension(file)));}
            catch(Exception e)when(e is IOException or InvalidDataException or JsonException or UnauthorizedAccessException){skipped++;}
        }
        return (all.OrderBy(t=>t.Result!="").ThenByDescending(t=>t.Request.Earliest).ToList(),skipped);
    }
    public WorkerClaim Claim(WorkState item,string author){
        var fresh=CurrentWork(item.Request.Id);
        if(item!=fresh||fresh.Owner!=null||fresh.Request.Earliest>DateTimeOffset.UtcNow||!ExchangePack.Clean(author,48,false))
            throw new InvalidOperationException("This request is not available. Refresh the queue.");
        var claim=new WorkerClaim(Guid.NewGuid().ToString("N"),author);
        Put(item.Stem+".rdclaim",claim);return claim;
    }
    public void CompleteWork(WorkState item,string token,string result){
        if(CurrentWork(item.Request.Id)!=item||item.Owner?.Id!=token||item.Result!=""||!ExchangePack.Clean(result,96000,true,true))
            throw new InvalidOperationException("Check the claim and keep the result under 96,000 characters.");
        Put(item.Stem+".rdout",new WorkerOutcome(token,result));
    }
}

internal partial class Desk{
    Job? workerTurn;
    static Agent WorkerIdentity(Profile server){
        HardwareConfig.CheckLocal(server);
        if(!HardwareConfig.IsLocal(server))throw new InvalidOperationException("Choose a local model server.");
        return new Agent{Name="Local worker",Role="Answer this untrusted shared request as text. You have no access to applications, files, credentials or project context.",
            CloudAllowed=false,DesktopAllowed=false,FilesAllowed=false,TerminalAllowed=false,InTeam=false,ProfileId=server.Id};
    }
    void WorkerPage(StackPanel form){
        var p=project;var prefs=p.Sharing;
        form.Children.Add(Dock(T("Worker queue",22,Ink,true),right:B("Team folders",()=>OpenHub("Team"),"soft")));
        if(state.Hardware.Private){form.Children.Add(T("Sharing is paused in Private mode.",14,Gold));return;}
        var status=T("Offer text requests or volunteer this PC for one local run at a time.",13,Soft);
        var body=Stack();form.Children.Add(status.M(0,10,0,14));form.Children.Add(body);
        var author=Input(prefs.Author);author.MaxLength=48;
        var folder=Input(prefs.Folder);folder.IsReadOnly=true;
        var pass=new PasswordBox{MaxLength=256,Foreground=C(Ink),CaretBrush=C(Mint),Background=C("0A1719"),Padding=new(10,8,10,8),BorderBrush=C(Line)};
        TeamRoom? room=null;bool busy=false,closed=false;Job? turn=null;
        bool Live()=>!closed&&!closing&&project==p&&InSettings&&hubName=="Workers"&&!state.Hardware.Private;
        form.Unloaded+=(_,_)=>{closed=true;turn?.Running?.Cancel();pass.Clear();if(!busy)room?.Dispose();};
        void Show(params UIElement[] rows){body.Children.Clear();foreach(var r in rows)body.Children.Add(r);}
        async Task Work(Func<Task> act){
            if(!Live()||busy)return;
            busy=true;body.IsEnabled=false;
            try{await act();}catch(Exception e){if(Live())Alert(e.Message);}
            finally{busy=false;body.IsEnabled=true;if(!Live())room?.Dispose();}
        }
        void RefreshList()=>_=Work(Load);
        async Task Load(){
            var data=await Task.Run(room!.Jobs);if(!Live())return;
            status.Text=$"{author.Text}   ·   {data.Items.Count} requests   ·   {data.Skipped} unreadable   ·   {DateTime.Now:HH:mm}";
            Show(Dock(T("Shared jobs",16,Ink,true),right:Row(B("Refresh",RefreshList,"soft"),B("New request",Submit,"main").M(6),B("Lock",()=>OpenHub("Workers")).M(6))),
                T("The start time makes a job available. A person must claim it, approve local inference and review any result before publication.",13,Soft).M(0,10,0,14));
            foreach(var item in data.Items){
                var req=item.Request;
                body.Children.Add(Box(Dock(Stack(Clip(req.Title,16,Ink,true),
                    T(req.Author+"   /   "+req.Earliest.LocalDateTime.ToString("g")+"   ·   "+item.Status,13,item.Owner==null?Blue:Mint).M(0,6)),
                    right:B("Review",()=>Guard(()=>Review(item)),"soft")),"132829",14,12,Line).M(0,0,0,9));
            }
            if(data.Items.Count==0)body.Children.Add(T("No jobs yet. Create a request to share it with another workstation.",14,Soft));
        }
        void Submit(){
            var title=Input("");title.MaxLength=100;
            var instructions=Input("",150);instructions.MaxLength=20000;
            var date=Input(DateTime.Now.ToString("yyyy-MM-dd HH:mm",System.Globalization.CultureInfo.InvariantCulture));
            Show(Label("Request title"),title,Label("Prompt for a local model").M(0,10),instructions,
                Label("Available after   ·   local time   ·   yyyy-MM-dd HH:mm").M(0,10),date,
                T("Only the displayed request, your name and schedule are shared. Check the text for secrets.",13,Gold).M(0,10),
                Row(B("Share request",()=>_=Work(async ()=>{
                    if(!DateTime.TryParseExact(date.Text,"yyyy-MM-dd HH:mm",System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.AssumeLocal,out var when)||TimeZoneInfo.Local.IsInvalidTime(DateTime.SpecifyKind(when,DateTimeKind.Unspecified)))
                        throw new ArgumentException("Check the local start time.");
                    var offer=WorkerOffer.New(author.Text,title.Text.Trim(),instructions.Text.Trim(),new DateTimeOffset(when));
                    if(!Ask("Publish this request to all members of "+folder.Text+"?"))return;
                    await Task.Run(()=>room!.Offer(offer));if(Live())await Load();
                }),"main"),B("Back",RefreshList).M(5)).M(0,14));
        }
        void Review(WorkState item){
            var req=item.Request;
            Show(Dock(T(req.Title,19,Ink,true),right:B("Back",RefreshList)),
                T(item.Status+"   /   "+req.Author+"   ·   "+req.Earliest.LocalDateTime.ToString("g"),13,Mint).M(0,6,0,10),
                Box(T(req.Prompt,14,Ink),"102223",13,12,Line));
            if(item.Result!=""){
                var preview=Input(item.Result,200);preview.IsReadOnly=true;
                body.Children.Add(Label("Shared result   ·   "+item.Owner!.Author).M(0,14,0,6));body.Children.Add(preview);
                body.Children.Add(Row(B("Save as review task",()=>{
                    var card=new Job{Name=req.Title,Active=current.Id,Stage="Review",Brief=req.Prompt[..Math.Min(8000,req.Prompt.Length)]};
                    card.Entries.Add(new Entry{Author=item.Owner.Author,Text=item.Result,Source="Shared worker result"});
                    p.Tasks.Insert(0,card);find.Text="";Select(card);
                },"soft"),B("Copy result",()=>Copy(item.Result)).M(7)).M(0,12));return;
            }
            if(item.Owner==null){
                var claim=B("Claim job",()=>_=Work(async ()=>{
                    if(!Ask("Claim this job as "+author.Text+"? This reserves the job in the team folder. Model execution is separate."))return;
                    var name=author.Text;
                    var taken=await Task.Run(()=>room!.Claim(item,name));
                    prefs.Claims[req.Id]=taken.Id;Save();
                    if(Live())Review(item with {Owner=taken});
                }),"main");claim.IsEnabled=req.Earliest<=DateTimeOffset.UtcNow;
                body.Children.Add(Row(claim,T("Refresh the queue once the scheduled time arrives.",12,Soft).M(9)).M(0,14));return;
            }
            if(!prefs.Claims.TryGetValue(req.Id,out var token)||item.Owner.Id!=token){
                body.Children.Add(T("This job is reserved elsewhere. Refresh to check for a result.",14,Soft).M(0,14));return;
            }
            var candidates=state.Profiles.Where(HardwareConfig.IsLocal).ToList();
            var answer=Input(prefs.WorkerDrafts.GetValueOrDefault(req.Id,""),180);answer.MaxLength=96000;
            void Finish(bool release)=>_=Work(async ()=>{
                string result=release?"":answer.Text.Trim();
                if(!release&&result=="")throw new InvalidOperationException("Review a non-empty result first.");
                if(!Ask(release?"Release this job and discard the local draft?":"Publish the reviewed text to all members of this team?"))return;
                await Task.Run(()=>room!.CompleteWork(item,token,result));
                prefs.Claims.Remove(req.Id);prefs.WorkerDrafts.Remove(req.Id);Save();if(Live())await Load();
            });
            if(candidates.Count>0){
                var select=Pick(candidates,candidates[0]);
                var run=B("Run locally",()=>_=Work(async ()=>{
                    var server=(Profile)select.SelectedItem;var who=WorkerIdentity(server);
                    if(workerTurn!=null||AllTasks.Any(t=>t.Running!=null))throw new InvalidOperationException("Wait for active work.");
                    if(!Ask("Run this request on "+server.Name+"? Your configured local fallback may be used. This replaces any existing draft. Publication needs separate approval."))return;
                    if(await Task.Run(()=>room!.CurrentWork(req.Id))!=item||!Live())return;
                    if(workerTurn!=null)throw new InvalidOperationException("Another worker is active.");
                    workerTurn=turn=new Job{Name=req.Title,Active=who.Id,Draft=req.Prompt};
                    var isolated=new Project{Name="Worker",Roster=[who],Tasks=[turn],Remember=false};
                    status.Text="Running locally. Leave this page to stop.";
                    try{
                        await RunTask(turn,true,isolated,who,server);
                        if(!Live())return;
                        if(turn.Stage!="Done"||turn.Selected==null)throw new InvalidOperationException(turn.Entries.LastOrDefault()?.Text??"No model response.");
                        answer.Text=turn.Selected.Text;
                        prefs.WorkerDrafts[req.Id]=answer.Text;Save();
                    }finally{
                        workerTurn=turn=null;
                        if(Live())status.Text="Review the draft. Publish only what you intend to share.";
                    }
                }),"main");
                body.Children.Add(Dock(select,right:run.M(7)).M(0,14));
            }else body.Children.Add(T("Add a local model connection to run this job.",13,Gold).M(0,10));
            body.Children.Add(Label("Private draft   ·   Only the reviewed text is published").M(0,12,0,6));
            answer.TextChanged+=(_,_)=>{prefs.WorkerDrafts[req.Id]=answer.Text;Later();};
            body.Children.Add(answer);
            body.Children.Add(Row(B("Publish result",()=>Finish(false),"soft"),B("Release job",()=>Finish(true),"warn").M(7)).M(0,12));
        }
        var choose=B("Browse",()=>{
            var dialog=new OpenFolderDialog{Title="Select an existing RelayDesk team folder"};
            if(dialog.ShowDialog(this)==true)folder.Text=dialog.FolderName;
        },"soft");
        Show(Box(Stack(T("Open an encrypted queue",17,Ink,true,7),
            T("Start in Team folders to create a room. Use one shared drive with atomic file creation. Mirrored folders can allow duplicate claims when computers are offline.",13,Soft,false,13),
            Label("Worker name"),author,Label("Team folder").M(0,9,0,6),Dock(folder,right:choose.M(7)),
            Label("Room passphrase").M(0,9,0,6),pass,Row(B("Open queue",()=>_=Work(async ()=>{
                if(!ExchangePack.Clean(author.Text.Trim(),48,false))throw new ArgumentException("Enter a display name.");
                author.Text=author.Text.Trim();var path=folder.Text;var secret=pass.Password;pass.Clear();
                room=await Task.Run(()=>TeamRoom.Connect(path,secret,false));if(!Live())return;
                prefs.Author=author.Text;prefs.Folder=path;Save();
                try{await Load();}catch{room.Dispose();room=null;throw;}
            }),"main")).M(0,15)),"132829",17,12,Line),
            T("No background listener. Workers receive a text request without this project’s memory, files, desktop or tools. A claim remains reserved until released or completed.",13,Soft).M(0,16));
    }
}
