using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace RelayDesk;

// Never start a shell shim from PATH or build commands from user-entered host fields.
// These are the four official native CLIs. Their sign-in state stays with each CLI.
public static partial class CliSetup
{
    private sealed record Tool(string Name,string Package,string Guide,string[] Login,string[] Logout,string[] Status);
    private static readonly IReadOnlyDictionary<string,Tool> Tools=new Dictionary<string,Tool>(StringComparer.Ordinal)
    {
        ["Codex CLI"]=new("codex.exe","OpenAI.Codex","https://learn.chatgpt.com/docs/cli",
            ["login"],["logout"],["login","status"]),
        ["Claude CLI"]=new("claude.exe","Anthropic.ClaudeCode","https://code.claude.com/docs/en/setup",
            ["auth","login"],["auth","logout"],["auth","status"]),
        ["Google CLI"]=new("agy.exe","Google.AntigravityCLI","https://antigravity.google/docs/getting-started/?tab=cli",
            ["login"],["logout"],["login","--status"]),
        ["Grok CLI"]=new("grok.exe","","https://docs.grok.com/build/overview#install",
            ["login"],["logout"],[])
    };
    private static readonly SemaphoreSlim InstallGate=new(1,1);
    private static string Home=>Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private static string Data=>Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static string ProgramFilesRoot=>Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    private static string ManagedGrok=>Path.Combine(State.Folder,"tools","grok","grok.exe");
    private static string PowerShell=>Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
    private static Tool Lookup(string kind)=>Tools.TryGetValue(kind,out var t)?t:throw new ArgumentException("Choose a supported CLI.");
    public static string Guide(string kind)=>Lookup(kind).Guide;
    private static bool LocalPath(string path)=>path.Length>=3&&char.IsAsciiLetter(path[0])&&path[1]==':'&&
        Path.IsPathFullyQualified(path)&&!path.Contains('\0')&&!path.AsSpan(2).Contains(':');

    private static string? WinGet()
    {
        foreach(string folder in new[]{Data,Path.Combine(Home,@"AppData\Local")})
        {
            var path=Path.Combine(folder,@"Microsoft\WindowsApps\winget.exe");
            if(LocalPath(path)&&File.Exists(path))return path;
        }
        return null;
    }

