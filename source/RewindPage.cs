using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using static RelayDesk.View;
namespace RelayDesk;

internal partial class Desk {
    void RewindPage(StackPanel form){
        var p=project;
        var history=p.Intelligence.Capsules;
        var selected=history.FirstOrDefault();
        var side=Stack();var preview=Stack();
        var used=T("",12,Soft);
        bool Here()=>!closing&&InSettings&&hubName=="Rewind"&&project==p;
        void Capture(){
            var label=Input(DateTime.Now.ToString("dd MMM   HH:mm")+"   ·   "+ShortText(p.Name,40));label.MaxLength=70;
            Dialog("Save snapshot",Stack(Label("Snapshot label"),label,
                T("Saves tasks, text conversations, agents, notes, skills, workflows, missions, disabled schedules and Recall cards in this workspace.",13,Soft).M(0,12),
                T("Leave credentials out of project text. Local snapshots are compressed and readable on this PC. Choose Backups for a password-protected export.",13,Gold).M(0,11)),()=>{
                if(!Here())return false;
                try{
                    var snapshot=TimeCapsule.Capture(p,label.Text);
                    history.Insert(0,snapshot);
                    try{state.Save();}catch{history.Remove(snapshot);throw;}
                    selected=snapshot;Draw();return true;
                }catch(Exception ex){Alert(ex.Message);return false;}
            });
        }
        void Remove(TimeCapsule snapshot){
            if(!Here()||!Ask("Remove “"+snapshot.Label+"” from this project’s saved snapshots?"))return;
            int pos=history.IndexOf(snapshot);if(pos<0)return;
            history.RemoveAt(pos);
            try{state.Save();}catch{history.Insert(pos,snapshot);throw;}
            selected=history.FirstOrDefault();Draw();
        }
        void RestoreCopy(TimeCapsule snapshot){
            string name=p.Name[..Math.Min(p.Name.Length,32)]+" restored";
            string suggestion=name;int n=2;
            while(state.Projects.Any(x=>x.Name.Equals(suggestion,StringComparison.OrdinalIgnoreCase)))suggestion=name+" "+n++;
            var title=Input(suggestion);title.MaxLength=48;
            Dialog("Restore as a new project",Stack(Label("Project name"),title,
                T("This creates an independent copy. The source project and live files stay in place.",14,Ink).M(0,10),
                T("Agents start outside the team with cloud, file, terminal and desktop access disabled. Missions are paused, schedules disabled and Recall cards set to search only. Review all instructions before using the copy.",13,Gold).M(0,11)),()=>{
                if(!Here()||!history.Contains(snapshot))return false;
                try{
                    string value=title.Text.Trim();
                    if(!ExchangePack.Clean(value,48,false)||state.Projects.Any(x=>x.Name.Equals(value,StringComparison.OrdinalIgnoreCase)))
                        throw new ArgumentException("Choose a valid and unique project name.");
                    var host=state.Profiles.FirstOrDefault(h=>h.Kind=="Local")??state.Profiles.First();
                    var restored=snapshot.Restore(host.Id);restored.Name=value;
                    state.Projects.Add(restored);
                    try{state.Save();}catch{state.Projects.Remove(restored);throw;}
                    SwitchProject(restored);OpenHub("Board");return true;
                }catch(Exception ex){Alert(ex.Message);return false;}
            });
        }
        form.Children.Add(Dock(Stack(T("Project rewind",25,Ink,true,4),T("Save a point in time and compare it with today’s workspace.",13,Soft)),
            right:B("+  Save snapshot",Capture,"main")).M(0,4,0,18));
        var grid=new Grid();
        grid.ColumnDefinitions.Add(new(){Width=new(278)});grid.ColumnDefinitions.Add(new());
        grid.RowDefinitions.Add(new(){Height=GridLength.Auto});grid.RowDefinitions.Add(new(){Height=GridLength.Auto});
        var timeline=Box(Stack(T("Saved snapshots",16,Ink,true,7),used,side.M(0,14)),"102425",14,12,Line);
        var detail=Box(preview,"132829",18,12,Line);
        timeline.VerticalAlignment=VerticalAlignment.Top;
        grid.Children.Add(timeline);grid.Children.Add(detail);Grid.SetColumn(detail,1);detail.Margin=new(14,0,0,0);
        grid.SizeChanged+=(_,e)=>{
            bool narrow=e.NewSize.Width<755;
            Grid.SetColumn(detail,narrow?0:1);Grid.SetRow(detail,narrow?1:0);
            Grid.SetColumnSpan(detail,narrow?2:1);Grid.SetColumnSpan(timeline,narrow?2:1);
            detail.Margin=narrow?new(0,12,0,0):new(14,0,0,0);
        };
        form.Children.Add(grid);
        form.Children.Add(T("Other recovery tools",16,Ink,true).M(0,20,0,10));
        var tools=new UniformGrid{Columns=2};
        void Tool(string title,string hint,string tab)=>tools.Children.Add(Box(Dock(Stack(T(title,15,Ink,true,4),T(hint,13,Soft)),
            right:B("Open",()=>OpenHub(tab),"soft").M(9)),"102324",14,12,Line).M(0,0,8));
        Tool("File timeline","Review text file changes and recover earlier versions.","Timeline");
        Tool("Encrypted backups","Export or import a password-protected project file.","Backups");
        form.Children.Add(tools);
        void Draw(){
            side.Children.Clear();preview.Children.Clear();
            used.Text=$"{history.Count} / {TimeCapsule.MaxCopies} saved    ·    {TimeCapsule.Used(p)/1024d:N0} / 4,096 KB";
            if(selected==null){
                side.Children.Add(T("No snapshots yet",13,Soft));
                preview.Children.Add(T("Keep a copy before a big change",19,Mint,true,10));
                preview.Children.Add(T("Capture project text and planning history. Each restore opens a fresh project with restricted agents. Files, logins, access grants and live tools stay outside the snapshot.",14,Ink,false,13));
                preview.Children.Add(T("Ten snapshots per project, up to 4 MB compressed in total. Remove older versions yourself when you need more room.",13,Soft,false,16));
                preview.Children.Add(Buttons(B("Save the first snapshot",Capture,"main")));return;
            }
            foreach(var version in history){
                var active=version==selected;
                var item=Stack(Dock(Clip(version.Label,14,active?Mint:Ink,true),left:T(active?"●   ":"○   ",13,active?Mint:Soft)),
                    Clip(version.Created.ToString("dd MMM yyyy   HH:mm")+"   ·   "+Math.Ceiling(version.Data.Length/1024d)+" KB",12,Soft).M(19,4));
                var button=B(item,()=>{selected=version;Draw();},active?"active":"soft",version.Label);
                button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.Padding=new(10);
                side.Children.Add(button.M(0,0,0,7));
            }
            var s=selected;
            preview.Children.Add(Dock(T(s.Label,19,Ink,true),right:B("Remove",()=>Guard(()=>Remove(s)),"warn").M(9)));
            preview.Children.Add(T(s.Created.ToString("dddd, dd MMMM yyyy   ·   HH:mm"),12,Soft).M(0,4,0,13));
            Project copy;
            try{copy=s.Restore("");}catch(Exception ex){preview.Children.Add(T("Cannot preview this snapshot. "+ex.Message,13,Gold));return;}
            var metrics=new UniformGrid{Columns=3};
            foreach(var pair in TimeCapsule.Stats(copy).Zip(TimeCapsule.Stats(p))){
                int difference=pair.Second.count-pair.First.count;
                var change=T(difference==0?"Unchanged":$"Now {pair.Second.count:N0}",12,difference==0?Dim:Gold);
                metrics.Children.Add(Box(Stack(T(pair.First.name,12,Soft,true,5),
                    Dock(T(pair.First.count.ToString("N0"),20,Mint,true),right:change)),"0C1F20",12,9).M(0,0,7,7));
            }
            preview.Children.Add(metrics);
            preview.Children.Add(T("Inspect saved content",15,Ink,true).M(0,11,0,7));
            var items=new List<(string title,Func<string> text)>();
            items.Add(("Project instructions and notes",()=>string.Join("\n\n",new[]{copy.Rules,copy.Knowledge}.Where(x=>x!=""))));
            foreach(var t in copy.Tasks.OrderByDescending(t=>t.Updated))
                items.Add(("Task    /    "+t.Name,()=>string.Join("\n\n",new[]{t.Brief,t.Draft}.Concat(t.Entries.Select(e=>e.Author+"\n"+e.Text)).Where(x=>x!=""))));
            foreach(var c in copy.Intelligence.Cards)items.Add(("Recall    /    "+c.Title,()=>c.Body));
            foreach(var a in copy.Roster)items.Add(("Agent    /    "+a.Name,()=>a.Role+"\n\n"+a.Staff.Memory));
            foreach(var m in copy.Missions)items.Add(("Mission    /    "+ShortText(m.Goal,60),()=>m.Instruction+"\n\n"+string.Join("\n\n",m.Work.Select(x=>x.Title+"\n"+x.Answer))));
            var options=items.Select((x,i)=>(i+1)+"    "+x.title).ToArray();
            var choice=Pick(options,options[0]);
            var view=Input("",113);view.IsReadOnly=true;view.Padding=new(10);
            void ShowItem(){
                if(choice.SelectedIndex<0)return;
                var text=items[choice.SelectedIndex].text();
                view.Text=string.IsNullOrWhiteSpace(text)?"No text saved in this item.":ShortText(text,28000);
            }
            if(copy.Rules==""&&copy.Knowledge==""&&items.Count>1)choice.SelectedIndex=1;
            choice.SelectionChanged+=(_,_)=>ShowItem();ShowItem();
            preview.Children.Add(choice);preview.Children.Add(view.M(0,8,0,12));
            preview.Children.Add(Dock(T("The original stays in place. Access and schedules start disabled.",13,Soft),
                right:B("Restore a copy",()=>RestoreCopy(s),"main").M(12)));
        }
        Draw();
    }
}
