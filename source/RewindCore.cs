using System.IO;
using System.IO.Compression;
using System.Text.Json;
namespace RelayDesk;

public sealed class TimeCapsule {
    public string Label {get;set;}="";
    public DateTime Created {get;set;}=DateTime.Now;
    public byte[] Data {get;set;}=[];
    public string Digest {get;set;}="";
    internal const int MaxCopies=10,MaxPacked=4*1024*1024,MaxRaw=8*1024*1024;
    internal static int Used(Project p)=>p.Intelligence.Capsules.Sum(x=>x.Data.Length);
    static Project Restricted(Project source,string host){
        var copy=TeamRoom.Portable(source,host);
        if(source.Intelligence.Cards.Count>250)throw new InvalidDataException("Too many Recall cards.");
        foreach(var c in source.Intelligence.Cards){
            if(c.Title.Length>90||c.Body.Length>4000)throw new InvalidDataException("Oversized Recall card.");
            copy.Intelligence.Cards.Add(new(){Title=c.Title,Body=c.Body,Updated=c.Updated,Approved=false});
        }
        return copy;
    }
    static void InspectText(byte[] data){
        var r=new Utf8JsonReader(data);
        while(r.Read()){
            if(r.TokenType==JsonTokenType.String&&DeveloperSession.Unsafe(r.GetString()!))
                throw new InvalidDataException("Possible credentials or hidden control characters in the project text. Review before saving.");
        }
    }
    internal static TimeCapsule Capture(Project p,string label){
        if(p.Tasks.Any(t=>t.Running!=null)||p.Missions.Any(m=>m.Run!=null))
            throw new InvalidOperationException("Let active tasks and missions finish before saving.");
        if(p.Intelligence.Capsules.Count>=MaxCopies)
            throw new InvalidOperationException("All ten snapshot slots are occupied. Remove a snapshot to free one.");
        label=label.Trim();
        if(!ExchangePack.Clean(label,70,false)||DeveloperSession.Unsafe(label))
            throw new ArgumentException("Choose a short label without credentials or hidden characters.");
        // Portable regenerates IDs, strips connections, removes all grants and parks scheduled work.
        var raw=JsonSerializer.SerializeToUtf8Bytes(Restricted(p,""));
        if(raw.Length>MaxRaw)throw new InvalidDataException("This snapshot exceeds 8 MB. Use Backups for larger projects.");
        InspectText(raw);
        using var bytes=new MemoryStream();
        using(var zip=new GZipStream(bytes,CompressionLevel.Fastest,true))zip.Write(raw);
        if(Used(p)+bytes.Length>MaxPacked)throw new InvalidOperationException("The project has 4 MB for compressed snapshots. Free space or use Backups.");
        return new(){Label=label,Data=bytes.ToArray(),Digest=LabValidation.Hash(raw)};
    }
    internal Project Restore(string host){
        if(Data.Length is 0 or >MaxPacked)throw new InvalidDataException("Invalid snapshot size.");
        using var input=new MemoryStream(Data);
        using var zip=new GZipStream(input,CompressionMode.Decompress);
        using var output=new MemoryStream();
        var buffer=new byte[32768];int n;
        while((n=zip.Read(buffer))>0){
            if(output.Length+n>MaxRaw)throw new InvalidDataException("Snapshot exceeds the 8 MB limit.");
            output.Write(buffer,0,n);
        }
        var bytes=output.ToArray();
        if(LabValidation.Hash(bytes)!=Digest)throw new InvalidDataException("Snapshot contents are damaged.");
        InspectText(bytes);
        var saved=JsonSerializer.Deserialize<Project>(bytes)??throw new InvalidDataException("Unreadable snapshot.");
        // Reapply the permission boundary even to a locally stored snapshot. Never return the deserialised object.
        return Restricted(saved,host);
    }
    internal static (string name,int count)[] Stats(Project p)=>[
        ("Tasks",p.Tasks.Count),("Messages",p.Tasks.Sum(t=>t.Entries.Count)),("Agents",p.Roster.Count),
        ("Missions",p.Missions.Count),("Workflows",p.Workflows.Count),("Recall",p.Intelligence.Cards.Count)
    ];
}
