using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Globalization;
using Microsoft.Win32;
using static RelayDesk.View;
namespace RelayDesk;

public sealed class DeploymentSettings{
    public string Brand{get;set;}="";
    public List<DeploymentRule> Policies{get;set;}=[];
    public string ReviewedBuild{get;set;}="";
    public List<string> Checks{get;set;}=[];
}
public sealed record DeploymentRule(string Format,string Name,string Brand,bool LocalOnly,bool BlockCloud,bool BlockDesktop,
    bool BlockFiles,bool BlockTerminal,bool PauseQueue,decimal Day,decimal Month,decimal PerAgent){
    internal const string Schema="RelayDesk.Policy.1";
    static readonly JsonSerializerOptions Options=new(){WriteIndented=true,MaxDepth=3,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
    public override string ToString()=>Name;
    internal void Validate(){
        if(Format!=Schema||!ExchangePack.Clean(Name,50,false)||!ExchangePack.Clean(Brand,25,false,true)||
            new[]{Day,Month,PerAgent}.Any(n=>n<0||n>1_000_000||decimal.Round(n,2)!=n))
            throw new ArgumentException("Check the template name, organisation label and GBP limits. Use up to two decimal places.");
    }
    internal string Encode(){Validate();return JsonSerializer.Serialize(this,Options);}
    internal static DeploymentRule Decode(string json){
        if(json.Length>8192)throw new InvalidDataException("Template exceeds 8 KB.");
        using var doc=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=3});
        if(doc.RootElement.ValueKind!=JsonValueKind.Object||doc.RootElement.EnumerateObject().Select(p=>p.Name).Distinct().Count()!=12||
           doc.RootElement.EnumerateObject().Count()!=12)throw new InvalidDataException("Use a complete policy template with unique fields.");
        var policy=JsonSerializer.Deserialize<DeploymentRule>(json,Options)??throw new InvalidDataException();
        policy.Validate();return policy;
    }
    internal static decimal Tighten(decimal was,decimal proposed)=>proposed==0?was:was<=0?proposed:Math.Min(was,proposed);
    internal void Apply(State workspace,IEnumerable<Project> targets,Profile? pinned){
        Validate();
        if(LocalOnly){
            if(pinned==null||!HardwareConfig.IsLocal(pinned)||!workspace.Profiles.Contains(pinned))throw new ArgumentException("Set up a local connection first.");
            HardwareConfig.CheckLocal(pinned);
        }
        var list=targets.ToArray();
        if(list.Length==0||list.Any(p=>!workspace.Projects.Contains(p)))throw new ArgumentException("Reopen Deployment and choose projects.");
        var h=workspace.Hardware;
        if(LocalOnly){h.Private=true;h.Routing=false;}
        workspace.PauseQueue|=PauseQueue;
        h.Daily=Tighten(h.Daily,Day);h.Monthly=Tighten(h.Monthly,Month);
        workspace.Deployment.Brand=Brand.Trim();
        foreach(var p in list){
            if(LocalOnly)p.Adaptive=false;
            foreach(var a in p.Roster){
                if(LocalOnly)a.ProfileId=pinned!.Id;
                if(LocalOnly||BlockCloud)a.CloudAllowed=false;
                if(BlockDesktop)a.DesktopAllowed=false;
                if(BlockFiles)a.FilesAllowed=false;
                if(BlockTerminal)a.TerminalAllowed=false;
                a.Staff.Limit=Tighten(a.Staff.Limit,PerAgent);
            }
        }
    }
    internal string Preview(IEnumerable<Project> projects,Profile? pinned){
        var targets=projects.ToArray();
        var agents=targets.SelectMany(p=>p.Roster).ToList();
        string Price(decimal n)=>n>0?"£"+n.ToString("0.00",CultureInfo.InvariantCulture):"Keep current";
        return $"{Name}    /    {targets.Length} projects, {agents.Count} agents\n"+
            $"Remove grants    ·    Cloud {agents.Count(a=>a.CloudAllowed&&(LocalOnly||BlockCloud))}    Desktop {agents.Count(a=>a.DesktopAllowed&&BlockDesktop)}    Files {agents.Count(a=>a.FilesAllowed&&BlockFiles)}    Terminal {agents.Count(a=>a.TerminalAllowed&&BlockTerminal)}\n"+
            $"Monthly per agent    {Price(PerAgent)}\n\nAcross this installation\n"+
            (LocalOnly?$"Enable Private mode and disable routing. Assign targeted agents to {pinned?.Name??"a local profile"}. Disable adaptive selection in targeted projects.\n":"")+
            (PauseQueue?"Pause schedules.\n":"")+
            $"Day    {Price(Day)}    /    Month    {Price(Month)}\nOrganisation label    {(Brand.Trim()==""?"Clear":Brand)}";
    }
}

