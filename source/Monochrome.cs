using System.Windows;
using System.Windows.Media;
namespace RelayDesk;

internal static partial class View {
    static bool light;
    static Color Grey(byte alpha,int value){
        byte v=(byte)Math.Clamp(value,0,255);
        return Color.FromArgb(alpha,v,v,v);
    }
    static int Luminance(Color c)=>(c.R*30+c.G*59+c.B*11)/100;
    public static SolidColorBrush Art(string id){
        var c=(Color)ColorConverter.ConvertFromString("#"+id);
        var brush=new SolidColorBrush(Grey(c.A,Luminance(c)));
        brush.Freeze();return brush;
    }
    static Color Paint(string id){
        var c=(Color)ColorConverter.ConvertFromString("#"+id);
        string key=id[^6..].ToUpperInvariant();
        int l=Luminance(c);
        (int dark,int day) pair=key switch{
            Ink=>(245,20),Mint=>(249,21),Soft=>(185,78),Dim=>(154,97),Line=>(54,214),
            Gold=>(228,45),Blue=>(211,61),"103329" or "0B2622"=>(12,255),
            "09191B" or "0C191B"=>(9,233),
            "0A1719" or "0B191A"=>(16,255),
            "102223"=>(21,246),"0C1A1D"=>(22,252),"112123"=>(25,252),
            "143337"=>(26,244),"132829" or "132527" or "102526"=>(31,246),
            "1C3334"=>(37,241),"30494A" or "36514F" or "34514A"=>(56,215),
            "20433D" or "432B2B"=>(54,223),"3B6F5F" or "37635C"=>(90,172),
            _ when l<18=>(l,255-l/3),
            _ when l<46=>(l-6,Math.Min(255,273-l*3/4)),
            _ when l<88=>(l-5,280-l),
            _ when l<131=>(l+10,238-l),
            _=>(Math.Max(l,159),Math.Max(20,235-l))
        };
        return Grey(c.A,light?pair.day:pair.dark);
    }
    public static void SetScheme(string theme){
        light=theme=="Light";
        if(store!=null)foreach(var item in store)if(!item.Value.IsFrozen)item.Value.Color=Paint(item.Key);
        var r=Application.Current.Resources;
        foreach(var pair in new (object Key,string Colour)[]{
            ("Ink",Ink),("Muted",Soft),("Mint",Mint),("Line",Line),("Panel","1C3334"),("Input","0A1719"),
            ("Focus",Dim),("Hover","20433D"),("Canvas","09191B"),(SystemColors.WindowBrushKey,"132527"),
            (SystemColors.WindowTextBrushKey,Ink),(SystemColors.HighlightBrushKey,"20433D"),(SystemColors.HighlightTextBrushKey,Ink)
        }){
            var b=new SolidColorBrush(Paint(pair.Colour));b.Freeze();r[pair.Key]=b;
        }
    }
}
