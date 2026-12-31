using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using static RelayDesk.View;
namespace RelayDesk;
internal partial class Desk{
    static List<string> StageProblems(GameKitData data){
        var problems=new List<string>();
        if(data.Plan!=""){
            var path=GameRoute.Trace(GameScene.Parse(data.Plan),data.Walk);
            if(!path.Reachable)problems.Add("Blocked walking route    /    "+path.Summary);
        }
        if(data.Frames.Length>0&&data.Target>0){
            double limit=1000d/data.Target;double p95=GameTiming.P95(data.Frames);
            if(p95>limit)problems.Add($"Frame time exceeds target    /    p95 {p95:0.00} ms against a {limit:0.00} ms budget. Reproduce on a matching route and device.");
        }
        if(data.Audit!="")problems.AddRange(GameScene.ReadAudit(data.Audit).Findings());
        return problems;
    }
    void ReviewGameCards(){
        var p=project;
        var issues=StageProblems(p.GameKit).Where(issue=>!p.Tasks.Any(j=>j.Category=="Bug"&&j.Brief==issue&&j.Stage!="Done")).Distinct().ToList();
        if(issues.Count==0){Alert("No new issues identified. This check covers a saved draft route, p95 frame time and imported selection findings only.");return;}
        var grid=Stack(T("Choose potential issues to reproduce. Each one becomes a local board card. No model will run.",13,Soft,false,12));
        var chosen=new HashSet<string>();
        foreach(var issue in issues){
            var item=new CheckBox{Content=T(issue,13,Ink),HorizontalContentAlignment=HorizontalAlignment.Stretch,IsChecked=false};
            item.Checked+=(_,_)=>chosen.Add(issue);item.Unchecked+=(_,_)=>chosen.Remove(issue);
            grid.Children.Add(item.M(0,0,0,12));
        }
        Dialog("Review QA findings",grid,()=>{
            if(project!=p||chosen.Count==0){Alert("Select at least one issue.");return false;}
            if(chosen.Count>24){Alert("Choose up to 24 issues at a time.");return false;}
            foreach(string txt in chosen)p.Tasks.Insert(0,new Job{Name=ShortText(txt.ReplaceLineEndings(" "),68),Category="Bug",Active=current.Id,Brief=txt,
                Draft="Investigate this unverified QA finding. Give reproduction steps, expected and actual behaviour, and the evidence needed to confirm a fix."});
            Log(p,"QA review    /    Added "+chosen.Count+" issues");Save();RenderTasks();OpenHub("Board");return true;
        });
    }
    static string StudioDigest(Project p,Mission m){
        var run=m.Studio;var ids=run?.Jobs.ToHashSet()??m.Work.Select(x=>x.JobId).ToHashSet();
        var calls=p.Results.Where(t=>ids.Contains(t.JobId)).ToList();
        var pending=m.Work.Where(x=>x.Stage!="Done").ToArray();
        var saved=m.Work.SelectMany(x=>x.Outputs).Distinct().ToList();
        var next=pending.FirstOrDefault(x=>x.Stage=="Review")??pending.FirstOrDefault(x=>m.Ready(x))??pending.FirstOrDefault();
        var status=next!=null?next.Title+"    /    "+(next.Reason!=""?next.Reason:next.Stage):m.TestEvidence!=""&&!m.TestPassed?"Inspect the failed test and prepare a revision.":m.Verified?"Inspect the evidence and decide whether to accept the work.":"Review the result and attach independent evidence.";
        return $"{p.Name}   /   {run?.Mode??m.Kind}\n{StudioStatus(m)}   ·   {m.Work.Count(x=>x.Stage=="Done")} of {m.Work.Count} steps\n"+
            $"{calls.Count} requests recorded   ·   {calls.Count(x=>x.Local)} local   ·   {calls.Sum(t=>t.Seconds):0.0} s combined model time\n"+
            (run==null?"":run.Summary(m)+"\n")+
            (saved.Count==0?"No output file recorded.":"Saved files    /    "+string.Join(", ",saved))+
            "\n\nNext decision\n"+status;
    }
    void BriefingPage(StackPanel form){
        var p=project;
        form.Children.Add(Dock(Stack(T("Production briefing",25,Ink,true,6),T("Review results, costs, outstanding checks and human decisions.",13,Soft)),right:B("New brief",()=>ShowStudio(p,null),"main")).M(0,4,0,16));
        var m=p.Missions.FirstOrDefault(x=>x.Id==p.SelectedMission)??p.Missions.FirstOrDefault();
        if(m==null){form.Children.Add(T("Prepare a plan in Director or Mission Control to see a briefing here.",14,Soft));return;}
        p.SelectedMission=m.Id;
        var selector=Pick(p.Missions,m);selector.SelectionChanged+=(_,_)=>{if(selector.SelectedItem is Mission n){p.SelectedMission=n.Id;OpenHub("Briefing");}};
        form.Children.Add(selector.M(0,0,0,15));
        string digest=StudioDigest(p,m);
        var final=m.Work.LastOrDefault();var result=final?.Stage=="Done"?final.Answer:"";
        var fullReport="# Production briefing\n\n"+digest+"\n\n"+MissionReport(m);
        var run=m.Studio;
        if(run!=null&&run.Charges.Count>0)fullReport+="\n\n## Cost estimates\n\n"+string.Join("\n",run.Charges.Select(x=>$"{x.When:g}    {x.Host}    £{x.Amount:F5}   {(x.Final?"estimated":"reserved")}"));
        var deliver=Stack(T(digest,15,Ink),Buttons(B("Save report",()=>SaveFile(fullReport,"studio-briefing.md"),"main"),
            B("Read locally",()=>Guard(()=>{StopPlayback();voice.Volume=state.Volume;voice.Rate=state.Rate;voice.VoiceName=state.VoiceName;voice.Speak(digest);}),"soft"),
            B("Stop voice",StopPlayback),B("Open plan",()=>{if(m.Studio==null)OpenHub(PageFor(m));else ShowStudio(p,m);},"soft"),
            B("Evidence",()=>OpenHub("Evidence"),"soft")).M(0,15));
        form.Children.Add(Box(deliver,"14332F",17,13,"376257"));
        if(result!=""){
            var read=Input(result,174);read.IsReadOnly=true;
            form.Children.Add(T("Final response",16,Ink,true).M(0,18,0,8));form.Children.Add(read);
            form.Children.Add(Buttons(B("Prepare project edits",()=>BranchFromMission(m),"soft"),B("Save as note",()=>Remember(new Entry{Text=result}),"soft"),
                B("Copy answer",()=>Copy(result))).M(0,8));
        }
        if(m.TestEvidence!=""){var log=Input(m.TestEvidence,123);log.IsReadOnly=true;form.Children.Add(Label("Local test log").M(0,14,0,7));form.Children.Add(log);}
        form.Children.Add(T("Next actions",17,Ink,true).M(0,18,0,9));
        var notes=Input("",58);notes.MaxLength=3000;
        form.Children.Add(notes);
        form.Children.Add(Buttons(B("Create follow-up task",()=>Guard(()=>{
            if(string.IsNullOrWhiteSpace(notes.Text))throw new InvalidOperationException("Write a decision or next step first.");
            var j=new Job{Active=current.Id,Category="Task",Name=ShortText(notes.Text.Trim().ReplaceLineEndings(" "),64),Brief=m.Goal,Draft=notes.Text.Trim()};
            p.Tasks.Insert(0,j);Select(j);
        }),"main"),B("Send to Director",()=>{if(string.IsNullOrWhiteSpace(notes.Text)){Alert("Add a next step first.");return;}
            if(p.Production.Goal!=""&&!Ask("Replace the existing Director draft?"))return;
            p.Production.Goal=notes.Text.Trim();p.Production.Strategy="Production";ShowStudio(p,null);
        },"soft")).M(0,8));
        var items=m.Work.Where(w=>w.JobId!="").Select(w=>(w,j:p.Tasks.FirstOrDefault(t=>t.Id==w.JobId))).Where(c=>c.j!=null);
        foreach(var pair in items){
            var task=pair.j!;var entry=task.Entries.LastOrDefault(e=>e.AgentId!="");
            form.Children.Add(Dock(Stack(Clip(pair.w.Title,14,Ink,true),Clip(entry?.Source??pair.w.Stage,12,Soft)),right:B("Inspect",()=>Select(task),"soft")).M(0,9));
        }
    }
    static string ReadinessNote(Profile host,Project p,HardwareConfig h){
        if(HardwareConfig.IsLocal(host)){
            try{HardwareConfig.CheckLocal(host);}catch(Exception e){return e.Message;}
            return h.PauseReason()??(host.Model==""?"Automatic local model · use Check models to confirm":"Local server · check that the model is loaded");
        }
        if(h.Private)return "Private mode blocks external requests.";
        if(!p.Roster.Any(a=>a.CloudAllowed&&a.InTeam))return "No current team member has cloud access.";
        if(!h.Prices.ContainsKey(HardwareConfig.PricingKey(host)))return "Studio needs a rate in Compute before a cloud run.";
        return "Cloud · review required for each request";
    }
    void ReadinessPage(StackPanel form){
        var p=project;var h=state.Hardware;
        form.Children.Add(Dock(Stack(T("Studio readiness",25,Ink,true,5),T("Inspect this project before running a production.",13,Soft)),
            right:Row(B("Refresh",()=>OpenHub("Readiness"),"soft"),B("Director",()=>OpenHub("Director"),"main").M(9))).M(0,4,0,16));
        var list=new UniformGrid{Columns=3};
        void Card(string title,string value,string tag,string hub){
            var panel=B(Stack(Clip(title,12,Soft,true),Clip(value,20,Mint,true).M(0,12,0,5),Clip(tag,12,Soft)),()=>OpenHub(hub),"soft");
            panel.HorizontalContentAlignment=HorizontalAlignment.Stretch;panel.Padding=new(15);
            list.Children.Add(panel.M(0,0,8,8));
        }
        var team=p.Roster.Where(x=>x.InTeam).ToList();
        Card("Crew",team.Count(x=>x.Staff.Available(DateTime.Now))+" / "+team.Count,"Available now","Office");
        Card("Routing",h.Private?"Private":"Review first",h.PauseLocal?"Local requests paused":h.Gaming?"Gaming mode enabled":"Gaming mode off","Compute");
        Card("Local servers",state.Profiles.Count(HardwareConfig.IsLocal).ToString(),"Configured connections","Offline");
        form.Children.Add(list);
        var gaps=Stack();var stats=T(modelBench==""?"Use Models to measure memory and refine local estimates.":modelBench,13,Soft);
        form.Children.Add(Box(Stack(Dock(T("Memory & capacity",16,Ink,true),right:B("Models",()=>OpenHub("Models"),"soft")),stats.M(0,6),gaps),"112527",15,11,Line).M(0,7,0,15));
        var hosts=state.Profiles.Where(x=>team.Any(a=>a.ProfileId==x.Id)||HardwareConfig.IsLocal(x)||x.Id==current.ProfileId).ToList();
        form.Children.Add(Dock(T("Assigned & local connections",17,Ink,true),right:B("Manage accounts",()=>Settings("Hosts"),"soft")).M(0,0,0,9));
        var cts=new CancellationTokenSource();
        form.Unloaded+=(_,_)=>{cts.Cancel();cts.Dispose();};
        foreach(var hst in hosts){
            var local=HardwareConfig.IsLocal(hst);
            var who=string.Join(", ",team.Where(a=>a.ProfileId==hst.Id).Select(a=>a.Name));
            var message=T(ReadinessNote(hst,p,h),13,Soft);
            var row=Stack(Clip(hst.Name+"    /    "+(hst.Model==""?"Default":hst.Model),15,Ink,true),Clip(who==""?"Unassigned":who,12,Mint).M(0,4),message.M(0,6));
            Button? test=null;
            if(local){
                test=B("Check models",async ()=>{
                    var token=cts.Token;
                    try{
                        test!.IsEnabled=false;HardwareConfig.CheckLocal(hst);
                        using var timer=CancellationTokenSource.CreateLinkedTokenSource(token);timer.CancelAfter(6000);
                        var ids=await LocalProbe(hst.Url,hst.Kind,timer.Token);
                        if(token.IsCancellationRequested)return;
                        message.Text=!ids.Any()?"No local models reported.":hst.Model!=""&&!ids.Contains(hst.Model)?"Selected model missing. Available    /    "+string.Join(", ",ids.Take(5)):
                            "Catalogue responded    /    "+string.Join(", ",ids.Take(5));
                    }catch(Exception ex){if(!token.IsCancellationRequested)message.Text="Check failed    /    "+ShortText(ex.Message,180);}
                    finally{if(!token.IsCancellationRequested)test!.IsEnabled=true;}
                },"soft");
                double estimate=EstimateModel(hst.Model);
                if(estimate>0)gaps.Children.Add(T($"{hst.Name}    /    {estimate:0.0} GiB estimated for one model"+(lastFreeVram>0&&estimate>lastFreeVram?"    ·    Above last measured free VRAM":""),13,estimate>lastFreeVram&&lastFreeVram>0?Gold:Mint).M(0,8));
            }
            form.Children.Add(Box(Dock(row,right:test?.M(10)),"112527",14,10,Line).M(0,0,0,7));
        }
        form.Children.Add(T("A catalogue check cannot verify inference. Run a test reply in Accounts before assigning important work. Model sizes are estimates. External tools manage actual GPU memory.",13,Soft).M(0,5,0,14));
        form.Children.Add(Buttons(B("Permissions",()=>OpenHub("Privacy"),"soft"),B("Workers",()=>OpenHub("Workers"),"soft"),B("Local schedules",()=>OpenHub("Queue"),"soft"),
            B("Backup project",()=>OpenHub("Backups"),"soft"),B("Release checks",()=>OpenHub("Deployment"),"soft")));
    }
}
