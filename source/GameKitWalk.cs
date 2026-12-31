using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using static RelayDesk.View;

namespace RelayDesk;

internal sealed class StageWalk{
    readonly GameScene scene;
    readonly GameRoute route;
    readonly double[] distances;
    readonly ScenePiece[] cameras;
    readonly Model3DGroup model=new();
    readonly PerspectiveCamera eye=new(){FieldOfView=78,NearPlaneDistance=.022,FarPlaneDistance=9000};
    internal double Length=>distances.LastOrDefault();
    readonly DispatcherTimer timer=new(DispatcherPriority.Render){Interval=TimeSpan.FromMilliseconds(32)};
    readonly Stopwatch clock=new();
    double last;
    static Point3D World(double[] p)=>new(p[0],-p[1],p[2]);
    internal StageWalk(GameScene stage,GameRoute path){
        scene=stage;route=path;
        cameras=stage.Pieces.Where(x=>x.Kind=="camera").ToArray();
        distances=new double[path.Path.Length];
        for(int i=1;i<distances.Length;i++)distances[i]=distances[i-1]+(path.Path[i]-path.Path[i-1]).Length;
        Build();
    }
    internal bool Available=>Length>0||cameras.Length>0;
    Point Where(double at){
        if(at<=0)return route.Path[0];
        for(int i=1;i<distances.Length;i++)if(at<=distances[i])
            return route.Path[i-1]+(route.Path[i]-route.Path[i-1])*((at-distances[i-1])/(distances[i]-distances[i-1]));
        return route.Path[^1];
    }
    internal (Point3D position,Vector3D look) Pose(double fraction,int camera){
        if(camera>=0){
            var c=cameras[camera];var pos=World(c.At);var dir=World(c.Aim!)-pos;dir.Normalize();
            return(pos,dir);
        }
        double at=Math.Clamp(fraction,0,1)*Length;
        var p=Where(at);
        // Walk exactly on the cleared segments. Blend headings across nearby bends,
        // with a longer forward sample to begin turning before reaching a corner.
        var delta=Where(at+.85)-Where(at-.30);
        if(delta.LengthSquared<1e-10)delta=Where(at+.001)-Where(at-.001);
        delta.Normalize();
        var forward=new Vector3D(delta.X,-delta.Y,-.22);forward.Normalize();
        return (new Point3D(p.X,-p.Y,route.Plane+route.Profile.Height*.9),forward);
    }
    void Apply(PerspectiveCamera cam,double fraction,int camera){
        var pose=Pose(fraction,camera);
        cam.Position=pose.position;cam.LookDirection=pose.look;
        cam.UpDirection=Math.Abs(pose.look.Z)>.999?new(0,1,0):new(0,0,1);
    }
    void Build(){
        model.Children.Add(new AmbientLight(Color.FromRgb(149,149,149)));
        model.Children.Add(new DirectionalLight(Color.FromRgb(229,229,229),new(1,.42,-1.8)));
        model.Children.Add(new DirectionalLight(Color.FromRgb(125,125,125),new(-1,-.62,-.2)));
        var meshes=new Dictionary<string,MeshGeometry3D>();
        void Block(Point3D centre,double dx,double dy,double dz,string hue){
            if(!meshes.TryGetValue(hue,out var mesh)){mesh=new();meshes[hue]=mesh;}
            Point3D Corner(int i)=>centre+new Vector3D(((i&1)-.5)*dx,(((i>>1)&1)-.5)*dy,(((i>>2)&1)-.5)*dz);
            void Face(int a,int b,int c,int d){
                int o=mesh.Positions.Count;
                foreach(int i in new[]{a,b,c,d})mesh.Positions.Add(Corner(i));
                foreach(int i in new[]{0,1,2,0,2,3})mesh.TriangleIndices.Add(o+i);
            }
            Face(0,2,3,1);Face(4,5,7,6);Face(0,1,5,4);Face(2,6,7,3);Face(0,4,6,2);Face(1,3,7,5);
        }
        var solids=scene.Pieces.Where(x=>x.Kind=="box").ToArray();
        var floor=solids.OrderByDescending(x=>x.Size![0]*x.Size[1]).FirstOrDefault();
        foreach(var piece in solids){
            var c=World(piece.At);var s=piece.Size!;
            double x=s[0],y=s[1],z=s[2];
            bool low=z<route.Profile.Height*.9;
            string tint=piece==floor?"42575B":low?"CB9159":"438783";
            Block(c,x,y,z,tint);
            if(piece==floor){
                for(int i=1;i<Math.Min(x,80);i++)Block(c+new Vector3D(i-x/2,0,z/2+.001),.018,y,.002,"71918F");
                for(int i=1;i<Math.Min(y,80);i++)Block(c+new Vector3D(0,i-y/2,z/2+.001),x,.018,.002,"71918F");
                continue;
            }
            string hue=low?"FFD09C":"9BE8CA";
            Block(c+new Vector3D(0,0,z/2-.009),x+.012,y+.012,.018,hue);
            Block(c+new Vector3D(0,0,-z/2+.009),x+.012,y+.012,.018,hue);
            if(!low){
                for(int i=1;i<Math.Min(z,14);i++)Block(c+new Vector3D(0,0,i-z/2),x+.008,y+.008,.019,"32706E");
            }
            foreach(int a in new[]{-1,1})foreach(int b in new[]{-1,1})
                Block(c+new Vector3D(a*x/2,b*y/2,0),.018,.018,z,hue);
        }
        foreach(var (hue,mesh) in meshes){
            var paint=new DiffuseMaterial(Art(hue));
            model.Children.Add(new GeometryModel3D(mesh,paint){BackMaterial=paint});
        }
        model.Freeze();
    }
    Border Surface(PerspectiveCamera camera){
        var view=new Viewport3D{Camera=camera,ClipToBounds=true};
        view.Children.Add(new ModelVisual3D{Content=model});
        return new Border{Child=view,Background=new LinearGradientBrush(C("305167").Color,C("B7DCD1").Color,90),ClipToBounds=true};
    }
    internal byte[] ContactSheet(int camera){
        var sheet=new System.Windows.Controls.Primitives.UniformGrid{Columns=2,Rows=2,Background=C("132527"),Width=1600,Height=1000};
        for(int i=0;i<4;i++){
            var cam=new PerspectiveCamera{FieldOfView=78,NearPlaneDistance=.022,FarPlaneDistance=9000};
            int choice=Length>0?-1:i%cameras.Length;
            if(Length>0&&i==3&&camera>=0)choice=camera;
            Apply(cam,i/3d,choice);
            string caption=choice>=0?cameras[choice].Name:$"Walk   /   {Length*i/3:0.00} m     ·     Eye height {route.Profile.Height*.9:0.00} m";
            sheet.Children.Add(Dock(Surface(cam),bottom:T(caption,18,Ink,true).M(10,8,0,8)).M(6,6,6,6));
        }
        sheet.Measure(new Size(1600,1000));sheet.Arrange(new Rect(0,0,1600,1000));sheet.UpdateLayout();
        var image=new RenderTargetBitmap(1600,1000,96,96,PixelFormats.Pbgra32);image.Render(sheet);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
        using var output=new MemoryStream();png.Save(output);return output.ToArray();
    }
    internal FrameworkElement Panel(Action<byte[]> save,Action close,double initial=0){
        var display=Surface(eye);display.Height=365;
        var names=cameras.Select(x=>"Camera    /    "+x.Name).ToList();
        if(Length>0)names.Insert(0,"Walking route");
        var source=Pick(names,names[0]);source.Width=205;
        int Index()=>source.SelectedIndex-(Length>0?1:0);
        var scrub=new Slider{Minimum=0,Maximum=1,Value=initial,VerticalAlignment=VerticalAlignment.Center,IsMoveToPointEnabled=true};
        Action toggle=()=>{};
        var status=T("",13,Soft);var play=B("Play",()=>toggle(),"main");play.MinWidth=70;
        void Draw(){
            int camera=Index();
            Apply(eye,scrub.Value,camera);
            if(camera>=0){
                status.Text="Placed camera   ·   78° preview";return;
            }
            status.Text=$"{scrub.Value*Length:0.0} / {Length:0.0} m    ·    Eye {route.Profile.Height*.9:0.00} m";
        }
        void Stop(){timer.Stop();clock.Reset();play.Content="Play";}
        void Choose(){
            Stop();scrub.IsEnabled=play.IsEnabled=Index()<0;Draw();
        }
        timer.Tick+=(_,_)=>{
            double now=clock.Elapsed.TotalSeconds;
            scrub.Value=Math.Min(1,scrub.Value+(now-last)*1.45/Length);last=now;
            if(scrub.Value>=1)Stop();
        };
        toggle=()=>{
            if(timer.IsEnabled){Stop();return;}
            if(scrub.Value>=1)scrub.Value=0;
            last=0;clock.Restart();timer.Start();play.Content="Pause";
        };
        source.SelectionChanged+=(_,_)=>Choose();
        scrub.ValueChanged+=(_,_)=>Draw();
        scrub.PreviewMouseDown+=(_,_)=>Stop();
        display.Unloaded+=(_,_)=>Stop();
        Choose();
        var heading=Dock(T("3D inspection",17,Ink,true),right:Row(source,B("Save 4 views",()=>{Stop();save(ContactSheet(Index()));},"soft").M(8),B("Back to plan",close).M(5)));
        return Box(Stack(heading,display.M(0,12,0,12),Dock(scrub,left:play.M(0,0,12),right:status.M(12)),
            T("Scale preview    /    1 m floor grid    ·    1.45 m/s walking speed    ·    Check collisions and camera lenses in your editor.",12,Soft).M(0,10)),"102524",16,12,Line);
    }
}
