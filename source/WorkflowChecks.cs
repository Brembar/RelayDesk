using System.IO;
using System.Text.Json;
namespace RelayDesk;

internal partial class Desk {
    Task CheckWorkflows(Action<bool,string> check){
        var space=State.Fresh().ActiveProject;
        var graph=WorkflowGraph.Sample(space,true);
        var yes=graph.Plan(space,false).mission;
        check(yes.Work.Count==2&&yes.Work[0].Title=="Speed checks"&&yes.Work[1].After.SequenceEqual(new[]{yes.Work[0].Id}),"Workflow brief condition and downstream dependency");
        graph.Brief="Review accessibility.";
        check(graph.Plan(space,false).mission.Work[0].Title=="Usability checks","Workflow alternative branch");
        var rule=graph.Nodes.First(n=>n.Kind=="Condition");
        rule.Rule="Private mode";
        check(graph.Plan(space,true).mission.Work[0].Title=="Speed checks"&&graph.Plan(space,false).mission.Work[0].Title=="Usability checks","Private mode evaluated at mission creation");
        bool Reject(){try{graph.Plan(space,false);return false;}catch(InvalidDataException){return true;}}
        var end=graph.Nodes.Last();
        graph.Wires.Add(new(end.Id,rule.Id));check(Reject(),"Workflow cycle rejection");graph.Wires.RemoveAt(graph.Wires.Count-1);
        var link=graph.Wires[1];graph.Wires.Remove(link);check(Reject(),"Workflow missing branch rejection");graph.Wires.Add(link);
        rule.Rule="Reply contains";check(Reject(),"Workflow requires one upstream reply for output conditions");
        var evaluate=new WorkflowNode{AgentId=space.Roster[0].Id,Name="Assess",Detail="Classify risk.",X=102,Y=89};
        graph.Nodes.Insert(1,evaluate);graph.Wires.RemoveAll(w=>w.To==rule.Id);
        graph.Wires.Add(new(graph.Nodes[0].Id,evaluate.Id));graph.Wires.Add(new(evaluate.Id,rule.Id));
        space.Workflows.Add(graph);
        var restored=JsonSerializer.Deserialize<Project>(JsonSerializer.Serialize(space))!;
        check(restored.Workflows.Count==1&&restored.Workflows[0].Nodes[1].X==102&&restored.Workflows[0].Wires.Count==graph.Wires.Count,"Workflow graph, links and layout survive project reload");
        var m=restored.Workflows[0].Plan(restored,false).mission;
        check(m.Work.Count==4&&m.Work[3].After.Count==2&&m.Ready(m.Work[0])&&!m.Ready(m.Work[1]),"Reply conditions compile to gated mission work");
        var first=m.Work[0];first.Answer="Check PERFORMANCE first.";first.Stage="Done";
        var speed=m.Work.First(x=>x.Title=="Speed checks");
        var manual=m.Work.First(x=>x.Title=="Usability checks");
        check(!WorkflowRules.Skip(m,speed)&&WorkflowRules.Skip(m,manual)&&manual.Stage=="Done"&&manual.WorkflowSkipped,"Inactive workflow branch skips inference");
        speed.Stage="Done";speed.Answer="done";
        check(m.Ready(m.Work[3])&&!WorkflowRules.Skip(m,m.Work[3])&&WorkflowRules.Parents(m,m.Work[3]).SequenceEqual(new[]{speed.Id}),"Workflow join receives active branch only");
        first.Answer="No issues";
        check(WorkflowRules.Skip(m,speed)&&!WorkflowRules.Skip(m,manual),"Workflow re-evaluates changed answers");
        return Task.CompletedTask;
    }
}
