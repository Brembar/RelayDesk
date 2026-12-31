using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Globalization;
using System.Text.RegularExpressions;

namespace RelayDesk;

public sealed class GameKitData {
    public WalkProfile? Walk {get;set;}
    public string Plan {get;set;}="";
    public string Audit {get;set;}="";
    public double[] Frames {get;set;}=[];
    public double[] Baseline {get;set;}=[];
    public int Target {get;set;}=60;
    internal const string PlanPrompt="""
        Return only a JSON scene plan with format "RelayDesk.Scene.1" and a pieces array of 1 to 24 items.
        Each item must be exactly {"kind":"box","name":"Floor","at":[0,0,-0.1],"size":[10,8,0.2]} or
        {"kind":"camera","name":"Wide","at":[-5,0,2],"aim":[0,0,1]}. Replace the example values.
        Names must be unique, 1-32 ASCII letters, numbers, spaces, hyphens or underscores. Metres. X forward, Y right, Z up.
        Position at box centre or camera origin, each axis within +/- 2000. Box size is full dimensions from 0.02 to 300 on each axis.
        Aim at a point at least 0.1 m away. No other keys, code, assets or commands.
        """;
    internal string Brief(){
        var lines=new List<string>();
        if(Plan!=""){
            var scene=GameScene.Parse(Plan);
            lines.Add($"Proposed scene only. {scene.Pieces.Count(x=>x.Kind=="box")} boxes and {scene.Pieces.Count(x=>x.Kind=="camera")} cameras.");
            var path=GameRoute.Trace(scene,Walk);
            lines.Add(path.Reachable?"A flat walking route passed the box clearance test.":"The box clearance test found no route. Review manually.");
        }
        if(Audit!=""){
            var audit=GameScene.ReadAudit(Audit);
            lines.Add($"Reported {audit.Source} selection of {audit.Objects.Length} objects. {audit.Findings().Count} indicators for review.");
        }
        if(Frames.Length>0)lines.Add(GameTiming.Summary(Frames,Target));
        if(Baseline.Length>0)lines.Add("Baseline    "+GameTiming.Summary(Baseline,Target));
        return string.Join("\n",lines);
    }
}

internal sealed record ScenePiece(string Kind,string Name,double[] At,double[]? Size=null,double[]? Aim=null);
internal sealed record AuditUnit(string Name,string Kind,double[] At,double[] Size,string Collision,int? Triangles);
internal sealed record SceneAudit(string Format,string Source,AuditUnit[] Objects){
    internal List<string> Findings(){
        var issues=new List<string>();
        foreach(var item in Objects){
            if(item.Collision=="Off")issues.Add(item.Name+"   /   Actor collision is disabled.");
            if(item.Triangles>100000)issues.Add(item.Name+"   /   Over 100k base triangles. Check distance and detail.");
            if(item.Kind=="Mesh"&&item.Size.Any(x=>x<0.001))issues.Add(item.Name+"   /   Flat or very small bound.");
        }
        var meshes=Objects.Where(x=>x.Kind=="Mesh").ToArray();
        int overlaps=0;
        for(int i=0;i<meshes.Length;i++)for(int j=0;j<i;j++){
            var a=meshes[i];var b=meshes[j];
            if(Enumerable.Range(0,3).All(k=>Math.Min(a.At[k]+a.Size[k]/2,b.At[k]+b.Size[k]/2)-Math.Max(a.At[k]-a.Size[k]/2,b.At[k]-b.Size[k]/2)>0.03)){
                overlaps++;
                if(overlaps<=12)issues.Add(a.Name+" × "+b.Name+"   /   Bounding boxes overlap by more than 3 cm on all axes.");
            }
        }
        if(overlaps>12)issues.Add((overlaps-12)+" more overlapping pairs.");
        return issues;
    }
}

