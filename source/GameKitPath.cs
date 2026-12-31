using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using static RelayDesk.View;

namespace RelayDesk;
public sealed record WalkProfile(double StartX,double StartY,double GoalX,double GoalY,double Radius,double Height);
internal sealed record GameRoute(string Detail,Point[] Path,double Plane,WalkProfile Profile){
    internal bool Reachable=>Path.Length>0;
    internal string Summary=>$"{Detail}   /   ({Profile.StartX:0.##}, {Profile.StartY:0.##}) to ({Profile.GoalX:0.##}, {Profile.GoalY:0.##})   /   Radius {Profile.Radius:0.##} m   ·   Height {Profile.Height:0.##} m";
    internal static GameRoute Trace(GameScene scene,WalkProfile? user=null){
        var boxes=scene.Pieces.Where(p=>p.Kind=="box").ToArray();
        var floor=boxes.OrderByDescending(b=>b.Size![0]*b.Size[1]).FirstOrDefault();
        if(floor==null)return new("A floor box is required.",[],0,user??new(0,0,1,0,.35,1.8));
        var size=floor.Size!;
        double z=floor.At[2]+size[2]/2,edgeX=size[0]/2,edgeY=size[1]/2;
        var p=user??new(floor.At[0]-edgeX*.75,floor.At[1],floor.At[0]+edgeX*.75,floor.At[1],.35,1.8);
        GameRoute Failure(string msg)=>new(msg,[],z,p);
        if(!new[]{p.StartX,p.StartY,p.GoalX,p.GoalY,p.Radius,p.Height}.All(double.IsFinite)||
            p.Radius is <.05 or >5||p.Height is <.1 or >10)return Failure("Check player dimensions.");
        if(edgeX<=p.Radius||edgeY<=p.Radius)return Failure("Floor too small for this radius.");
        var room=new Rect(floor.At[0]-edgeX+p.Radius,floor.At[1]-edgeY+p.Radius,size[0]-2*p.Radius,size[1]-2*p.Radius);
        var start=new Point(p.StartX,p.StartY);var goal=new Point(p.GoalX,p.GoalY);
        if(!room.Contains(start)||!room.Contains(goal))return Failure("Player extends beyond the floor at start or goal.");
        if(start==goal)return Failure("Choose distinct start and goal coordinates.");
        var obstacles=new List<Rect>();
        // Orthogonal visibility grid on inflated box faces. Test the full swept segment,
        // never just its endpoints, so thin walls cannot be skipped.
        var xs=new SortedSet<double>{room.Left,room.Right,start.X,goal.X};
        var ys=new SortedSet<double>{room.Top,room.Bottom,start.Y,goal.Y};
        foreach(var b in boxes){
            var s=b.Size!;
            if(b==floor||b.At[2]+s[2]/2<=z+1e-6||b.At[2]-s[2]/2>=z+p.Height)continue;
            var r=new Rect(b.At[0]-s[0]/2-p.Radius,b.At[1]-s[1]/2-p.Radius,s[0]+2*p.Radius,s[1]+2*p.Radius);
            if(!room.IntersectsWith(r))continue;
            if(r.Contains(start))return Failure("Start obstructed by "+b.Name+".");
            if(r.Contains(goal))return Failure("Goal obstructed by "+b.Name+".");
            obstacles.Add(r);
            if(r.Left-.001>room.Left)xs.Add(r.Left-.001);
            if(r.Right+.001<room.Right)xs.Add(r.Right+.001);
            if(r.Top-.001>room.Top)ys.Add(r.Top-.001);
            if(r.Bottom+.001<room.Bottom)ys.Add(r.Bottom+.001);
        }
        var x=xs.ToArray();var y=ys.ToArray();
        int Index(Point point)=>Array.IndexOf(x,point.X)+Array.IndexOf(y,point.Y)*x.Length;
        Point At(int index)=>new(x[index%x.Length],y[index/x.Length]);
        int src=Index(start),dest=Index(goal);
        var previous=Enumerable.Repeat(-1,x.Length*y.Length).ToArray();
        var distance=Enumerable.Repeat(double.PositiveInfinity,previous.Length).ToArray();
        var q=new PriorityQueue<int,double>();q.Enqueue(src,0);distance[src]=0;
        while(q.TryDequeue(out int i,out double cost)){
            if(i==dest)break;
            if(cost>distance[i])continue;
            foreach(int next in new[]{i+1,i-1,i+x.Length,i-x.Length}){
                if(next<0||next>=distance.Length)continue;
                var a=At(i);var b=At(next);
                if(a.X!=b.X&&a.Y!=b.Y)continue;
                double trial=cost+(b-a).Length;
                if(trial>=distance[next])continue;
                var sweep=new Rect(a,b);
                if(obstacles.Any(r=>r.IntersectsWith(sweep)))continue;
                previous[next]=i;distance[next]=trial;q.Enqueue(next,trial);
            }
        }
        if(previous[dest]<0)return Failure("No clear route. Check doorway widths, walls and overhead clearance.");
        var points=new List<Point>();
        for(int i=dest;i!=-1;i=previous[i])points.Add(At(i));
        points.Reverse();
        return new($"Clear route   ·   {distance[dest]:0.##} m across {floor.Name}",points.ToArray(),z,p);
    }
}
internal partial class Desk{
    void ConfigureRoute(GameKitData data,GameScene scene,GameRoute route){
        var p=route.Profile;
        var grid=new UniformGrid{Columns=2};
        var controls=new List<TextBox>();
        foreach(var field in new[]{("Start X",p.StartX),("Start Y",p.StartY),("Goal X",p.GoalX),("Goal Y",p.GoalY),("Radius",p.Radius),("Height",p.Height)}){
            var input=Input(field.Item2.ToString("0.####",CultureInfo.InvariantCulture));
            input.MaxLength=18;controls.Add(input);
            grid.Children.Add(Stack(Label(field.Item1+"   /   m"),input).M(0,0,8,10));
        }
        var note=T(route.Detail,13,Gold);
        var visual=Stack();
        WalkProfile? Preview(){
            var v=controls.Select(c=>double.TryParse(c.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out var d)?d:double.NaN).ToArray();
            if(v.Any(n=>!double.IsFinite(n)||Math.Abs(n)>2200)||v[4] is <.05 or >5||v[5] is <.1 or >10){note.Text="Check values. Radius 0.05–5 m and height 0.1–10 m.";return null;}
            var next=GameRoute.Trace(scene,new(v[0],v[1],v[2],v[3],v[4],v[5]));
            visual.Children.Clear();visual.Children.Add(new GameCanvas(scene,next){Height=142});
            note.Text=next.Detail;return next.Profile;
        }
        Preview();
        Dialog("Check a walking route",Stack(T("Use metres and decimal points. The largest box footprint supplies one flat floor. Clearance uses a square player footprint and solid boxes. No jumping or steps.",13,Soft,false,11),
            grid,B("Test route",()=>Preview(),"active"),visual.M(0,8),note.M(0,9)),()=>{
            var next=Preview();if(next==null)return false;
            data.Walk=next;Save();OpenHub("Game tools");return true;
        });
    }
}
