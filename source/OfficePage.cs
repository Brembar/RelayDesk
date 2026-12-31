using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using static RelayDesk.View;
namespace RelayDesk;

internal partial class Desk{
    string officeSelection="";
    void OfficePage(StackPanel form){
        var p=project;int page=0;const int count=6;bool compact=false;
        var heading=Stack(T("Virtual office",24,Ink,true,4),T("Select a desk to inspect work, review progress or assign a draft.",13,Soft));
        var match=B("Match a task",()=>OfficeAssign(p,p.Roster[0],true),"main");
        var styles=B("Preferences",()=>{OfficeStyle(p);if(project==p&&InSettings&&hubName=="Office")OpenHub("Office");},"soft");
        form.Children.Add(Dock(heading,right:Row(styles,match.M(8))).M(0,0,0,18));
        var filter=Pick(new[]{"All desks","Working","Waiting","Review","Available","Off shift"},"All desks");filter.Width=132;
        var nav=Row();var metrics=Clip("",13,Soft,true);
        var floor=Box(null,"0A1B1F",8,15,"2A4849");floor.ClipToBounds=true;
        var info=Box(null,"102324",17,15,Line);
        var legend=Dock(Clip("Lines show reporting relationships",12,Dim),left:Row(T("●",13,Mint),T("Live",12,Mint,true).M(6,0,20)),right:nav);
        var left=Stack(Dock(metrics,right:filter).M(0,0,0,12),floor,legend.M(3,9,3,0));
        var grid=new Grid();grid.ColumnDefinitions.Add(new());grid.ColumnDefinitions.Add(new(){Width=new(318)});
        grid.RowDefinitions.Add(new(){Height=GridLength.Auto});grid.RowDefinitions.Add(new(){Height=GridLength.Auto});
        grid.Children.Add(left);grid.Children.Add(info);form.Children.Add(grid);
        var recent=Stack();form.Children.Add(recent.M(0,18));
        void Responsive(bool narrow){
            compact=narrow;grid.ColumnDefinitions[1].Width=new(narrow?0:318);
            Grid.SetColumn(info,narrow?0:1);Grid.SetRow(info,narrow?1:0);
            info.Margin=narrow?new(0,12,0,0):new(16,0,0,0);info.VerticalAlignment=VerticalAlignment.Top;
        }
        Responsive(false);
        form.SizeChanged+=(_,_)=>{bool narrow=form.ActualWidth<1040;if(narrow!=compact)Responsive(narrow);};
        void FocusMember(Agent a){
            officeSelection=a.Id;
            if(filter.SelectedIndex!=0)filter.SelectedIndex=0;
            page=Math.Max(0,p.Roster.IndexOf(a))/count;Draw();
        }
        void Inspect(OfficeSeat seat){
            var a=seat.Member;var profile=state.For(a);var plan=seat.Plan;
            var inspector=Stack(Dock(Stack(Clip(a.Name,18,Ink,true),Clip(seat.Area,12,Soft).M(0,3)),Portrait(a,43).M(0,0,12),
                Icon("\uE713","Edit profile",()=>StaffForm(a))).M(0,0,0,14));
            inspector.Children.Add(Dock(Clip(profile.Name,13,Soft),right:Clip(HardwareConfig.IsLocal(profile)?"Local":"Cloud",12,Blue,true)));
            var work=Stack(T(seat.Status,12,seat.Color,true,6),Clip(seat.Subject,14,Ink,true));
            if(seat.Task is { } task)work.Children.Add(B(task.Stage=="Backlog"?"Open draft":"Open task",()=>Select(task),"soft").M(0,10));
            else if(seat.Mission is { } mission)work.Children.Add(B("Open mission",()=>{p.SelectedMission=mission.Id;OpenHub(PageFor(mission));},"soft").M(0,10));
            inspector.Children.Add(Box(work,"172F30",12,10,"274344").M(0,12,0,16));
            inspector.Children.Add(Dock(T("Experience",14,Ink,true),right:T(seat.Replies+" replies",12,Mint)));
            var stats=seat.Attempts.GroupBy(r=>r.Category).OrderByDescending(g=>g.Count(x=>x.Success)).Take(4);
            if(seat.Replies==0)inspector.Children.Add(T("Completed replies will appear here.",12,Soft).M(0,9));
            foreach(var g in stats){
                int answered=g.Count(x=>x.Success);
                var bar=new Grid{Height=4};
                bar.ColumnDefinitions.Add(new(){Width=new(answered,GridUnitType.Star)});
                bar.ColumnDefinitions.Add(new(){Width=new(Math.Max(0,seat.Replies-answered),GridUnitType.Star)});
                bar.Children.Add(Box(null,g.Key switch{"Design"=>"CCACF9","Engineering"=>Mint,"Research"=>Blue,_=>Gold},0,2));
                inspector.Children.Add(Dock(Clip(g.Key,12,Soft),right:T(answered.ToString(),12,Ink)).M(0,8,0,4));
                inspector.Children.Add(Box(bar,"24403F",0,2));
            }
            string delta=seat.Attempts.Count(r=>r.Rating<0)+" to improve";
            inspector.Children.Add(T(seat.Helpful+" helpful    ·    "+delta+"    ·    "+(seat.Attempts.Length-seat.Replies)+" failed",12,Soft).M(0,10,0,14));
            if(plan.Goal!=""){
                inspector.Children.Add(T("Next goal",13,Ink,true,3));
                var target=T(plan.Goal,12,Soft,false,12);target.MaxHeight=48;target.TextTrimming=TextTrimming.CharacterEllipsis;target.ToolTip=plan.Goal;
                inspector.Children.Add(target);
            }
            var manager=p.Roster.FirstOrDefault(x=>x.Id==a.ManagerId);
            if(manager!=null)inspector.Children.Add(B(Clip("Reports to "+manager.Name,12,Blue),()=>FocusMember(manager)).M(0,0,0,6));
            inspector.Children.Add(Buttons(B("Assign task",()=>OfficeAssign(p,a,false),"main"),B("Development",()=>{OfficeReview(p,seat);Draw();},"soft")));
            info.Child=inspector;
        }
        int lastHash=0;bool drawn=false;
        void Draw(bool changedOnly=false){
            if(project!=p||closing)return;
            var all=OfficeData.Floor(p,DateTime.Now);
            var hash=new HashCode();
            foreach(var s in all){
                hash.Add(s.Status);hash.Add(s.Member.Id);hash.Add(s.Subject);hash.Add(s.Task?.Id);
                hash.Add(s.Mission?.Id);hash.Add(s.Queue);hash.Add(s.Attempts.Length);hash.Add(s.Helpful);
            }
            int next=hash.ToHashCode();if(changedOnly&&drawn&&next==lastHash)return;
            lastHash=next;drawn=true;
            styles.Content=p.Office.Preferences.Count==0?"Preferences":"Preferences   "+p.Office.Preferences.Count;
            int active=all.Count(x=>x.Status=="Working"),waiting=all.Count(x=>x.Status is "Queued" or "Waiting" or "Draft");
            metrics.Text=$"{all.Length} desks     /     {active} working     ·     {waiting} waiting     ·     {all.Count(x=>x.Status=="Review")} for review";
            var shown=all.Where(s=>filter.SelectedIndex==0||s.Status==filter.SelectedItem?.ToString()||
                (filter.SelectedIndex==2&&s.Status is "Draft" or "Queued")).ToArray();
            nav.Children.Clear();
            page=Math.Clamp(page,0,Math.Max(0,(shown.Length-1)/count));
            var seats=shown.Skip(page*count).Take(count).ToArray();
            if(shown.Length>count){
                var prev=Icon("\uE76B","Previous desks",()=>{page--;Draw();});
                var nextPage=Icon("\uE76C","More desks",()=>{page++;Draw();});
                prev.IsEnabled=page>0;nextPage.IsEnabled=(page+1)*count<shown.Length;
                nav.Children.Add(prev);nav.Children.Add(T($"{page+1} / {(shown.Length+count-1)/count}",12,Soft));nav.Children.Add(nextPage);
            }
            if(seats.Length==0){floor.Child=T("No desks match this filter.",14,Soft).M(14,24,10,24);info.Child=T("Select another filter to view a desk.",13,Soft);}
            else{
                int selected=Math.Max(0,Array.FindIndex(seats,s=>s.Member.Id==officeSelection));
                officeSelection=seats[selected].Member.Id;
                int cols=seats.Length==4?2:Math.Min(seats.Length,3);
                var scene=new Grid();scene.Children.Add(new OfficeFloor(seats,cols,selected){IsHitTestVisible=false});
                var booths=new UniformGrid{Columns=cols};
                for(int index=0;index<seats.Length;index++){
                    var seat=seats[index];var a=seat.Member;bool chosen=index==selected;
                    int id=p.Roster.IndexOf(a);
                    var figure=new Image{Source=OfficeArt.Seat(id,seat.Status),Height=100,Stretch=Stretch.Uniform,Opacity=seat.Status=="Off shift"?.45:1};
                    var name=Clip(a.Name,15,Ink,true);
                    var dot=T("●",11,seat.Color);
                    if(state.Motion&&!App.Testing&&seat.Status=="Working"){
                        var blink=new DoubleAnimation(1,.36,new Duration(TimeSpan.FromMilliseconds(950))){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever};
                        dot.Loaded+=(_,_)=>dot.BeginAnimation(OpacityProperty,blink);
                        dot.Unloaded+=(_,_)=>dot.BeginAnimation(OpacityProperty,null);
                    }
                    var line=Dock(Clip((id+1).ToString("00"),11,Dim,true),right:Row(dot,T(seat.Status,12,seat.Color,true).M(6)));
                    var body=Stack(line,figure.M(0,1,0,3),name,Clip(seat.Area,12,Soft).M(0,2),Clip(seat.Subject,12,seat.Color).M(0,8));
                    var card=B(body,()=>{officeSelection=a.Id;Draw();},"",a.Name+"   /   "+seat.Subject);
                    card.HorizontalContentAlignment=HorizontalAlignment.Stretch;card.Padding=new(13,9,13,12);
                    card.BorderBrush=C(chosen?"6CC8A8":"2A484A");card.Background=C(chosen?"153933":"102629");
                    booths.Children.Add(card.M(9,13,9,13));
                }
                scene.Children.Add(booths);floor.Child=scene;Inspect(seats[selected]);
            }
            recent.Children.Clear();
            var known=p.Tasks.Select(t=>t.Id).ToHashSet();
            var feed=p.Results.AsEnumerable().Reverse().Where(r=>known.Contains(r.JobId)).DistinctBy(r=>r.JobId).Take(5).ToList();
            if(feed.Count==0)return;
            recent.Children.Add(Dock(T("Latest activity",16,Ink,true),right:B("Project board",()=>OpenHub("Board"),"soft")).M(0,0,0,9));
            foreach(var r in feed){
                var who=p.Roster.FirstOrDefault(a=>a.Id==r.AgentId);var task=p.Tasks.First(t=>t.Id==r.JobId);
                var name=Clip(who?.Name??"Former agent",13,Ink,true);name.Width=120;
                var time=T(r.At.ToString("dd MMM  HH:mm"),12,Dim);
                var line=Dock(Clip(task.Name,13,Soft),left:Row(time.M(0,0,17),name),right:Row(T(r.Category,12,Soft),T(r.Success?"Replied":"Failed",12,r.Success?Mint:Gold,true).M(20),Glyph("\uE76C",11).M(16)));
                var view=B(line,()=>Select(task),"",task.Name);view.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                recent.Children.Add(Box(view,"102426",1,8).M(0,0,0,5));
            }
        }
        filter.SelectionChanged+=(_,_)=>{page=0;Draw();};
        if(p.Roster.FirstOrDefault(x=>x.Id==officeSelection) is { } focused)page=p.Roster.IndexOf(focused)/count;
        Draw();
        var clock=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1.5)};
        clock.Tick+=(_,_)=>{if(!InSettings||project!=p||hubName!="Office"||closing){clock.Stop();return;}Draw(true);};
        form.Loaded+=(_,_)=>clock.Start();form.Unloaded+=(_,_)=>clock.Stop();
    }
}
