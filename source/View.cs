using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.IO;
using static System.Math;
namespace RelayDesk;
internal static partial class View {
    [ThreadStatic] static Dictionary<string,SolidColorBrush>? store;
    public static SolidColorBrush C(string s){
        var cache=store??=new();
        if(!cache.TryGetValue(s,out var b)||b.IsFrozen)cache[s]=b=new(Paint(s));
        return b;
    }
    public const string Ink="EDF6F4", Mint="89F0C6", Soft="A0B7B6", Line="293F40", Dim="799495", Gold="F3C486", Blue="A3C2FA";
    public static TextBlock T(string s,double n=14,string color=Ink,bool bold=false,double bottom=0)=>new(){
        Text=s,FontSize=n,Foreground=C(color),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
        Margin=new(0,0,0,bottom),TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center
    };
    public static TextBlock Label(string s)=>T(s,12,Soft,true,7);
    public static TextBlock Clip(string s,double size=13,string color=Ink,bool bold=false){
        var t=T(s,size,color,bold);t.TextWrapping=TextWrapping.NoWrap;t.TextTrimming=TextTrimming.CharacterEllipsis;return t;
    }
    public static TextBlock Glyph(string code,double size=16,string color=Soft)=>new(){
        Text=code,Foreground=C(color),FontSize=size,FontFamily=new("Segoe Fluent Icons, Segoe MDL2 Assets"),VerticalAlignment=VerticalAlignment.Center
    };
    public static StackPanel Stack(params UIElement[] items){
        StackPanel p=new();foreach(var i in items)p.Children.Add(i);return p;
    }
    public static StackPanel Row(params UIElement[] items){var p=Stack(items);p.Orientation=Orientation.Horizontal;return p;}
    public static Border Box(UIElement? el,string bg="132527",double pad=14,double radius=12,string? line=null)=>new(){
        Child=el,Background=C(bg),Padding=new(pad),CornerRadius=new(radius),BorderBrush=line==null?null:C(line),BorderThickness=new(line==null?0:1)
    };
    public static TItem M<TItem>(this TItem e,double left=0,double top=0,double right=0,double bottom=0) where TItem:FrameworkElement{
        e.Margin=new(left,top,right,bottom);return e;
    }
    public static ScrollViewer Scroll(UIElement e)=>new(){Content=e,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    public static DockPanel Dock(UIElement centre,UIElement? left=null,UIElement? right=null,UIElement? top=null,UIElement? bottom=null){
        var d=new DockPanel();
        void add(UIElement? e,System.Windows.Controls.Dock edge){if(e==null)return;DockPanel.SetDock(e,edge);d.Children.Add(e);}
        add(top,System.Windows.Controls.Dock.Top);add(bottom,System.Windows.Controls.Dock.Bottom);add(right,System.Windows.Controls.Dock.Right);add(left,System.Windows.Controls.Dock.Left);d.Children.Add(centre);return d;
    }
    public static Button B(object content,Action act,string style="",string? tip=null){
        Button b=new(){Content=content,ToolTip=tip,VerticalAlignment=VerticalAlignment.Center};
        if(style=="main"){b.Background=C(Mint);b.Foreground=C("0B2622");}
        if(style=="soft"){b.Background=C("1C3334");b.BorderBrush=C("30494A");}
        if(style=="active"){b.Background=C("20433D");b.Foreground=C(Mint);}
        if(style=="warn"){b.Foreground=C("FFB7A8");b.Background=C("432B2B");}
        b.Click+=(_,e)=>{e.Handled=true;act();};return b;
    }
    public static Button Icon(string code,string label,Action act,string color=Soft)=>B(Glyph(code,16,color),act,"",label);
    public static TextBox Input(string value,int height=0){
        TextBox t=new(){Text=value,FontSize=14};
        if(height>0){t.AcceptsReturn=true;t.TextWrapping=TextWrapping.Wrap;t.Height=height;t.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;}
        return t;
    }
    public static ComboBox Pick<TItem>(IEnumerable<TItem> items,TItem current){
        var box=new ComboBox{ItemsSource=items.ToList(),SelectedItem=current,FontSize=13};
        if(box.SelectedIndex<0&&box.Items.Count>0)box.SelectedIndex=0;return box;
    }
    public static Border Badge(string name,int i=0){
        var color=new[]{Mint,Blue,"D4ACFD",Gold}[Abs(i)%4];
        var bg=new[]{"20493F","233B53","3B3154","4B3927"}[Abs(i)%4];
        var t=T(name.Trim().Take(1).FirstOrDefault().ToString().ToUpperInvariant(),14,color,true);
        t.HorizontalAlignment=HorizontalAlignment.Center;
        var box=Box(t,bg,0,10);box.Width=box.Height=32;box.VerticalAlignment=VerticalAlignment.Center;return box;
    }
    public static BitmapImage Bitmap(byte[] bytes){
        using MemoryStream s=new(bytes);var b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.StreamSource=s;b.EndInit();b.Freeze();return b;
    }
    public static DrawingImage Logo(){
        DrawingGroup g=new();
        using(var dc=g.Open()){
            dc.DrawRoundedRectangle(Art("272B3E"),null,new(0,0,36,36),10,10);
            dc.DrawGeometry(Art("D1D7FF"),null,Geometry.Parse("M6,19 L15,6 L22,6 L13,19 Z M10,29 L25,7 L31,7 L16,29 Z M19,29 L26,19 L32,19 L25,29 Z"));
        }
        g.Freeze();return new(g);
    }
}
// A lightweight animated point cloud. Only redraw while a request or dictation is active.
internal sealed class Signal:FrameworkElement {
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(55)};
    double phase;
    public Signal(){
        Height=144;IsHitTestVisible=false;
        timer.Tick+=(_,_)=>{phase+=0.055;InvalidateVisual();};
        Unloaded+=(_,_)=>timer.Stop();
    }
    public void Animate(bool on){if(on)timer.Start();else timer.Stop();}
    protected override void OnRender(DrawingContext dc){
        double cx=ActualWidth/2,cy=ActualHeight/2;
        dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(48,150,150,150),Colors.Transparent),null,new(cx,cy),150,cy*1.45);
        for(int k=0;k<38;k++){
            double a=k*PI/19;
            for(int j=0;j<102;j++){
                double u=2*PI*(j+k*.11)/102, v=a+2*u+phase;
                double r=42+14*Cos(v)+5*Sin(u*3-phase);
                double x=r*Cos(u),y=r*Sin(u),z=17*Sin(v)+12*Cos(3*u+phase);
                double front=(Sin(v)+1)*.5;
                var c=View.C(front>.92?"D3FFF1":front>.69?"8EEDCA":front>.35?"48BFA2":front>.12?"298576":"225854");
                var size=.48+.45*front;
                dc.DrawEllipse(c,null,new(cx+x*.88-y*.45,cy+x*.45+y*.74+z*.54),size,size);
            }
        }
    }
}
