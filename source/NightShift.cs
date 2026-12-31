using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using static RelayDesk.View;
namespace RelayDesk;
internal partial class Desk{
    readonly Dictionary<Mission,string> nightConsent=[];
    string CheckFile(Project p,Mission m){
        var lead=p.Roster.SingleOrDefault(a=>a.Id==m.Work[0].AgentId);
        if(lead==null||!lead.TerminalAllowed||!lead.FilesAllowed)throw new InvalidOperationException("The lead needs Files and Terminal permission for .NET tests.");
        var store=p.Files.ForAgent(p.Id,lead.Id);
        if(store.Scoped)throw new InvalidOperationException("A folder-restricted agent cannot run project tests.");
        string file=store.Resolve(m.CheckProject);
        if(!file.EndsWith(".csproj",StringComparison.OrdinalIgnoreCase)||!File.Exists(file)||new FileInfo(file).Length>2_000_000)throw new IOException("Choose an existing .csproj inside the project folder.");
        return file;
    }
    void SelectBuild(Project p,Mission m){
        Guard(()=>{
            if(m.CheckProject!=""&&Ask("Remove the selected .NET test project from this shift?")){m.CheckProject="";MissionRefresh(p,m);return;}
            if(string.IsNullOrEmpty(p.Files.Root))throw new Exception("Select a project folder in Files first.");
            var dialog=new OpenFileDialog{Title="Choose a trusted .NET test project",Filter="C# test project|*.csproj",InitialDirectory=p.Files.Root};
            if(dialog.ShowDialog(this)!=true)return;
            m.CheckProject=Path.GetRelativePath(p.Files.Root,dialog.FileName);
            try{CheckFile(p,m);}catch{m.CheckProject="";throw;}
            MissionRefresh(p,m);
        });
    }
    string FingerprintShift(Project p,Mission m){
        var assignments=m.Work.Select(x=>{
            var agent=p.Roster.FirstOrDefault(t=>x.AgentId==t.Id)??throw new Exception("Reassign the missing agent first.");
            var host=x.Account==""?state.For(agent):state.Profiles.Single(t=>t.Id==x.Account);
            if(x.Auto||!HardwareConfig.IsLocal(host))throw new Exception("Choose explicit local models or local agent defaults for every night assignment.");
            HardwareConfig.CheckLocal(host);
            return new{x.Instruction,x.Title,x.After,agent.Id,agent.Role,agent.Staff,HostId=host.Id,host.Url,host.Model};
        }).ToArray();
        string file=m.CheckProject==""?"":CheckFile(p,m);
        var body=JsonSerializer.SerializeToUtf8Bytes(new{p.Id,p.Rules,p.Knowledge,p.Remember,p.Office.Preferences,m.Goal,m.Instruction,assignments,m.Concurrent,file,m.Studio,m.TestEvidence,
            hash=file==""?"":Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)))});
        return Convert.ToHexString(SHA256.HashData(body));
    }
    bool ApproveShift(Project p,Mission m){
        try{
            var fingerprint=FingerprintShift(p,m);
            if(state.PauseQueue)throw new Exception("Resume the Queue before starting a shift.");
            string check=m.CheckProject==""?"No external command will run.":
                "Run dotnet test --no-restore on "+m.CheckProject+" before analysis. Only approve trusted projects. Tests and build scripts can modify files and use the network as your Windows account. Their output goes into local task history.";
            if(!Ask("Approve one local shift with "+m.Work.Count+" assignments?\n\n"+ShortText(m.Goal,400)+"\n\n"+check))return false;
            nightConsent[m]=fingerprint;return true;
        }catch(Exception ex){Alert(ex.Message);return false;}
    }
    void ArmShift(Project p,Mission m){
        var at=Input(DateTime.Today.AddDays(1).AddHours(1).ToString("yyyy-MM-dd HH:mm"));
        Dialog("Schedule a local shift",Stack(Label("Local time · yyyy-MM-dd HH:mm"),at,T("Runs once while this PC is awake with RelayDesk open. Review any changes before re-arming.",13,Soft).M(0,10)),()=>{
            if(!DateTime.TryParseExact(at.Text,"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var start)||start<=DateTime.Now){
                Alert("Enter a future date and time.");return false;
            }
            if(!ApproveShift(p,m))return false;
            m.Scheduled=start;MissionRefresh(p,m);return true;
        });
    }
    static ProcessStartInfo TestCommand(string projectFile){
        var dotnet=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"dotnet","dotnet.exe");
        var start=new ProcessStartInfo(dotnet){WorkingDirectory=Path.GetDirectoryName(projectFile)!,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true};
        foreach(var arg in new[]{"test",projectFile,"--no-restore","--nologo","--verbosity","minimal"})start.ArgumentList.Add(arg);
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"]="1";
        return start;
    }
    static async Task<string> CheckLog(StreamReader reader,CancellationToken ct){
        char[] buf=new char[4096];var text=new StringBuilder();int n;
        while((n=await reader.ReadAsync(buf,ct))>0){
            text.Append(buf,0,n);if(text.Length>4800)text.Remove(0,text.Length-4800);
        }
        return text.ToString();
    }
    async Task RunBuildCheck(Project p,Mission m,CancellationToken user){
        if(App.Testing)throw new InvalidOperationException("Real projects cannot execute in self-test.");
        using var cts=CancellationTokenSource.CreateLinkedTokenSource(user);cts.CancelAfter(TimeSpan.FromMinutes(20));
        var token=cts.Token;
        using var child=Process.Start(TestCommand(CheckFile(p,m)))??throw new Exception("Install the .NET SDK to run project tests.");
        child.StandardInput.Close();
        using var stop=token.Register(()=>{try{if(!child.HasExited)child.Kill(true);}catch{}});
        var stdout=CheckLog(child.StandardOutput,token);var stderr=CheckLog(child.StandardError,token);
        await child.WaitForExitAsync(token);var logs=await Task.WhenAll(stdout,stderr);token.ThrowIfCancellationRequested();
        m.TestPassed=child.ExitCode==0;
        m.TestEvidence="dotnet test · "+m.CheckProject+" · exit "+child.ExitCode+" · "+DateTime.Now.ToString("g")+"\n"+string.Join("\n",logs);
        if(!m.TestPassed)m.TestEvidence+="\nDiagnose the failure using these logs. Propose a patch and a verification plan. No changes were applied by RelayDesk.";
        Save();
    }
}
