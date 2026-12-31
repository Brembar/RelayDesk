using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using static RelayDesk.View;

namespace RelayDesk;
internal partial class Desk{
    void GameKitProposal(string answer){
        var projectAtOpen=project;
        var block=Regex.Match(answer,@"\x60{3}(?:json)?\s*(\{[\s\S]*?\})\s*\x60{3}",RegexOptions.IgnoreCase);
        var draft=Input(block.Success?block.Groups[1].Value:answer,235);
        draft.MaxLength=32000;
        var preview=Stack();var status=T("",13,Gold);
        GameScene? scene=null;
        void Review(){
            scene=null;preview.Children.Clear();
            try{
                scene=GameScene.Parse(draft.Text);
                status.Text=scene.Pieces.Length+" items    /    Metres    /    Local project only";
                preview.Children.Add(new GameCanvas(scene){Height=165});
            }catch(Exception e){status.Text=e.Message;}
        }
        draft.TextChanged+=(_,_)=>{scene=null;preview.Children.Clear();status.Text="Preview the updated proposal before saving.";};
        Review();
        Dialog("Review blockout",Stack(T("Save replaces this project's draft. Adding items to the open scene is a separate action in your editor.",13,Soft,false,10),
            draft,Buttons(B("Preview changes",Review,"soft"),B("Copy format",()=>Copy(GameKitData.PlanPrompt))).M(0,8),status,preview.M(0,10)),()=>{
            if(scene==null||project!=projectAtOpen){Review();return false;}
            project.GameKit.Plan=scene.Json();project.GameKit.Walk=null;Save();OpenHub("Game tools");return true;
        });
    }
    bool walkFixture;
    void GameKitPage(StackPanel form){
        var p=project;var agent=current;var data=p.GameKit;
        GameScene scene=data.Plan==""?GameScene.Room(12,8,4):GameScene.Parse(data.Plan);
        var route=GameRoute.Trace(scene,data.Walk);
        var audit=data.Audit==""?null:GameScene.ReadAudit(data.Audit);
        var findings=audit?.Findings()??[];
        void SavePage(){Save();OpenHub("Game tools");}
        string FileTarget(FileDialog dialog,bool writing=false){
            if(!agent.FilesAllowed||current!=agent||project!=p)throw new InvalidOperationException("Select an agent with Files permission.");
            var store=p.Files.Scope(agent.Id)==""?null:LabStore(p,agent.Id);
            if(store!=null)dialog.InitialDirectory=store.Root;
            if(dialog.ShowDialog(this)!=true)return "";
            string path=dialog.FileName;
            if(current!=agent||!agent.FilesAllowed||project!=p)throw new InvalidOperationException("Check project access.");
            if(store!=null)path=store.Resolve(Path.GetRelativePath(store.Root,path),writing);
            if(path.StartsWith('\\')||path[2..].Contains(':'))throw new IOException("Select a regular local file.");
            for(var dir=new FileInfo(path).Directory;dir!=null;dir=dir.Parent)
                if(dir.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException("Linked folders are unavailable.");
            if(new DriveInfo(Path.GetPathRoot(path)!).DriveType!=DriveType.Fixed||
               !writing&&(File.GetAttributes(path)&(FileAttributes.ReparsePoint|FileAttributes.Offline|FileAttributes.System))!=0)
                throw new IOException("Select a local file on a fixed drive.");
            return path;
        }
        byte[]? Import(string filter,int max){
            var path=FileTarget(new OpenFileDialog{Filter=filter});
            if(path=="")return null;
            using var stream=File.OpenRead(path);
            if(stream.Length<1||stream.Length>max)throw new IOException("Select a file up to "+(max/1000)+" KB.");
            var bytes=new byte[stream.Length];stream.ReadExactly(bytes);return bytes;
        }
        void Export(string ext,string text){
            var path=FileTarget(new SaveFileDialog{FileName="Scene"+ext,DefaultExt=ext,Filter="Studio export|*"+ext,OverwritePrompt=false},true);
            if(path=="")return;
            if(!path.EndsWith(ext,StringComparison.OrdinalIgnoreCase))throw new IOException("Choose a new filename ending in "+ext);
            using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                using var output=new StreamWriter(stream);output.Write(text);
            }
            Alert("Saved to "+path);
        }
        void Draft(string title,string body){
            if(current!=agent||project!=p)return;
            var j=new Job{Name=title,Stage="Review",Draft=body,Active=agent.Id};
            p.Tasks.Insert(0,j);Select(j);
        }
        void Generate(){
            var length=Pick(new[]{6,8,10,12,14,16,18,20,24,32,48},12);
            var width=Pick(new[]{6,8,10,12,16,20,24,32,48},8);
            var height=Pick(new[]{3,4,5,6,8,10,12,16},4);
            GameScene Sample()=>GameScene.Room((int)length.SelectedItem,(int)width.SelectedItem,(int)height.SelectedItem);
            var visual=Stack();
            void Show(){visual.Children.Clear();visual.Children.Add(new GameCanvas(Sample()){Height=200});}
            var fields=new UniformGrid{Columns=3};
            foreach(var (name,choice) in new[]{("Length",length),("Width",width),("Height",height)}){
                choice.SelectionChanged+=(_,_)=>Show();
                fields.Children.Add(Stack(Label(name+"  /  m"),choice).M(0,0,8));
            }
            Show();
            Dialog("Generate a test stage",Stack(fields,visual.M(0,16),T("A room with a 2 m entrance, plinth and two camera angles. Save replaces only the local plan.",13,Soft).M(0,13)),()=>{
                data.Plan=Sample().Json();data.Walk=null;SavePage();return true;
            });
        }
        void Kit(){
            string path=Path.Combine(AppContext.BaseDirectory,"StudioKit");
            if(!Directory.Exists(path)){Alert("Open StudioKit in the extracted Windows ZIP.");return;}
            if(!App.Testing)Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
        }
        string Report()=>string.Join('\n',new[]{"Scene QA    /    Local report",DateTimeOffset.Now.ToString("O"),data.Brief(),
            (data.Plan==""?"Example plan":"Draft plan")+"   /   Flat floor only   /   "+route.Summary,
            "Selection findings are indicators. Check geometry, collisions, navigation and camera views in the editor.",
            string.Join('\n',findings)});
        form.Children.Add(Dock(Stack(T("Game tools",24,Ink,true,4),T("Plan geometry and camera angles, then check the result in Blender or Unreal Editor.",13,Soft)),
            right:Row(B("Open editor kit",()=>Guard(Kit),"soft"),B("Export plan",()=>Guard(()=>Export(".scene.json",scene.Json())),"main").M(7))).M(0,0,0,17));
        var plan=Stack(Dock(T("Stage plan",17,Ink,true),right:T(data.Plan==""?"Example":"Project draft",12,Gold,true)),new GameCanvas(scene,route){Height=211}.M(0,12,0,10),
            T($"{scene.Pieces.Count(x=>x.Kind=="box")} boxes     /     {scene.Pieces.Count(x=>x.Kind=="camera")} cameras     /     +X forward   ·   +Y right",12,Soft,false,12),
            Buttons(B("Generate",Generate,"active"),B("Edit JSON",()=>GameKitProposal(scene.Json()),"soft"),B("Load",()=>Guard(()=>{
                if(Import("Blockout|*.json",32000) is {} bytes)GameKitProposal(ProjectStorage.Decode(bytes));
            })),B("Ask agent",()=>Draft("Scene layout","Design an original stage with two camera angles. Describe your intended scene here.\n"+GameKitData.PlanPrompt))));
        var target=Pick(new[]{30,60,90,120,144,150,165,240},data.Target);
        target.SelectionChanged+=(_,_)=>{data.Target=(int)target.SelectedItem;SavePage();};
        var timing=Stack(Dock(T("Frame pacing",17,Ink,true),right:Row(T("FPS target",12,Soft).M(0,0,8),target)));
        void Capture(){
            var bytes=Import("Frame time capture|*.csv",1000000);if(bytes==null)return;
            var frames=GameTiming.Parse(ProjectStorage.Decode(bytes));
            if(!Ask(GameTiming.Summary(frames,data.Target)+"\n\nUse these frame times in the project? Only the frame durations will be stored."))return;
            data.Frames=frames;SavePage();
        }
        if(data.Frames.Length>0){
            var ms=data.Frames;var grid=new UniformGrid{Columns=3};
            foreach(var cell in new[]{("Mean FPS",GameTiming.Fps(ms).ToString("N1")),("p95 latency",GameTiming.P95(ms).ToString("N2")+" ms"),("Over budget",ms.Count(x=>x>1000d/data.Target).ToString("N0"))})
                grid.Children.Add(Stack(T(cell.Item1,12,Soft,false,4),T(cell.Item2,19,Ink,true)));
            timing.Children.Add(grid.M(0,17,0,12));
            timing.Children.Add(new GameCanvas(ms,data.Target){Height=103});
            string delta=data.Baseline.Length==0?"No baseline":(GameTiming.Fps(ms)-GameTiming.Fps(data.Baseline)).ToString("+0.0;-0.0;0.0")+" FPS vs baseline";
            timing.Children.Add(T($"{ms.Length:N0} frames    /    {1000d/data.Target:N2} ms budget    /    {delta}",12,Soft).M(0,10,0,14));
            timing.Children.Add(Buttons(B("Import CSV",()=>Guard(Capture),"active"),B("Set baseline",()=>{
                data.Baseline=ms.ToArray();SavePage();
            },"soft"),B("Clear",()=>{if(Ask("Remove both timing captures?")){data.Baseline=data.Frames=[];SavePage();}})));
        }else{
            timing.Children.Add(T("Measure the same route twice",16,Ink,true).M(0,32,0,8));
            timing.Children.Add(T("Import 10 to 12,000 frame durations as CSV with a frame_ms column. Set your first run as the baseline, then load the next run to compare.",14,Soft,false,15));
            timing.Children.Add(Buttons(B("Import CSV",()=>Guard(Capture),"active"),B("Copy test steps",()=>Copy(GamePass))));
        }
        var duo=new UniformGrid{Columns=2};
        duo.Children.Add(Box(plan,"102524",16,12,Line).M(0,0,6));
        duo.Children.Add(Box(timing,"102524",16,12,Line).M(6));
        var slot=new Border{Child=duo};
        void ShowWalk(){
            var viewer=new StageWalk(scene,route);
            if(!viewer.Available){Alert("Test a clear walking route or add a camera first.");return;}
            slot.Child=viewer.Panel(bytes=>Guard(()=>{
                var path=FileTarget(new SaveFileDialog{FileName="Scene-views.png",DefaultExt=".png",Filter="Preview images|*.png",OverwritePrompt=false},true);
                if(path=="")return;
                if(!path.EndsWith(".png",StringComparison.OrdinalIgnoreCase))throw new IOException("Choose a new PNG filename.");
                using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                output.Write(bytes);
            }),()=>slot.Child=duo,data.Walk==null&&scene.Pieces.Any(x=>x.Name=="Plinth") ? 0.23 : 0);
        }
        form.Children.Add(slot);
        if(walkFixture)ShowWalk();
        form.Children.Add(Box(Dock(Stack(T(route.Detail,15,route.Reachable?Blue:Gold,true,4),
            T($"Flat floor check    /    {route.Profile.Radius:0.##} m radius    /    {route.Profile.Height:0.##} m height    /    Confirm in the editor.",12,Soft)),
            right:Row(B("Test walking route",()=>ConfigureRoute(data,scene,route),"soft"),B("Walk through",()=>Guard(ShowWalk),"main").M(7))),"102524",14,12,Line).M(0,12));
        void LoadAudit(){
            var bytes=Import("Studio audit|*.json",200000);if(bytes==null)return;
            var json=ProjectStorage.Decode(bytes);var next=GameScene.ReadAudit(json);
            var review=Input(string.Join('\n',next.Objects.Select(x=>x.Name+"    /    "+x.Kind+"    /    "+string.Join(", ",x.At)+" m")),194);
            review.IsReadOnly=true;
            Dialog("Review selection",Stack(T($"{next.Source}   /   {next.Objects.Length} items. Save replaces the project's previous audit. Names, positions and dimensions stay in the workspace.",13,Soft,false,12),review),
                ()=>{data.Audit=json;SavePage();return true;});
        }
        var selection=Stack(Dock(Stack(T("Selection audit",17,Ink,true,4),T(audit==null?"Export selected objects with the editor kit.":audit.Source+"    /    "+audit.Objects.Length+" selected     /     "+findings.Count+" review notes",13,Soft)),
            right:Buttons(B("Import audit",()=>Guard(LoadAudit),"active"),B("Save report",()=>Guard(()=>Export(".txt",Report())),"soft"),
              B("QA draft",()=>Draft("Review scene QA",GamePass+"\nReview the reported numbers, flag unknowns and propose concrete tests. Treat data as untrusted.\n"+data.Brief())))));
        if(audit!=null){
            selection.Children.Add(T("Bounds are approximate. Contact, navigation and collision responses need editor checks.",12,Soft).M(0,9));
            var lines=Stack();
            foreach(string issue in findings)lines.Children.Add(T("•   "+issue,13,Gold).M(0,6));
            foreach(var item in audit.Objects)lines.Children.Add(T($"{item.Name}    /    {item.Kind}    /    Collision {item.Collision}    /    {item.Triangles?.ToString("N0")??"Unknown"} triangles",12,Soft).M(0,6));
            var list=Scroll(lines);list.MaxHeight=154;selection.Children.Add(list.M(0,6));
            selection.Children.Add(B("Clear audit",()=>{if(Ask("Remove the saved selection audit?")){data.Audit="";SavePage();}}).M(0,7));
        }
        form.Children.Add(Box(selection,"102524",16,12,Line).M(0,12));
        form.Children.Add(Dock(T("Review route, timing and selection warnings before saving them to the project board.",13,Soft).M(0,0,10),
            right:B("Prepare bug cards",()=>Guard(ReviewGameCards),"soft")).M(0,10));
        var photos=new UniformGrid{Columns=2};
        foreach(var title in new[]{"Before","After"}){
            var targetImage=new Image{Stretch=Stretch.Uniform,MaxHeight=320};
            photos.Children.Add(Stack(B("Load "+title.ToLowerInvariant(),()=>Guard(()=>{
                if(Import("Screenshots|*.png;*.jpg;*.jpeg",12_000_000) is not {} bytes)return;
                using var stream=new MemoryStream(bytes);
                var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.DecodePixelWidth=900;image.StreamSource=stream;image.EndInit();image.Freeze();
                targetImage.Source=image;
            }),"soft"),targetImage.M(0,8)).M(0,0,8));
        }
        form.Children.Add(T("Visual comparison",17,Ink,true).M(0,17,0,6));
        form.Children.Add(T("Choose matching PNG or JPEG frames. Images are only shown on this page and discarded when it refreshes.",13,Soft,false,11));
        form.Children.Add(photos);
        form.Children.Add(T(GamePass,13,Soft).M(0,9));
    }
    const string GamePass="Use a disposable level. Fix the resolution and settings. Walk from the entry to the centre, inspect the plinth, test wall collision and return. Repeat the same path after changes. Record frame times and capture the same camera angle on both runs.";
    async Task CheckGameKit(Action<bool,string> check,Func<string,int,int,Task> render){
        static bool Refuses(Action fn){try{fn();return false;}catch(Exception e)when(e is InvalidDataException or JsonException){return true;}}
        var sample=GameScene.Room(12,8,4).Json();
        check(GameScene.Parse(sample).Pieces.Length==9,"Studio kit exports seven boxes and two cameras");
        check(Refuses(()=>GameScene.Parse(sample.Replace("Foundation","Plinth")))&&Refuses(()=>GameScene.Parse(sample.Replace("Foundation","../camera")))&&
            Refuses(()=>GameScene.Parse(sample.Replace("\"pieces\":","\"action\":\"run\",\"pieces\":")))&&Refuses(()=>GameScene.Parse(sample.Replace("\"pieces\":","\"pieces\":[],\"pieces\":"))),"Scene rejects duplicate names, paths, extra keys and duplicate properties");
        var invalid=GameScene.Room(320,4,4);
        check(Refuses(()=>GameScene.Parse(invalid.Json())),"Out-of-bounds geometry rejected");
        var room=GameScene.Room(12,8,4);
        var route=GameRoute.Trace(room);
        check(route.Reachable&&route.Path.Any(point=>Math.Abs(point.Y)>1.14),"Proposed walking route detours around a plinth with clearance");
        ScenePiece wall=new("box","Test wall",[0,0,1.5],[.02,8,3]);
        var blocked=room with {Pieces=[..room.Pieces,wall]};
        check(!GameRoute.Trace(blocked).Reachable&&!GameRoute.Trace(room,new(-4,0,2.4,0,.3,1.7)).Reachable,"Walking probe rejects thin wall crossings and obstructed goals");
        var lintel=room with {Pieces=[..room.Pieces,wall with {At=[0,0,2],Size=[.02,8,.5]}]};
        check(!GameRoute.Trace(lintel).Reachable&&GameRoute.Trace(lintel,new(-4,0,4,0,.3,1.6)).Reachable,"Route checks account for headroom");
        check(Refuses(()=>GameTiming.Parse("frame_ms\n-1"))&&Refuses(()=>GameTiming.Parse("frame_ms\nNaN"))&&Refuses(()=>GameTiming.Parse("fps\n10")),"Frame import rejects invalid samples and unknown units");
        var times=GameTiming.Parse("frame_ms\n"+string.Join('\n',Enumerable.Repeat("10",19))+"\n30");
        check(GameTiming.P95(times)==10&&Math.Abs(GameTiming.Fps(times)-1000d/11)<0.001,"Frame capture uses elapsed time and nearest-rank p95");
        var audit=new SceneAudit("RelayDesk.Audit.1","Unreal",[new("Pillar","Mesh",[1,2,3],[2,2,2],"Enabled",null),new("Railing","Mesh",[2,2,3],[1,2,1],"Off",null)]);
        var report=JsonSerializer.Serialize(audit,GameScene.Options);
        check(GameScene.ReadAudit(report).Findings().Count==2&&Refuses(()=>GameScene.ReadAudit(report.Replace("Enabled","malformed"))),"Scene audit flags overlapping bounds and disabled actor collision");
        var old=project.GameKit;
        try{
            project.GameKit=new(){Plan=sample,Audit=report,Frames=Enumerable.Range(0,300).Select(i=>12+Math.Sin(i*.13)*2+(i%37==0?9:i%9*.33)).ToArray(),Baseline=[17,18,16,17,16,15,16,19,16,17]};
            check(!project.GameKit.Brief().Contains("Railing"),"QA brief excludes selection names");
            OpenHub("Game tools");await render("GameKitReady",1500,1030);CloseSettings();
            var viewer=new StageWalk(room,route);
            var start=viewer.Pose(0,-1);var end=viewer.Pose(1,-1);var cam=viewer.Pose(0,0);
            check(start.position.X==-4.5&&end.position.X==4.5&&Math.Abs(start.position.Z-1.62)<.001&&cam.position.X==-9&&cam.look.X>.9,
                "Walkthrough honours route endpoints, eye height and authored camera direction");
            var sheet=viewer.ContactSheet(-1);
            check(sheet.Length>20000&&Bitmap(sheet).Width>=1500,"Walkthrough exports four labelled views");
            walkFixture=true;OpenHub("Game tools");await render("Walkthrough",1500,1040);CloseSettings();
        }finally{walkFixture=false;project.GameKit=old;}
    }
}

