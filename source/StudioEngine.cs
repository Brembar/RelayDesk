using System.Globalization;
using System.Text.Json.Serialization;
namespace RelayDesk;

public sealed class StudioDraft {
    public string Goal {get;set;}="";
    public string Strategy {get;set;}="Production";
    public string Criteria {get;set;}="";
    public string Lead {get;set;}="";
    public string Focused {get;set;}="";
    public string Routing {get;set;}="Local only";
    public string Budget {get;set;}="1.00";
    public int Slots {get;set;}=1;
    public string A {get;set;}="";
    public string B {get;set;}="";
    public List<string> Excluded {get;set;}=[];
}
public sealed class StudioCost {
    public string Host {get;set;}="";
    public DateTime When {get;set;}=DateTime.Now;
    public HardwarePrice Price {get;set;}=new(0,0);
    public int Input {get;set;}
    public decimal Amount {get;set;}
    public bool Final {get;set;}
    public void Finish(int chars){
        Amount=Price.Cost(HardwareConfig.Tokens(Input),HardwareConfig.Tokens(chars));Final=true;
    }
}
public sealed class StudioRun {
    public string Mode {get;set;}="";
    public string Route {get;set;}="";
    public string Criteria {get;set;}="";
    public string A {get;set;}="";
    public string B {get;set;}="";
    public DateTime Created {get;set;}=DateTime.Now;
    public List<string> Team {get;set;}=[];
    public List<string> Ballots {get;set;}=[];
    public string Chair {get;set;}="";
    public string Layout {get;set;}="";
    public List<string> Jobs {get;set;}=[];
    public List<StudioCost> Charges {get;set;}=[];
    public int Slots {get;set;}=1;
    public decimal Budget {get;set;}
    [JsonIgnore] public decimal Spent=>Charges.Sum(x=>x.Amount);
    [JsonIgnore] public bool LocalOnly=>Mode=="Dream mode"||Route=="Local only";
    public decimal Check(Profile host,HardwarePrice? rates,int chars,int output){
        if(HardwareConfig.IsLocal(host)){HardwareConfig.CheckLocal(host);return 0;}
        if(LocalOnly)throw new InvalidOperationException("This production is local only.");
        if(rates==null)throw new InvalidOperationException("Set a rate for "+host.Name+" in Compute, or use an on-device model.");
        decimal estimate=rates.Cost(HardwareConfig.Tokens(chars),output);
        if(Budget<=0||Spent+estimate>Budget)throw new InvalidOperationException("Estimated production spend would exceed £"+Budget.ToString("N2")+". Switch to a local connection or review the production limit.");
        return estimate;
    }
    public StudioCost? Reserve(Profile host,HardwarePrice? rates,int chars,int output){
        var cost=Check(host,rates,chars,output);
        if(HardwareConfig.IsLocal(host))return null;
        var item=new StudioCost{Host=host.Name,Price=rates!,Amount=cost,Input=chars};
        Charges.Add(item);return item;
    }
    internal static decimal ParseBudget(string raw){
        if(!decimal.TryParse(raw.Trim().TrimStart('£'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var n)||n<=0||n>10000)
            throw new InvalidOperationException("Enter a production estimate from £0.01 to £10,000.");
        if(decimal.Round(n,2)!=n)throw new InvalidOperationException("Use at most two decimal places.");
        return n;
    }
    internal static string Vote(string result){
        var value=result.Trim().Split(['\r','\n'],2)[0].Trim().ToUpperInvariant();
        return value switch{"VOTE A"=>"A","VOTE B"=>"B","ABSTAIN"=>"Abstain",_=>"Unclear"};
    }
    internal (int a,int b,int pending,int skipped,string verdict) Count(Mission m){
        var seen=new HashSet<string>();int a=0,b=0,pending=0,skipped=0;
        foreach(var id in Ballots){
            var step=m.Work.FirstOrDefault(x=>x.Id==id);
            if(step==null||step.Stage!="Done"){pending++;continue;}
            if(!seen.Add(step.AgentId)||step.WorkflowSkipped){skipped++;continue;}
            switch(Vote(step.Answer)){case "A":a++;break;case "B":b++;break;default:skipped++;break;}
        }
        var verdict=pending>0?"Voting open":a>Ballots.Count/2?"Majority for A":b>Ballots.Count/2?"Majority for B":"No majority";
        return(a,b,pending,skipped,verdict);
    }
    internal string Tally(Mission m){
        var v=Count(m);return $"{v.verdict}    /    A · {v.a}     B · {v.b}     No valid choice · {v.skipped}     Pending · {v.pending}";
    }
    internal string Summary(Mission m)=>Mode+"    /    "+Route+"    /    "+(LocalOnly?"On device":$"£{Spent:0.0000} estimated of £{Budget:0.00}")+
        (Mode=="Parliament"?"\n"+Tally(m):"")+(Criteria==""?"":"\nAcceptance criteria\n"+Criteria);
}
internal partial class Desk{
    static readonly string[] StudioModes=["Production","Parliament","Dream mode","Blockout","Swarm"];
    static readonly string[] StudioRoutes=["Local only","Assigned models","Lowest estimate"];
    static string StudioContext(Mission m,Assignment x){
        if(m.Studio is not {} run)return "";
        return (run.Criteria==""?"":"\n\nUser acceptance criteria\n"+run.Criteria)+
            (run.Ballots.Count>0?"\n\nOption A\n"+run.A+"\n\nOption B\n"+run.B+(x.Id==run.Chair?"\n\nApplication tally\n"+run.Tally(m)+"\nDo not override or recompute the tally.":""):"");
    }
    static List<Agent> StudioTeam(Project p,StudioDraft d){
        var lead=p.Roster.FirstOrDefault(a=>a.Id==d.Lead)??p.Roster[0];
        return [lead,..p.Roster.Where(a=>a!=lead&&a.InTeam&&!d.Excluded.Contains(a.Id)).Take(7)];
    }
    Profile SelectStudioHost(Project p,Agent a,StudioRun run,string query){
        var primary=state.For(a);
        if(!run.LocalOnly&&run.Route=="Assigned models")return primary;
        var candidates=state.Profiles.Where(host=>host.Id==primary.Id||p.Roster.Any(x=>x.ProfileId==host.Id&&x.InTeam)||
            p.Results.Any(x=>x.Account==host.Id&&x.Success)).Where(h=>HardwareConfig.IsLocal(h)||(!run.LocalOnly&&a.CloudAllowed&&!state.Hardware.Private&&Quote(h).Rates!=null))
            .Where(h=>!HardwareConfig.IsLocal(h)||!HardwareConfig.IsCloudModel(h.Model)).ToList();
        var pattern=WorkCategory(query);
        var preferred=candidates.Select(h=>{
            var history=p.Results.Where(r=>r.Category==pattern&&r.Account==h.Id).TakeLast(12).ToList();
            bool local=HardwareConfig.IsLocal(h);
            bool unreliable=history.Count>=2&&!history.TakeLast(2).Any(r=>r.Success);
            var risk=local&&lastFreeVram>0&&EstimateModel(h.Model)>lastFreeVram;
            var known=history.Any(r=>r.Success);
            var price=local?0:Quote(h).Rates!.Cost(HardwareConfig.Tokens(query.Length+1000),state.Hardware.ReserveTokens);
            return new{h,unreliable,risk,price,known};
        }).OrderBy(x=>x.unreliable).ThenBy(x=>x.risk).ThenBy(x=>x.price).ThenByDescending(x=>x.known).ThenByDescending(x=>x.h==primary).FirstOrDefault();
        if(preferred==null)throw new InvalidOperationException("No eligible connection for "+a.Name+". Assign a local host or configure a price in Compute.");
        return preferred.h;
    }
    Mission PrepareStudio(Project p,StudioDraft d){
        if(string.IsNullOrWhiteSpace(d.Goal)||d.Goal.Length>7000||d.Criteria.Length>3000)throw new InvalidOperationException("Add an objective up to 7,000 characters and up to 3,000 characters of criteria.");
        if(!StudioModes.Contains(d.Strategy)||!StudioRoutes.Contains(d.Routing))throw new InvalidOperationException("Choose a production type and routing policy.");
        var team=StudioTeam(p,d);var lead=team[0];
        var r=new StudioRun{Mode=d.Strategy,Route=d.Strategy=="Dream mode"?"Local only":d.Routing,Slots=Math.Clamp(d.Slots,1,4),Criteria=d.Criteria.Trim()};
        if(!r.LocalOnly)r.Budget=StudioRun.ParseBudget(d.Budget);
        var m=new Mission{Goal=d.Goal.Trim(),Kind=r.Mode=="Dream mode"?"Night":"Mission",Studio=r,Concurrent=r.Slots>1,RequireProof=true};
        Assignment Add(Agent a,string title,string instruction,params Assignment[] parents){
            var host=SelectStudioHost(p,a,r,instruction+"\n"+m.Goal);
            if(HardwareConfig.IsLocal(host))HardwareConfig.CheckLocal(host);
            var x=new Assignment{AgentId=a.Id,Title=title,Instruction=instruction,After=parents.Select(t=>t.Id).ToList(),Account=host.Id};
            m.Work.Add(x);return x;
        }
        Agent Member(int i)=>team[i%team.Count];
        switch(r.Mode){
            case "Parliament":{
                if(team.Count<2)throw new InvalidOperationException("Choose at least two different agents for Parliament.");
                r.A=d.A.Trim();r.B=d.B.Trim();
                if(r.A==""||r.B==""||r.A.Equals(r.B,StringComparison.OrdinalIgnoreCase)||Math.Max(r.A.Length,r.B.Length)>1200)throw new InvalidOperationException("Enter two distinct options of at most 1,200 characters each.");
                var votes=team.Select(a=>Add(a,"Ballot · "+a.Name,
                    "Compare both options independently against the objective and criteria. On the first line write exactly VOTE A, VOTE B, or ABSTAIN. Then give the strongest reason, one weakness of your choice and one test that could change your vote.")).ToArray();
                r.Ballots=votes.Select(x=>x.Id).ToList();
                r.Chair=Add(lead,"Chair's report","State the supplied tally, strongest minority objection and unresolved evidence. A tie or lack of majority must go to the user. Propose a reversible next step.",votes).Id;
                break;
            }
            case "Dream mode":{
                var variants=new[]{"Find the smallest low-risk change that achieves the objective.","Take a substantially different approach that prioritises quality and originality.","Find a scalable approach optimised for memory and speed."}
                    .Select((t,i)=>Add(Member(i+1),"Experiment "+(char)('A'+i),t+" Give a concrete prototype in text and a measurable test. Do not claim to have executed it.")).ToArray();
                var review=Add(Member(2),"Try to break each idea","Critique each experiment. Design a falsifiable acceptance test, identify regressions and rank by effort.",variants);
                Add(lead,"Morning brief","Summarise all three alternatives with a recommendation, cost assumptions, test plan and exactly which decisions need human approval. Distinguish drafted work from measured results.",review);
                break;
            }
            case "Blockout":{
                var layout=Add(Member(1),"Layout study","Propose a playable greybox layout, dimensions, entrances, exits and a short camera plan. Keep object count small.");
                var qa=Add(Member(2),"Playtest plan","Review the proposed layout for obstructions, inaccessible routes, scale, collision checks and performance. Give concrete adjustments.",layout);
                r.Layout=Add(lead,"Scene proposal","Return only the requested JSON. Apply the corrections and respect the objective. "+GameKitData.PlanPrompt,qa).Id;
                break;
            }
            case "Swarm":{
                var plan=MakeMission(p,lead,m.Goal,"Mission",m.Concurrent,true);plan.Studio=r;plan.RequireProof=true;
                plan.Work[0].Instruction="Create a JSON plan for the selected team only. Recruit temporary roles if needed. Selected team\n"+
                    string.Join("\n",team.Select(a=>a.Name+" · "+ShortText(a.Role,200)))+
                    "\nReturn JSON only, up to 8 steps. Format {\"steps\":[{\"agent\":\"selected name or temporary role\",\"title\":\"short work item\",\"instruction\":\"specific deliverable\"}]}";
                plan.Work.RemoveAll(w=>w!=plan.Work[0]&&w!=plan.Work.Last()&&!team.Any(a=>a.Id==w.AgentId));
                if(plan.Work.Count==2)plan.Work.Insert(1,new Assignment{AgentId=lead.Id,Title="Prototype",Instruction="Prepare a usable implementation.",After=[plan.Work[0].Id]});
                for(int i=1;i<plan.Work.Count-1;i++)plan.Work[i].After=[plan.Work[plan.Concurrent?0:i-1].Id];
                plan.Work.Last().After=plan.Work.Skip(1).SkipLast(1).Select(x=>x.Id).ToList();
                foreach(var x in plan.Work)x.Account=SelectStudioHost(p,team.First(a=>a.Id==x.AgentId),r,x.Instruction).Id;
                r.Team=team.Select(a=>a.Id).ToList();
                return plan;
            }
            default:{
                var plan=Add(lead,"Production plan","Create a short implementation plan. Define success, dependencies and explicit tests. Separate requested outputs from things outside the available tools.");
                var work=team.Skip(1).DefaultIfEmpty(lead).Select(a=>Add(a,"Build · "+a.Name,"Deliver your specialist contribution as concrete usable text, code or specification. Cover your part of the brief and state what needs verification.",plan)).ToArray();
                var review=Add(Member(2),"Quality review","Audit the actual contributions against the acceptance criteria. List critical issues, omissions, test cases and precise corrections. Do not claim unobserved results.",work);
                Add(lead,"Handover","Resolve the review comments. Deliver the final work, reproducible verification steps and outstanding human decisions. Separate model proposals from changes actually applied.",review);
                break;
            }
        }
        return m;
    }
}
