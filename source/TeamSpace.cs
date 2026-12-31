using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RelayDesk;

// Only local preferences, links and reviewed extensions live in workspace.json.
public sealed class TeamSpace{
    public Dictionary<string,string> Claims{get;set;}=[];
    public Dictionary<string,string> WorkerDrafts{get;set;}=[];
    public string Folder{get;set;}="";
    public string Author{get;set;}="";
    public Dictionary<string,TeamLink> Links{get;set;}=[];
    public List<string> Applied{get;set;}=[];
    public List<DeskExtension> Extensions{get;set;}=[];
}
public sealed record TeamLink(string JobId,string Revision,string Digest);

internal sealed record TeamPost(string Id,string Thread,string Parent,DateTimeOffset When,
    string Author,string Kind,string Title,string Text,string Stage="",string Category=""){
    public static TeamPost New(string author,string kind,string title,string text,string stage="",string category="",TeamPost? parent=null){
        var id=Guid.NewGuid().ToString("N");
        var post=new TeamPost(id,parent?.Thread??id,parent?.Id??"",DateTimeOffset.UtcNow,author.Trim(),kind,title.Trim(),text,stage,category);
        post.Validate();return post;
    }
    public static TeamPost Card(string author,Job job,TeamPost? parent=null)=>New(author,"Task",job.Name,job.Brief,job.Stage,job.Category,parent);
    public static TeamPost AgentPost(string author,Agent a)=>New(author,"Agent",a.Name,a.Role);
    static bool Code(string s)=>Guid.TryParseExact(s,"N",out _);
    public void Validate(){
        if(!Code(Id)||!Code(Thread)||Parent!=""&&!Code(Parent)||(Parent=="")!=(Id==Thread)||Parent==Id||
            !ExchangePack.Clean(Author,48,false)||!ExchangePack.Clean(Title,Kind=="Agent"?32:100,false)||
            !ExchangePack.Clean(Text,Kind=="Agent"?6000:8000,true,Kind=="Task")||
            Kind is not ("Task" or "Agent" or "Note")||When.Year is <2000 or >9900)
            throw new InvalidDataException("Check the author, title and text. Use up to 8,000 characters or 6,000 for an agent.");
        if(Kind=="Task"){
            if(Stage is not ("Backlog" or "Working" or "Review" or "Done")||
               Category is not ("Task" or "Research" or "Decision" or "Bug" or "Milestone"))
                throw new InvalidDataException("This task has an unknown stage or category.");
        }else if(Stage!=""||Category!=""||Kind=="Agent"&&Parent!="")throw new InvalidDataException("Invalid item type.");
    }
    public static string Digest(Job j)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new[]{j.Name,j.Brief,j.Stage,j.Category})));
    public void Link(Project p,Job job){
        p.Sharing.Links[Thread]=new(job.Id,Id,Digest(job));
        Mark(p);
    }
    public void Mark(Project p){if(!p.Sharing.Applied.Contains(Id))p.Sharing.Applied.Add(Id);}
    public Job? Bound(Project p)=>p.Sharing.Links.TryGetValue(Thread,out var link)?p.Tasks.FirstOrDefault(x=>x.Id==link.JobId):null;
    public bool CanApply(Project p){
        if(Kind!="Task"||p.Sharing.Applied.Contains(Id)||!p.Sharing.Links.TryGetValue(Thread,out var link)||link.Revision!=Parent)return false;
        var job=Bound(p);return job!=null&&job.Running==null&&Digest(job)==link.Digest;
    }
    public Job Apply(Project p,string agentId,bool replace){
        Validate();
        if(Kind!="Task"||p.Sharing.Applied.Contains(Id)||!p.Roster.Any(a=>a.Id==agentId))
            throw new InvalidOperationException("This item cannot be added to that board.");
        if(replace&&!CanApply(p))throw new InvalidOperationException("The task changed or has another revision. Keep both copies.");
        var job=replace?Bound(p)!:new Job{Active=agentId};
        job.Name=Title;job.Brief=Text;job.Stage=Stage;job.Category=Category;job.Updated=DateTime.Now;
        if(!replace)p.Tasks.Insert(0,job);
        if(replace||Bound(p)==null)Link(p,job);else Mark(p);
        return job;
    }
    public void Recruit(Project p,Profile profile){
        Validate();
        if(Kind!="Agent"||p.Sharing.Applied.Contains(Id)||p.Tasks.Any(j=>j.Running!=null))
            throw new InvalidOperationException("Wait for active tasks or choose a different agent.");
        var pack=new ExchangePack(ExchangePack.Version,Title,[new ExchangeRole(Title,Text)],[],"In order",false);
        pack.AddTo(p,profile,false,false);Mark(p);
    }
}

