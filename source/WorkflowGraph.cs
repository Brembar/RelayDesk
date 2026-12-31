using System.IO;
using System.Text.Json;

namespace RelayDesk;

public sealed class WorkflowGraph {
    public string Id {get;set;}=Guid.NewGuid().ToString("N");
    public string Name {get;set;}="New workflow";
    public string Brief {get;set;}="";
    public bool Parallel {get;set;}
    public List<WorkflowNode> Nodes {get;set;}=[];
    public List<WorkflowWire> Wires {get;set;}=[];
    public override string ToString()=>Name;
    internal static WorkflowGraph Sample(Project p,bool demo){
        var lead=p.Roster.First();
        var graph=new WorkflowGraph();
        WorkflowNode Add(string kind,string label,double x,double y,int member=0,string note=""){
            var node=new WorkflowNode{Kind=kind,Name=label,X=x,Y=y,AgentId=p.Roster.ElementAtOrDefault(member)?.Id??lead.Id,Detail=note};
            graph.Nodes.Add(node);return node;
        }
        var start=Add("Start","Brief",22,115);
        if(!demo){
            var first=Add("Task","First assignment",232,115);
            graph.Wires.Add(new(start.Id,first.Id));
            return graph;
        }
        graph.Name="Release review";
        graph.Brief="Prepare a release checklist for a Windows app. Include a performance test.";
        var decision=Add("Condition","Performance?",221,115,0,"performance");
        var perf=Add("Task","Speed checks",435,35,1,"Design a repeatable performance test with measurable pass criteria. Report how to collect evidence.");
        var manual=Add("Task","Usability checks",435,195,2,"Design a short manual usability test and identify blocking issues.");
        var review=Add("Review","Release checklist",655,115,0,"Check the proposed tests for gaps. Provide a release checklist and flag missing evidence.");
        graph.Wires=[new(start.Id,decision.Id),new(decision.Id,perf.Id,"Yes"),new(decision.Id,manual.Id,"No"),
            new(perf.Id,review.Id),new(manual.Id,review.Id)];
        return graph;
    }
    internal bool Reaches(string start,string target){
        var pending=new Stack<string>();pending.Push(start);
        var seen=new HashSet<string>();
        while(pending.TryPop(out var id)){
            if(id==target)return true;
            if(seen.Add(id))foreach(var edge in Wires.Where(x=>x.From==id))pending.Push(edge.To);
        }
        return false;
    }
    internal (Mission mission,List<string> decisions) Plan(Project p,bool privateMode){
        if(string.IsNullOrWhiteSpace(Name)||Name.Length>60)throw new InvalidDataException("Name this workflow first.");
        if(string.IsNullOrWhiteSpace(Brief)||Brief.Length>7000)throw new InvalidDataException("Add a brief up to 7,000 characters.");
        if(Nodes.Count is <2 or >30||Wires.Count>90||Nodes.Count(x=>x.Kind=="Start")!=1||
            Nodes.Any(n=>string.IsNullOrWhiteSpace(n.Id))||Nodes.DistinctBy(n=>n.Id).Count()!=Nodes.Count)
            throw new InvalidDataException("Use one start, up to 30 nodes and up to 90 links.");
        var start=Nodes.First(x=>x.Kind=="Start");
        var byId=Nodes.ToDictionary(n=>n.Id);
        if(Wires.Distinct().Count()!=Wires.Count||Wires.Any(w=>w.From==w.To||w.To==start.Id||!byId.ContainsKey(w.From)||!byId.ContainsKey(w.To)))
            throw new InvalidDataException("Remove duplicate, missing or invalid connections.");
        foreach(var n in Nodes){
            if(n.Kind is not ("Start" or "Condition" or "Task" or "Review"))throw new InvalidDataException("Unsupported step type.");
            if(string.IsNullOrWhiteSpace(n.Name)||n.Name.Length>48||n.Name.Any(char.IsControl))throw new InvalidDataException("Each node needs a short name.");
            if(!double.IsFinite(n.X)||!double.IsFinite(n.Y)||n.X is <0 or >4000||n.Y is <0 or >2500)
                throw new InvalidDataException("Use Arrange to reset the node positions.");
            if(!Reaches(start.Id,n.Id))throw new InvalidDataException("Connect "+n.Name+" to the start.");
            var outputs=Wires.Where(w=>w.From==n.Id).ToArray();
            if(n.Kind=="Condition"){
                if(!WorkflowNode.Rules.Contains(n.Rule)||n.Rule is "Brief contains" or "Reply contains"&&(string.IsNullOrWhiteSpace(n.Detail)||n.Detail.Length>180))
                    throw new InvalidDataException("Choose a rule and enter the search text for "+n.Name+".");
                var inputs=Wires.Where(w=>w.To==n.Id).ToList();
                if(n.Rule=="Reply contains"&&(inputs.Count!=1||byId[inputs[0].From].Kind is not ("Task" or "Review")))
                    throw new InvalidDataException("Reply conditions need one direct input from a task or review.");
                if(outputs.Length!=2||!outputs.Any(w=>w.Port=="Yes")||!outputs.Any(w=>w.Port=="No"))
                    throw new InvalidDataException("Connect both Yes and No on "+n.Name+".");
            }else if(outputs.Any(w=>w.Port!="Next"))throw new InvalidDataException("Use Next on ordinary assignments.");
            if(n.Kind is "Task" or "Review"){
                if(p.Roster.All(a=>a.Id!=n.AgentId))throw new InvalidDataException("Choose an agent for "+n.Name+".");
                if(string.IsNullOrWhiteSpace(n.Detail)||n.Detail.Length>3000)throw new InvalidDataException("Enter instructions for "+n.Name+".");
            }
        }
        var pending=Nodes.ToList();
        var routes=new Dictionary<string,(string port,List<WorkflowInput> dependencies)>();
        var m=new Mission{Goal=Brief.Trim(),Concurrent=Parallel,RequireProof=p.RequireProof};
        var decisions=new List<string>();
        while(pending.Count!=0){
            var n=pending.FirstOrDefault(node=>Wires.Where(link=>link.To==node.Id).All(link=>pending.All(x=>x.Id!=link.From)))
                ??throw new InvalidDataException("Remove the circular dependency before preparing a mission.");
            pending.Remove(n);
            var active=Wires.Where(link=>link.To==n.Id&&routes.TryGetValue(link.From,out var output)&&(output.port=="Both"||output.port==link.Port)).ToList();
            if(n!=start&&active.Count==0)continue;
            var required=active.SelectMany(x=>routes[x.From].dependencies.Select(d=>routes[x.From].port=="Both"?d with {Match=x.Port=="Yes"}:d)).Distinct().ToList();
            if(n==start)routes[n.Id]=("Next",[new("")]);
            else if(n.Kind=="Condition"&&n.Rule=="Reply contains"){
                routes[n.Id]=("Both",[new(required.Single().Parent,n.Detail.Trim())]);
                decisions.Add(n.Name+"   /   Check previous reply for “"+n.Detail.Trim()+"” when running.");
            }
            else if(n.Kind=="Condition"){
                bool yes=n.Rule switch{
                    "Private mode"=>privateMode,
                    "Project memory on"=>p.Remember,
                    _=>Brief.Contains(n.Detail.Trim(),StringComparison.OrdinalIgnoreCase)
                };
                var port=yes?"Yes":"No";
                decisions.Add(n.Name+"   /   "+n.Rule+(n.Rule=="Brief contains"?" “"+n.Detail.Trim()+"”":"")+"   →   "+port);
                routes[n.Id]=(port,required);
            }else{
                var item=new Assignment{AgentId=n.AgentId,Title=n.Name.Trim(),WorkflowInputs=required,
                    After=required.Select(x=>x.Parent).Where(x=>x!="").Distinct().ToList(),
                    Instruction=(n.Kind=="Review"?"Review the available evidence. Report gaps and distinguish proposed work from verified results.\n":"")+n.Detail.Trim()};
                routes[n.Id]=("Next",[new(item.Id)]);m.Work.Add(item);
            }
        }
        if(m.Work.Count==0)throw new InvalidDataException("The active route has no assignment.");
        return (m,decisions);
    }
}
public sealed class WorkflowNode {
    internal static readonly string[] Rules=["Brief contains","Reply contains","Private mode","Project memory on"];
    public string Id {get;set;}=Guid.NewGuid().ToString("N");
    public string Name {get;set;}="";
    public string Kind {get;set;}="Task";
    public string Rule {get;set;}="Brief contains";
    public string Detail {get;set;}="";
    public string AgentId {get;set;}="";
    public double X {get;set;}
    public double Y {get;set;}
    public override string ToString()=>Name;
}
public sealed record WorkflowWire(string From,string To,string Port="Next");
public sealed record WorkflowInput(string Parent,string Contains="",bool Match=true);
public sealed partial class Assignment {
    public List<WorkflowInput> WorkflowInputs {get;set;}=[];
    public bool WorkflowSkipped {get;set;}
}
internal static class WorkflowRules {
    static bool Active(Mission m,Assignment a,WorkflowInput i){
        if(i.Parent=="")return true;
        var x=m.Work.FirstOrDefault(w=>w.Id==i.Parent);
        return a.After.Contains(i.Parent)&&x is {WorkflowSkipped:false,Stage:"Done"}&&
            (i.Contains==""||x.Answer.Contains(i.Contains,StringComparison.OrdinalIgnoreCase)==i.Match);
    }
    internal static IEnumerable<string> Parents(Mission m,Assignment a)=>a.WorkflowInputs.Count==0?a.After:
        a.After.Where(id=>!a.WorkflowInputs.Any(i=>i.Parent==id)||a.WorkflowInputs.Any(i=>i.Parent==id&&Active(m,a,i)));
    internal static bool Skip(Mission m,Assignment a){
        a.WorkflowSkipped=a.WorkflowInputs.Count>0&&!a.WorkflowInputs.Any(i=>Active(m,a,i));
        if(!a.WorkflowSkipped)return false;
        a.Answer="";a.Reason="Skipped by workflow condition.";a.Stage="Done";a.Ended=DateTime.Now;
        return true;
    }
}