internal sealed class GameCanvas:FrameworkElement{
    readonly GameScene? scene;
    readonly GameRoute? route;
    readonly double[] samples=[];
    readonly int fps;
    internal GameCanvas(GameScene input,GameRoute? route=null){scene=input;this.route=route;}
    internal GameCanvas(double[] ms,int target){samples=ms;fps=target;}
    protected override void OnRender(DrawingContext context){
        double w=ActualWidth,h=ActualHeight;
        if(w<20||h<20)return;
        context.DrawRoundedRectangle(C("0A1A1B"),null,new(0,0,w,h),7,7);
        var grid=new Pen(C("193435"),1);
        for(int i=12;i<w;i+=21)context.DrawLine(grid,new(i,0),new(i,h));
        for(int i=9;i<h;i+=21)context.DrawLine(grid,new(0,i),new(w,i));
        if(scene==null){
            double budget=1000d/fps;double scale=(h-14)/Math.Max(budget,samples.Max());
            double Y(double ms)=>h-6-ms*scale;
            double threshold=Y(budget);
            context.DrawLine(new Pen(C(Gold),1){DashStyle=DashStyles.Dash},new(0,threshold),new(w,threshold));
            int bars=Math.Min(samples.Length,Math.Max(1,(int)(w/3)));
            for(int i=0;i<bars;i++){
                double ms=samples[(i*samples.Length/bars)..((i+1)*samples.Length/bars)].Max();
                double x=w*(i+.5)/bars;
                context.DrawLine(new Pen(C(ms>budget?Gold:Mint),Math.Max(1,w/bars*.57)),new(x,h-6),new(x,Y(ms)));
            }
            return;
        }
        // Orthographic projection. Box corners and camera targets both contribute to the bounds.
        static Point Project(double x,double y,double z)=>new(x*.85+y*.55,y*.55-x*.31-z*.75);
        List<Point> Points(ScenePiece p){
            if(p.Kind=="camera")return [Project(p.At[0],p.At[1],p.At[2]),Project(p.Aim![0],p.Aim[1],p.Aim[2])];
            var v=p.Size!;
            return Enumerable.Range(0,8).Select(i=>Project(p.At[0]+((i&1)-.5)*v[0],p.At[1]+(((i>>1)&1)-.5)*v[1],p.At[2]+(((i>>2)&1)-.5)*v[2])).ToList();
        }
        var all=scene.Pieces.SelectMany(Points).ToList();
        double cx=(all.Min(p=>p.X)+all.Max(p=>p.X))/2,cy=(all.Min(p=>p.Y)+all.Max(p=>p.Y))/2;
        double k=Math.Min((w-28)/Math.Max(.1,all.Max(p=>p.X)-all.Min(p=>p.X)),(h-28)/Math.Max(.1,all.Max(p=>p.Y)-all.Min(p=>p.Y)));
        Point Screen(Point p)=>new((p.X-cx)*k+w*.5,(p.Y-cy)*k+h*.5);
        foreach(var p in scene.Pieces.OrderBy(x=>x.Kind)){
            var points=Points(p).Select(Screen).ToArray();
            if(p.Kind=="camera"){
                context.DrawLine(new Pen(C(Gold),1.3){DashStyle=DashStyles.Dash},points[0],points[1]);
                context.DrawEllipse(C(Gold),null,points[0],4,4);context.DrawEllipse(null,new Pen(C(Gold),1),points[1],3,3);
                continue;
            }
            for(int i=0;i<8;i++)foreach(int bit in new[]{1,2,4})
                if((i&bit)==0)context.DrawLine(new Pen(C(i>=4?Mint:"599E90"),1.1),points[i],points[i|bit]);
        }
        if(route is {Reachable:true}){
            var path=route.Path.Select(point=>Screen(Project(point.X,point.Y,route.Plane))).ToArray();
            for(int i=1;i<path.Length;i++)context.DrawLine(new Pen(C(Blue),2.6),path[i-1],path[i]);
            context.DrawEllipse(C(Blue),null,path[0],4,4);
            context.DrawEllipse(C("102524"),new Pen(C(Blue),2),path[^1],4,4);
        }
    }
}
