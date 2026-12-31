using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using static RelayDesk.View;
namespace RelayDesk;

internal sealed partial class TeamRoom{
    const int MaxProject=32*1024*1024;
    static readonly byte[] ProjectTag="RelayDesk.Project.1"u8.ToArray();
    public static void SaveProject(string path,string pass,Project copy){
        var json=JsonSerializer.SerializeToUtf8Bytes(copy);
        if(json.Length>MaxProject-44)throw new IOException("The backup exceeds 32 MB.");
        var salt=RandomNumberGenerator.GetBytes(16);
        var secret=Derive(pass,salt);
        try{Write(path,[..salt,..Seal(secret,json,ProjectTag)]);}
        finally{CryptographicOperations.ZeroMemory(secret);CryptographicOperations.ZeroMemory(json);}
    }
    public static Project LoadProject(string path,string pass,string host){
        var data=Read(path,MaxProject);
        if(data.Length<44)throw new InvalidDataException("Incomplete project backup.");
        var secret=Derive(pass,data.AsSpan(0,16));
        try{
            var json=Open(secret,data.AsSpan(16),ProjectTag);
            try{return Portable(JsonSerializer.Deserialize<Project>(json)??throw new InvalidDataException(),host);}
            finally{CryptographicOperations.ZeroMemory(json);}
        }finally{CryptographicOperations.ZeroMemory(secret);}
    }
    // Copy the same allowlist in both directions. Imported backup data never becomes a live workspace.
    public static Project Portable(Project from,string host){
        static string Text(string value,int max=2_000_000){
            if(value==null||value.Length>max)throw new InvalidDataException("Missing or oversized project text.");
            return value;
        }
        if(!ExchangePack.Clean(from.Name,48,false)||from.Roster.Count is <1 or >500||from.Tasks.Count>10000)
            throw new InvalidDataException("Check project name, roster and task count.");
        var dest=new Project{Name=from.Name,Knowledge=Text(from.Knowledge),Rules=Text(from.Rules),Remember=false,RequireProof=from.RequireProof,
            Mode=from.Mode is "Director" or "Council" or "Parallel"?from.Mode:"In order",Verify=from.Verify};
        var people=from.Roster.ToDictionary(a=>a.Id,a=>Guid.NewGuid().ToString("N"));
        var tasks=from.Tasks.ToDictionary(j=>j.Id,j=>Guid.NewGuid().ToString("N"));
        var runs=from.Missions.ToDictionary(m=>m.Id,m=>Guid.NewGuid().ToString("N"));
        var map=new Dictionary<string,string>{{"project","project"},{"memory","memory"},{"rules","rules"}};
        foreach(var a in from.Roster){
            var person=new Agent{Id=people[a.Id],Name=Text(a.Name,60),Role=Text(a.Role),ManagerId=people.GetValueOrDefault(a.ManagerId,""),
                ProfileId=host,CloudAllowed=false,TerminalAllowed=false,FilesAllowed=false,DesktopAllowed=false,InTeam=false,
                Staff=new(){Title=Text(a.Staff.Title),Persona=Text(a.Staff.Persona),Memory=Text(a.Staff.Memory),
                    Start=Math.Clamp(a.Staff.Start,0,23),End=Math.Clamp(a.Staff.End,0,23),Limit=Math.Max(0,a.Staff.Limit)}};
            dest.Roster.Add(person);map["agent-"+a.Id]="agent-"+person.Id;
        }
        var hierarchy=dest.Roster.ToDictionary(a=>a.Id);
        foreach(var a in dest.Roster){
            var current=a;var seen=new HashSet<string>();
            while(current.ManagerId!=""){
                if(!seen.Add(current.Id))throw new InvalidDataException("Cyclic project hierarchy.");
                current=hierarchy[current.ManagerId];
            }
        }
        var lead=dest.Roster[0].Id;
        foreach(var graph in from.Workflows){
            if(graph.Nodes.Count>30||graph.Wires.Count>90)throw new InvalidDataException("Oversized workflow.");
            var copy=new WorkflowGraph{Name=Text(graph.Name,60),Brief=Text(graph.Brief,7000),Parallel=graph.Parallel};
            var ids=graph.Nodes.ToDictionary(n=>n.Id,n=>Guid.NewGuid().ToString("N"));
            foreach(var n in graph.Nodes){
                if(!double.IsFinite(n.X)||!double.IsFinite(n.Y))throw new InvalidDataException("Invalid workflow position.");
                copy.Nodes.Add(new(){Id=ids[n.Id],Name=Text(n.Name,48),Kind=Text(n.Kind,30),Detail=Text(n.Detail,3000),
                    X=Math.Clamp(n.X,0,4000),Y=Math.Clamp(n.Y,0,2500),Rule=Text(n.Rule,50),AgentId=people.GetValueOrDefault(n.AgentId,lead)});
            }
            foreach(var edge in graph.Wires)
                copy.Wires.Add(new(ids[edge.From],ids[edge.To],Text(edge.Port,12)));
            dest.Workflows.Add(copy);
        }
        foreach(var j in from.Tasks){
            var card=new Job{Id=tasks[j.Id],Name=Text(j.Name,500),Brief=Text(j.Brief),Draft=Text(j.Draft),Updated=j.Updated,
                Active=people.GetValueOrDefault(j.Active,lead),Stage=j.Stage is "Backlog" or "Done"?j.Stage:"Review",Category=Text(j.Category,100)};
            foreach(var e in j.Entries)card.Entries.Add(new Entry{Text=Text(e.Text),Author=Text(e.Author,512),Time=Text(e.Time,80),
                AgentId=people.GetValueOrDefault(e.AgentId,""),Note=e.Note||e.Pending,Image=e.Image});
            dest.Tasks.Add(card);map["task-"+j.Id]="task-"+card.Id;
        }
        if(dest.Tasks.Count==0)dest.Tasks.Add(new Job{Active=lead});
        dest.Focus=tasks.GetValueOrDefault(from.Focus,dest.Tasks[0].Id);
        foreach(var s in from.Skills)dest.Skills.Add(new Recipe{Name=Text(s.Name,100),Body=Text(s.Body)});
        foreach(var q in from.Plans)
            dest.Plans.Add(new Plan{Name=Text(q.Name,200),AgentId=people.GetValueOrDefault(q.AgentId,lead),Prompt=Text(q.Prompt),Enabled=false,
                Repeat=q.Repeat is "Daily" or "Weekly" or "Hourly"?q.Repeat:"Once",Next=q.Next,Result="Restored. Check the trigger and settings before enabling."});
        foreach(var m in from.Missions){
            var saved=new Mission{Id=runs[m.Id],Goal=Text(m.Goal),Instruction=Text(m.Instruction),Paused=true,RequireProof=m.RequireProof,
                Kind=m.Kind is "Night" or "Meeting"?m.Kind:"Mission",Concurrent=m.Concurrent,Notice="Restored. Check all assignments before continuing."};
            var ids=m.Work.ToDictionary(x=>x.Id,x=>Guid.NewGuid().ToString("N"));
            if(m.Studio is {} r){
                if(r.Slots is <1 or >4||r.Budget is <0 or >10000||r.Charges.Any(x=>x.Amount<0))
                    throw new InvalidDataException("Invalid production settings.");
                // Restore as local-only. Carry historical estimates without connection IDs or account names.
                saved.Studio=new StudioRun{Mode=Text(r.Mode,40),Route="Local only",Slots=r.Slots,Budget=r.Budget,
                    Criteria=Text(r.Criteria,3000),A=Text(r.A,1200),B=Text(r.B,1200),Created=r.Created,
                    Ballots=r.Ballots.Select(id=>ids[id]).ToList(),Chair=r.Chair==""?"":ids[r.Chair],Layout=r.Layout==""?"":ids[r.Layout],
                    Team=r.Team.Where(people.ContainsKey).Select(id=>people[id]).ToList(),
                    Jobs=r.Jobs.Where(tasks.ContainsKey).Select(id=>tasks[id]).ToList(),
                    Charges=r.Charges.Select(x=>new StudioCost{When=x.When,Amount=x.Amount,Final=x.Final,Host="Previous account"}).ToList()};
            }
            foreach(var x in m.Work){
                saved.Work.Add(new Assignment{Id=ids[x.Id],AgentId=people.GetValueOrDefault(x.AgentId,lead),
                    WorkflowSkipped=x.WorkflowSkipped,WorkflowInputs=x.WorkflowInputs.Select(v=>new WorkflowInput(v.Parent==""?"":ids[v.Parent],Text(v.Contains,180),v.Match)).ToList(),
                    Title=Text(x.Title),Instruction=Text(x.Instruction),TempRole=Text(x.TempRole),Stage=x.Stage is "Done" or "Waiting"?x.Stage:"Review",
                    Answer=Text(x.Answer),Reason=Text(x.Reason),After=x.After.Where(ids.ContainsKey).Select(k=>ids[k]).ToList(),
                    JobId=tasks.GetValueOrDefault(x.JobId,""),Started=x.Started,Ended=x.Ended});
            }
            dest.Missions.Add(saved);map["mission-"+m.Id]="mission-"+saved.Id;
        }
        dest.SelectedMission=runs.GetValueOrDefault(from.SelectedMission,"");
        foreach(var c in from.Atlas.Cards.Where(c=>c.Relative=="")){
            var pin=new AtlasCard{Title=Text(c.Title),Body=Text(c.Body),Kind=Text(c.Kind,100)};
            dest.Atlas.Cards.Add(pin);map[c.Key]=pin.Key;
        }
        foreach(var link in from.Atlas.Links)
            if(map.TryGetValue(link.A,out var a)&&map.TryGetValue(link.B,out var b)&&a!=b)
                dest.Atlas.Links.Add(new AtlasLink(a,b,Text(link.Label,100)));
        return dest;
    }
}

