using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace RelayDesk;
internal partial class Desk {
    Task CheckOverlay(Action<bool,string> check){
        if(!App.Testing)throw new InvalidOperationException();
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen())dc.DrawRectangle(Brushes.White,null,new Rect(0,0,100,80));
        var picture=new RenderTargetBitmap(100,80,96,96,PixelFormats.Pbgra32);picture.Render(visual);
        var crop=CropSnapshot(picture,new Rect(10,10,62,42),true);
        var cut=(BitmapSource)View.Bitmap(crop);
        var bgra=new FormatConvertedBitmap(cut,PixelFormats.Bgra32,null,0);
        var px=new byte[62*42*4];bgra.CopyPixels(px,62*4,0);
        check(cut.PixelWidth==62&&cut.PixelHeight==42&&px[0]==0&&px[4*(21*62+31)]==255,"Circle selection excludes corner pixels");
        var box=(BitmapSource)View.Bitmap(CropSnapshot(picture,new Rect(-30,30,50,110),false));
        check(box.PixelWidth==20&&box.PixelHeight==50,"Rectangular selection constrained to window bounds");
        var test=new Job{Image=crop};
        var actor=new Agent{DesktopAllowed=true};
        overlayOrigins.Add(crop,new(actor.Id,new AppWindow(1,"Fixture","Fixture")));
        var enabled=state.DesktopEnabled;
        try{
            state.DesktopEnabled=true;
            bool normal=OverlayAllowed(test,actor);
            test.Team=true;
            check(normal&&!OverlayAllowed(test,actor)&&!OverlayAllowed(new Job{Image=crop},new Agent()),"Window region stays with the selected agent");
            test.Team=false;state.DesktopEnabled=false;
            check(!OverlayAllowed(test,actor),"Disabling desktop access blocks crop delivery");
        }finally{state.DesktopEnabled=enabled;}
        check(OverlayInstruction("Translate","hello","Welsh").Contains("Welsh")&&OverlayInstruction("Rewrite","example","").EndsWith("example"),"Clipboard transformation drafts on synthetic text");
        var steps=new List<DesktopStep>{new("press","Enter",0,0),new("press","Tab",0,0)};
        MoveStep(steps,1,0);
        check(steps[0].Key=="Tab"&&steps[1].Key=="Enter","Teach sequence editing");
        using var memory=new MemoryStream();
        using(var zip=new ZipArchive(memory,ZipArchiveMode.Create,true)){
            zip.CreateEntry("xl/workbook.xml");
            using var xml=new StreamWriter(zip.CreateEntry("xl/worksheets/sheet1.xml").Open());
            xml.Write("""<worksheet><sheetData><row><c r="A1"><v>42</v></c><c r="B1" t="e"><f>1/0</f><v>#DIV/0!</v></c></row></sheetData></worksheet>""");
        }
        memory.Position=0;var summary=AssetInspection.Workbook(memory);
        check(summary.Contains("2 cells")&&summary.Contains("1 formulas")&&summary.Contains("B1")&&!summary.Contains("#DIV/0!"),"Excel inspection counts formulas and locates errors without copying cell values");
        using var unreal=new MemoryStream("""{"EngineAssociation":"5.9","Modules":[{"Name":"Sample","Type":"Runtime"}]}"""u8.ToArray());
        check(AssetInspection.Unreal(unreal).Contains("Sample   /   Runtime"),"Unreal module inspection");
        using var projectData=new MemoryStream("<Project><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup></Project>"u8.ToArray());
        check(AssetInspection.Dotnet(projectData).Contains("net11.0"),"Static C# project inspection");
        var psd=new byte[26];"8BPS"u8.CopyTo(psd);psd[5]=1;psd[17]=128;psd[21]=192;psd[25]=3;
        check(AssetInspection.Photoshop(psd).Contains("192 × 128")&&AssetInspection.Blender(Encoding.ASCII.GetBytes("BLENDER-v405")).Contains("4.5"),"Photoshop and Blender metadata inspection");
        return Task.CompletedTask;
    }
}
