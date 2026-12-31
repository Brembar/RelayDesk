using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static System.Math;
using static RelayDesk.View;
namespace RelayDesk;

public sealed record CreativeData {
    public int Seed {get;set;}=1637;
    public string Palette {get;set;}="Afterglow";
    public int Seconds {get;set;}=6;
    public int Width {get;set;}=1280;
    public string Score {get;set;}="Glass keys";
    public string Effect {get;set;}="Shimmer";
    public string Mix {get;set;}="Music + effect";
    public int Tempo {get;set;}=90;
    public string Prompt {get;set;}="";
    public int Port {get;set;}=7860;
}
internal static class CreativeArt {
    public static readonly string[] Palettes=["Afterglow","Northern lights","Blue hour","Wildflower"];
    static readonly string[][] tones=[
        ["211B48","9B517B","FF926B","FFDF97","FFF6CB","BF6380","804978","513663","28224C","151733","0B142B","FFA98B","44295F"],
        ["091743","057281","4AD6BC","BAFCC4","F6FFE3","4DA69B","296D7D","2C526F","203565","111F41","0B1631","80ECC0","132C50"],
        ["0D1943","32398D","638BD0","FFD4BF","F9F8FE","7984B4","556198","383D81","2B2E58","191F47","0A1131","D4B8D3","1D2554"],
        ["311B4D","934292","FC84A4","FFBEAF","FFF5D7","CA6396","973F78","673462","462855","221543","180E31","F993AB","5B2765"]
    ];
    public static BitmapSource Frame(CreativeData d,double time,int width){
        var colors=tones[Max(0,Array.IndexOf(Palettes,d.Palette))];
        var palette=colors.Select(id=>new SolidColorBrush((Color)ColorConverter.ConvertFromString("#"+id))).ToArray();
        double phase=Tau*time;
        var visual=new DrawingVisual();
        using(var g=visual.RenderOpen()){
            g.PushTransform(new ScaleTransform(width/1280d,width/1280d));
            var sky=new LinearGradientBrush{StartPoint=new(.5,0),EndPoint=new(.5,1)};
            foreach(var (index,offset) in new[]{(0,0d),(1,.49),(2,.8),(3,1d)})
                sky.GradientStops.Add(new(palette[index].Color,offset));
            g.DrawRectangle(sky,null,new Rect(0,0,1280,490));
            var rng=new Random(d.Seed);
            double sx=755+rng.Next(-100,90),sy=304+12*Cos(phase);
            var glow=new RadialGradientBrush(Color.FromArgb(134,255,239,188),Colors.Transparent);
            g.DrawEllipse(glow,null,new(sx,sy),370,370);
            for(int i=0;i<115;i++){
                var p=new Point(rng.Next(1280),rng.Next(230));double r=.4+rng.NextDouble()*1.15;
                g.PushOpacity(.55+.38*Sin(i*31+phase));
                g.DrawEllipse(palette[4],null,p,r,r);g.Pop();
            }
            g.DrawEllipse(palette[4],null,new(sx,sy),96,96);
            for(int i=0;i<55;i++){
                double y=rng.Next(153,380), x=rng.Next(1280)+48*Sin(phase+i/7d);
                g.PushOpacity(.09+i%4*.025);
                g.DrawEllipse(palette[3],null,new(x,y),rng.Next(50,275),rng.Next(1,6));g.Pop();
            }
            void Shape(Brush b,List<Point> path){
                var geometry=new StreamGeometry();
                using(var p=geometry.Open()){
                    p.BeginFigure(path[0],true,true);p.PolyLineTo(path,true,false);
                }
                g.DrawGeometry(b,null,geometry);
            }
            double Ridge(int layer,double x){
                double px=x+(12+layer*4)*Sin(phase+layer*.4), v=d.Seed+layer*13;
                return 379+layer*30-140*Pow(Abs(px-sx)/660d,1.1)
                    +39*Sin(px/93+v)+16*Cos(px/42+v)+9*Sin(px/17+v)+4*Cos(px/5+v)+2*Sin(px/2.7+v);
            }
            for(int i=0;i<3;i++){
                List<Point> pts=[new(0,500)];
                for(int x=0;x<=1280;x+=2)pts.Add(new(x,Ridge(i,x)));
                pts.Add(new(1280,500)); Shape(palette[5+i],pts);
            }
            var lake=new LinearGradientBrush(palette[11].Color,palette[12].Color,90);
            g.DrawRectangle(lake,null,new Rect(0,473,1280,247));
            for(int i=0;i<550;i++){
                double y=rng.Next(474,720),x=rng.Next(1280)+Sin(phase+i)*12;
                g.PushOpacity(.22);
                g.DrawEllipse(palette[6+i%3],null,new(x,y),rng.Next(5,65),rng.Next(1,3));g.Pop();
            }
            for(int i=0;i<132;i++){
                double y=rng.Next(474,720),x=sx+(rng.NextDouble()-.5)*(112+.55*(y-474))+14*Sin(phase+i);
                g.PushOpacity(.42+.34*Sin(i*16+phase*2));
                g.DrawEllipse(palette[4],null,new(x,y),rng.Next(7,56),rng.Next(1,4));g.Pop();
            }
            void Pine(double x,double y,double h,int color){
                List<Point> pts=[new(x,y-h)];
                for(int j=1;j<=7;j++){
                    pts.Add(new(x-j*h*.025,y-h+j*h*.13));
                    pts.Add(new(x-j*h*.012,y-h+j*h*.118));
                }
                pts.Add(new(x+1,y+3));
                for(int j=7;j>=1;j--){
                    pts.Add(new(x+j*h*.012,y-h+j*h*.118));
                    pts.Add(new(x+j*h*.025,y-h+j*h*.13));
                }
                Shape(palette[color],pts);
            }
            for(int i=0;i<3;i++)for(int side=0;side<2;side++){
                double end=(side==0?575:405)-i*87+rng.Next(55), y=508+i*67;
                double X(double x)=>side==0?x:1280-x;
                double Hill(double x)=>y-(end-x)*(.19+i*.1)+7*Sin((x-end)/37)+4*Sin((x-end)/17);
                List<Point> pts=[new(X(0),y+8)];
                for(int n=0;n<120;n++){
                    double x=end*n/120;pts.Add(new(X(x),Hill(x)));
                    Pine(X(x),Hill(x)+4,(rng.NextDouble()+.3)*(18+i*26)*(end-x)/end+6,8+i);
                }
                pts.Add(new(X(end),y)); Shape(palette[8+i],pts);
            }
            for(int i=0;i<2;i++){
                var x=i==0?0:1280;
                Shape(palette[10],[new(x,730),new(x,569),new(i==0?501:887,730)]);
                for(int j=0;j<28;j++){
                    int w=rng.Next(375);
                    Pine(i==0?w:1280-w,579+w*(i==0?.33:.415),(390-w)*(.2+rng.NextDouble()*.61)+25,10);
                }
            }
            for(int i=0;i<6;i++){
                double x=sx-325+34*i+45*Sin(phase),y=242+13*Sin(i*2)+7*Cos(phase);
                double flap=4*Sin(phase*3+i);
                Shape(palette[9],[new(x-10,y-4+flap),new(x,y),new(x+10,y-5+flap),new(x,y+3)]);
            }
            g.Pop();
        }
        var bmp=new RenderTargetBitmap(width,width*9/16,96,96,PixelFormats.Pbgra32);
        bmp.Render(visual);bmp.Freeze();return bmp;
    }
    public static byte[] Encode(BitmapSource image,bool jpg=false){
        BitmapEncoder encoder=jpg?new JpegBitmapEncoder{QualityLevel=89}:new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var data=new MemoryStream();encoder.Save(data);return data.ToArray();
    }
}
