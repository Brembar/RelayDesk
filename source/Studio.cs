using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static RelayDesk.View;
namespace RelayDesk;
public sealed class Project{
    public CreativeData Creative {get;set;}=new();
    public DeveloperData Developer {get;set;}=new();
    public ConnectData Connect {get;set;}=new();
    public IntelligenceData Intelligence {get;set;}=new();
    public OfficeData Office {get;set;}=new();
    public BranchData Branching {get;set;}=new();
    public GameKitData GameKit {get;set;}=new();
    public StudioDraft Production {get;set;}=new();
    public List<WorkflowGraph> Workflows {get;set;}=[];
    public List<LabTrial> Trials {get;set;}=[];
    public string ActiveTrial {get;set;}="";
    public bool RequireProof {get;set;}
    public bool SuggestRoutines {get;set;}
    public List<string> Observations {get;set;}=[];
    public ProjectAtlas Atlas {get;set;}=new();
    public TeamSpace Sharing {get;set;}=new();
    public List<Mission> Missions {get;set;}=[];
    public string SelectedMission {get;set;}="";
    public List<DispatchNote> Dispatches {get;set;}=[];
    public List<Performance> Results {get;set;}=[];
    public bool Adaptive {get;set;}
    public string Id {get;set;}=Guid.NewGuid().ToString("N");
    public string Name {get;set;}="My workspace";
    public string Focus {get;set;}="";
    public string Knowledge {get;set;}="";
    public string Rules {get;set;}="";
    public bool Remember {get;set;}=true;
    public List<Agent> Roster {get;set;}=[];
    public List<Job> Tasks {get;set;}=[];
    public List<string> Events {get;set;}=[];
    public List<Recipe> Skills {get;set;}=[];
    public List<Plan> Plans {get;set;}=[];
    public ProjectToolsConfig Files {get;set;}=new();
    public string Mode {get;set;}="In order";
    public bool Verify {get;set;}
    public override string ToString()=>Name;
}
public sealed class Recipe{
    public string Name {get;set;}="";
    public string Body {get;set;}="";
}
internal partial class Desk{
    readonly Border projectSlot=Box(null,"00000000",0);
    readonly TextBlock location=Clip("Workspace",12,Soft);
    IEnumerable<Job> AllTasks=>state.Projects.SelectMany(p=>p.Tasks);
    static readonly string[] stages=["Backlog","Working","Review","Done"];
    static readonly string[] modes=["In order","Parallel","Council","Director"];
    static readonly (string Title,string[] Tabs)[] sections=[
        ("Home",["Welcome","Create","Develop","Connect","Teams","Personalise"]),
        ("Mission Control",["Missions","Autopilot","Workflows","People","Meetings","Night shift","Board","Queue"]),
        ("Studio",["Director","Office","Branches","Game tools","Screen review","Briefing","Readiness"]),
        ("Lab",["Arena","Sandbox","Trials","Evidence","Suggestions"]),
        ("Project",["Search","Recall","Project DNA","Graph","Memory","Files","Timeline","Rewind"]),
        ("Tools",["Overlay","Models","Offline","Compute","Fleet","Subscriptions","Privacy","Companion"]),
        ("Community",["Team","Workers","Backups","Bridges","Exchange","Extensions","Deployment"])
    ];
    static readonly string[] hubs=sections.SelectMany(x=>x.Tabs).ToArray();
    string hubName="";
    internal void ShowInstaller()=>Settings("Install");
    void RenderProjectSlot(){
        location.Text=(state.Deployment.Brand==""?"":state.Deployment.Brand+"    /    ")+project.Name+(state.Hardware.Private?"     /     Private":"")+"    ·    4.0 Desktop RC";
        var select=Pick(state.Projects,project);select.SelectionChanged+=(_,_)=>{
            if(select.SelectedItem is Project dest&&dest!=project)SwitchProject(dest);
        };
        projectSlot.Child=Dock(select,right:Icon("\uE710","Create project",()=>ProjectForm(true),Mint)).M(0,0,0,11);
    }
    void SwitchProject(Project dest){
        StopLab();EndOverlay();StopCompanion();StopSession();state.SelectedProject=dest.Id;
        find.Text="";Select(dest.Tasks.FirstOrDefault(j=>j.Id==dest.Focus)??dest.Tasks[0]);
    }
    void ProjectForm(bool add){
        var name=Input(add?"":project.Name);name.MaxLength=48;
        Dialog(add?"New project":"Rename project",Stack(Label("Project name"),name,T(add?"A fresh roster and empty memory. Connections stay available.":"The new name appears throughout this workspace.",13,Soft).M(0,12)),()=>{
            var n=name.Text.Trim();
            if(n==""||state.Projects.Any(p=>(add||p!=project)&&string.Equals(p.Name,n,StringComparison.OrdinalIgnoreCase))){Alert("Choose a unique project name.");return false;}
            if(add){
                var p=State.Fresh().ActiveProject;p.Name=n;
                foreach(var a in p.Roster)a.ProfileId=state.Profiles.First().Id;
                state.Projects.Add(p);SwitchProject(p);
            }else project.Name=n;
            Save();OpenHub("Board");return true;
        });
    }
    void Log(Project p,string text){
        p.Events.Insert(0,$"{DateTime.Now:dd MMM  HH:mm}    {text}");
        if(p.Events.Count>250)p.Events.RemoveRange(250,p.Events.Count-250);
        if(InSettings&&hubName=="Board")Dispatcher.BeginInvoke(()=>{if(InSettings&&hubName=="Board")OpenHub("Board");});
    }
    void SetWallpaper(){
        if(state.BackgroundImage!=""&&File.Exists(state.BackgroundImage)){
            try{
                var photo=new BitmapImage();photo.BeginInit();photo.UriSource=new Uri(state.BackgroundImage);photo.DecodePixelWidth=1920;photo.CacheOption=BitmapCacheOption.OnLoad;photo.EndInit();
                shell.Background=new ImageBrush(photo){Stretch=Stretch.UniformToFill};
            }catch{state.BackgroundImage="";}
        }
        foreach(var pair in new[]{(centre,"0C1A1D"),(right,"112123")}){
            var brush=C(pair.Item2).Clone();brush.Opacity=Math.Clamp(state.Tint/100d,.70,.97);pair.Item1.Background=brush;
        }
    }
    void OpenHub(string page){
        EndAccountWork();
        StopSession();StopListening();settings.Visibility=Visibility.Visible;hubName=page;
        var bar=new WrapPanel();var groups=new WrapPanel();
        foreach(var section in sections){
            bool selected=section.Tabs.Contains(page);
            var b=B(section.Title,()=>OpenHub(section.Tabs[0]),selected?"active":"");
            b.FontWeight=FontWeights.SemiBold;b.FontSize=14;
            groups.Children.Add(b.M(0,0,5,4));
            if(selected)foreach(var name in section.Tabs){
                var tab=B(name,()=>OpenHub(name));
                tab.Foreground=C(page==name?Mint:Soft);tab.FontWeight=page==name?FontWeights.SemiBold:FontWeights.Normal;
                tab.BorderThickness=new(0,0,0,2);tab.BorderBrush=page==name?C(Mint):Brushes.Transparent;
                bar.Children.Add(tab.M(0,0,5,0));
            }
        }
        var header=Stack(Dock(groups,right:Row(Icon("\uE713","Settings",()=>Settings()),Icon("\uE8BB","Return to task",CloseSettings))),bar.M(0,5));
        FrameworkElement ShowPage(Action<StackPanel> draw){var body=Stack();draw(body);return body;}
        FrameworkElement content;
        try{content=page switch{
            "Welcome"=>ShowPage(WelcomePage),"Create"=>ShowPage(CreativePage),"Develop"=>ShowPage(DeveloperPage),"Connect"=>ShowPage(ConnectPage),
            "Teams"=>ShowPage(BusinessPage),"Personalise"=>ShowPage(PersonalisePage),"Recall"=>ShowPage(RecallPage),"Arena"=>ShowPage(ArenaPage),
            "Autopilot"=>ShowPage(AutopilotPage),"Rewind"=>ShowPage(RewindPage),"Fleet"=>ShowPage(FleetPage),
            "Director"=>ShowPage(DirectorPage),"Office"=>ShowPage(OfficePage),"Branches"=>ShowPage(BranchPage),"Game tools"=>ShowPage(GameKitPage),
            "Screen review"=>ShowPage(ScreenReviewPage),"Briefing"=>ShowPage(BriefingPage),"Readiness"=>ShowPage(ReadinessPage),
            "Sandbox"=>ShowPage(SandboxPage),"Trials"=>ShowPage(TrialsPage),"Evidence"=>ShowPage(EvidencePage),"Suggestions"=>ShowPage(SuggestionsPage),
            "Search"=>ShowPage(SearchPage),"Project DNA"=>ShowPage(DnaPage),"Workflows"=>ShowPage(WorkflowPage),
            "Workers"=>ShowPage(WorkerPage),"Backups"=>ShowPage(BackupPage),"Bridges"=>ShowPage(BridgesPage),"Deployment"=>ShowPage(DeploymentPage),"Offline"=>ShowPage(OfflinePage),
            "Missions"=>ShowPage(MissionPage),"People"=>ShowPage(PeoplePage),"Night shift"=>ShowPage(NightPage),"Meetings"=>ShowPage(MeetingPage),
            "Graph"=>ShowPage(KnowledgePage),"Timeline"=>ShowPage(TimelinePage),"Overlay"=>ShowPage(OverlayPage),
            "Team"=>ShowPage(TeamPage),"Extensions"=>ShowPage(PluginPage),"Models"=>ShowPage(ModelPage),"Privacy"=>ShowPage(PrivacyPage),"Subscriptions"=>ShowPage(SubscriptionPage),
            "Files"=>FilesPage(),"Queue"=>QueuePage(),"Exchange"=>ExchangePage(),"Compute"=>HardwarePage(),
            "Companion"=>CompanionPage(),"Memory"=>MemoryPage(),_=>BoardPage()
        };}catch(Exception ex){if(App.Testing)throw;content=T(ex.Message,14,Gold);}
        settings.Child=Dock(Scroll(content.M(24,12,24,32)),top:header.M(24,16,14,12));
    }
    FrameworkElement BoardPage(){
        var p=project;
        var top=Dock(T("Project board",21,Ink,true),right:Row(B("Rename",()=>ProjectForm(false)),B("+  Project",()=>ProjectForm(true),"soft").M(4),B("+  Task",()=>CardEditor(null),"main").M(8)));
        var lanes=new Grid();
        foreach(var status in stages){
            lanes.ColumnDefinitions.Add(new());
            var cards=p.Tasks.Where(j=>j.Stage==status).OrderByDescending(j=>j.Updated).ToList();
            var hue=new[]{Soft,Mint,Gold,Blue}[Array.IndexOf(stages,status)];
            var column=Stack(Dock(T(status,13,hue,true),right:T(cards.Count.ToString(),13,hue,true)).M(3,2,3,13));
            foreach(var j in cards){
                var a=p.Roster.FirstOrDefault(x=>x.Id==j.Active);
                var edit=Icon("\uE70F","Edit task",()=>CardEditor(j));
                edit.Padding=new(5);
                var name=T(j.Name,14,Ink,true,10);name.MaxHeight=66;name.TextTrimming=TextTrimming.CharacterEllipsis;
                var detail=Clip(j.Interrupted?"Interrupted":j.Team?p.Mode:a?.Name??"Unassigned",12,j.Interrupted?Gold:Soft);
                var card=B(Stack(Dock(T(j.Category,11,hue,true),right:edit).M(0,0,0,7),name,detail),()=>Select(j),"soft",j.Name).M(0,0,0,9);
                card.HorizontalContentAlignment=HorizontalAlignment.Stretch;card.Padding=new(11);column.Children.Add(card);
            }
            if(cards.Count==0)column.Children.Add(T("No tasks",13,Dim).M(4,8,0,12));
            var lane=Box(column,"990B191A",10,12,Line).M(0,0,8);
            Grid.SetColumn(lane,lanes.ColumnDefinitions.Count-1);lanes.Children.Add(lane);
        }
        var events=Stack(T("Activity",16,Ink,true,12));
        if(p.Events.Count==0)events.Children.Add(T("Run a task to start the activity log.",14,Soft));
        foreach(var item in p.Events.Take(50))events.Children.Add(T(item,13,Soft,false,8));
        var utilities=new WrapPanel();
        foreach(var pair in new[]{("Project instructions","Memory"),("Checkpoints","Files"),("Overnight runs","Queue"),("Agent packs","Exchange")})
            utilities.Children.Add(B(pair.Item1,()=>OpenHub(pair.Item2),"soft").M(0,0,9,8));
        return Stack(top,utilities.M(0,16),lanes.M(0,10,0,24),events);
    }
    void CardEditor(Job? task){
        var p=project;
        var name=Input(task?.Name??"");name.MaxLength=100;
        var details=Input(task?.Brief??"",105);details.MaxLength=8000;
        var kind=Pick(new[]{"Task","Bug","Milestone","Decision","Research"},task?.Category??"Task");
        var stage=Pick(stages,task?.Stage??"Backlog");
        var assign=Pick(p.Roster,p.Roster.FirstOrDefault(a=>a.Id==task?.Active)??current);
        Dialog(task==null?"Create task":"Edit task",Stack(Label("Title"),name,Label("Category").M(0,10),kind,Label("Status").M(0,10),stage,Label("Assigned to").M(0,10),assign,Label("Brief").M(0,10),details),()=>{
            if(string.IsNullOrWhiteSpace(name.Text))return false;
            var j=task??new Job();if(task==null)p.Tasks.Insert(0,j);
            j.Name=name.Text.Trim();j.Brief=details.Text;j.Category=(string)kind.SelectedItem;j.Active=((Agent)assign.SelectedItem).Id;
            j.Stage=j.Running==null?(string)stage.SelectedItem:"Working";j.Updated=DateTime.Now;
            Log(p,j.Name+"   /   "+j.Stage);Save();RenderTasks();OpenHub("Board");return true;
        });
    }
    void Remember(Entry e){
        var p=project;
        var body=Input(e.Text,190);
        Dialog("Save to project memory",Stack(T("Future tasks in "+p.Name+" can use this note. Check it for sensitive information.",13,Soft,false,12),body),()=>{
            var s=(p.Knowledge+"\n\n"+body.Text).Trim();
            if(s.Length>16000){Alert("Trim the note or edit Memory first. Limit 16,000 characters.");return false;}
            p.Knowledge=s;Log(p,"Saved a note from "+e.Author);Save();return true;
        });
    }
    FrameworkElement MemoryPage(){
        var p=project;var rules=Input(p.Rules,123);rules.MaxLength=6000;
        var memory=Input(p.Knowledge,210);memory.MaxLength=16000;
        var count=T($"{memory.Text.Length:N0} / 16,000",12,Soft);
        rules.TextChanged+=(_,_)=>{p.Rules=rules.Text;Later();};
        memory.TextChanged+=(_,_)=>{p.Knowledge=memory.Text;count.Text=$"{memory.Text.Length:N0} / 16,000";Later();};
        return Stack(T("Project memory",22,Ink,true,9),T("Instructions apply across this project. Save decisions from Output or edit the notes below. Changes save automatically.",14,Soft,false,20),
            Label("Standing instructions"),rules,Option("Include notes in new requests",["On","Off"],p.Remember?"On":"Off",s=>{p.Remember=s=="On";Save();OpenHub("Memory");},
            "All selected agents see enabled notes, including approved cloud connections.").M(0,20,0,16),Dock(Label("Decisions and knowledge"),right:count),memory,
            B("Export notes",()=>SaveFile(p.Rules+"\n\n"+p.Knowledge,"memory.md"),"soft").M(0,12));
    }
    void Redirect(){
        var owner=job;
        var box=Input(owner.Direction,110);
        Dialog("Redirect the team",Stack(T("Updates take effect at the next step. If the last agent is already responding, the change becomes your follow-up draft.",14,Soft,false,10),box),()=>{
            if(owner.Running==null)owner.Draft=(owner.Draft+"\n"+box.Text).Trim();
            else owner.Direction=box.Text.Trim();
            Save();Conversation();return true;
        });
    }
}