internal sealed record GameScene(string Format,ScenePiece[] Pieces){
    internal static readonly JsonSerializerOptions Options=new(){
        PropertyNamingPolicy=JsonNamingPolicy.CamelCase,AllowDuplicateProperties=false,MaxDepth=6,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,DefaultIgnoreCondition=JsonIgnoreCondition.WhenWritingNull
    };
    internal string Json()=>JsonSerializer.Serialize(this,Options);
    static bool Vec(double[]? v,double min,double max)=>v is {Length:3}&&v.All(x=>double.IsFinite(x)&&x>=min&&x<=max);
    internal static GameScene Parse(string json){
        if(Encoding.UTF8.GetByteCount(json)>32000)throw new InvalidDataException("Use a plan no larger than 32 KB.");
        var s=JsonSerializer.Deserialize<GameScene>(json,Options);
        if(s is not {Format:"RelayDesk.Scene.1",Pieces.Length:>=1 and <=24})throw new InvalidDataException("Expected 1 to 24 items in RelayDesk.Scene.1.");
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var p in s.Pieces){
            if(p==null||string.IsNullOrWhiteSpace(p.Name)||p.Name.Trim()!=p.Name||!Regex.IsMatch(p.Name,@"\A[A-Za-z0-9 _-]{1,32}\z")||!names.Add(p.Name)||!Vec(p.At,-2000,2000))
                throw new InvalidDataException("Check item names and positions. Names must be unique and coordinates within 2,000 m.");
            if(p.Kind=="box"&&p.Aim==null&&Vec(p.Size,0.02,300))continue;
            if(p.Kind=="camera"&&p.Size==null&&Vec(p.Aim,-2000,2000)&&p.Aim!.Zip(p.At,(a,b)=>(a-b)*(a-b)).Sum()>=0.01)continue;
            throw new InvalidDataException("Use a box with full dimensions 0.02 to 300 m, or a camera aimed at least 0.1 m away.");
        }
        return s;
    }
    internal static SceneAudit ReadAudit(string json){
        if(Encoding.UTF8.GetByteCount(json)>200000)throw new InvalidDataException("Audit exceeds 200 KB.");
        var s=JsonSerializer.Deserialize<SceneAudit>(json,Options);
        if(s is not {Format:"RelayDesk.Audit.1",Source:"Unreal" or "Blender",Objects.Length:>=1 and <=200})throw new InvalidDataException("Expected an editor audit of 1 to 200 selected objects.");
        if(s.Objects.Any(x=>x==null||string.IsNullOrWhiteSpace(x.Name)||x.Name.Length>128||x.Name.Any(c=>char.IsControl(c)||char.GetUnicodeCategory(c)==UnicodeCategory.Format)||
            x.Kind is not ("Mesh" or "Camera" or "Other")||x.Collision is not ("Off" or "Enabled" or "Unknown")||x.Triangles is <0||
            !Vec(x.At,-1e7,1e7)||!Vec(x.Size,0,1e7)))throw new InvalidDataException("Invalid audit entry.");
        return s;
    }
    internal static GameScene Room(double length,double width,double height){
        const double t=0.2;
        double side=(width-2)/2;
        return new("RelayDesk.Scene.1",[
            new("box","Foundation",[0,0,-t/2],[length,width,t]),
            new("box","Left wall",[0,(t-width)/2,height/2],[length,t,height]),
            new("box","Right wall",[0,(width-t)/2,height/2],[length,t,height]),
            new("box","Rear wall",[(length-t)/2,0,height/2],[t,width-2*t,height]),
            new("box","Entry left",[(t-length)/2,-(width+2)/4,height/2],[t,side,height]),
            new("box","Entry right",[(t-length)/2,(width+2)/4,height/2],[t,side,height]),
            new("box","Plinth",[length/5,0,0.45],[1.6,1.6,0.9]),
            new("camera","Approach",[-length/2-3,0,1.6],Aim:[length/5,0,0.9]),
            new("camera","Reverse",[length*0.38,width*0.33,2.1],Aim:[-length/3,0,1.3])
        ]);
    }
}
internal static class GameTiming{
    internal static double[] Parse(string csv){
        if(csv.Length>1_000_000)throw new InvalidDataException("Frame capture too large.");
        using var reader=new StringReader(csv);
        var headers=(reader.ReadLine()??"").Split(',').Select(x=>x.Trim().Trim('"').ToLowerInvariant()).ToArray();
        var columns=Enumerable.Range(0,headers.Length).Where(i=>headers[i] is "frame_ms" or "frametime_ms" or "frame time (ms)" or "frametime (ms)" or "msbetweenpresents").ToList();
        if(columns.Count!=1||headers.Length>128)throw new InvalidDataException("Choose a simple comma-separated file with one frame_ms column in milliseconds.");
        var values=new List<double>();string? row;
        while((row=reader.ReadLine())!=null){
            if(string.IsNullOrWhiteSpace(row))continue;
            var fields=row.Split(',');
            if(values.Count>=12000||fields.Length!=headers.Length||
                !double.TryParse(fields[columns[0]].Trim().Trim('"'),NumberStyles.Float,CultureInfo.InvariantCulture,out double ms)||!double.IsFinite(ms)||ms is <=0 or >60000)
                throw new InvalidDataException("Invalid row or more than 12,000 frames. Use simple CSV, decimal points and positive milliseconds.");
            values.Add(ms);
        }
        if(values.Count<10)throw new InvalidDataException("Use at least ten frames.");
        return values.ToArray();
    }
    internal static double P95(double[] ms)=>ms.Order().ElementAt((int)Math.Ceiling(ms.Length*.95)-1);
    internal static double Fps(double[] ms)=>1000/ms.Average();
    internal static string Summary(double[] ms,int fps)=>$"{ms.Length:N0} frames    /    {Fps(ms):N1} FPS    /    p95 {P95(ms):N2} ms    /    {ms.Count(x=>x>1000d/fps)} exceed {1000d/fps:N2} ms at {fps} FPS";
}