internal partial class Desk{
    void BackupPage(StackPanel form){
        var p=project;
        var pass=new PasswordBox{MaxLength=256,Padding=new(10,8,10,8),CaretBrush=C(Mint),Foreground=C(Ink),BorderBrush=C(Line),Background=C("0A1719")};
        var status=T("Keep the passphrase separately. Lost passphrases cannot be recovered.",13,Soft);
        var preview=Stack();var controls=Stack();
        bool busy=false,closed=false;
        form.Unloaded+=(_,_)=>{closed=true;pass.Clear();};
        bool Ready()=>!closed&&!closing&&project==p&&InSettings&&hubName=="Backups";
        static string Count(Project x)=>string.Join("   ·   ",new[]{(x.Tasks.Count,"task"),(x.Roster.Count,"agent"),(x.Missions.Count,"mission"),(x.Skills.Count,"skill")}.Select(pair=>pair.Item1+" "+pair.Item2+(pair.Item1==1?"":"s")));
        void Inspect(Project restored){
            preview.Children.Clear();
            var name=Input(restored.Name[..Math.Min(restored.Name.Length,33)]+" restored");name.MaxLength=48;
            var read=Input(restored.Rules+"\n\n"+restored.Knowledge,120);read.IsReadOnly=true;
            var add=B("Restore as new project",()=>Guard(()=>{
                if(!Ready())return;
                string title=name.Text.Trim();
                if(!ExchangePack.Clean(title,48,false)||state.Projects.Any(s=>s.Name.Equals(title,StringComparison.OrdinalIgnoreCase)))throw new ArgumentException("Choose a new project name.");
                if(!Ask("Restore to a separate project? Review all roles, prompts and standing instructions before using them. The restored text will be saved in your local workspace."))return;
                restored.Name=title;state.Projects.Add(restored);
                try{state.Save();}catch{state.Projects.Remove(restored);throw;}
                SwitchProject(restored);OpenHub("Board");
            }),"main");
            preview.Children.Add(Box(Stack(T(Count(restored),15,Mint,true,8),Label("New project name"),name,
                Label("Review instructions and notes").M(0,10,0,5),read,T("All access grants, team membership, project memory injection and schedules start off. Reassign models in Accounts and check every task before resuming.",13,Gold).M(0,10),
                Row(add,B("Discard preview",()=>preview.Children.Clear()).M(7)).M(0,12)),"132829",16,12,Line));
        }
        async Task Transfer(bool create){
            if(busy||!Ready())return;
            busy=true;controls.IsEnabled=false;preview.Children.Clear();
            try{
                string file;
                if(create){
                    if(p.Tasks.Any(t=>t.Running!=null)||p.Missions.Any(m=>m.Run!=null))throw new InvalidOperationException("Let active work finish first.");
                    var save=new SaveFileDialog{DefaultExt=".rdproject",Filter="Encrypted RelayDesk project|*.rdproject",AddExtension=true,FileName=$"RelayDesk-{DateTime.Now:yyyyMMdd-HHmmss}.rdproject"};
                    if(save.ShowDialog(this)!=true)return;
                    file=save.FileName;
                    if(File.Exists(file))throw new IOException("Use a new filename. Existing backups are kept.");
                }else{
                    var open=new OpenFileDialog{Filter="Encrypted RelayDesk project|*.rdproject"};
                    if(open.ShowDialog(this)!=true)return;
                    file=open.FileName;
                }
                if(state.Hardware.Private&&file.StartsWith(@"\\"))throw new IOException("Choose an offline local folder in Private mode.");
                var key=pass.Password;pass.Clear();status.Foreground=C(Soft);
                if(create){
                    status.Text="Writing encrypted copy…";
                    var safe=TeamRoom.Portable(p,"");
                    await Task.Run(()=>TeamRoom.SaveProject(file,key,safe));
                    status.Text="Encrypted backup saved   /   "+file;
                }else{
                    status.Text="Opening encrypted copy…";
                    var profile=(state.Profiles.FirstOrDefault(HardwareConfig.IsLocal)??state.Profiles[0]).Id;
                    var safe=await Task.Run(()=>TeamRoom.LoadProject(file,key,profile));
                    if(!Ready())return;
                    status.Text="Ready for review. Your existing projects are unchanged.";Inspect(safe);
                }
                status.Foreground=C(Mint);
            }catch(Exception e){status.Text=e.Message;status.Foreground=C(Gold);}
            finally{busy=false;controls.IsEnabled=true;}
        }
        form.Children.Add(T("Project backups",22,Ink,true,8));
        form.Children.Add(T("Save an encrypted snapshot or inspect one before restoring it alongside your existing projects.",13,Soft,false,17));
        controls.Children.Add(Box(Stack(T(p.Name,17,Ink,true,5),T(Count(p),13,Mint,false,13),Label("Backup passphrase   ·   At least 14 characters"),pass,
            Row(B("Create backup",()=>_=Transfer(true),"main"),B("Inspect backup",()=>_=Transfer(false),"soft").M(8)).M(0,13)),"132829",17,12,Line));
        form.Children.Add(controls);form.Children.Add(status.M(0,12,0,14));form.Children.Add(preview);
        form.Children.Add(T("What travels with the project",16,Ink,true).M(0,12,0,6));
        form.Children.Add(T("Includes instructions, notes, role descriptions, text conversations, graph notes, skills, workflows, mission history and paused schedules. Text can contain secrets you entered. Choose a trusted destination.",13,Soft,false,9));
        form.Children.Add(T("Restored productions start local only. Excludes accounts, team rooms, extensions, logs, branches, trials, evidence, game data, Office preferences, device settings, app permissions, file bindings, attachments and actual project files. Reconnect triggers and verify evidence again. Maximum 32 MB.",13,Soft));
    }
}