// One new file per revision. Local changes are never silently overwritten by a peer.
internal sealed partial class TeamRoom:IDisposable{
    internal const int Limit=500;
    const int MaxPost=64*1024, MaxBundle=16*1024*1024;
    static readonly byte[] Header="RelayDesk.Room.1"u8.ToArray(),Bundle="RelayDesk.Board.1"u8.ToArray();
    static readonly JsonSerializerOptions Strict=new(){UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,MaxDepth=8};
    readonly byte[] key;
    readonly string root;
    TeamRoom(string folder,byte[] secret){root=folder;key=secret;}
    public void Dispose()=>CryptographicOperations.ZeroMemory(key);
    static byte[] Derive(string password,ReadOnlySpan<byte> salt){
        if(password==null||password.Trim().Length<14||password.Length>256)throw new ArgumentException("Enter a passphrase of 14 to 256 characters.");
        return Rfc2898DeriveBytes.Pbkdf2(password,salt,600_000,HashAlgorithmName.SHA256,32);
    }
    static byte[] Seal(byte[] key,byte[] plain,ReadOnlySpan<byte> context){
        var bytes=new byte[28+plain.Length];
        RandomNumberGenerator.Fill(bytes.AsSpan(0,12));
        using var aes=new AesGcm(key,16);
        aes.Encrypt(bytes.AsSpan(0,12),plain,bytes.AsSpan(28),bytes.AsSpan(12,16),context);return bytes;
    }
    static byte[] Open(byte[] key,ReadOnlySpan<byte> bytes,ReadOnlySpan<byte> context){
        if(bytes.Length<28)throw new InvalidDataException("This encrypted file is incomplete.");
        var plain=new byte[bytes.Length-28];
        using var aes=new AesGcm(key,16);
        try{aes.Decrypt(bytes[..12],bytes[28..],bytes[12..28],plain,context);return plain;}
        catch(CryptographicException){throw new InvalidDataException("The passphrase is incorrect or the data has changed.");}
    }
    static void Ordinary(string path){
        if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("Choose a regular folder or file without links or placeholders.");
    }
    static byte[] Read(string path,int max){
        Ordinary(path);
        using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(stream.Length>max)throw new InvalidDataException("File exceeds the size limit.");
        var bytes=new byte[stream.Length];stream.ReadExactly(bytes);return bytes;
    }
    static void Write(string target,byte[] bytes){
        var temp=target+"."+Guid.NewGuid().ToString("N")+".partial";
        using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(bytes);
        try{File.Move(temp,target,false);}finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public static TeamRoom Connect(string folder,string password,bool create){
        if(!Path.IsPathFullyQualified(folder)||!Directory.Exists(folder))throw new DirectoryNotFoundException("Choose an existing folder.");
        folder=Path.GetFullPath(folder);Ordinary(folder);
        var marker=Path.Combine(folder,"Room.rdkey");
        var header=create?RandomNumberGenerator.GetBytes(16):Read(marker,256);
        if(header.Length<16)throw new InvalidDataException("Missing room header.");
        var key=Derive(password,header.AsSpan(0,16));
        try{
            if(create)Write(marker,[..header,..Seal(key,Header,Header)]);
            else if(!Open(key,header.AsSpan(16),Header).AsSpan().SequenceEqual(Header))throw new InvalidDataException("Unexpected team format.");
            return new(folder,key);
        }catch{CryptographicOperations.ZeroMemory(key);throw;}
    }
    public void Publish(TeamPost post){
        post.Validate();Ordinary(root);
        if(Directory.EnumerateFiles(root,"*.rdpost").Take(Limit).Count()>=Limit)
            throw new IOException("The room has 500 items. Export a copy and start another room.");
        var bytes=Seal(key,JsonSerializer.SerializeToUtf8Bytes(post),Guid.ParseExact(post.Id,"N").ToByteArray());
        if(bytes.Length>MaxPost)throw new InvalidDataException("Reduce the post size.");
        Write(Path.Combine(root,post.Id+".rdpost"),bytes);
    }
    public (List<TeamPost> posts,int skipped) ReadPosts(){
        Ordinary(root);int skipped=0;var all=new List<TeamPost>();
        foreach(var file in Directory.EnumerateFiles(root,"*.rdpost").Take(Limit+1)){
            if(all.Count+skipped>=Limit)throw new InvalidDataException("More than 500 posts. Choose a smaller room.");
            try{
                var id=Path.GetFileNameWithoutExtension(file);
                if(!Guid.TryParseExact(id,"N",out var guid))throw new InvalidDataException();
                var bytes=Open(key,Read(file,MaxPost),guid.ToByteArray());
                var item=JsonSerializer.Deserialize<TeamPost>(bytes,Strict);
                if(item==null||item.Id!=id)throw new InvalidDataException();
                item.Validate();all.Add(item);
            }catch(Exception ex)when(ex is IOException or JsonException or InvalidDataException or UnauthorizedAccessException){skipped++;}
        }
        return(all.OrderByDescending(e=>e.When).ToList(),skipped);
    }
    public static void Export(string file,string pass,List<TeamPost> items){
        if(items.Count is <1 or >Limit)throw new InvalidDataException("Choose 1 to 500 posts.");
        foreach(var e in items)e.Validate();
        var plain=JsonSerializer.SerializeToUtf8Bytes(items);
        if(plain.Length>MaxBundle-44)throw new InvalidDataException("The encrypted copy would exceed 16 MB.");
        var salt=RandomNumberGenerator.GetBytes(16);
        var key=Derive(pass,salt);
        try{Write(file,[..salt,..Seal(key,plain,Bundle)]);}finally{CryptographicOperations.ZeroMemory(key);}
    }
    public static List<TeamPost> Import(string file,string pass){
        var bytes=Read(file,MaxBundle);if(bytes.Length<44)throw new InvalidDataException("Incomplete encrypted copy.");
        var key=Derive(pass,bytes.AsSpan(0,16));
        try{
            var items=JsonSerializer.Deserialize<List<TeamPost>>(Open(key,bytes.AsSpan(16),Bundle),Strict);
            if(items==null||items.Count is <1 or >Limit||items.Any(i=>i==null)||items.DistinctBy(i=>i.Id).Count()!=items.Count)
                throw new InvalidDataException("Invalid encrypted copy.");
            foreach(var e in items)e.Validate();return items.OrderByDescending(e=>e.When).ToList();
        }finally{CryptographicOperations.ZeroMemory(key);}
    }
}
