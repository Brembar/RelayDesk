using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using static RelayDesk.View;
namespace RelayDesk;

internal static class Horizon {
    public static FrameworkElement Scene(int index,bool motion){
        var group=new DrawingGroup();
        using(var d=group.Open()){
            var sky=new LinearGradientBrush(new GradientStopCollection{
                new(Art("113339").Color,0),new(Art("22595D").Color,.39),new(Art("60AD92").Color,.67),new(Art("F6C586").Color,.82),new(Art("4F7370").Color,1)},90);
            d.PushClip(new RectangleGeometry(new(0,0,500,216),14,14));
            d.DrawRectangle(sky,null,new(0,0,500,216));
            void Shape(string fill,string path)=>d.DrawGeometry(Art(fill),null,Geometry.Parse(path));
            void Dot(string fill,double x,double y,double r)=>d.DrawEllipse(Art(fill),null,new(x,y),r,r);
            var random=new Random(91);
            for(int i=0;i<62;i++)Dot("92EFFFFB",random.Next(66,495),random.Next(2,101),i%9==0?1.3:.58);
            d.DrawEllipse(new RadialGradientBrush(Art("88FDD980").Color,Colors.Transparent),null,new(362,96),104,104);
            d.DrawEllipse(new LinearGradientBrush(Art("FFF1C3").Color,Art("F1B880").Color,90),null,new(362,96),49,49);
            var ring=new Pen(Art("7AC4F6DD"),1);
            d.PushTransform(new RotateTransform(-21,356,94));
            d.DrawEllipse(null,ring,new(356,94),128,32);Dot("E7F9E8",454,73,3.6);
            d.Pop();
            Shape("488882","M0,123 L105,65 198,108 255,78 329,122 383,104 406,117 473,66 500,89 V216 H0Z");
            Shape("306263","M0,128 L157,108 209,74 267,115 302,107 376,144 453,99 500,113 V216 H0Z");
            Shape("84AFA1","M170,99 L209,74 242,98 217,88 220,96 207,88 195,95 196,89Z");
            Shape("234B50","M0,121 L134,95 264,146 311,134 409,163 500,121 V216 H0Z");
            Shape("47847F","M0,153 H500 V216 H0Z");
            for(int i=0;i<25;i++)d.DrawRoundedRectangle(Art("78EFD6A1"),null,new(320+random.Next(-35,56),random.Next(153,202),random.Next(12,58),1.4),.7,.7);
            Shape("102E35","M0,142 L62,122 116,141 207,158 281,173 328,199 470,174 500,156 V216 H0Z");
            for(int i=0;i<34;i++){
                double x=random.Next(55,240),y=143+(x-120)*.23,h=random.Next(12,51);
                if(i%3==0){x=random.Next(416,500);y=188-(x-416)*.24;}
                for(int k=0;k<3;k++){
                    double w=h*(.13+k*.03),tip=y-h+h*.2*k;
                    var g=new StreamGeometry();
                    using(var ctx=g.Open()){ctx.BeginFigure(new(x,tip),true,true);ctx.LineTo(new(x-w,tip+h*.65),true,false);ctx.LineTo(new(x+w,tip+h*.65),true,false);}
                    d.DrawGeometry(Art("102E35"),null,g);
                }
            }
            d.DrawRectangle(new LinearGradientBrush(new GradientStopCollection{new(Art("1A1C23").Color,0),new(Art("AD1A1C23").Color,.14),new(Colors.Transparent,.55)},0),null,new(0,0,500,216));
            d.Pop();
        }
        group.Freeze();
        var robot=new Image{Source=OfficeArt.Seat(index,"Working"),Width=232,Height=111,Margin=new(124,97,0,0),VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Left};
        var light=Box(null,"C8DFFFFA",0,4);light.Width=light.Height=6;light.VerticalAlignment=VerticalAlignment.Top;light.HorizontalAlignment=HorizontalAlignment.Left;light.Margin=new(298,31,0,0);
        if(motion&&!App.Testing){
            light.Loaded+=(_,_)=>light.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.1,1,TimeSpan.FromSeconds(1.7)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever});
            light.Unloaded+=(_,_)=>light.BeginAnimation(UIElement.OpacityProperty,null);
        }
        return new Viewbox{Width=412,Stretch=Stretch.Uniform,Child=new Grid{Width=500,Height=216,Children={new Image{Source=new DrawingImage(group)},robot,light}}};
    }
}
