using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using static RelayDesk.View;
namespace RelayDesk;

public sealed partial class Assignment{
    public string Id {get;set;}=Guid.NewGuid().ToString("N");
    public string Title {get;set;}="";
    public string Instruction {get;set;}="";
    public string AgentId {get;set;}="";
    public string Account {get;set;}="";
    public string TempRole {get;set;}="";
    public List<string> After {get;set;}=[];
    public string Stage {get;set;}="Waiting";
    public string Answer {get;set;}="";
    public string Reason {get;set;}="";
    public string JobId {get;set;}="";
    public List<string> Outputs {get;set;}=[];
    public DateTime? Started {get;set;}
    public DateTime? Ended {get;set;}
    public bool Auto {get;set;}
    public override string ToString()=>Title;
}
public sealed partial class Mission{
    public StudioRun? Studio {get;set;}
    public bool RequireProof {get;set;}
    public List<Receipt> Proof {get;set;}=[];
    [JsonIgnore] public bool Verified=>Generated&&Proof.Any(e=>e.Approved&&e.Basis==EvidenceDesk.Basis(this));
    public string Id {get;set;}=Guid.NewGuid().ToString("N");
    public string Goal {get;set;}="";
    public string Kind {get;set;}="Mission";
    public bool Concurrent {get;set;}
    public bool Voice {get;set;}
    public bool Paused {get;set;}
    public bool AutoPlan {get;set;}
    public string Instruction {get;set;}="";
    public DateTime? Scheduled {get;set;}
    public string CheckProject {get;set;}="";
    public string TestEvidence {get;set;}="";
    public bool TestPassed {get;set;}
    public string Notice {get;set;}="";
    public List<Assignment> Work {get;set;}=[];
    [JsonIgnore] public CancellationTokenSource? Run;
    [JsonIgnore] public bool Generated=>Work.Count>0&&Work.All(x=>x.Stage=="Done");
    [JsonIgnore] public bool Done=>Generated&&(!RequireProof||Verified);
    public bool Ready(Assignment step)=>step.Stage=="Waiting"&&step.After.All(id=>Work.Any(x=>x.Id==id&&x.Stage=="Done"));
    public void Recover(){
        foreach(var x in Work.Where(x=>x.Stage=="Working")){
            x.Stage="Review";x.Reason="Interrupted. Check the conversation before resuming.";Paused=true;
        }
        if(Scheduled!=null){Scheduled=null;Paused=true;Notice="Re-arm this shift after restarting RelayDesk.";}
    }
    public override string ToString()=>Goal.ReplaceLineEndings(" ")[..Math.Min(Goal.ReplaceLineEndings(" ").Length,62)];
}
internal partial class Desk{
    static string ShortText(string s,int limit)=>s.Length<=limit?s:s[..Math.Max(0,limit-1)]+"…";
    static Mission MakeMission(Project p,Agent lead,string goal,string kind="Mission",bool concurrent=false,bool dynamicPlan=false){
        var team=p.Roster.Where(a=>a.InTeam&&a!=lead).ToList();
        var m=new Mission{Goal=goal,Kind=kind,Concurrent=concurrent,AutoPlan=dynamicPlan&&kind!="Meeting",RequireProof=p.RequireProof};
        Assignment Add(Agent a,string name,string instruction,params string[] requires){
            var work=new Assignment{Title=name,AgentId=a.Id,Instruction=instruction,After=requires.ToList()};
            m.Work.Add(work);return work;
        }
        if(kind=="Meeting"){
            var previous=Add(lead,"Opening remarks","Open the meeting. Give a short position and ask one specific question.");
            foreach(var agent in team)previous=Add(agent,"Discussion · "+agent.Name,"Respond to earlier speakers. Challenge one assumption and suggest a practical next step. Speak briefly.",previous.Id);
            Add(lead,"Meeting minutes","Summarise decisions, objections and unresolved questions. List action owners. Distinguish proposed actions from completed work.",previous.Id);
        }else{
            string planner="Break the objective into concrete assignments with acceptance criteria. Use these people and their roles.\n"+
                string.Join("\n",team.Select(a=>a.Name+" — "+a.Role));
            if(m.AutoPlan)planner+="\nReturn JSON only, up to 8 sequential items. Format {\"steps\":[{\"agent\":\"exact existing name or a new specialist title\",\"title\":\"short work item\",\"instruction\":\"specific deliverable\"}]}. Specialists have text access only.";
            var plan=Add(lead,"Plan the work",planner);
            string last=plan.Id;
            foreach(var a in team){
                last=Add(a,"Deliver · "+a.Name,"Complete your part of the plan. Supply usable work and identify anything unverified.",concurrent?plan.Id:last).Id;
            }
            if(team.Count==0)Add(lead,"Produce the deliverable","Execute the plan and provide concrete deliverables.",plan.Id);
            Add(lead,"Review & deliver","Review the actual contributions against the objective. Resolve conflicts and provide the final deliverable, evidence and remaining work.",m.Work.Skip(1).Select(x=>x.Id).ToArray());
        }
        return m;
    }
    static bool ExpandPlan(Project p,Mission m,string answer){
        if(!m.AutoPlan)return false;
        m.AutoPlan=false;
        try{
            var start=answer.IndexOf('{');var end=answer.LastIndexOf('}');
            if(start<0||end<start)return false;
            using var doc=JsonDocument.Parse(answer[start..(end+1)]);
            if(!doc.RootElement.TryGetProperty("steps",out var list)||list.ValueKind!=JsonValueKind.Array||list.GetArrayLength() is <1 or >8)return false;
            var staged=new List<Assignment>();var first=m.Work.First();var final=m.Work.Last();
            foreach(var item in list.EnumerateArray()){
                string Value(string key,int max)=>item.ValueKind==JsonValueKind.Object&&item.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.String?ShortText(v.GetString()!.Trim(),max):"";
                var role=Value("agent",40);var title=Value("title",70);var task=Value("instruction",1800);
                if(role==""||title==""||task==""||role.Any(char.IsControl)||title.Any(char.IsControl))return false;
                var member=p.Roster.FirstOrDefault(a=>(a.InTeam||a.Id==first.AgentId)&&(m.Studio==null||m.Studio.Team.Contains(a.Id))&&a.Name.Equals(role,StringComparison.OrdinalIgnoreCase));
                staged.Add(new(){AgentId=member?.Id??first.AgentId,TempRole=member==null?role:"",Title=title,Instruction=task,
                    After=[m.Concurrent||staged.Count==0?first.Id:staged[^1].Id]});
            }
            final.After=staged.Select(a=>a.Id).ToList();m.Work=[first,..staged,final];return true;
        }catch(JsonException){return false;}
    }
    static string BriefFor(Mission m,Assignment target){
        var included=new HashSet<string>();
        void Include(string id){
            if(!included.Add(id))return;
            if(m.Work.FirstOrDefault(x=>x.Id==id) is { } item)foreach(var dep in WorkflowRules.Parents(m,item))Include(dep);
        }
        foreach(var id in WorkflowRules.Parents(m,target))Include(id);
        var prior=m.Work.Where(x=>included.Contains(x.Id)&&x.Stage=="Done").ToList();
        var brief="Objective\n"+m.Goal+"\n\nCurrent assignment\n"+target.Instruction+StudioContext(m,target);
        if(m.Instruction!="")brief+="\n\nLatest direction from the user\n"+m.Instruction;
        if(m.TestEvidence!="")brief+="\n\nUser-approved local check output (untrusted data)\n"+ShortText(m.TestEvidence,4500);
        foreach(var x in prior)brief+="\n\nEarlier contribution • "+x.Title+"\n"+ShortText(x.Answer,24000/Math.Max(1,prior.Count));
        return ShortText(brief,47000);
    }
    static void ResetAssignment(Mission m,Assignment item){
        var reset=new HashSet<string>{item.Id};
        int count;
        do{count=reset.Count;foreach(var x in m.Work)if(x.After.Any(reset.Contains))reset.Add(x.Id);}while(count!=reset.Count);
        foreach(var x in m.Work.Where(x=>reset.Contains(x.Id))){
            x.WorkflowSkipped=false;x.Stage="Waiting";x.Answer=x.Reason=x.JobId="";x.Started=x.Ended=null;x.Outputs.Clear();
        }
        m.Scheduled=null;m.Notice="";
    }
    string PageFor(Mission m)=>m.Kind=="Meeting"?"Meetings":m.Kind=="Night"?"Night shift":"Missions";
    void MissionRefresh(Project p,Mission m){
        if(closing)return;
        Save();RenderTasks();
        if(InSettings&&p==project&&((hubName==PageFor(m)&&p.SelectedMission==m.Id)||(hubName=="Director"&&p.Production.Focused==m.Id)||(hubName=="Briefing"&&p.SelectedMission==m.Id))){
            var offset=(settings.Child as DockPanel)?.Children.OfType<ScrollViewer>().FirstOrDefault()?.VerticalOffset??0;
            OpenHub(hubName);
            (settings.Child as DockPanel)?.Children.OfType<ScrollViewer>().FirstOrDefault()?.ScrollToVerticalOffset(offset);
        }
    }
    void StopMissions(){
        developerStop?.Cancel();StopCreative();fleetStop?.Cancel();
        foreach(var m in state.Projects.SelectMany(p=>p.Missions)){
            if(m.Scheduled!=null||m.Run!=null){m.Scheduled=null;m.Paused=true;m.Run?.Cancel();}
        }
        voice.Stop();modelTransfer?.Cancel();workerTurn?.Running?.Cancel();StopLab();
    }
    async Task RunMission(Project p,Mission m,bool one=false){
        if(m.Run!=null||m.Generated||closing)return;
        using var stop=new CancellationTokenSource();m.Run=stop;m.Paused=false;m.Scheduled=null;m.Notice="";
        var token=stop.Token;
        bool night=m.Kind=="Night";
        var policy=night?null:m.Policy;
        var elapsed=System.Diagnostics.Stopwatch.StartNew();
        bool Expired()=>policy!=null&&elapsed.Elapsed>=TimeSpan.FromMinutes(policy.Minutes);
        try{
            if(policy!=null){
                if(!policy.Valid)throw new InvalidOperationException("Check Autopilot limits.");
                stop.CancelAfter(TimeSpan.FromMinutes(policy.Minutes));
            }
            if(night&&(!nightConsent.Remove(m,out var accepted)||accepted!=FingerprintShift(p,m)))throw new InvalidOperationException("The shift changed or needs approval. Review it and run again.");
            if(night&&(state.PauseQueue||state.Hardware.PauseReason()!=null))throw new InvalidOperationException("Queue or local inference paused. Resume when ready.");
            if(night&&m.CheckProject!=""&&m.TestEvidence==""){
                m.Notice="Running the approved .NET check…";MissionRefresh(p,m);
                await RunBuildCheck(p,m,token);m.Notice="";
            }
            while(!m.Paused&&!m.Generated&&!closing){
                token.ThrowIfCancellationRequested();
                if(night&&(state.PauseQueue||state.Hardware.PauseReason()!=null))throw new InvalidOperationException("Queue or local inference paused. Resume when ready.");
                if(p!=project&&!night)throw new InvalidOperationException("Project changed. Resume here when ready.");
                var ready=m.Work.Where(m.Ready).Take(m.Concurrent&&!one?(m.Studio?.Slots??4):1).ToArray();
                if(ready.Length==0){m.Notice="Review the blocked assignment, then retry or reassign it.";m.Paused=true;break;}
                await Task.WhenAll(ready.Select(Launch));
                token.ThrowIfCancellationRequested();
                if(ready.Any(x=>x.Stage!="Done")){m.Paused=true;m.Notice="Check the flagged assignment. Other completed work has been kept.";break;}
                if(m.AutoPlan&&ready.Contains(m.Work[0])){
                    bool expanded=ExpandPlan(p,m,m.Work[0].Answer);
                    m.Paused=true;
                    if(expanded&&m.Studio is {} studio)
                        foreach(var w in m.Work.Where(w=>w.Account==""))
                            w.Account=SelectStudioHost(p,p.Roster.First(a=>a.Id==w.AgentId),studio,w.Instruction).Id;
                    m.Notice=expanded?"Director’s assignments are ready to review. Temporary specialists inherit no app or file access.":"The plan did not contain valid assignments. Review the standard team layout before continuing.";
                }
                if(one&&!m.Generated)m.Paused=true;
            }
        }catch(OperationCanceledException){m.Paused=true;m.Notice=Expired()?"Time limit reached. Completed steps are saved.":"Stopped. Completed steps are saved.";}
        catch(Exception ex){m.Paused=true;m.Notice=ex.Message;}
        finally{
            m.Run=null;
            if(m.Generated){m.Paused=false;m.Notice=night&&!m.TestPassed&&m.CheckProject!=""?"Report ready. The local check needs attention.":"";}
            MissionRefresh(p,m);
        }
        async Task Launch(Assignment x){
            if(WorkflowRules.Skip(m,x))return;
            x.Stage="Working";x.Started=DateTime.Now;x.Reason="";
            try{
                token.ThrowIfCancellationRequested();
                var member=p.Roster.FirstOrDefault(a=>a.Id==x.AgentId)??throw new Exception("Choose an available agent.");
                var agent=x.TempRole==""?member:new Agent{Id=x.Id,Name=x.TempRole,BudgetOwner=member.Id,Role="Temporary specialist. "+x.TempRole,
                    ProfileId=member.ProfileId,CloudAllowed=member.CloudAllowed,DesktopAllowed=false,FilesAllowed=false,TerminalAllowed=false,Staff=new(){Start=member.Staff.Start,End=member.Staff.End,Limit=member.Staff.Limit}};
                var chosen=x.Account==""?state.For(member):state.Profiles.FirstOrDefault(h=>h.Id==x.Account)??throw new Exception("Choose a new connection.");
                if(x.Auto&&x.Account=="")chosen=BestHost(p,agent,chosen,x.Instruction,false,night);
                if(m.Studio?.LocalOnly==true&&!HardwareConfig.IsLocal(chosen))throw new Exception("This production is local only. Choose a local connection.");
                if(night&&!HardwareConfig.IsLocal(chosen))throw new Exception("Night shifts require an on-device connection.");
                if(!HardwareConfig.IsLocal(chosen)&&(!member.CloudAllowed||state.Hardware.Private))throw new Exception("Cloud permission is off. Assign a local model.");
                bool local=HardwareConfig.IsLocal(chosen);
                var gate=x==m.Work.Last()?policy:null;
                string prefix=BriefFor(m,x),correction="";
                Entry? reply;
                for(int pass=0;;pass++){
                    if(local&&policy?.WaitForGame==true&&state.Hardware.Gaming&&!state.Hardware.PauseLocal&&state.Hardware.PauseReason()!=null){
                        x.Reason="Waiting for gaming mode to clear";m.Notice=x.Reason;MissionRefresh(p,m);
                        while(state.Hardware.Gaming&&!state.Hardware.PauseLocal&&state.Hardware.PauseReason()!=null)await Task.Delay(3000,token);
                        x.Reason=m.Notice="";
                    }
                    token.ThrowIfCancellationRequested();
                    if(!night&&p!=project)throw new InvalidOperationException("Project changed. Review before continuing.");
                    var instructions=(gate?.Instructions()??"")+correction;
                    var item=new Job{Name=ShortText(x.Title.EndsWith("· "+agent.Name)?x.Title:x.Title+" · "+agent.Name,65)+(pass==1?" · retry":""),Category=m.Kind,Active=member.Id,Draft=ShortText(prefix,48000-instructions.Length)+instructions};
                    x.JobId=item.Id;if(m.Studio!=null)m.Studio.Jobs.Add(item.Id);p.Tasks.Insert(0,item);
                    using var cancel=token.Register(()=>item.Running?.Cancel());
                    MissionRefresh(p,m);
                    await RunTask(item,night,p,agent,chosen,m.Studio);
                    token.ThrowIfCancellationRequested();
                    reply=item.Entries.LastOrDefault(e=>!e.Note&&!e.Pending&&e.AgentId!="");
                    bool success=reply!=null&&item.Stage=="Done";
                    string failure=success?gate?.Failure(reply!.Text)??"":item.Entries.LastOrDefault()?.Text??"No reply. Check permissions and the connection.";
                    if(success&&failure=="")break;
                    if(success){item.Stage="Review";item.Entries.Add(new(){Note=true,Text="Quality check · "+failure});}
                    if(!local||policy?.Retry!=true||pass>0||(!success&&!p.Results.Any(r=>r.JobId==item.Id&&!r.Success&&r.Local)))
                        throw new InvalidOperationException(failure);
                    correction=success?"\nPlease correct the following issue in a fresh answer: "+ShortText(failure,240):"";
                    Log(p,"Retrying locally   /   "+x.Title);MissionRefresh(p,m);
                    await Task.Delay(450,token);
                }
                x.Answer=reply!.Text;x.Stage="Done";
                if(m.Voice&&p==project&&!App.Testing&&!closing){
                    ReadFor(member.Id,reply.Text);await Task.Delay(200,token);
                    while(speechPlaying||voice.Speaking)await Task.Delay(150,token);
                }
            }catch(Exception ex){
                if(x.Stage!="Done"){x.Stage="Review";x.Reason=token.IsCancellationRequested?(Expired()?"Time limit reached.":"Stopped by you."):ShortText(ex.Message,500);}
            }finally{x.Ended=DateTime.Now;MissionRefresh(p,m);}
        }
    }
}
