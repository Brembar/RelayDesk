using System.Windows;
using System.Windows.Controls;
using System.IO;
using System.Text.RegularExpressions;
using static RelayDesk.View;
namespace RelayDesk;
internal partial class Desk{
    static List<(string pattern,string sample,int count)> RepeatedRequests(Project p){
        var grouped=new List<(string label,string seed)>();
        foreach(var occurrence in p.Observations.Distinct()){
            var parts=occurrence.Split('|');
            if(parts.Length!=2||!int.TryParse(parts[1],out var position)||position<0)continue;
            var job=p.Tasks.FirstOrDefault(x=>x.Id==parts[0]&&x.Category!="Lab");if(job==null)continue;
            if(job.Entries.ElementAtOrDefault(position) is {AgentId:"",Note:false,Pending:false,Image:false} entry){
                var terms=Regex.Matches(ShortText(entry.Text,450).ToLowerInvariant(),@"[\p{L}]{2,}").Select(x=>x.Value).Where(w=>w is not ("please" or "could" or "you" or "would" or "can" or "the")).Take(4).ToArray();
                if(terms.Length>=2)grouped.Add((string.Join(" ",terms),entry.Text));
            }
        }
        return grouped.GroupBy(x=>x.label).Where(x=>x.Count()>=2).OrderByDescending(x=>x.Count()).Take(12).Select(x=>(x.Key,x.Last().seed,x.Count())).ToList();
    }
    void SuggestionsPage(StackPanel form){
        var p=project;
        form.Children.Add(T("Workflow suggestions",25,Ink,true,8));
        form.Children.Add(T("Find repeated requests in RelayDesk. Review each suggestion before converting it to a workflow, reusable skill or local schedule.",14,Soft,false,15));
        var card=Stack(T("Shadow mode",17,Ink,true,6),T("When enabled, RelayDesk remembers up to 120 local task references in this project and compares the opening words of requests. It does not record keystrokes, clipboard text or the screen.",13,Soft));
        form.Children.Add(Box(Dock(card,right:B(p.SuggestRoutines?"Stop & clear":"Enable",()=>{
            if(!p.SuggestRoutines&&!Ask("Observe requests in tasks completed from now on for this project? Analysis stays on your PC."))return;
            p.SuggestRoutines=!p.SuggestRoutines;p.Observations.Clear();Save();OpenHub("Suggestions");
        },p.SuggestRoutines?"soft":"main").M(20)),"18332F",18,12,Line));
        var results=RepeatedRequests(p);
        form.Children.Add(Dock(T("Repeated requests",17,Ink,true),right:B("Refresh",()=>OpenHub("Suggestions"),"soft")).M(0,20,0,12));
        if(results.Count==0)form.Children.Add(T(p.SuggestRoutines?"No patterns yet. Two requests with matching opening words will appear here.":"Enable Shadow mode to begin.",13,Soft));
        foreach(var row in results){
            var details=Stack(T(row.pattern,16,Ink,true,4),T(ShortText(row.sample,170),13,Soft,false,11),Buttons(B("Make workflow",()=>{
                var graph=WorkflowGraph.Sample(p,false);graph.Name=ShortText(row.pattern,55);graph.Brief=ShortText(row.sample,2500);graph.Nodes.Last().Detail="Complete this recurring request and list evidence of your result.";
                p.Workflows.Insert(0,graph);activeWorkflows[p.Id]=graph.Id;Save();OpenHub("Workflows");
            },"active"),B("Create skill",()=>SkillForm(null,row.sample),"soft"),B("Plan local run",()=>PlanEditor(suggestion:ShortText(row.sample,28000)),"soft")));
            form.Children.Add(Box(Dock(details,right:T(row.count+" requests",13,Mint,true)),"112626",15,12,Line).M(0,0,0,9));
        }
        form.Children.Add(T("For repeatable desktop steps, use Teach from Desktop and review each action during replay.",13,Soft).M(0,20));
    }
    void OfflinePage(StackPanel form){
        var work=project;var local=state.Profiles.Where(HardwareConfig.IsLocal).ToList();
        form.Children.Add(T("Offline readiness",25,Ink,true,7));
        form.Children.Add(T("Check a running server on this PC, select a downloaded model and prepare a local connection. External providers are untouched.",14,Soft,false,17));
        form.Children.Add(Box(Dock(T(state.Hardware.Private?"Private mode is on":"Cloud use still requires approval",15,Ink,true),right:Buttons(B("Downloads",()=>OpenHub("Models"),"soft"),B("Compute",()=>OpenHub("Compute"),"soft"))),"17332C",14,12,Line).M(0,0,0,17));
        if(local.Count==0){form.Children.Add(B("Add a local connection",()=>Settings(),"main"));return;}
        var host=Pick(local,local.FirstOrDefault(x=>x==state.For(current))??local[0]);var status=T("Select Check models to read the local catalogue.",13,Soft);
        var list=Stack();var stop=B("Cancel",EndAccountWork,"warn");stop.Visibility=Visibility.Collapsed;
        var probe=B("Check models",()=>{},"main");
        probe.AddHandler(Button.ClickEvent,new RoutedEventHandler(async (_,_)=>{
            if(accountWork!=null||host.SelectedItem is not Profile selected)return;
            using var source=new CancellationTokenSource();accountWork=source;
            probe.IsEnabled=host.IsEnabled=false;stop.Visibility=Visibility.Visible;list.Children.Clear();
            try{
                HardwareConfig.CheckLocal(selected);
                var models=EligibleModels(selected.Kind,await Providers.ModelsAsync(selected.Connect(),source.Token));
                source.Token.ThrowIfCancellationRequested();
                status.Text=models.Count+" on-device model IDs listed. Check reply quality before disconnecting.";
                foreach(var id in models.Take(100)){
                    var option=B("Prepare",()=>Guard(()=>{
                        if(AllTasks.Any(t=>t.Running!=null)||labStop!=null||workerTurn!=null)throw new Exception("Let running tasks finish first.");
                        if(project!=work||!state.Profiles.Contains(selected))throw new Exception("Refresh this page.");
                        if(!Ask("Create or reuse a local profile for "+id+" and make it the preferred connection for agents in "+work.Name+"? Private mode will apply across the app. Adaptive selection and routing will be disabled here. Existing profiles stay available."))return;
                        var profile=state.Profiles.FirstOrDefault(h=>h.Kind==selected.Kind&&h.Url==selected.Url&&h.Model==id&&h.Cipher==selected.Cipher);
                        if(profile==null){profile=SnapshotHost(selected);profile.Usage=new();profile.Id=Guid.NewGuid().ToString("N");profile.Name=UniqueAccount(state.Profiles,ShortText("Offline · "+id,35));profile.Model=id;state.Profiles.Add(profile);}
                        StopCompanion();StopSession();state.Hardware.Private=true;state.Hardware.Routing=false;work.Adaptive=false;
                        foreach(var a in work.Roster)a.ProfileId=profile.Id;
                        Save();RenderProjectSlot();Settings("Hosts",profile);
                    }),"soft");
                    list.Children.Add(Box(Dock(Clip(id,14,Ink,true),right:option),"122729",12,10,Line).M(0,0,0,6));
                }
            }catch(Exception ex){status.Text=source.IsCancellationRequested?"Cancelled.":ex.Message;}
            finally{if(accountWork==source)accountWork=null;probe.IsEnabled=host.IsEnabled=true;stop.Visibility=Visibility.Collapsed;}
        }),true);
        host.SelectionChanged+=(_,_)=>{list.Children.Clear();status.Text="Check the selected server.";};
        form.Children.Add(Dock(host,right:Row(probe.M(12),stop.M(6))));form.Children.Add(status.M(0,13,0,12));form.Children.Add(list);
        form.Children.Add(T("A successful catalogue check cannot guarantee offline inference. Use Test reply after preparing. Private mode blocks cloud model calls in RelayDesk and does not control how a separate server processes data.",13,Soft).M(0,14));
    }
}
