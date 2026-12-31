using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RelayDesk;

public sealed class ProjectToolsConfig {
    public string Root { get; set; }="";
    public Dictionary<string,string> AgentFolders { get; set; }=[];
    internal string Scope(string agentId)=>AgentFolders.TryGetValue(agentId,out var relative)
        ? !string.IsNullOrWhiteSpace(relative)?relative:throw new IOException("The configured agent folder is invalid.")
        :"";
    internal ProjectStorage ForAgent(string projectId,string agentId,string? dataFolder=null){
        var root=new ProjectStorage(Root,projectId,dataFolder);
        string scope=Scope(agentId);
        if(scope=="")return root;
        return new ProjectStorage(root.Resolve(scope,directory:true),projectId,dataFolder){Scoped=true};
    }
    public Dictionary<string,string> Editors { get; set; }=[];
    public string McpAddress { get; set; }="http://127.0.0.1:3000/mcp";
}
internal sealed record ProjectVersion(string Path,string Hash,string Reason,DateTimeOffset Time,long Size,string Token);
internal sealed record ProjectSnapshot(int Count,long Bytes,int Skipped,bool AtLimit);
internal sealed class ProjectStorage {
    internal const int MaxFile=1_000_000;
    static readonly UTF8Encoding Utf8=new(false,true);
    static readonly HashSet<string> Ignored=new(StringComparer.OrdinalIgnoreCase){
        ".git",".svn",".hg",".idea",".vs",".vscode",".ssh",".aws",".codex",".env","node_modules","__pycache__",
        "bin","obj","dist","target","Intermediate","Saved","Binaries","DerivedDataCache","System Volume Information","$Recycle.Bin"
    };
    static readonly HashSet<string> TextTypes=new((".md .txt .csv .tsv .json .jsonl .yaml .yml .toml .xml .svg .html .css .scss .scss .py "+
        ".js .jsx .mjs .ts .tsx .vue .svelte .xaml .cs .csproj .sln .cpp .c .cc .h .hpp .rs .go .java .kt .rb .lua .sql .ps1 .sh "+
        ".ini .gd .ush .usf .hlsl .glsl .wgsl .shader .uproject .uplugin .dart .swift .fs .vb .gdshader .r .tex .rst .cfg .conf").Split(' '),StringComparer.OrdinalIgnoreCase);
    internal static bool IsText(string name)=>TextTypes.Contains(System.IO.Path.GetExtension(name));
    static bool Sensitive(string name){
        var n=System.IO.Path.GetFileName(name).ToLowerInvariant();
        return n.StartsWith(".env")||n.StartsWith("id_rsa")||n.StartsWith("id_ed25519")||n.Contains("credential")||n.Contains("secret")||n is "token.json" or "auth.json";
    }
    static void Segment(string part){
        if(part.Length==0||part.EndsWith('.')||part.EndsWith(' ')||part.IndexOfAny(Path.GetInvalidFileNameChars())!=-1||
           part.Any(c=>char.GetUnicodeCategory(c)==UnicodeCategory.Format)||Ignored.Contains(part)||Sensitive(part)||
           Regex.IsMatch(part,@"^(CON|AUX|NUL|PRN|CONIN\$|CONOUT\$|COM[0-9¹²³]|LPT[0-9¹²³])(\.|$)",RegexOptions.IgnoreCase))
            throw new IOException("Choose a regular project file or folder. Generated folders, credentials and special names are excluded.");
    }
    internal static string LocalRoot(string value){
        if(!Path.IsPathFullyQualified(value)||value.StartsWith('\\')||value.StartsWith('/'))throw new IOException("Choose a folder on a local drive.");
        var full=Path.TrimEndingDirectorySeparator(Path.GetFullPath(value));
        string drive=Path.GetPathRoot(full)!;
        if(full.Length<=drive.Length||new DriveInfo(drive).DriveType!=DriveType.Fixed)throw new IOException("Choose a project folder on a fixed local drive.");
        DirectoryInfo dir=new(full);
        if(!dir.Exists)throw new DirectoryNotFoundException("The selected folder is unavailable.");
        for(DirectoryInfo? d=dir;d!=null;d=d.Parent){
            if((d.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("Links and junctions are excluded.");
        }
        return full;
    }
    internal readonly string Root;
    internal readonly string Archive;
    internal bool Scoped {get;init;}
    internal ProjectStorage(string root,string id,string? dataFolder=null){
        Root=LocalRoot(root);
        var baseDir=Path.GetFullPath(dataFolder??State.Folder);
        if(Inside(baseDir,Root)||Inside(Root,baseDir))throw new IOException("Choose a project separate from the RelayDesk app data folder.");
        var unique=Convert.ToHexString(SHA256.HashData(Utf8.GetBytes(id+"\n"+Root)));
        Archive=Path.Combine(baseDir,"history",unique);
    }
    static bool Inside(string path,string parent)=>path.Equals(parent,StringComparison.OrdinalIgnoreCase)||path.StartsWith(Path.TrimEndingDirectorySeparator(parent)+"\\",StringComparison.OrdinalIgnoreCase);
    internal string Resolve(string relative,bool allowNew=false,bool directory=false){
        var path=LocalRoot(Root);
        if(relative==""&&directory)return path;
        if(string.IsNullOrWhiteSpace(relative)||Path.IsPathRooted(relative))throw new IOException("Use a path relative to the project.");
        var parts=relative.Replace('/','\\').Split('\\');
        for(int i=0;i<parts.Length;i++){
            var name=parts[i]; Segment(name);
            path=Path.GetFullPath(Path.Combine(path,name));
            if(!Inside(path,Root))throw new IOException("The path must stay inside this project.");
            bool last=i==parts.Length-1;
            FileAttributes flags;
            try{flags=File.GetAttributes(path);}
            catch(FileNotFoundException)when(last&&allowNew&&!directory){return path;}
            if((flags&(FileAttributes.ReparsePoint|FileAttributes.System|FileAttributes.Offline))!=0)throw new IOException("Links, offline placeholders and system files are unavailable.");
            if(flags.HasFlag(FileAttributes.Directory)!=(!last||directory))throw new IOException("Check the file name and parent folder.");
            // Reject short-name aliases that could address excluded files.
            if(name.Contains('~')&&Regex.IsMatch(name,@"~[0-9]+(?:\.|$)"))throw new IOException("Use the long file name.");
        }
        return path;
    }
    internal IEnumerable<(string Relative,bool Folder)> List(string relative){
        string dir=Resolve(relative,directory:true);
        foreach(var entry in new DirectoryInfo(dir).EnumerateFileSystemInfos()){
            try{Segment(entry.Name);}catch(IOException){continue;}
            if((entry.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Hidden|FileAttributes.System|FileAttributes.Offline))!=0)continue;
            yield return (Path.Combine(relative,entry.Name),entry is DirectoryInfo);
        }
    }
    static byte[] ReadBounded(string file,int limit=MaxFile){
        using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(stream.Length>limit)throw new IOException($"Choose a UTF-8 file under {limit/1000:N0} KB.");
        var bytes=new byte[(int)stream.Length];stream.ReadExactly(bytes);
        return bytes;
    }
    internal static string Decode(byte[] bytes){
        if(bytes.Contains((byte)0))throw new IOException("Only UTF-8 text is supported.");
        try{return Utf8.GetString(bytes).TrimStart('\uFEFF');}
        catch(DecoderFallbackException){throw new IOException("Only UTF-8 text is supported.");}
    }
    internal static byte[] Encode(string text,byte[]? original){
        bool preamble=original!=null&&original.AsSpan().StartsWith(Encoding.UTF8.Preamble);
        var result=Utf8.GetBytes((preamble?"\uFEFF":"")+text);
        if(result.Length>MaxFile||text.Contains('\0'))throw new IOException("Use text up to 1 MB.");
        return result;
    }
    internal byte[]? Read(string relative,bool allowNew=false){
        var file=Resolve(relative,allowNew);
        if(!IsText(file))throw new IOException("Use a supported text or source extension, for example .md, .cs or .py.");
        if(allowNew&&!File.Exists(file))return null;
        byte[] bytes=ReadBounded(file);Decode(bytes);return bytes;
    }
    static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
    void EnsureArchive(){
        var parent=Directory.GetParent(Archive)!;
        Directory.CreateDirectory(parent.Parent!.FullName);
        LocalRoot(parent.Parent.FullName);
        parent.Create();LocalRoot(parent.FullName);
        Directory.CreateDirectory(Archive);LocalRoot(Archive);
    }
    internal ProjectVersion SaveSnapshot(string relative,byte[] bytes,string reason){
        EnsureArchive();
        string hash=Hash(bytes);
        string blob=Path.Combine(Archive,hash+".blob");
        if(!File.Exists(blob))WriteOnce(blob,bytes);
        if(!VerifyBlob(blob,hash,out _))throw new IOException("Could not verify the backup. The project file was left unchanged.");
        var now=DateTimeOffset.UtcNow;
        var token=now.ToString("yyyyMMddHHmmssfffffff",CultureInfo.InvariantCulture)+"-"+Guid.NewGuid().ToString("N");
        var item=new ProjectVersion(relative,hash,reason,now,bytes.LongLength,token);
        WriteOnce(Path.Combine(Archive,token+".json"),JsonSerializer.SerializeToUtf8Bytes(item));
        return item;
    }
    static void WriteOnce(string dest,byte[] content){
        using var stream=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        stream.Write(content);stream.Flush(true);
    }
    static bool VerifyBlob(string path,string hash,out byte[] bytes){
        if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))throw new IOException("A checkpoint points to a link.");
        bytes=ReadBounded(path);return Hash(bytes)==hash;
    }
    internal byte[] RestoreBytes(ProjectVersion item){
        LocalRoot(Archive);
        if(!Regex.IsMatch(item.Hash,@"\A[A-F0-9]{64}\z")||!VerifyBlob(Path.Combine(Archive,item.Hash+".blob"),item.Hash,out var data))throw new IOException("This checkpoint failed integrity verification.");
        Decode(data);return data;
    }
    internal IEnumerable<ProjectVersion> Versions(){
        if(!Directory.Exists(Archive))yield break;
        LocalRoot(Archive);
        foreach(var file in Directory.EnumerateFiles(Archive,"*.json").OrderDescending(StringComparer.Ordinal)){
            if(File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint))continue;
            ProjectVersion? item;
            try{item=JsonSerializer.Deserialize<ProjectVersion>(ReadBounded(file,64_000));}
            catch(JsonException){continue;}
            if(item is {Path:not null,Hash:not null,Reason:not null}&&item.Token==Path.GetFileNameWithoutExtension(file))yield return item;
        }
    }
    internal bool Commit(string relative,byte[]? expected,byte[] next,string reason){
        if(next.Length>MaxFile)throw new IOException("Use a file up to 1 MB.");
        Decode(next);
        var target=Resolve(relative,true);
        void Check(){
            var actual=Read(relative,true);
            if(actual==null?expected!=null:expected==null||!actual.AsSpan().SequenceEqual(expected))throw new IOException("This file changed. Reopen it to review the latest version.");
        }
        Check();
        if(expected!=null&&next.AsSpan().SequenceEqual(expected))return false;
        if(expected!=null)SaveSnapshot(relative,expected,"Before "+reason);
        var tmp=Path.Combine(Path.GetDirectoryName(target)!,".relay-"+Guid.NewGuid().ToString("N")+".tmp");
        try{
            WriteOnce(tmp,next);
            for(int attempt=0;;attempt++){
                // A scanner or editor may briefly deny delete sharing. Retry only if both
                // the reviewed destination and the staged replacement are still intact.
                Check();
                if(attempt>0&&(File.GetAttributes(tmp).HasFlag(FileAttributes.ReparsePoint)||
                   !ReadBounded(tmp).AsSpan().SequenceEqual(next)))
                    throw new IOException("The staged file changed. Review this edit again.");
                if(expected==null){File.Move(tmp,target);break;}
                try{File.Replace(tmp,target,null);break;}
                catch(Exception ex)when(attempt<4&&ex is IOException or UnauthorizedAccessException&&
                    (ex.HResult&0xffff) is 5 or 32 or 33 or 1175){
                    Thread.Sleep(25<<attempt);
                }
            }
        }finally{
            if(File.Exists(tmp)&&!File.GetAttributes(tmp).HasFlag(FileAttributes.ReparsePoint))File.Delete(tmp);
        }
        try{SaveSnapshot(relative,next,reason);}
        catch(Exception error){throw new IOException("The project file was saved, but its new checkpoint failed. "+error.Message);}
        return true;
    }
    internal ProjectSnapshot Snapshot(CancellationToken token){
        int count=0,skipped=0,seen=0;long total=0;
        Stack<string> pending=new();pending.Push("");
        var label="Folder snapshot · "+DateTime.Now.ToString("dd MMM HH:mm:ss");
        while(pending.TryPop(out string? parent)){
            try{
                foreach(var item in List(parent)){
                    token.ThrowIfCancellationRequested();
                    if(++seen>20000||count>=1000||total>=32_000_000)return new(count,total,skipped,true);
                    if(item.Folder){pending.Push(item.Relative);continue;}
                    if(!IsText(item.Relative)){skipped++;continue;}
                    byte[] bytes;
                    try{bytes=Read(item.Relative)!;}
                    catch(Exception e)when(e is IOException or UnauthorizedAccessException){skipped++;continue;}
                    if(total+bytes.Length>32_000_000)return new(count,total,skipped,true);
                    SaveSnapshot(item.Relative,bytes,label);
                    count++;total+=bytes.Length;
                }
            }catch(UnauthorizedAccessException){skipped++;}
        }
        return new(count,total,skipped,false);
    }
    internal static string Diff(string oldText,string nextText){
        string[] a=oldText.ReplaceLineEndings("\n").Split('\n'),b=nextText.ReplaceLineEndings("\n").Split('\n');
        int prefix=0,suffix=0;
        while(prefix<a.Length&&prefix<b.Length&&a[prefix]==b[prefix])prefix++;
        while(suffix<a.Length-prefix&&suffix<b.Length-prefix&&a[^(suffix+1)]==b[^(suffix+1)])suffix++;
        int n=a.Length-prefix-suffix,m=b.Length-prefix-suffix;
        if(n+m==0)return oldText==nextText?"No text changes.":"Only line endings changed.";
        var sb=new StringBuilder($"@@ line {prefix+1} @@\n");
        if(prefix>0)sb.AppendLine("  "+a[prefix-1]);
        if((long)(n+1)*(m+1)<=1_000_000){
            var lcs=new int[n+1,m+1];
            for(int i=n-1;i>=0;i--)for(int j=m-1;j>=0;j--)
                lcs[i,j]=a[prefix+i]==b[prefix+j]?1+lcs[i+1,j+1]:Math.Max(lcs[i+1,j],lcs[i,j+1]);
            for(int i=0,j=0;i<n||j<m;){
                if(i<n&&j<m&&a[prefix+i]==b[prefix+j]){sb.AppendLine("  "+a[prefix+i++]);j++;}
                else if(i<n&&(j==m||lcs[i+1,j]>=lcs[i,j+1]))sb.AppendLine("- "+a[prefix+i++]);
                else sb.AppendLine("+ "+b[prefix+j++]);
            }
        }else{
            for(int i=0;i<n;i++)sb.AppendLine("- "+a[prefix+i]);
            for(int j=0;j<m;j++)sb.AppendLine("+ "+b[prefix+j]);
        }
        if(suffix>0)sb.AppendLine("  "+a[^suffix]);
        return sb.ToString();
    }
}
