using System.Windows;
using System.Windows.Controls;
using static RelayDesk.View;
namespace RelayDesk;

internal partial class Desk {
    static void MoveStep(List<DesktopStep> steps,int from,int to){
        if(from<0||to<0||from>=steps.Count||to>=steps.Count||from==to)return;
        var step=steps[from];steps.RemoveAt(from);steps.Insert(to,step);
    }
    void EditRoutine(DesktopRoutine routine){
        var scope=project;
        if(scope.Id!=routine.ProjectId||!CanUseWindow||job.Running!=null||recording!=null||replay!=null)return;
        var copy=routine.Actions.ToList();
        var name=Input(routine.Title);name.MaxLength=42;
        int delay=routine.SettleMs;
        int[] intervals=[350,650,1200,2500,5000];
        if(!intervals.Contains(delay))delay=650;
        var times=intervals.Select(x=>x+" ms").ToList();
        var time=Pick(times,delay+" ms");
        time.SelectionChanged+=(_,_)=>{if(time.SelectedIndex>=0)delay=intervals[time.SelectedIndex];};
        var panel=Stack();
        var hint=T("",12,Gold);
        void Draw(){
            panel.Children.Clear();
            panel.Children.Add(T(copy.Count+" of 20 steps",13,Mint,true,8));
            foreach(var (step,i) in copy.Select((s,index)=>(s,index))){
                var summary=step.Action=="click"?$"Click {step.X:P0} across, {step.Y:P0} down":"Press "+step.Key;
                var up=Icon("\uE74A","Move up",()=>{MoveStep(copy,i,i-1);Draw();});up.IsEnabled=i>0;
                var down=Icon("\uE74B","Move down",()=>{MoveStep(copy,i,i+1);Draw();});down.IsEnabled=i+1<copy.Count;
                var duplicate=Icon("\uE8C8","Repeat step",()=>{if(copy.Count<20){copy.Insert(i+1,step);Draw();}});duplicate.IsEnabled=copy.Count<20;
                var remove=Icon("\uE74D","Remove step",()=>{copy.RemoveAt(i);Draw();},Gold);remove.IsEnabled=copy.Count>1;
                panel.Children.Add(Dock(T($"{i+1}.  "+summary,13,Ink),right:Row(up,down,duplicate,remove)).M(0,2,0,2));
            }
        }
        Draw();
        Dialog("Edit routine",Stack(Label("Name"),name,Label("Delay before the next preview").M(0,12,0,6),time,
            T("This routine stays in "+routine.Process+". Each step still needs approval. Reordering can change where an action lands.",13,Soft).M(0,12,0,15),panel,hint),()=>{
                if(project!=scope||!state.Sensory.Routines.Contains(routine)||!CanUseWindow||replay!=null)return false;
                if(name.Text.Trim()==""||copy.Count is <1 or >20){hint.Text="Use a name and 1 to 20 steps.";return false;}
                routine.Title=name.Text.Trim();routine.Actions=copy;routine.SettleMs=delay;Save();Workspace();return true;
            });
    }
}
