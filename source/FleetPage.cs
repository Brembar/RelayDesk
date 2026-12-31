using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using static RelayDesk.View;
namespace RelayDesk;

internal partial class Desk {
    CancellationTokenSource? fleetStop;
    List<WorkState>? fleetExample;

    void FleetPage(StackPanel form) {
        var p=project;var local=p.Sharing;
        var status=T("Open a shared room to review text requests. Each PC takes another request only when a slot is free.",13,Soft);
        var stop=B("Stop batch",()=>fleetStop?.Cancel(),"warn");stop.Visibility=Visibility.Collapsed;
        form.Children.Add(Dock(T("Worker fleet",23,Ink,true),right:Row(stop.M(0,0,8),B("Workers",()=>OpenHub("Workers"),"soft"),B("Team folders",()=>OpenHub("Team"),"soft").M(8))));
        form.Children.Add(status.M(0,10,0,14));
        if(state.Hardware.Private){status.Text="Team folders are paused in Private mode.";return;}
        var pass=new PasswordBox{MaxLength=256,Foreground=C(Ink),CaretBrush=C(Mint),Background=C("0A1719"),Padding=new(10,8,10,8),BorderBrush=C(Line)};
        var folder=Input(local.Folder);folder.IsReadOnly=true;
        var author=Input(local.Author);author.MaxLength=48;
        var body=Stack();form.Children.Add(body);
        TeamRoom? room=null;
        bool busy=false,closed=false;
        CancellationTokenSource? owned=null;
        bool Live()=>!closed&&!closing&&InSettings&&project==p&&hubName=="Fleet"&&!state.Hardware.Private;
        bool Ready()=>Live()&&state.Hardware.PauseReason()==null&&labStop==null&&
            !AllTasks.Any(t=>t.Running!=null)&&!state.Projects.Any(q=>q.Missions.Any(m=>m.Run!=null));
        form.Unloaded+=(_,_)=>{closed=true;owned?.Cancel();pass.Clear();if(!busy)room?.Dispose();};
        void Tell(string text,string color=Soft){status.Text=text;status.Foreground=C(color);}
        async void Work(Func<Task> start){
            if(busy||!Live())return;
            busy=true;body.IsEnabled=false;
            try{await start();}
            catch(OperationCanceledException){if(Live())Tell("Batch stopped. Review or release reserved requests in Workers.",Gold);}
            catch(Exception e){if(Live())Tell(e.Message+" Check reservations in Workers.",Gold);}
            finally{
                busy=false;body.IsEnabled=true;
                if(!Live()){room?.Dispose();pass.Clear();body.Children.Clear();}
            }
        }
        async Task Load(){
            var data=await Task.Run(room!.Jobs);if(!Live())return;
            var list=data.Items.Where(w=>FleetAvailable(w,local)).OrderBy(w=>w.Request.Earliest).ToList();
            Tell($"{list.Count} ready   /   {data.Items.Count} in room   /   {data.Skipped} unreadable   /   {local.WorkerDrafts.Count} local drafts",Mint);
            QueueView(list);
        }
        async Task<string> Generate(WorkState item,Profile host,CancellationToken token){
            token.ThrowIfCancellationRequested();
            var who=WorkerIdentity(host);
            var turn=new Job{Name=item.Request.Title,Active=who.Id,Draft=item.Request.Prompt};
            var isolated=new Project{Name="Fleet worker",Roster=[who],Tasks=[turn],Remember=false};
            using var registration=token.Register(()=>{
                if(Dispatcher.CheckAccess())turn.Running?.Cancel();
                else Dispatcher.BeginInvoke(()=>turn.Running?.Cancel());
            });
            await RunTask(turn,true,isolated,who,host);
            token.ThrowIfCancellationRequested();
            if(turn.Stage!="Done"||turn.Selected==null)
                throw new InvalidOperationException("No complete response from "+host.Name+".");
            return turn.Selected.Text;
        }
        void QueueView(List<WorkState> list){
            body.Children.Clear();
            var options=state.Profiles.Where(FleetHost).ToList();
            var saved=p.Intelligence.FleetHosts??=[];
            var enabled=options.Where(h=>saved.Contains(h.Id)).ToList();
            if(enabled.Count==0&&options.Count>0)enabled.Add(options[0]);
            var slots=Pick(Enumerable.Range(1,Math.Min(4,Math.Max(1,options.Count))),1);
            var hostList=Stack();
            var pending=new List<WorkState>();
            var labels=new Dictionary<string,TextBlock>();
            var counter=T("",13,Mint,true);
            var controls=Stack();
            var queue=Stack();
            var run=B("Run reviewed batch",()=>Work(Start),"main");
            void Update(){
                counter.Text=$"{pending.Count} of 12 reviewed   ·   {enabled.Count} "+(enabled.Count==1?"profile":"profiles");
                run.IsEnabled=pending.Count>0&&enabled.Count>0&&room!=null&&slots.SelectedIndex+1<=enabled.Count;
            }
            void Profiles(){
                hostList.Children.Clear();
                foreach(var host in options){
                    bool chosen=enabled.Contains(host);
                    var title=Stack(Clip((chosen?"✓   ":"+   ")+host.Name,14,chosen?Mint:Ink,true),Clip(host.Model==""?"Auto  /  on device":host.Model,12,Soft).M(0,3));
                    var b=B(title,()=>{
                        if(chosen)enabled.Remove(host);else enabled.Add(host);
                        p.Intelligence.FleetHosts=enabled.Select(h=>h.Id).ToList();Save();
                        if(slots.SelectedIndex>=enabled.Count)slots.SelectedIndex=0;
                        Profiles();Update();
                    },chosen?"active":"soft",host.Url);b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                    hostList.Children.Add(b.M(0,0,0,6));
                }
                if(options.Count==0)hostList.Children.Add(T("Add a local loopback connection first.",13,Gold,false,9));
            }
            async Task Start(){
                if(room==null||fleetStop!=null||workerTurn!=null||!Ready())
                    throw new InvalidOperationException(state.Hardware.PauseReason()??"Finish other active work before starting a batch.");
                var chosen=pending.ToList();var hosts=enabled.Select(SnapshotHost).ToList();int parallel=slots.SelectedIndex+1;
                var fallback=state.Profiles.FirstOrDefault(h=>h.Id==state.Hardware.FallbackId&&FleetHost(h));
                string names=string.Join("\n",hosts.Select(h=>h.Name+"  /  "+(h.Model==""?"Auto":h.Model)+"  /  "+h.Url));
                string backup=fallback==null?"":"\nLocal fallback may use "+fallback.Name+" at "+fallback.Url+".";
                if(!Ask($"Claim up to {chosen.Count} reviewed requests as {author.Text} in {folder.Text}?\n\nRun up to {parallel} at a time using\n{names}{backup}\n\nEach claim is visible to the team. Drafts stay on this PC until you review and publish in Workers. Leaving stops this batch and keeps existing claims."))return;
                if(!Ready()||workerTurn!=null||fleetStop!=null)return;
                using var batch=new CancellationTokenSource();fleetStop=owned=batch;
                workerTurn=new Job{Name="Fleet batch"};
                var monitor=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(500)};
                monitor.Tick+=(_,_)=>{if(!Ready())batch.Cancel();};monitor.Start();
                stop.Visibility=Visibility.Visible;
                void Progress(WorkState w,string text){
                    if(!Live())return;
                    labels[w.Request.Id].Text=text;Tell(w.Request.Title+"   /   "+text,Mint);
                }
                try{
                    var result=await RunFleet(room,local,author.Text,chosen,hosts,parallel,Ready,state.Save,Generate,Progress,batch.Token);
                    if(Live())Tell($"{result.Saved} private drafts   /   {result.Skipped} skipped. Open Workers to review, publish or release.",Mint);
                }finally{
                    monitor.Stop();workerTurn=null;owned=fleetStop=null;
                    stop.Visibility=Visibility.Collapsed;
                    body.IsEnabled=true;controls.IsEnabled=false;queue.IsEnabled=false;
                }
            }
            slots.SelectionChanged+=(_,_)=>Update();
            Profiles();Update();
            var bar=Dock(counter,right:Row(B("Refresh",()=>Work(Load),"soft"),B("Lock",()=>OpenHub("Fleet")).M(6)));
            body.Children.Add(bar.M(0,0,0,12));
            controls.Children.Add(Stack(T("Local profiles",16,Ink,true,10),hostList,
                B("Manage accounts",()=>Settings("Hosts"),"soft").M(0,3,0,12),
                Label("Concurrent requests"),slots,
                T("Select at least one profile per slot. Faster profiles pick up more work.",12,Soft).M(0,9,0,14),run,
                T("Leaving stops this batch. Review private drafts or release claims in Workers.",12,Soft).M(0,12)));
            var panel=Box(controls,"142C2C",15,12,Line);panel.Width=272;panel.VerticalAlignment=VerticalAlignment.Top;
            if(list.Count==0)queue.Children.Add(T("No available requests. Offer a request in Workers or refresh when the next scheduled job is due.",14,Soft));
            foreach(var item in list){
                var req=item.Request;
                var tag=T("Ready",12,Mint,true);labels[req.Id]=tag;
                var detail=Stack();detail.Visibility=Visibility.Collapsed;
                var review=B("Review",()=>detail.Visibility=detail.IsVisible?Visibility.Collapsed:Visibility.Visible,"soft");
                var prompt=Input(req.Prompt,114);prompt.IsReadOnly=true;
                Button add=null!;
                add=B("Include request",()=>{
                    if(pending.Remove(item)){tag.Text="Ready";add.Content="Include request";}
                    else{
                        if(pending.Count>=12){Tell("A batch holds up to 12 requests.",Gold);return;}
                        pending.Add(item);tag.Text="Reviewed";add.Content="Remove request";
                    }
                    Update();
                },"active");
                detail.Children.Add(Stack(prompt,add.M(0,8)).M(0,10));
                var head=Dock(Stack(Clip(req.Title,15,Ink,true),Clip(req.Author+"   /   "+req.Earliest.LocalDateTime.ToString("g"),12,Soft).M(0,5)),
                    right:Row(tag.M(0,0,11),review));
                queue.Children.Add(Box(Stack(head,detail),"132829",14,12,Line).M(0,0,0,9));
            }
            body.Children.Add(Dock(queue,panel.M(0,0,14)));
        }
        if(App.Testing&&fleetExample!=null){
            Tell("Offline test room   /   "+fleetExample.Count+" ready   /   no requests selected",Mint);
            QueueView(fleetExample);return;
        }
        var choose=B("Browse",()=>{
            var dialog=new OpenFolderDialog{Title="Select an encrypted team folder"};
            if(dialog.ShowDialog(this)==true)folder.Text=dialog.FolderName;
        },"soft");
        var open=B("Review queue",()=>Work(async()=>{
            string name=author.Text.Trim(),path=folder.Text;
            if(!ExchangePack.Clean(name,48,false))throw new ArgumentException("Enter a worker name.");
            var secret=pass.Password;pass.Clear();
            room?.Dispose();room=await Task.Run(()=>TeamRoom.Connect(path,secret,false));if(!Live())return;
            local.Author=author.Text=name;local.Folder=path;Save();await Load();
        }),"main");
        body.Children.Add(Box(Stack(T("Connect this PC",17,Ink,true,7),
            T("Use one shared filesystem with atomic file creation. Independently synced copies can allow duplicate claims.",13,Soft,false,14),
            Label("Worker name"),author,Label("Team folder").M(0,10,0,6),Dock(folder,right:choose.M(7)),
            Label("Room passphrase").M(0,10,0,6),pass,Row(open).M(0,14)),"132829",17,12,Line));
        body.Children.Add(T("Choose up to 12 requests and one to four local slots. Each model receives only its text request. No ports are opened. Results need a separate publishing decision in Workers.",13,Soft).M(0,14));
    }
}
