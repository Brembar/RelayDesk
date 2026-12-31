using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Globalization;
using System.Text;
using System.IO;
using static RelayDesk.View;
namespace RelayDesk;
public class Plan{
    public string Id {get;set;}=Guid.NewGuid().ToString("N");
    public string AgentId {get;set;}="";
    public string Name {get;set;}="";
    public string Prompt {get;set;}="";
    public string Repeat {get;set;}="Once";
    public DateTime Next {get;set;}=DateTime.Now;
    public bool Enabled {get;set;}=true;
    public string Result {get;set;}="";
    public string LastJob {get;set;}="";
    public DateTime? LastRun {get;set;}
    public string Watched {get;set;}="";
    public long Stamp {get;set;}
    public bool Team {get;set;}
    public bool Running {get;set;}
    public bool Ready(DateTime now)=>Enabled&&!Running&&(Repeat=="File changed"
        ? File.Exists(Watched)&&File.GetLastWriteTimeUtc(Watched).Ticks!=Stamp : Next<=now);
    public void Advance(DateTime now){
        if(Repeat=="File changed"){Stamp=File.GetLastWriteTimeUtc(Watched).Ticks;return;}
        if(Repeat=="Once"){Enabled=false;return;}
        int hours=Repeat switch{"Hourly"=>1,"Weekly"=>168,_=>24};
        if(Next<=now)Next=Next.AddHours(hours*(1+Math.Floor((now-Next).TotalHours/hours)));
    }
}
internal partial class Desk{
    readonly DispatcherTimer queueTimer=new(){Interval=TimeSpan.FromSeconds(15)};
    bool draining;
    void StartQueue(){
        foreach(var p in state.Projects)foreach(var plan in p.Plans.Where(s=>s.Running)){
            plan.Running=false;plan.Enabled=false;plan.Result="Interrupted. Review before running again.";
        }
        queueTimer.Tick+=async (_,_)=>await Drain();
        queueTimer.Start();
    }
    partial void HaltSchedules(){
        state.PauseQueue=true;StopCompanion();
        foreach(var item in AllTasks){item.Running?.Cancel();item.Proposal=null;if(item.Target!=null)ClearImage(item);}
        Save();
    }
    async Task Drain(){
        if(draining||closing||state.PauseQueue||AllTasks.Any(j=>j.Running!=null))return;
        draining=true;
        try{
            if(state.Hardware.PauseReason()!=null)return;
            foreach(var p in state.Projects.ToArray()){
                var shift=p.Missions.FirstOrDefault(m=>m.Kind=="Night"&&m.Run==null&&!m.Generated&&m.Scheduled<=DateTime.Now);
                if(shift!=null){await RunMission(p,shift);break;}
                var plan=p.Plans.FirstOrDefault(s=>s.Ready(DateTime.Now));
                if(plan==null)continue;
                await ExecutePlan(p,plan);break;
            }
        }catch(Exception ex){state.PauseQueue=true;Log(project,"Queue paused   /   "+ex.Message);Save();}
        finally{draining=false;}
    }
    async Task ExecutePlan(Project p,Plan plan){
        if(plan.Running||closing)return;
        if(!p.Roster.Any(a=>a.Id==plan.AgentId)){
            plan.Enabled=false;plan.Result="Agent was removed. Choose another agent.";Save();return;
        }
        plan.Running=true;plan.LastRun=DateTime.Now;plan.Advance(DateTime.Now);
        var item=new Job{Name=plan.Name+"   ·   "+DateTime.Now.ToString("dd MMM HH:mm"),Active=plan.AgentId,
            Draft=plan.Prompt,Team=plan.Team,Category="Scheduled"};
        p.Tasks.Insert(0,item);plan.LastJob=item.Id;plan.Result="Running";Save();
        try{await RunTask(item,true,p);plan.Result=item.Stage=="Done"?"Completed":"Review needed";}
        catch(Exception ex){plan.Result=ex.Message;item.Stage="Review";}
        finally{
            if(!closing){plan.Running=false;Save();RenderTasks();if(InSettings&&hubName=="Queue")OpenHub("Queue");}
        }
    }
    void PlanEditor(Plan? existing=null,string? suggestion=null){
        var p=project;
        var a=existing??new Plan{AgentId=current.Id,Next=DateTime.Today.AddDays(1).AddHours(1)};
        var name=Input(a.Name);name.MaxLength=70;
        var promptBox=Input(existing?.Prompt??suggestion??job.Draft,105);promptBox.MaxLength=30000;
        var mode=Pick(new[]{"Once","Hourly","Daily","Weekly","File changed"},a.Repeat);
        var agent=Pick(p.Roster,p.Roster.FirstOrDefault(x=>x.Id==a.AgentId)??current);
        var scope=Pick(new[]{"Single agent","Team"},a.Team?"Team":"Single agent");
        var when=Input(a.Next.ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture));
        var file=Input(a.Watched);file.IsReadOnly=true;
        var picker=Dock(file,right:B("Choose file",()=>{
            var dlg=new Microsoft.Win32.OpenFileDialog();
            if(dlg.ShowDialog()==true&&System.IO.Path.GetPathRoot(dlg.FileName) is string root&&!root.StartsWith(@"\\"))
                file.Text=dlg.FileName;
        },"soft"));
        var timing=Stack();
        void Update(){
            timing.Children.Clear();
            if((string)mode.SelectedItem=="File changed"){timing.Children.Add(Label("Watch modified time only"));timing.Children.Add(picker);}
            else{timing.Children.Add(Label("Local start   ·   yyyy-MM-dd HH:mm"));timing.Children.Add(when);}
        }
        mode.SelectionChanged+=(_,_)=>Update();Update();
        var inputs=Stack(Label("Name"),name,Label("Local work request").M(0,10),promptBox,
            Label("Participants").M(0,10),Dock(agent,right:scope.M(5)),Label("Trigger").M(0,10),mode,timing.M(0,10),
            T("Saving enables local text generation with this project’s current notes and routing. No PC actions. RelayDesk must be open.",13,Soft).M(0,12));
        Dialog(existing==null?"Schedule local work":"Edit schedule",inputs,()=>{
            if(name.Text.Trim()==""||promptBox.Text.Trim()==""){Alert("Give this run a name and request.");return false;}
            if(!DateTime.TryParseExact(when.Text,"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var next)){Alert("Use yyyy-MM-dd HH:mm.");return false;}
            if((string)mode.SelectedItem=="File changed"&&!File.Exists(file.Text)){Alert("Choose an existing file first.");return false;}
            if(a.Running)return false;
            a.AgentId=((Agent)agent.SelectedItem).Id;a.Team=scope.SelectedIndex==1;a.Name=name.Text.Trim();a.Prompt=promptBox.Text.Trim();
            a.Enabled=true;a.Repeat=(string)mode.SelectedItem;a.Next=next;a.Watched=file.Text;
            if(a.Repeat=="File changed")a.Stamp=File.GetLastWriteTimeUtc(a.Watched).Ticks;
            if(existing==null)p.Plans.Add(a);
            Save();OpenHub("Queue");return true;
        });
    }
    string Report(Project p){
        var tasks=p.Tasks.Where(x=>x.Category=="Scheduled"&&x.Updated>DateTime.Now.AddDays(-1)).OrderByDescending(x=>x.Updated);
        var summary=new StringBuilder("# "+p.Name+"   /   Last 24 hours\n\n");
        foreach(var j in tasks){
            summary.AppendLine($"## {j.Name}   ·   {j.Stage}\n");
            foreach(var e in j.Entries.Where(x=>x.AgentId!=""||x.Note))summary.AppendLine($"### {e.Author}\n\n{e.Text}\n");
        }
        return summary.ToString();
    }
    FrameworkElement QueuePage(){
        var p=project;
        var root=Stack(Dock(T("Background queue",21,Ink,true),right:Row(
            B(state.PauseQueue?"Resume all":"Pause all",()=>{state.PauseQueue=!state.PauseQueue;Save();OpenHub("Queue");},"soft"),
            B("+  Schedule",()=>PlanEditor(),"main").M(9))),
            T("Local text runs only. The queue checks every 15 seconds while RelayDesk is open. Missed repeats run once. Pausing prevents new starts. Ctrl + Alt + F12 also cancels active runs.",13,Soft).M(0,10,0,18));
        var reason=state.Hardware.PauseReason();
        if(state.PauseQueue||reason!=null)root.Children.Add(T(state.PauseQueue?"All schedules paused":reason!,14,Gold,true,14));
        foreach(var plan in p.Plans){
            var title=Dock(Clip(plan.Name,16,Ink,true),right:T(plan.Running?"Running":plan.Enabled?"Enabled":"Off",13,plan.Enabled?Mint:Soft));
            var when=plan.Repeat=="File changed"?Path.GetFileName(plan.Watched):plan.Next.ToString("ddd dd MMM HH:mm");
            var desc=T(plan.Repeat+"   /   "+when+"   ·   "+(plan.Team?p.Mode:p.Roster.FirstOrDefault(x=>x.Id==plan.AgentId)?.Name??"Missing agent"),13,Soft).M(0,5);
            var actions=new WrapPanel();
            void Act(string label,Action f,string style=""){var b=B(label,f,style);b.IsEnabled=!plan.Running;actions.Children.Add(b);}
            Act("Edit",()=>PlanEditor(plan));Act(plan.Enabled?"Disable":"Enable",()=>{plan.Enabled=!plan.Enabled;Save();OpenHub("Queue");});
            Act("Run now",async ()=>{
                if(draining||state.PauseQueue||AllTasks.Any(x=>x.Running!=null)){Alert("Resume the queue and wait for active jobs to finish.");return;}
                if(!Ask("Run this local schedule now? A one-time schedule will be marked as used."))return;
                draining=true;
                try{await ExecutePlan(p,plan);}catch(Exception ex){Alert(ex.Message);}finally{draining=false;}
            },"soft");
            if(p.Tasks.FirstOrDefault(x=>x.Id==plan.LastJob) is Job last)actions.Children.Add(B("Open result",()=>Select(last)));
            Act("Remove",()=>{if(Ask("Remove this schedule? Previous results will stay in Tasks.")){p.Plans.Remove(plan);Save();OpenHub("Queue");}});
            root.Children.Add(Box(Stack(title,desc,T(plan.Result,13,Gold).M(0,6),actions.M(0,8)),"142627",15,11,Line).M(0,0,0,9));
        }
        if(p.Plans.Count==0)root.Children.Add(T("No schedules yet. Use a daily run for an overnight review or watch a project file for changes.",14,Soft,false,18));
        var report=Report(p);
        var text=Input(report,175);text.IsReadOnly=true;
        root.Children.Add(Dock(T("Morning report",17,Ink,true),right:B("Save report",()=>SaveFile(report,"morning-report.md"),"soft")).M(0,13,0,10));
        root.Children.Add(text);return root;
    }
}
