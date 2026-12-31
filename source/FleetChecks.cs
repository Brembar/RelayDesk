using System.IO;
namespace RelayDesk;
internal partial class Desk {
    async Task CheckFleet(Action<bool,string> check,Func<string,int,int,Task> render){
        if(!App.Testing)throw new InvalidOperationException();
        var temp=Directory.CreateTempSubdirectory("RelayFleet-");
        bool privacy=state.Hardware.Private;
        try{
            const string pass="Temporary fleet queue for testing";
            using var first=await Task.Run(()=>TeamRoom.Connect(temp.FullName,pass,true));
            using var second=await Task.Run(()=>TeamRoom.Connect(temp.FullName,pass,false));
            var names=new[]{"Review a test plan","Draft release notes","Compare render settings","Check accessibility","List rollback steps","Summarise design choices"};
            var requested=names.Select((name,i)=>WorkerOffer.New(i%2==0?"Studio":"QA",name,"Write a short checklist for "+name.ToLowerInvariant()+".",DateTimeOffset.UtcNow.AddMinutes(-6+i))).ToList();
            foreach(var item in requested)first.Offer(item);
            var jobs=first.Jobs().Items;
            var models=new[]{new Profile{Name="A"},new Profile{Name="B"}};
            check(!FleetHost(new Profile{Kind="Cloud"})&&!FleetHost(new Profile{Url="https://example.invalid"})&&
                !FleetHost(new Profile{Model="model:cloud"})&&models.All(FleetHost),"Fleet · accept local profiles only");
            int calls=0;var used=new HashSet<string>();
            async Task<string> Answer(WorkState w,Profile host,CancellationToken token){
                calls++;used.Add(host.Id);await Task.Delay(15,token);return "Private answer "+w.Request.Id;
            }
            var a=new TeamSpace();var b=new TeamSpace();var reviewed=jobs.Take(4).ToArray();
            Task<(int Saved,int Skipped)> Race(TeamRoom room,TeamSpace prefs,string name)=>
                RunFleet(room,prefs,name,reviewed,models,2,()=>true,()=>{},Answer,(_,_)=>{},CancellationToken.None);
            var totals=await Task.WhenAll(Race(first,a,"First"),Race(second,b,"Second"));
            check(calls==4&&totals.Sum(r=>r.Saved)==4&&totals.Sum(r=>r.Skipped)==4&&used.Count==2&&
                !a.Claims.Keys.Intersect(b.Claims.Keys).Any(),"Fleet · two PCs compete for four claims exactly once across two local profiles");
            check(a.WorkerDrafts.Count+b.WorkerDrafts.Count==4&&reviewed.All(item=>first.CurrentWork(item.Request.Id).Result==""),
                "Fleet · private drafts retained without publishing");
            bool blocked=false;
            try{await RunFleet(first,a,"First",Enumerable.Repeat(jobs[4],13).ToArray(),models,1,()=>true,()=>{},Answer,(_,_)=>{},CancellationToken.None);}
            catch(InvalidOperationException){blocked=true;}
            check(blocked&&first.CurrentWork(jobs[4].Request.Id).Owner==null,"Fleet · reject oversize batch before reserving jobs");
            var interrupted=new TeamSpace();
            using var stop=new CancellationTokenSource();bool stopped=false;
            try{await RunFleet(first,interrupted,"First",jobs.Skip(4).ToArray(),models,1,()=>true,()=>{},
                (_,_,token)=>{stop.Cancel();return Task.FromCanceled<string>(token);},(_,_)=>{},stop.Token);}
            catch(OperationCanceledException){stopped=true;}
            check(stopped&&interrupted.Claims.Count==1&&interrupted.WorkerDrafts.Count==0&&first.CurrentWork(jobs[5].Request.Id).Owner==null,
                "Fleet · stop preserves owned claim, discards partial reply and leaves next job free");
            state.Hardware.Private=false;fleetExample=jobs;
            OpenHub("Fleet");await render("Fleet",1480,980);
        }finally{
            fleetExample=null;state.Hardware.Private=privacy;CloseSettings();temp.Delete(true);
        }
    }
}
