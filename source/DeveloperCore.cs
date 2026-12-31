using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Xml;
using System.Xml.Linq;

namespace RelayDesk;

public sealed class DeveloperData {
    public string AppProject { get; set; } = "";
    public string TestProject { get; set; } = "";
    public string BaseBranch { get; set; } = "main";
    public List<string> History { get; set; } = [];
}

internal sealed record GitReview(string Branch,string Head,string Tree,string Status,string Branches,string Staged,string Changes) {
    internal bool CanCommit => Staged.Length>0 && Tree.Length>0 && Head.Length>0;
    internal bool SameIndex(GitReview other) => CanCommit && other.CanCommit &&
        (Branch,Head,Tree,Staged)==(other.Branch,other.Head,other.Tree,other.Staged);
}

internal sealed class DeveloperSession(ProjectStorage store,CancellationToken stop,bool fixture=false) {
    static string Installed(string path)=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),path);
    internal static string Git=>Installed(@"Git\cmd\git.exe");
    internal static string Dotnet=>Installed(@"dotnet\dotnet.exe");
    static readonly Regex sensitive = new(@"(?i)(?:-----BEGIN [^\n]*PRIVATE KEY|(?:api[_-]?key|access[_-]?token|secret|password|passwd|authorization|connectionstring)\s*[""']?\s*[:=]|bearer\s+\S+|(?:sk-|gh[pousr]_|github_pat_|AIza|AKIA)[A-Za-z0-9_-]{14,}|https?://[^\s/]+@)",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(300));
    internal static bool Unsafe(string value)=>sensitive.IsMatch(value)||value.Any(c=>char.IsControl(c)&&c is not ('\r' or '\n' or '\t')||char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format);
    static string Clean(string s)=>string.Join('\n',s.Replace("\r","").Split('\n').Select(l=>Unsafe(l)?"[sensitive line hidden]":l));
    internal static void BranchName(string name) {
        if(!Regex.IsMatch(name,@"\A[A-Za-z0-9][A-Za-z0-9_./-]{0,99}\z")||name.Contains("..")||name.Contains("//")||
           name.Split('/').Any(p=>p==""||p.StartsWith('.')||p.EndsWith('.')||p.EndsWith(".lock",StringComparison.OrdinalIgnoreCase))||Unsafe(name))
            throw new IOException("Use a short branch name with letters, numbers, hyphens, slashes or underscores.");
    }
    internal string Root=>store.Root;
    internal void Validate(bool git){
        if(store.Scoped)throw new IOException("A scoped agent cannot run project processes.");
        ProjectStorage.LocalRoot(Root);
        if(git) {
            string metadata=Path.Combine(Root,".git");
            if(!Directory.Exists(metadata))throw new IOException("Choose an existing Git repository root with a .git directory under Files.");
            ProjectStorage.LocalRoot(metadata);
            foreach(var flag in new[]{"MERGE_HEAD","CHERRY_PICK_HEAD","REVERT_HEAD","rebase-apply","rebase-merge","sequencer","index.lock"})
                if(Path.Exists(Path.Combine(metadata,flag)))throw new IOException("Finish the active Git operation before reviewing this repository.");
        }
    }
    async Task<string> Run(bool git,string[] args,Action<string>? report=null) {
        stop.ThrowIfCancellationRequested();
        Validate(git);
        var executable=git?Git:Dotnet;
        if(!File.Exists(executable))throw new IOException("Install "+(git?"Git for Windows":"the .NET SDK")+" in Program Files first.");
        var info=new ProcessStartInfo(executable) {
            WorkingDirectory=Root,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true,
            StandardOutputEncoding=new UTF8Encoding(false,true),StandardErrorEncoding=Encoding.UTF8
        };
        foreach(var name in info.Environment.Keys.ToArray())
            if(name.StartsWith("GIT_",StringComparison.OrdinalIgnoreCase)||Regex.IsMatch(name,"(?i)(TOKEN|KEY|PASS|SECRET|CREDENTIAL|CONNECTIONSTRING)"))info.Environment.Remove(name);
        info.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"]="1";
        info.Environment["DOTNET_NOLOGO"]="1";
        info.Environment["GIT_TERMINAL_PROMPT"]="0";
        info.Environment["GIT_ALLOW_PROTOCOL"]="";
        info.Environment["GIT_NO_LAZY_FETCH"]="1";
        info.Environment["GIT_OPTIONAL_LOCKS"]="0";
        if(git) {
            foreach(var a in new[]{"--no-pager","-c","core.fsmonitor=false","-c","color.ui=false"}) info.ArgumentList.Add(a);
            if(fixture){
                if(!App.Testing)throw new InvalidOperationException();
                info.Environment["GIT_CONFIG_NOSYSTEM"]="1";info.Environment["GIT_CONFIG_GLOBAL"]="NUL";
                foreach(var a in new[]{"-c","user.name=Relay test","-c","user.email=fixture@example.invalid"})info.ArgumentList.Add(a);
            }
        }
        foreach(string a in args)info.ArgumentList.Add(a);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(git?TimeSpan.FromSeconds(40):TimeSpan.FromMinutes(8));
        using var child=Process.Start(info)??throw new IOException("Could not start the tool.");
        using var kill=timeout.Token.Register(()=>{try{child.Kill(true);}catch{}});
        child.StandardInput.Close();
        async Task<string> Drain(StreamReader source) {
            var result=new StringBuilder();
            var buffer=new char[4096];
            try {
                while(await source.ReadAsync(buffer.AsMemory(),timeout.Token).ConfigureAwait(false) is int n&&n>0){
                    if(result.Length+n>512_000)throw new IOException("Output exceeded the review limit. Narrow the changes and retry.");
                    result.Append(buffer,0,n);
                }
                return result.ToString();
            } catch {timeout.Cancel();throw;}
        }
        var output=Drain(child.StandardOutput);
        var error=Drain(child.StandardError);
        await Task.WhenAll(output,error,child.WaitForExitAsync(timeout.Token));
        timeout.Token.ThrowIfCancellationRequested();
        if(!git)report?.Invoke(Clean(output.Result+"\n"+error.Result).Trim());
        if(child.ExitCode!=0) {
            string hint=git?Clean(error.Result).Trim():"Check the log and restore the project dependencies separately.";
            throw new IOException($"{Path.GetFileNameWithoutExtension(executable)} {args[0]} exited with {child.ExitCode}. "+hint[..Math.Min(350,hint.Length)]);
        }
        return output.Result;
    }

    Task<string> Local(params string[] args)=>Run(true,args);
    internal async Task StageExample(string text,bool initial=false){
        if(!App.Testing||!fixture)throw new InvalidOperationException();
        if(initial){
            string metadata=Directory.CreateDirectory(Path.Combine(Root,".git")).FullName;
            Directory.CreateDirectory(Path.Combine(metadata,"objects"));
            Directory.CreateDirectory(Path.Combine(metadata,"refs","heads"));
            File.WriteAllText(Path.Combine(metadata,"HEAD"),"ref: refs/heads/feature/release\n");
        }
        File.WriteAllText(Path.Combine(Root,"Desktop.cs"),text);
        await Local("add","--","Desktop.cs");
        if(initial){
            await Local("commit","-m","Initial fixture");
            await Local("branch","main");
        }
    }
    async Task<string> Diff(bool staged){
        string[] mode=staged?["--cached"]:[];
        var paths=await Local(["diff",..mode,"--ignore-submodules=none","--no-ext-diff","--no-textconv","--no-renames","--name-only","-z","--"]);
        if(paths.Length==0)return "";
        foreach(string p in paths.Split('\0',StringSplitOptions.RemoveEmptyEntries)) {
            if(!ProjectStorage.IsText(p)||Unsafe(p))throw new IOException("Review non-text or sensitive files in your Git client first.");
            store.Resolve(p,true);
        }
        string patch=await Local(["diff",..mode,"--ignore-submodules=none","--no-ext-diff","--no-textconv","--no-renames","--full-index","--"]);
        if(Unsafe(patch)||patch.Contains("\nBinary files ")||patch.Contains("\nGIT binary patch"))
            throw new IOException("Potential secrets, binary content or invisible controls. Review the changes outside RelayDesk.");
        return patch;
    }
    internal async Task<GitReview> Review() {
        var branch=(await Local("symbolic-ref","--short","HEAD")).Trim();
        BranchName(branch);
        var head=(await Local("rev-parse","--verify","HEAD")).Trim();
        var tree=(await Local("write-tree")).Trim();
        string staged=await Diff(true);
        string changes;
        try{changes=await Diff(false);}catch(IOException e){changes="Unstaged preview unavailable. "+e.Message;}
        var branches=Clean(await Local("branch","--list","--format=%(refname:short)")).Trim();
        var status=Clean(await Local("status","--short","--ignore-submodules=all","--untracked-files=normal")).TrimEnd();
        if((await Local("write-tree")).Trim()!=tree||(await Local("rev-parse","HEAD")).Trim()!=head)
            throw new IOException("The repository changed while loading. Refresh to review again.");
        return new(branch,head,tree,status,branches,staged,changes);
    }
    internal async Task<string> Commit(GitReview reviewed,string message) {
        if(string.IsNullOrWhiteSpace(message)||message.Length>120||message.Contains('\n')||message.Contains('\r')||Unsafe(message))
            throw new IOException("Enter a non-sensitive commit title of up to 120 characters.");
        if(!reviewed.SameIndex(await Review()))throw new IOException("Staged changes or HEAD moved. Refresh and review again.");
        await Local("commit","-m",message,"--");
        var actual=(await Local("rev-parse","HEAD^{tree}")).Trim();
        if(actual!=reviewed.Tree)throw new IOException("A Git hook or another process changed the commit. Inspect Git history before continuing.");
        return (await Local("rev-parse","--short","HEAD")).Trim();
    }
    internal async Task NewBranch(GitReview reviewed,string name){
        BranchName(name);
        await Local("branch","--no-track",name,reviewed.Head);
    }
    internal async Task<string> Draft(GitReview reviewed,string target) {
        BranchName(target);
        if(target==reviewed.Branch)throw new IOException("Choose a different base branch.");
        var range=$"refs/heads/{target}...{reviewed.Head}";
        var summary=await Local("diff","--stat","--no-ext-diff","--no-textconv",range,"--");
        if(string.IsNullOrWhiteSpace(summary))throw new IOException("There are no changes against that local base branch.");
        string commits=await Local("log","--max-count=32","--format=- %s",$"refs/heads/{target}..{reviewed.Head}","--");
        if(Unsafe(summary)||Unsafe(commits))throw new IOException("Remove potentially sensitive information before preparing a draft.");
        return $"## {reviewed.Branch} → {target}\n\nSource commit {reviewed.Head}\n\n### Changes\n{commits}\n### Files\n\n~~~text\n{summary}~~~\n\n### Verification\n- [ ] Check build and tests\n- [ ] Review rollout and rollback steps\n";
    }

    internal string ProjectFile(string name) {
        if(!name.EndsWith(".csproj",StringComparison.OrdinalIgnoreCase))throw new IOException("Select an application and a test .csproj inside this project.");
        return store.Resolve(name);
    }
    internal static int Passed(string file) {
        using var reader=XmlReader.Create(file,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=8_000_000});
        var doc=XDocument.Load(reader);
        var counts=doc.Descendants().Single(e=>e.Name.LocalName=="ResultSummary").Elements().Single(e=>e.Name.LocalName=="Counters");
        int total=(int?)counts.Attribute("total")??0;
        if(total<=0||(int?)counts.Attribute("passed")!=total||(int?)counts.Attribute("failed")!=0)
            throw new IOException("All discovered tests must pass, with no skips or failures.");
        return total;
    }
    internal async Task<int> Package(string app,string tests,string work,Action<string> report) {
        string results=Path.Combine(work,"results");
        string package=Path.Combine(work,"publish");
        string[] flags=["--configuration","Release","--no-restore","--disable-build-servers","-p:NuGetAudit=false"];
        report("01    Build  /  "+app);
        await Run(false,["build",ProjectFile(app),..flags],report);
        report("02    Test  /  "+tests);
        await Run(false,["test",ProjectFile(tests),..flags,"--results-directory",results,"--logger","trx"],report);
        ProjectStorage.LocalRoot(results);
        int total=0;
        foreach(var file in new DirectoryInfo(results).EnumerateFiles("*.trx")){
            if(file.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException("Linked reports are excluded.");
            total=checked(total+Passed(file.FullName));
        }
        if(total==0)throw new IOException("No passing TRX reports. Packaging blocked.");
        report($"Passed {total} tests.\n03    Publish  /  Release");
        await Run(false,["publish",ProjectFile(app),..flags,"--no-build","--output",package],report);
        return total;
    }

    internal static (string Digest,int Files) Archive(string source,string archive,CancellationToken token){
        int count=0;long size=0;
        var root=new ProjectStorage(source,"package");
        var queue=new Queue<string>();queue.Enqueue("");
        using(var stream=new FileStream(archive,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(var zip=new ZipArchive(stream,ZipArchiveMode.Create)) {
            while(queue.TryDequeue(out var relative)){
                var directory=new DirectoryInfo(root.Resolve(relative,directory:true));
                foreach(var item in directory.EnumerateFileSystemInfos()){
                    token.ThrowIfCancellationRequested();
                    string name=Path.Combine(relative,item.Name);
                    if(item is DirectoryInfo){
                        root.Resolve(name,directory:true);queue.Enqueue(name);continue;
                    }
                    var file=root.Resolve(name);
                    if(Path.GetExtension(file).ToLowerInvariant() is ".pem" or ".pfx" or ".key" or ".p12")throw new IOException("Remove key material from the published output.");
                    using var input=File.OpenRead(file);
                    if(++count>10000||(size+=input.Length)>536870912)throw new IOException("Release limit is 10,000 files and 512 MiB.");
                    using var output=zip.CreateEntry(name.Replace('\\','/'),CompressionLevel.Fastest).Open();
                    var bytes=new byte[81920];
                    int n;
                    while((n=input.Read(bytes))>0){token.ThrowIfCancellationRequested();output.Write(bytes,0,n);}
                }
            }
        }
        if(count==0)throw new IOException("Publish produced no files.");
        using var data=File.OpenRead(archive);
        return (Convert.ToHexString(SHA256.HashData(data)),count);
    }
    internal static async Task Deploy(string package,string digest,string target,CancellationToken token) {
        ProjectStorage.LocalRoot(Path.GetDirectoryName(target)!);
        using var input=File.OpenRead(package);
        if(Convert.ToHexString(await SHA256.HashDataAsync(input,token))!=digest)throw new IOException("Package changed after review.");
        input.Position=0;
        await using var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        await input.CopyToAsync(output,token);
        await output.FlushAsync(token);
    }
}
