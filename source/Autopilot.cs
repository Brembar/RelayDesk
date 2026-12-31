using System.Text.Json;
using System.Windows.Controls;
using static RelayDesk.View;
namespace RelayDesk;

public sealed partial class Mission {
    public RunPolicy? Policy {get;set;}
}
public sealed class RunPolicy {
    public int Minutes {get;set;}=120;
    public int Minimum {get;set;}
    public bool Json {get;set;}
    public bool Retry {get;set;}
    public bool WaitForGame {get;set;}
    public string Terms {get;set;}="";
    internal bool Valid=>Minutes is >=1 and <=720&&Minimum is >=0 and <=32000&&Terms.Length<=900;
    internal string Instructions(){
        if(!Valid)throw new InvalidOperationException("Review run limits in Autopilot.");
        string s=(Minimum==0?"":"At least "+Minimum+" characters.\n")+(Json?"Return a JSON object or array only.\n":"");
        foreach(var t in Terms.Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
            s+=(t.StartsWith('!')?"Omit "+t[1..]:"Include "+t)+"\n";
        return s==""?"":"\n\nOutput requirements for this step\n"+s;
    }
    internal string Failure(string reply){
        if(reply.Trim().Length<Minimum)return "The response is shorter than "+Minimum+" characters.";
        if(Json){
            try{using var doc=JsonDocument.Parse(reply);if(doc.RootElement.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))return "Expected a JSON object or array.";}
            catch(JsonException){return "Return valid JSON without fences or commentary.";}
        }
        foreach(var t in Terms.Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)){
            bool absent=t.StartsWith('!');var term=absent?t[1..].Trim():t;
            if(term.Length==0||reply.Contains(term,StringComparison.OrdinalIgnoreCase)==absent)return (absent?"Unwanted text: ":"Missing: ")+term;
        }
        return "";
    }
}
internal partial class Desk {
    void AutopilotPage(StackPanel form){
        var p=project;
        form.Children.Add(Dock(T("Mission autopilot",23,Ink,true),right:Buttons(B("Build workflow",()=>OpenHub("Workflows"),"soft"),B("Missions",()=>OpenHub("Missions"),"active"))));
        form.Children.Add(T("Give a mission a time limit and a checklist. A failed check pauses dependent work. Completed assignments and unsuccessful replies remain available for review.",14,Soft).M(0,10,0,17));
        var items=p.Missions.Where(m=>!m.Generated&&m.Kind!="Night").ToList();
        if(items.Count==0){
            form.Children.Add(Box(Stack(T("Start with a mission",17,Ink,true,8),T("Create an objective in Missions or Director, then come back here before pressing Run. Night shifts keep their separate approval process.",14,Soft,false,14),Buttons(B("Create a mission",()=>OpenHub("Missions"),"main"),B("Director",()=>OpenHub("Director"),"soft"))),"102526",18,12,Line));
            return;
        }
        var select=Pick(items,items.FirstOrDefault(m=>m.Id==p.SelectedMission)??items[0]);form.Children.Add(Label("Unfinished missions"));form.Children.Add(select);
        var panel=Stack();form.Children.Add(panel.M(0,16));
        void Show(){
            panel.Children.Clear();
            var m=(Mission)select.SelectedItem;
            var cfg=m.Policy??new();
            var minutes=Pick(new[]{15,30,60,120,240,480,720},cfg.Minutes);
            var minimum=Input(cfg.Minimum.ToString());minimum.MaxLength=5;
            var rules=Input(cfg.Terms,88);rules.MaxLength=900;
            var json=Choice4("Require a JSON object or array",cfg.Json);
            var retry=Choice4("Retry one failed local response per step",cfg.Retry);
            var gaming=Choice4("Wait during gaming mode",cfg.WaitForGame);
            var status=T(m.Run!=null?"Running   /   Stop the mission before editing.":m.Policy!=null?"Policy saved   /   Applies on the next run":"No policy attached",14,m.Policy==null?Soft:Mint,true);
            panel.Children.Add(Box(Stack(status,HardwareFields(("Time limit per run · minutes",minutes),("Minimum length · characters",minimum)).M(0,14,0,15),
                Label("Required text, one phrase per line. Prefix exclusions with !"),rules,json,Row(retry,gaming),
                T("Rules apply to the final step. A local check failure or failed local request can be retried once. Cloud calls are never retried by this policy. Waiting for a game counts towards the deadline.",13,Soft).M(0,6)),"102526",16,12,Line));
            var save=B("Attach policy",()=>Guard(()=>{
                if(m.Run!=null||m.Generated||!p.Missions.Contains(m))throw new InvalidOperationException("Refresh and select an idle mission.");
                if(!int.TryParse(minimum.Text,out int min)||min is <0 or >32000||rules.Text.Split('\n').Any(t=>t.Trim()=="!"))throw new ArgumentException("Use a length from 0 to 32,000 and a word after each !.");
                m.Policy=new(){Minutes=(int)minutes.SelectedItem,Minimum=min,Terms=rules.Text.Trim(),Json=json.IsChecked==true,Retry=retry.IsChecked==true,WaitForGame=gaming.IsChecked==true};
                p.SelectedMission=m.Id;Save();Show();
            }),"main");
            var remove=B("Remove policy",()=>{if(m.Run==null){m.Policy=null;Save();Show();}});
            save.IsEnabled=m.Run==null;remove.IsEnabled=m.Policy!=null&&m.Run==null;
            panel.Children.Add(Buttons(save,B("Open mission",()=>{p.SelectedMission=m.Id;if(m.Studio!=null)ShowStudio(p,m);else OpenHub(PageFor(m));},"soft"),remove,B("Gaming controls",()=>OpenHub("Compute"))).M(0,14));
            panel.Children.Add(T("Execution order",16,Ink,true).M(0,15,0,5));
            foreach(var x in m.Work){
                var parents=WorkflowRules.Parents(m,x).ToHashSet();
                var names=string.Join("  •  ",m.Work.Where(w=>parents.Contains(w.Id)).Select(w=>w.Title));
                panel.Children.Add(Box(Dock(Stack(Clip(x.Title,14,Ink,true),Clip(names==""?"No dependencies":"After "+names,13,Soft)),right:T(x.Stage+(x==m.Work.Last()?"    /    Final check":""),13,x.Stage=="Review"?Gold:Mint)),"132829",11,9,Line).M(0,5));
            }
        }
        select.SelectionChanged+=(_,_)=>Show();Show();
    }
}