internal partial class Desk{
    static readonly string[] releaseChecks=[
        "Launch the packaged build on a clean Windows account",
        "Verify installer signatures and a tested rollback",
        "Test provider login, renewal and sign-out with authorised accounts",
        "Confirm plan permissions and distribution terms for each provider",
        "Check local-only routing, consent prompts and emergency stop",
        "Restore a disposable encrypted backup and test a second workstation",
        "Review accessibility, privacy information and support contacts"
    ];
    static string ReleaseText(DeploymentSettings data,string hash){
        var done=releaseChecks.Where(x=>data.ReviewedBuild==hash&&data.Checks.Contains(x)).ToHashSet();
        return "RelayDesk   /   Private release review\n"+DateTimeOffset.Now.ToString("O")+"\nBuild    "+
            typeof(Desk).Assembly.GetName().Version+"\nRelayDesk.dll SHA-256    "+hash+"\n"+
            $"Manually checked    {done.Count} of {releaseChecks.Length}\n\n"+
            string.Join("\n",releaseChecks.Select(x=>(done.Contains(x)?"[x] ":"[ ] ")+x))+
            "\n\nSelf-reported checklist. No publication, signing or provider verification occurs here.";
    }
    void DeploymentPage(StackPanel form){
        var data=state.Deployment;
        void Review(){
            using var file=File.OpenRead(typeof(Desk).Assembly.Location);
            var hash=Convert.ToHexString(SHA256.HashData(file));
            form.Children.Clear();
            var count=T("",15,Mint,true);
            void Update()=>count.Text=$"{releaseChecks.Count(x=>data.ReviewedBuild==hash&&data.Checks.Contains(x))} of {releaseChecks.Length} checks recorded";
            var save=B("Export review",()=>Guard(()=>{
                var dlg=new SaveFileDialog{Filter="Text report|*.txt",FileName="RelayDesk-release-review.txt",AddExtension=true};
                if(dlg.ShowDialog(this)==true)File.WriteAllText(dlg.FileName,ReleaseText(data,hash));
            }),"main");
            form.Children.Add(Dock(T("Release review",21,Ink,true),right:Row(B("Policies",()=>OpenHub("Deployment")),save.M(8))));
            form.Children.Add(T("Record only checks you have personally completed. Entries apply to this DLL. Changing builds starts a new checklist.",13,Soft).M(0,7,0,13));
            form.Children.Add(Box(Stack(count,T("RelayDesk.dll   /   SHA-256",12,Soft).M(0,7),T(hash,12,Soft)),"102223",15,12,Line).M(0,0,0,12));
            foreach(var item in releaseChecks){
                var button=B("",()=>{});
                void Paint(){
                    bool yes=data.ReviewedBuild==hash&&data.Checks.Contains(item);
                    button.Content=yes?"Checked":"Mark done";button.Background=C(yes?"20433D":"1C3334");button.Foreground=C(yes?Mint:Ink);
                }
                button.AddHandler(Button.ClickEvent,new RoutedEventHandler((_,_)=>{
                    if(data.ReviewedBuild!=hash){data.Checks.Clear();data.ReviewedBuild=hash;}
                    if(!data.Checks.Remove(item))data.Checks.Add(item);
                    Paint();Update();Save();
                }),true);
                Paint();form.Children.Add(Box(Dock(T(item,14,Ink),right:button.M(8)),"132829",12,11,Line).M(0,0,0,7));
            }
            Update();
        }
        void Draw(DeploymentRule template){
            form.Children.Clear();
            form.Children.Add(Dock(T("Deployment",21,Ink,true),right:Row(B("Import policy",()=>Guard(()=>{
                var dlg=new OpenFileDialog{Filter="Policy template|*.json"};
                if(dlg.ShowDialog(this)!=true)return;
                using var stream=File.OpenRead(dlg.FileName);
                if(stream.Length>8192)throw new InvalidDataException("Select a policy file up to 8 KB.");
                var bytes=new byte[stream.Length];stream.ReadExactly(bytes);
                Draw(DeploymentRule.Decode(System.Text.Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF')));
            }),"soft"),B("Release review",()=>Guard(Review),"soft").M(7))));
            form.Children.Add(T("Apply restrictions to existing agents. Templates are one-time changes, and authorised users can edit settings later. No policy is applied during import.",13,Soft).M(0,9,0,14));
            if(data.Policies.Count>0){
                var saved=Pick(data.Policies,data.Policies.FirstOrDefault(x=>x.Name==template.Name)??data.Policies[0]);
                form.Children.Add(Dock(saved,left:Label("Saved policies").M(0,0,12),right:Row(B("Load",()=>Draw((DeploymentRule)saved.SelectedItem),"soft"),
                    B("Remove",()=>{if(Ask("Remove the saved template? Applied settings stay in effect.")){data.Policies.Remove((DeploymentRule)saved.SelectedItem);Save();OpenHub("Deployment");}})).M(7)).M(0,0,0,13));
            }
            var name=Input(template.Name);name.MaxLength=50;
            var brand=Input(template.Brand);brand.MaxLength=25;
            var scope=Pick(new[]{"This project","All projects"},"This project");
            var local=state.Profiles.Where(HardwareConfig.IsLocal).ToList();
            var target=Pick(local,local.FirstOrDefault()??new Profile());target.IsEnabled=local.Count>0;
            form.Children.Add(HardwareFields(("Policy name",name),("Organisation label",brand),("Apply grants to",scope)));
            var options=new WrapPanel();
            Func<bool> Toggle(string label,bool start){
                var button=B("",()=>{});
                void Paint(){button.Content=label+(start?"   ✓":"");button.Foreground=C(start?Mint:Soft);button.Background=C(start?"20433D":"15292B");}
                button.AddHandler(Button.ClickEvent,new RoutedEventHandler((_,_)=>{start=!start;Paint();}),true);
                Paint();options.Children.Add(button.M(0,0,7,7));return ()=>start;
            }
            var offline=Toggle("Local only",template.LocalOnly);var cloud=Toggle("Block cloud",template.BlockCloud);
            var desktop=Toggle("Block desktop",template.BlockDesktop);var files=Toggle("Block files",template.BlockFiles);
            var terminal=Toggle("Block terminal",template.BlockTerminal);var pause=Toggle("Pause queue",template.PauseQueue);
            form.Children.Add(T("Restrictions to apply",16,Ink,true).M(0,16,0,9));form.Children.Add(options);
            form.Children.Add(Dock(target,left:T("Local-only assignment",13,Soft).M(0,0,10)).M(0,5));
            form.Children.Add(T("Local only enables Private mode for the whole app and disables routing. Unchecked restrictions keep existing grants unchanged. Queue pause is global.",13,Soft).M(0,8,0,15));
            var amounts=new[]{template.Day,template.Month,template.PerAgent}.Select(n=>Input(n.ToString(CultureInfo.InvariantCulture))).ToArray();
            form.Children.Add(HardwareFields(("Daily   ·   app",amounts[0]),("Monthly   ·   app",amounts[1]),("Monthly   ·   per agent",amounts[2])));
            form.Children.Add(T("Estimated GBP limits only get tighter. Enter zero to keep an existing value. Configure prices in Compute before applying spending limits.",12,Soft).M(0,8,0,15));
            DeploymentRule Read(){
                decimal Amount(int index)=>decimal.TryParse(amounts[index].Text,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var n)?n:throw new ArgumentException("Enter nonnegative GBP values.");
                var rule=new DeploymentRule(DeploymentRule.Schema,name.Text.Trim(),brand.Text.Trim(),offline(),cloud(),desktop(),files(),terminal(),pause(),Amount(0),Amount(1),Amount(2));
                rule.Validate();return rule;
            }
            var actions=new WrapPanel();
            void Btn(string label,Action click,string style="soft")=>actions.Children.Add(B(label,()=>Guard(click),style).M(0,0,7,7));
            Btn("Review & apply",()=>{
                var rule=Read();
                var projects=scope.SelectedIndex==0?new[]{project}:state.Projects.ToArray();
                var profile=target.SelectedItem as Profile;
                if(rule.LocalOnly&&profile==null)throw new ArgumentException("Add a local server connection first.");
                if(labStop!=null||workerTurn!=null||AllTasks.Any(t=>t.Running!=null)||state.Projects.Any(p=>p.Missions.Any(m=>m.Run!=null)))throw new InvalidOperationException("Finish active work first.");
                if(!Ask(rule.Preview(projects,profile)+"\n\nApply these changes now?"))return;
                rule.Apply(state,projects,profile);
                if(rule.LocalOnly)StopCompanion();
                foreach(var p in projects)Log(p,"Policy applied   /   "+rule.Name);
                Save();Refresh();Alert("Applied the reviewed settings. Future agents need their own review.");
            },"main");
            Btn("Save template",()=>{
                var rule=Read();
                var old=data.Policies.FirstOrDefault(x=>x.Name.Equals(rule.Name,StringComparison.OrdinalIgnoreCase));
                if(old!=null&&!Ask("Replace the saved template with this name?"))return;
                if(old!=null)data.Policies.Remove(old);data.Policies.Insert(0,rule);Save();Draw(rule);
            });
            Btn("Export JSON",()=>{
                var rule=Read();
                var dlg=new SaveFileDialog{Filter="Policy template|*.json",FileName="RelayDesk-policy.json"};
                if(dlg.ShowDialog(this)==true)File.WriteAllText(dlg.FileName,rule.Encode());
            });
            form.Children.Add(actions);
            form.Children.Add(T("Exports include the policy name, organisation label, switches and limits. Project names, accounts, credentials and local paths stay on this PC.",12,Soft).M(0,4));
        }
        Draw(data.Policies.FirstOrDefault()??new DeploymentRule(DeploymentRule.Schema,"Studio baseline",data.Brand,false,false,false,false,true,false,0,0,0));
    }
    Task CheckDeployment(Action<bool,string> check){
        var sample=State.Fresh();var p=sample.ActiveProject;
        sample.Hardware.Daily=2;sample.Profiles[0].Cipher="private-credential";
        p.Roster[0].DesktopAllowed=false;p.Roster[1].TerminalAllowed=true;
        var rule=new DeploymentRule(DeploymentRule.Schema,"Offline","Team",true,true,false,true,true,true,5,12,3);
        var encoded=rule.Encode();
        var imported=DeploymentRule.Decode(encoded);
        check(imported==rule&&!encoded.Contains("private-credential")&&!sample.Hardware.Private,"Portable policy decode without changes or account data");
        imported.Apply(sample,[p],sample.Profiles[0]);
        check(sample.Hardware.Private&&sample.PauseQueue&&sample.Hardware.Daily==2&&sample.Hardware.Monthly==12&&
            p.Roster.All(x=>!x.TerminalAllowed&&!x.CloudAllowed&&!x.FilesAllowed&&x.Staff.Limit==3)&&!p.Roster[0].DesktopAllowed,"Deployment limits and grants only tighten");
        sample.Deployment.Checks.Add(releaseChecks[0]);sample.Deployment.ReviewedBuild="before";
        check(ReleaseText(sample.Deployment,"before").Contains("[x]")&&!ReleaseText(sample.Deployment,"after").Contains("[x]"),"Release checklist bound to build hash");
        return Task.CompletedTask;
    }
}