    private static IEnumerable<string> CandidateFolders(string kind)
    {
        // WinGet links and provider defaults work even before Windows refreshes PATH.
        yield return Path.Combine(Data,@"Microsoft\WinGet\Links");
        yield return Path.Combine(Home,@"AppData\Local\Microsoft\WinGet\Links");
        yield return Path.Combine(ProgramFilesRoot,@"WinGet\Links");
        if(Tools.TryGetValue(kind,out var tool)&&tool.Package!=""){
            var directory=tool.Package+WinGetSuffix;
            yield return Path.Combine(Data,@"Microsoft\WinGet\Packages",directory);
            yield return Path.Combine(Home,@"AppData\Local\Microsoft\WinGet\Packages",directory);
            yield return Path.Combine(ProgramFilesRoot,@"WinGet\Packages",directory);
        }
        yield return Path.Combine(Home,@".local\bin");
        if(kind=="Google CLI"){
            yield return Path.Combine(Home,@".antigravity\bin");
            yield return Path.Combine(Home,@".gemini\antigravity\bin");
        }
        if(kind=="Grok CLI"){
            if(Environment.GetEnvironmentVariable("GROK_HOME") is string gh&&LocalPath(gh))
                yield return Path.Combine(gh,"bin");
            yield return Path.Combine(Home,@".grok\bin");
            yield return Path.GetDirectoryName(ManagedGrok)!;
        }
        foreach(var variable in (Environment.GetEnvironmentVariable("PATH")??"").Split(';'))
            yield return variable.Trim().Trim('"');
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"npm");
    }

    internal const string WinGetSuffix="_Microsoft.Winget.Source_8wekyb3d8bbwe";
    internal static string? Locate(string kind,IEnumerable<string> folders)
    {
        if(!Tools.TryGetValue(kind,out var tool))return null;
        foreach(string folder in folders.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if(!LocalPath(folder))continue;
            string dir;
            try { dir=Path.GetFullPath(folder); } catch(Exception ex)when(ex is IOException or ArgumentException or NotSupportedException){continue;}
            var file=Path.Combine(dir,tool.Name);
            if(File.Exists(file))return file;
            if(kind=="Grok CLI"){
                var custom=Environment.GetEnvironmentVariable("GROK_HOME");
                bool grokDirectory=dir.Equals(Path.Combine(Home,@".grok\bin"),StringComparison.OrdinalIgnoreCase)||
                    custom!=null&&LocalPath(custom)&&dir.Equals(Path.Combine(custom,"bin"),StringComparison.OrdinalIgnoreCase);
                if(grokDirectory&&File.Exists(Path.Combine(dir,"agent-host.exe")))return Path.Combine(dir,"agent-host.exe");
            }
            if(kind!="Codex CLI")continue;
            var arm=RuntimeInformation.OSArchitecture==Architecture.Arm64;
            string platform=arm?"codex-win32-arm64":"codex-win32-x64";
            string target=arm?"aarch64-pc-windows-msvc":"x86_64-pc-windows-msvc";
            if(Path.GetFileName(dir).Equals(tool.Package+WinGetSuffix,StringComparison.OrdinalIgnoreCase)){
                var nativeFile=Path.Combine(dir,"codex-"+target+".exe");
                if(File.Exists(nativeFile))return nativeFile;
            }
            if(!File.Exists(Path.Combine(dir,"codex.cmd")))continue;
            foreach(var sub in new[]{"codex",platform,Path.Combine(@"codex\node_modules\@openai",platform)})
            {
                var native=Path.Combine(dir,@"node_modules\@openai",sub,"vendor",target,"codex","codex.exe");
                if(File.Exists(native))return native;
            }
        }
        return null;
    }
    public static string? Executable(string kind)=>Locate(kind,CandidateFolders(kind));
    public static bool CanLogout(string kind)=>Tools.TryGetValue(kind,out var tool)&&tool.Logout.Length>0;
    public static bool CanInstall(string kind)=>Tools.ContainsKey(kind)&&OperatingSystem.IsWindows()&&
        (kind=="Grok CLI"?RuntimeInformation.OSArchitecture is Architecture.X64 or Architecture.Arm64&&File.Exists(PowerShell):WinGet()!=null);
    public static string InstallDescription(string kind)
    {
        var tool=Lookup(kind);
        if(!CanInstall(kind))
            return kind=="Grok CLI"?"Use the official Grok Windows installation guide.":"WinGet is unavailable. Install Microsoft App Installer, or follow the provider’s Windows guide, then refresh.";
        return kind=="Grok CLI"
            ?"Download the official Grok Windows CLI into this user’s RelayDesk tools folder. RelayDesk verifies the published SHA-256 and X Corp. digital signature. No PATH or shell profile edits."
            :"Install "+tool.Package+" for this Windows user from the WinGet community source. Complete any package prompts in the installer window. No account sign-in is performed.";
    }

    private static ProcessStartInfo Native(string executable)
    {
        var p=new ProcessStartInfo(executable){UseShellExecute=false,WorkingDirectory=Home};
        // A subscription login should not silently use a developer key, a custom base URL or a gateway.
        foreach(string name in new[]{
            "OPENAI_API_KEY","OPENAI_BASE_URL","CODEX_API_KEY","CODEX_ACCESS_TOKEN",
            "ANTHROPIC_API_KEY","ANTHROPIC_AUTH_TOKEN","ANTHROPIC_BASE_URL","CLAUDE_CODE_OAUTH_TOKEN",
            "CLAUDE_CODE_USE_BEDROCK","CLAUDE_CODE_USE_VERTEX","CLAUDE_CODE_USE_FOUNDRY",
            "GOOGLE_API_KEY","GEMINI_API_KEY","GOOGLE_GENAI_USE_VERTEXAI","GOOGLE_APPLICATION_CREDENTIALS",
            "GROK_API_KEY","XAI_API_KEY","XAI_BASE_URL","GROK_BASE_URL","GROK_CLI_BASE_URL"
        })p.Environment.Remove(name);
        return p;
    }
    public static ProcessStartInfo Start(string kind)=>Native(Executable(kind)??throw new InvalidOperationException("Install "+kind+" first, then refresh its status."));

    private static ProcessStartInfo Command(string kind,string[] args)
    {
        var p=Start(kind);foreach(var a in args)p.ArgumentList.Add(a);return p;
    }
    private static void Interactive(string kind,string[] args)
    {
        // The provider owns the console and browser interaction. No redirect, password form or log.
        var psi=Command(kind,args);
        using var process=Process.Start(psi)??throw new InvalidOperationException("Could not open the provider CLI.");
    }
    public static void Login(string kind)=>Interactive(kind,Lookup(kind).Login);
    public static void Logout(string kind)=>Interactive(kind,Lookup(kind).Logout);

    private static async Task<int> QuietExitCodeAsync(ProcessStartInfo psi,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        psi.CreateNoWindow=true;psi.WindowStyle=ProcessWindowStyle.Hidden;
        psi.RedirectStandardOutput=psi.RedirectStandardError=psi.RedirectStandardInput=true;
        using var p=Process.Start(psi)??throw new InvalidOperationException("The verification process could not start.");
        p.StandardInput.Close();
        var output=p.StandardOutput.BaseStream.CopyToAsync(Stream.Null,ct);
        var errors=p.StandardError.BaseStream.CopyToAsync(Stream.Null,ct);
        try{
            await p.WaitForExitAsync(ct).ConfigureAwait(false);
            await Task.WhenAll(output,errors).WaitAsync(ct).ConfigureAwait(false);
            return p.ExitCode;
        }finally{
            if(ct.IsCancellationRequested)try{if(!p.HasExited)p.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        }
    }
    public static async Task<string> StatusAsync(string kind,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if(!Tools.TryGetValue(kind,out var tool))throw new ArgumentException("Choose a supported CLI.");
        if(Executable(kind)==null)return "Not installed";
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(14));
        try{
            if(kind=="Grok CLI"){
                var state=await Providers.GrokStatusAsync(deadline.Token).ConfigureAwait(false);
                if(state.StartsWith("Signed in",StringComparison.OrdinalIgnoreCase))return "Signed in";
                if(state.StartsWith("Sign in to",StringComparison.OrdinalIgnoreCase))return "Not signed in";
                return "Installed · sign-in status unavailable";
            }
            var code=await QuietExitCodeAsync(Command(kind,tool.Status),deadline.Token).ConfigureAwait(false);
            return code switch{0=>"Signed in",1=>"Not signed in",_=>"Installed · sign-in status unavailable"};
        }catch(OperationCanceledException)when(!ct.IsCancellationRequested){return "Installed · status check timed out";}
        catch(OperationCanceledException){throw;}
        catch(Exception){ct.ThrowIfCancellationRequested();return "Installed · sign-in status unavailable";}
    }

    internal static string[] InstallArguments(string kind)
    {
        var package=Lookup(kind).Package;
        if(package=="")throw new ArgumentException("This CLI uses another installer.");
        return ["install","--id",package,"--exact","--source","winget","--scope","user","--no-upgrade"];
    }

    public static async Task<string> InstallAsync(string kind,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();Lookup(kind);
        if(!await InstallGate.WaitAsync(0,ct).ConfigureAwait(false))throw new InvalidOperationException("Finish the current CLI installation first.");
        try{
            if(Executable(kind)!=null)return "Already installed. Sign in when ready.";
            if(!CanInstall(kind))throw new InvalidOperationException(InstallDescription(kind));
            if(kind=="Grok CLI"){
                await InstallGrokAsync(ct).ConfigureAwait(false);
            }else{
                var installer=Native(WinGet()??throw new InvalidOperationException("WinGet is unavailable."));
                foreach(var arg in InstallArguments(kind))installer.ArgumentList.Add(arg);
                ct.ThrowIfCancellationRequested();
                using var process=Process.Start(installer)??throw new InvalidOperationException("Could not open WinGet.");
                // Cancellation stops waiting only, never interrupts Windows while it is writing packages.
                await process.WaitForExitAsync(ct).ConfigureAwait(false);
                if(process.ExitCode!=0&&Executable(kind)==null)
                    throw new InvalidOperationException($"WinGet exited with 0x{process.ExitCode:X8}. Check App Installer or use the provider’s installation guide.");
            }
            if(Executable(kind)==null)throw new InvalidOperationException("Installer finished, but the native CLI was not found. Restart RelayDesk and check again.");
            return "Installed. Sign in to connect your account.";
        }finally{InstallGate.Release();}
    }
}
