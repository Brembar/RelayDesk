using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using static RelayDesk.View;
namespace RelayDesk;

internal partial class Desk {
    static CheckBox Choice4(string caption,bool selected){
        var c=new CheckBox{Content=caption,Foreground=C(Ink),IsChecked=selected,FontSize=14,VerticalContentAlignment=VerticalAlignment.Center};
        return c.M(0,9,10,9);
    }
    static Button Wide4(object label,Action action,string style="soft"){
        var b=B(label,action,style);b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.Padding=new(15,13,15,13);return b;
    }
    void WelcomePage(StackPanel form){
        var p=project;int avatar=Math.Clamp(p.Intelligence.Avatar,0,5);
        var start=Choice4("Show Home on launch",state.StartHome);start.Click+=(_,_)=>{state.StartHome=start.IsChecked==true;Save();};
        var local=state.Profiles.Count(HardwareConfig.IsLocal);
        var links=Buttons(B("Set up AI",()=>Settings("Hosts"),"main"),B("Open Director",()=>OpenHub("Director"),"soft"),B("New project",()=>ProjectForm(true)));
        var info=Stack(T("RELAYDESK     /     DESKTOP    4.0     RC",11,Mint,true,9),Clip(p.Name,29,Ink,true),
            T($"{p.Roster.Count} agents    ·    {local} local profiles    ·    {state.Profiles.Count-local} cloud profiles",14,"B3CECA").M(0,6,0,18),links);
        var scene=Horizon.Scene(avatar,state.Motion);
        var strip=Box(Dock(info.M(22,19,0,12),right:scene),"143337",0,15,"37635C");
        strip.SizeChanged+=(_,_)=>scene.Width=Math.Clamp(strip.ActualWidth*.4,225,445);
        form.Children.Add(strip);
        if(state.Profiles.All(x=>x.Model==""&&x.Cipher==""&&!Providers.IsCli(x.Kind)&&x.Kind!="ChatGPT")){
            form.Children.Add(Box(Dock(Stack(T("Connect your first model",15,Ink,true,4),T("Choose a local server or add an account. Test a reply before starting a run.",13,Soft)),
                right:Buttons(B("Local server",()=>Settings("Hosts",state.Profiles.First()),"soft"),B("Add account",()=>Settings("Hosts",add:true),"active"))),"102526",14,10,Line).M(0,12));
        }
        var clouds=state.Profiles.Where(x=>!HardwareConfig.IsLocal(x)).ToList();
        if(clouds.Count>0){
            var rows=Stack();
            foreach(var host in clouds.OrderByDescending(x=>x.Id==current.ProfileId).Take(3)){
                var model=Clip(host.Name+"    /    "+(host.Model==""?"Default":host.Model),13,Ink,true);model.Width=205;
                rows.Children.Add(Dock(WatchUsage(host),model).M(0,4,12,4));
            }
            form.Children.Add(Box(Dock(rows,right:B("AI usage  →",()=>OpenHub("Subscriptions"),"soft")),"102526",13,11,Line).M(0,12));
        }
        form.Children.Add(Dock(T("Start something",18,Ink,true),right:B("Personalise",()=>OpenHub("Personalise"))).M(1,15,1,8));
        var grid=new UniformGrid{Columns=3};
        void Tile(string icon,string name,string text,string accent,string page){
            var link=Wide4(Stack(Dock(T(name,16,Ink,true),Glyph(icon,17,accent).M(0,0,10),Glyph("\uE974",11,Dim)),T(text,13,Soft).M(0,7)),()=>OpenHub(page));
            link.VerticalAlignment=VerticalAlignment.Stretch;
            grid.Children.Add(link.M(0,0,9,9));
        }
        Tile("\uE790","Creative Studio","Artwork, animation and audio",Mint,"Create");
        Tile("\uE943","Developer Studio","Git, builds and releases",Blue,"Develop");
        Tile("\uE715","Communications","Messages and calendar",Gold,"Connect");
        Tile("\uE716","Team templates","Set up a business workflow",Gold,"Teams");
        Tile("\uE7FC","Agent Arena","Compare answers, time and cost","DAB7FD","Arena");
        Tile("\uE81C","Recall","Find and reuse project knowledge",Mint,"Recall");
        form.Children.Add(grid.M(0,0,-9));
        var query=Input("");query.Width=194;query.MaxLength=120;query.ToolTip="Find a project, task or draft";
        form.Children.Add(Dock(T("Pick up where you left off",18,Ink,true),right:Row(Glyph("\uE721",15,Soft).M(0,0,8),query,B("Board",()=>OpenHub("Board"),"soft").M(9))).M(0,14,0,10));
        var list=Stack();form.Children.Add(list);
        void Recent(){
            list.Children.Clear();
            var pattern=query.Text.Trim();
            foreach(var pair in state.Projects.SelectMany(pr=>pr.Tasks.Select(t=>(pr,t)))
                .Where(x=>pattern==""?x.t.Name!="New task"||x.t.Draft!=""||x.t.Interrupted:
                    (x.pr.Name+" "+x.t.Name+" "+x.t.Draft+" "+x.t.Brief).Contains(pattern,StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x=>x.t.Interrupted).ThenByDescending(x=>x.t.Updated).Take(pattern==""?4:20)){
                var t=pair.t;var tag=t.Interrupted?"Interrupted":t.Stage;
                var line=Dock(Clip(t.Name=="New task"?t.Draft:t.Name,14,Ink,true),Badge(pair.pr.Name).M(0,0,11),T(tag,13,t.Interrupted?Gold:Mint,true));
                var row=Wide4(Stack(line,Clip(pair.pr.Name+"   /   "+t.Updated.ToString("dd MMM yyyy    HH:mm")+"    ·    "+t.Category,12,Soft).M(43)),()=>{
                    if(pair.pr!=project)SwitchProject(pair.pr);Select(t);
                });
                row.Padding=new(13,8,13,10);list.Children.Add(row.M(0,0,0,7));
            }
            if(list.Children.Count==0)list.Children.Add(Box(Dock(T(pattern==""?"Your recent tasks and unfinished drafts will appear here.":"No matching tasks.",14,Soft),right:B("New task",NewTask,"active")),"112526",14,10,Line));
        }
        query.TextChanged+=(_,_)=>Recent();Recent();
        form.Children.Add(Dock(start,right:Buttons(B("Autopilot",()=>OpenHub("Autopilot")),B("Fleet",()=>OpenHub("Fleet")),B("Rewind",()=>OpenHub("Rewind")),B("Install & updates",()=>Settings("Install")))).M(0,8));
    }
    void PersonalisePage(StackPanel form){
        var data=project.Intelligence;
        form.Children.Add(Dock(T("Make it yours",23,Ink,true),right:Buttons(B("Voice",()=>Settings("Voice"),"soft"),B("Wallpaper",()=>Settings("Look"),"soft"))));
        form.Children.Add(T("Choose a workstation for this project",15,Ink,true).M(0,15,0,9));
        var theme=Pick(new[]{"Dark","Light"},state.Theme);
        var grid=new UniformGrid{Columns=3};
        foreach(var k in Enumerable.Range(0,6)){
            var tile=Wide4(Stack(new Image{Source=OfficeArt.Seat(k,"Working"),Height=90},T(new[]{"Code","Studio","Garden","Studio II","Focus","Garden II"}[k]+(data.Avatar==k?"   ✓":""),13,data.Avatar==k?Mint:Soft,true)),()=>{data.Avatar=k;Save();OpenHub("Personalise");},k==data.Avatar?"active":"soft");
            grid.Children.Add(tile.M(0,0,8,8));
        }
        form.Children.Add(grid);
        var motion=Choice4("Animate the workspace",state.Motion);motion.Click+=(_,_)=>{state.Motion=motion.IsChecked==true;Refresh();Save();};
        theme.SelectionChanged+=(_,_)=>{state.Theme=(string)theme.SelectedItem;ApplyLook();Save();};
        form.Children.Add(Row(T("Window theme",14,Ink,true).M(0,0,12),theme,motion.M(22,0)));
        form.Children.Add(T("Agent personality",17,Ink,true).M(0,24,0,7));
        foreach(var a in project.Roster){
            var text=Input(a.Staff.Persona);text.MaxLength=1200;
            var action=B("Save style",()=>{a.Staff.Persona=text.Text.Trim();Save();OpenHub("Personalise");},"active");
            var title=Clip(a.Name,14,Ink,true);title.Width=125;
            form.Children.Add(Box(Dock(text,title,right:Row(action.M(10),B("Photo & profile",()=>StaffForm(a)).M(6))),"112526",12,10,Line).M(0,4,0,4));
        }
        form.Children.Add(T("Saved styles accompany future requests. Set a separate photo, role and reviewed memory for each agent in their profile.",13,Soft).M(0,10));
    }
}
