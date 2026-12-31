using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using static RelayDesk.View;

namespace RelayDesk;
internal partial class Desk {
    private static UniformGrid HardwareFields(params (string title,FrameworkElement value)[] fields){
        var row=new UniformGrid{Rows=1,Columns=fields.Length};
        foreach(var (title,value) in fields)row.Children.Add(Stack(Label(title),value).M(0,0,9));
        return row;
    }
    private int hardwareSection;
    private FrameworkElement HardwarePage(){
        var h=state.Hardware;
        var head=Stack();var tabs=new WrapPanel();var body=Stack();
        var page=Stack(head,tabs,body);
        void Draw(){
            tabs.Children.Clear();body.Children.Clear();head.Children.Clear();
            var privacy=B(h.Private?"Private mode on":"Private mode off",()=>{
                if(h.Private){if(!Ask("Allow cloud connections again? Remote agent requests still require confirmation."))return;}
                if(!h.Private){
                    if(labStop!=null||AllTasks.Any(j=>j.Running!=null)){Alert("Stop active agent tasks before enabling private mode.");return;}
                    StopCompanion();
                }
                h.Private=!h.Private;Save();RenderProjectSlot();Draw();
            },h.Private?"active":"soft");
            head.Children.Add(Dock(T("Compute",23,Ink,true),right:privacy));
            head.Children.Add(T(h.Private?"New requests are limited to loopback hosts. Only use servers you trust to process data locally.":"Monitor this PC, choose a model for each workload and track estimated spend.",13,Soft).M(0,7,0,20));
            string[] labels=["Performance","Routing","Local models","Usage & limits"];
            for(var i=0;i<labels.Length;i++){
                int n=i;
                tabs.Children.Add(B(labels[i],()=>{hardwareSection=n;Draw();},n==hardwareSection?"active":"soft").M(0,0,8,9));
            }
            if(hardwareSection==0){
                body.Children.Add(HardwareGauges());
                body.Children.Add(T("Gaming mode",17,Ink,true).M(0,22,0,7));
                body.Children.Add(T("Block new local requests while Windows reports a full-screen Direct3D game or any named game is running. Current generations can finish. This does not redirect traffic to the cloud.",13,Soft,false,14));
                var games=Input(h.Games);var enabled=Pick(new[]{"Off","Automatic"},h.Gaming?"Automatic":"Off");
                body.Children.Add(HardwareFields(("Game detection",enabled),("Process names, separated by commas",games)));
                var why=h.PauseReason();
                body.Children.Add(T(why??"Local requests enabled.",13,why==null?Mint:Gold).M(0,12,0,12));
                var apply=B("Save gaming settings",()=>{h.Games=games.Text.Trim();h.Gaming=enabled.SelectedIndex==1;Save();Draw();},"main");
                var pause=B(h.PauseLocal?"Resume local":"Pause local",()=>{h.PauseLocal=!h.PauseLocal;Save();Draw();},"soft");
                body.Children.Add(Row(apply,pause.M(8)));
            }else if(hardwareSection==1)body.Children.Add(HardwareRoutes());
            else if(hardwareSection==2){
                body.Children.Add(Box(HardwareOllama(),"132829",14,12,Line).M(0,0,0,13));
                body.Children.Add(Box(HardwareLlama(),"132829",14,12,Line));
            }else body.Children.Add(HardwareUsagePage());
        }
        body.Margin=new(0,12,0,18);Draw();return page;
    }
    private FrameworkElement HardwareRoutes(){
        var h=state.Hardware;
        var form=Stack(T("Automatic routing",17,Ink,true,7),T("Agent assignments are the default. Enable rules to override them. Images take priority, then prompt length and matching phrases. Cloud choices still need approval.",13,Soft,false,16));
        var enabled=Pick(new[]{"Agent assignment","Use routing rules"},h.Routing?"Use routing rules":"Agent assignment");
        var profiles=state.Profiles.ToList();
        var options=new[]{"Keep agent assignment"}.Concat(profiles.Select(p=>p.Name+"  ·  "+p.Kind)).ToList();
        ComboBox Choice(string id)=>Pick(options,options[profiles.FindIndex(p=>p.Id==id)+1]);
        string Id(ComboBox b)=>b.SelectedIndex>0?profiles[b.SelectedIndex-1].Id:"";
        var easy=Choice(h.SimpleId);var hard=Choice(h.ComplexId);var image=Choice(h.VisionId);
        static bool EligibleFallback(Profile p){
            if(!HardwareConfig.IsLocal(p))return false;
            try{HardwareConfig.CheckLocal(p);return true;}
            catch(InvalidOperationException){return false;}
        }
        var backups=profiles.Where(EligibleFallback).ToList();
        var backupNames=new[]{"No fallback"}.Concat(backups.Select(p=>p.Name+"  ·  "+p.Kind)).ToList();
        var fallback=Pick(backupNames,backupNames[backups.FindIndex(p=>p.Id==h.FallbackId)+1]);
        var length=Input(h.Threshold.ToString());var words=Input(h.Triggers);
        form.Children.Add(HardwareFields(("Policy",enabled),("Routine work",easy)));
        form.Children.Add(HardwareFields(("Complex work",hard),("Images & desktop",image)).M(0,13));
        form.Children.Add(HardwareFields(("Complex from this many characters",length),("Complex phrases, comma separated",words)).M(0,13));
        form.Children.Add(T("Set the length to 0 to use phrases only. Under private mode, cloud text routes fall back to the routine local host or an assigned local host. Cloud image routes are blocked.",12,Soft).M(0,8,0,14));
        form.Children.Add(Label("Local fallback"));
        form.Children.Add(fallback);
        form.Children.Add(T("If a local connection fails, retry once on the selected local host. This retry never sends the request to a cloud host.",12,Soft).M(0,8,0,14));
        var info=T("",13,Mint);
        form.Children.Add(Dock(info.M(12),left:B("Save rules",()=>{
            if(!int.TryParse(length.Text,out var n)||n<0||n>48000){info.Text="Enter 0–48,000 characters.";return;}
            var backup=fallback.SelectedIndex>0?backups[fallback.SelectedIndex-1]:null;
            if(backup!=null&&(!state.Profiles.Contains(backup)||!EligibleFallback(backup))){info.Text="Choose an available local fallback host.";return;}
            h.FallbackId=backup?.Id??"";
            h.Routing=enabled.SelectedIndex==1;h.SimpleId=Id(easy);h.ComplexId=Id(hard);h.VisionId=Id(image);h.Threshold=n;h.Triggers=words.Text.Trim();Save();info.Text="Rules saved.";
        },"main")));
        var sample=Input("",68);
        var agent=Pick(state.Agents,state.Agents[0]);
        var type=Pick(new[]{"Text","With image"},"Text");
        var answer=T("",13,Mint);
        form.Children.Add(Box(Stack(T("Test saved rules",15,Ink,true,7),T("Preview a destination without sending a request.",13,Soft,false,12),
            HardwareFields(("Agent",agent),("Input",type)),sample.M(0,10,0,10),Dock(answer.M(12),left:B("Preview",()=>{
                try{
                    var a=(Agent)agent.SelectedItem;
                    var p=h.Choose(state.Profiles,state.For(a),sample.Text,type.SelectedIndex==1);
                    answer.Text=(HardwareConfig.IsLocal(p)?"Local  /  ":"Cloud  /  ")+p.Name+"  /  "+(p.Model==""?"Auto":p.Model);
                }catch(Exception ex){answer.Text=ex.Message;}
            },"soft"))),"102022",14,12,Line).M(0,22));
        return form;
    }
    private FrameworkElement HardwareUsagePage(){
        var h=state.Hardware;
        var form=Stack();var report=Stack();
        var date=DateOnly.FromDateTime(DateTime.Today);
        string Money(decimal amount)=>"£"+amount.ToString("N4",CultureInfo.GetCultureInfo("en-GB"));
        var month=h.Ledger.Where(r=>r.Date.Year==date.Year&&r.Date.Month==date.Month).ToList();
        var today=month.Where(r=>r.Date==date).Sum(r=>r.Cost);
        int unknown=month.Sum(r=>r.Unpriced);
        var summary=new UniformGrid{Columns=3};
        void Stat(string label,string value,string colour)=>summary.Children.Add(Box(Stack(Label(label),T(value,19,colour,true)),"102022",12,10,Line).M(0,0,7));
        Stat("Today",Money(today),Mint);Stat(date.ToString("MMMM"),Money(month.Sum(r=>r.Cost)),Ink);Stat("Local savings",Money(month.Sum(r=>r.Saved)),Blue);
        form.Children.Add(summary);
        if(state.Profiles.Any(h=>h.Kind=="ChatGPT"))form.Children.Add(Dock(T("ChatGPT plan",13,Mint,true),right:B("Manage usage",()=>AccountLink(PlanUsage),"soft")).M(0,9));
        form.Children.Add(T("Estimates use one token per four text characters and 1,500 tokens per image. Savings compare local replies with the complex route’s cloud price at the time. Tools, reasoning and provider adjustments are excluded.",12,Soft).M(0,10,0,8));
        if(unknown>0)form.Children.Add(T($"{unknown} unpriced cloud requests this month are excluded from cost totals.",13,Gold,false,8));
        var projects=new[]{"All projects"}.Concat(h.Ledger.Select(x=>x.Project).Append(state.ProjectName).Distinct().OrderBy(x=>x)).ToList();
        var project=Pick(projects,projects[0]);
        form.Children.Add(project.M(0,6,0,10));
        void Report(){
            report.Children.Clear();
            var rows=month.Where(x=>project.SelectedIndex==0||x.Project==(string)project.SelectedItem).ToList();
            if(rows.Count==0){report.Children.Add(T("No completed requests this month.",13,Soft));return;}
            foreach(var group in rows.GroupBy(x=>(x.Host,x.Local)).OrderByDescending(g=>g.Sum(r=>r.Requests))){
                var cost=group.Key.Local?"Local":group.All(x=>x.Unpriced==x.Requests)?"Unpriced":Money(group.Sum(x=>x.Cost));
                var text=$"{group.Sum(x=>x.Requests):N0} requests   ·   {group.Sum(x=>x.Input):N0} in   ·   {group.Sum(x=>x.Output):N0} out";
                report.Children.Add(Dock(Stack(View.Clip(group.Key.Host,14,Ink,true),T(text,12,Soft)),right:T(cost,13,Mint,true)).M(0,0,0,8));
            }
        }
        project.SelectionChanged+=(_,_)=>Report();Report();form.Children.Add(report);
        var daily=Input(h.Daily.ToString());var monthly=Input(h.Monthly.ToString());var hold=Input(h.ReserveTokens.ToString());
        form.Children.Add(T("Spending limits",17,Ink,true).M(0,15,0,8));
        form.Children.Add(HardwareFields(("Daily  ·  £",daily),("Monthly  ·  £",monthly),("Reserved output tokens",hold)));
        form.Children.Add(T("Zero disables a limit. All projects share the limits. A cloud request needs a saved price when limits are enabled. These checks reserve an estimated amount. Longer replies and extra provider charges can exceed it.",12,Soft).M(0,9,0,12));
        bool Parse(TextBox box,out decimal n)=>decimal.TryParse(box.Text,NumberStyles.AllowDecimalPoint,CultureInfo.CurrentCulture,out n)&&n>=0&&n<=1000000;
        var info=T("",13,Mint);
        form.Children.Add(Dock(info.M(12),left:B("Save limits",()=>{
            if(!Parse(daily,out var d)||!Parse(monthly,out var m)||!int.TryParse(hold.Text,out var n)||n<1||n>1000000){info.Text="Check the amounts and reserve 1–1,000,000 tokens.";return;}
            h.Daily=d;h.Monthly=m;h.ReserveTokens=n;Save();info.Text="Limits saved.";
        },"main")));
        var cloud=state.Profiles.Where(x=>!HardwareConfig.IsLocal(x)).ToList();
        if(cloud.Count==0){form.Children.Add(T("Add a cloud host to set its prices.",13,Soft).M(0,20));return form;}
        var selected=Pick(cloud,cloud[0]);var input=Input("");var output=Input("");var result=T("",13,Mint);
        void Reprice(){
            var c=(Profile)selected.SelectedItem;var rates=h.Prices.GetValueOrDefault(HardwareConfig.PricingKey(c));
            input.Text=rates?.Input.ToString()??"";output.Text=rates?.Output.ToString()??"";
            result.Text=c.Model==""?"Default model":c.Model;
        }
        Reprice();selected.SelectionChanged+=(_,_)=>Reprice();
        form.Children.Add(T("Cloud prices per million tokens",17,Ink,true).M(0,20,0,9));
        form.Children.Add(HardwareFields(("Host",selected),("Input  ·  £",input),("Output  ·  £",output)));
        form.Children.Add(Dock(result.M(12),left:B("Save price",()=>{
            if(!Parse(input,out var i)||!Parse(output,out var o)){result.Text="Enter both rates. Use zero for no charge.";return;}
            h.Prices[HardwareConfig.PricingKey((Profile)selected.SelectedItem)]=new(i,o);Save();result.Text="Price saved for future requests.";
        },"soft")).M(0,12));
        return form;
    }
}
