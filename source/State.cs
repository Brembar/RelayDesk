using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Threading;

namespace RelayDesk;
public class Profile {
    public UsageBook Usage {get;set;}=new();
    public string Id {get;set;}=Guid.NewGuid().ToString("N");
    public string Name {get;set;}="Bionic";
    public string Kind {get;set;}="Local";
    public string Url {get;set;}="http://127.0.0.1:1235/v1";
    public string Model {get;set;}="";
    public string Cipher {get;set;}="";
    public string Effort {get;set;}="";
    public Connection Connect()=>new(Kind,Url,Model,Kind=="ChatGPT"?Id:Cipher==""?"":Providers.Unseal(Cipher),Effort);
    public override string ToString()=>Name;
}
public class Agent {
    [JsonIgnore] public string BudgetOwner {get;set;}="";
    public StaffCard Staff {get;set;}=new();
    public bool DesktopAllowed {get;set;}=true;
    public bool FilesAllowed {get;set;}=true;
    public bool TerminalAllowed {get;set;}
    public bool CloudAllowed {get;set;}=true;
    public string ManagerId {get;set;}="";
    public bool InTeam {get;set;}=true;
    public string Id {get;set;}=Guid.NewGuid().ToString("N");
    public string Name {get;set;}="";
    public string Role {get;set;}="";
    public string ProfileId {get;set;}="";
    public override string ToString()=>Name;
}
public class Entry {
    public string ResultId {get;set;}="";
    public string Author {get;set;}="";
    public string Text {get;set;}="";
    public string AgentId {get;set;}="";
    public string Source {get;set;}="";
    public string Time {get;set;}=DateTime.Now.ToString("HH:mm");
    public bool Note {get;set;}
    public bool Image {get;set;}
    public bool Pending {get;set;}
}
public class Job {
    public string Id {get;set;}=Guid.NewGuid().ToString("N");
    public string Stage {get;set;}="Backlog";
    public string Category {get;set;}="Task";
    public string Direction {get;set;}="";
    public bool Interrupted {get;set;}
    public string RetryText {get;set;}="";
    public DateTime Updated {get;set;}=DateTime.Now;
    public string Name {get;set;}="New task";
    public string Brief {get;set;}="";
    public string Draft {get;set;}="";
    public string Active {get;set;}="";
    public List<Entry> Entries {get;set;}=[];
    [JsonIgnore] public CancellationTokenSource? Running;
    [JsonIgnore] public byte[]? Image;
    [JsonIgnore] public string? ImageName;
    [JsonIgnore] public AppWindow? Target;
    [JsonIgnore] public Proposed? Proposal;
    [JsonIgnore] public Entry? Selected;
    public bool Team {get;set;}
    [JsonIgnore] public int Tab;
}
public class State {
    public bool StartHome {get;set;}=true;
    public DeploymentSettings Deployment {get;set;}=new();
    public HardwareConfig Hardware {get;set;}=new();
    public SensoryConfig Sensory {get;set;}=new();
    public List<Project> Projects {get;set;}=[new()];
    public string SelectedProject {get;set;}="";
    [JsonIgnore] public Project ActiveProject=>Projects.FirstOrDefault(p=>p.Id==SelectedProject)??Projects[0];
    [JsonIgnore] public string ProjectName=>ActiveProject.Name;
    [JsonIgnore] public bool Sequential {get=>ActiveProject.Mode=="In order";set=>ActiveProject.Mode=value?"In order":"Parallel";}
    public bool PauseQueue {get;set;}
    public string UpdateFolder {get;set;}="";
    public string UpdatePublisher {get;set;}="";
    public string UpdateKey {get;set;}="";
    public int Tint {get;set;}=100;
    public string BackgroundImage {get;set;}="";
    public bool SpeakReplies {get;set;}
    public string VoiceName {get;set;}="";
    public int Volume {get;set;}=100;
    public int Rate {get;set;}
    public bool Motion {get;set;}=true;
    public bool DesktopEnabled {get;set;}=true;
    public string Theme {get;set;}="Dark";
    public List<Profile> Profiles {get;set;}=[];
    [JsonIgnore] public List<Agent> Agents {get=>ActiveProject.Roster;set=>ActiveProject.Roster=value;}
    [JsonIgnore] public List<Job> Jobs {get=>ActiveProject.Tasks;set=>ActiveProject.Tasks=value;}
    public static State Fresh(){
        State state=new();
        var p=new Profile();
        state.Profiles.Add(p);
        state.Agents=[
            new(){Name="Lead",Role="Coordinate the task. Clarify assumptions, prioritise the user's objective and provide actionable answers.",ProfileId=p.Id},
            new(){Name="Builder",Role="Implement the request. Supply usable code or concrete production steps. Identify anything you could not test.",ProfileId=p.Id},
            new(){Name="Reviewer",Role="Review the work critically. Find concrete defects, propose corrections and specify verification steps.",ProfileId=p.Id}
        ];
        state.Jobs.Add(new(){Active=state.Agents[0].Id});
        return state;
    }
    public Profile For(Agent a)=>Profiles.First(p=>p.Id==a.ProfileId);
    public static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"RelayDesk");
    static string FilePath=>Path.Combine(Folder,"workspace.json");
    public static State Read(string json){
        var s=JsonSerializer.Deserialize<State>(json)??throw new InvalidDataException();
        using var doc=JsonDocument.Parse(json);
        if(s.Theme!="Light")s.Theme="Dark";
        if(!doc.RootElement.TryGetProperty("Projects",out _)){
            s.Agents=doc.RootElement.GetProperty("Agents").Deserialize<List<Agent>>()??[];
            s.Jobs=doc.RootElement.GetProperty("Jobs").Deserialize<List<Job>>()??[];
            s.Sequential=!doc.RootElement.TryGetProperty("Sequential",out var seq)||seq.GetBoolean();
        }
        if(s.Projects.Count==0||s.Profiles.Count==0)throw new InvalidDataException("Missing workspace data");
        foreach(var p in s.Projects){
            foreach(var b in p.Trials.SelectMany(t=>t.Branches).Where(b=>b.Status=="Working")){
                b.Status="Interrupted";b.Error="Interrupted. Review before running again.";
            }
            foreach(var mission in p.Missions)mission.Recover();
            if(p.Roster.Count==0||p.Roster.Any(a=>!s.Profiles.Any(h=>h.Id==a.ProfileId)))throw new InvalidDataException("Missing agent or host");
            if(p.Tasks.Count==0)p.Tasks.Add(new(){Active=p.Roster[0].Id});
            foreach(var j in p.Tasks){
                foreach(var e in j.Entries.Where(e=>e.Pending)){
                    e.Pending=false;e.Note=true;e.Text="Interrupted  /  "+e.Author+"\n"+e.Text;j.Interrupted=true;
                }
                if(j.Interrupted){j.Stage="Review";if(j.Draft=="")j.Draft=j.RetryText;}
            }
        }
        return s;
    }
    public static State Load(){
        if(!File.Exists(FilePath))return Fresh();
        try{
            var json=File.ReadAllText(FilePath);
            var data=Read(json);
            string previous=Path.Combine(Folder,"workspace-before-4.0.json");
            if(!File.Exists(previous)&&!json.Contains("\"StartHome\":"))File.Copy(FilePath,previous);
            using var doc=JsonDocument.Parse(json);
            var legacy=Path.Combine(Folder,"workspace-v01-backup.json");
            if(!doc.RootElement.TryGetProperty("Projects",out _)&&!File.Exists(legacy))File.Copy(FilePath,legacy);
            return data;
        }
        catch when(File.Exists(FilePath+".bak")){
            var restored=Read(File.ReadAllText(FilePath+".bak"));
            File.Copy(FilePath,FilePath+"."+DateTime.UtcNow.Ticks+".damaged");
            restored.PauseQueue=true;
            MessageBox.Show("RelayDesk recovered the previous save and paused the queue. The damaged file was preserved.");
            return restored;
        }
    }
    public void Save(){
        if(App.Testing)return;
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FilePath+".tmp",JsonSerializer.Serialize(this));
        if(File.Exists(FilePath))File.Replace(FilePath+".tmp",FilePath,FilePath+".bak");
        else File.Move(FilePath+".tmp",FilePath);
    }
    public static List<Turn> History(Job job, Agent a){
        // Keep recent turns within a conservative character budget for local servers.
        var history=new List<Turn>();
        int remaining=48000;
        foreach(var e in job.Entries.Where(e=>!e.Note&&!e.Pending).Reverse()){
            bool own=e.AgentId==a.Id;
            var t=(own||e.AgentId==""?"":"["+e.Author+"] ")+e.Text;
            if(t.Length>remaining)t="[Earlier text omitted]\n"+t[^remaining..];
            history.Add(new(own?"assistant":"user",t));
            remaining-=t.Length;
            if(remaining<1)break;
        }
        history.Reverse();
        // Providers that require alternating roles accept combined consecutive turns.
        var result=new List<Turn>();
        foreach(var turn in history){
            if(result.Count>0&&result[^1].Role==turn.Role)result[^1]=new(turn.Role,result[^1].Text+"\n\n"+turn.Text);
            else result.Add(turn);
        }
        if(result.Count>0&&result[0].Role=="assistant")result.Insert(0,new("user","Continue this conversation."));
        if(job.Image!=null&&result.Count>0)result[^1]=result[^1] with {Image=job.Image};
        return result;
    }
}
public partial class App:Application {
    public static bool Testing;
    Mutex? single;
    protected override async void OnStartup(StartupEventArgs e){
        base.OnStartup(e);
        Testing=e.Args.Contains("--self-test");
        try {
            if(!Testing){
                single=new Mutex(true,@"Local\RelayDesk.Workbench.v1",out bool created);
                if(!created){MessageBox.Show("RelayDesk is already running. Check the taskbar.");Shutdown();return;}
            }
            var window=new Desk(Testing?State.Fresh():State.Load());
            MainWindow=window;
            if(Testing){
                await window.Test();
                Shutdown(0);
            } else {window.Show();if(e.Args.Contains("--install-page"))window.ShowInstaller();}
        } catch(Exception ex){
            if(Testing)File.WriteAllText("test-error.txt",ex.ToString());
            else MessageBox.Show(ex.Message+"\n\nWorkspace location\n"+State.Folder,"RelayDesk • startup");
            Shutdown(1);
        }
    }
}
