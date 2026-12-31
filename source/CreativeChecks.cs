using System.IO;
using System.Text;
using System.Net.Http;
using System.Net.Http.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace RelayDesk;

internal partial class Desk{
    sealed class CreativeFixture(byte[] png):HttpMessageHandler {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage msg,CancellationToken ct){
            if(msg.RequestUri?.AbsoluteUri!="http://127.0.0.1:7860/sdapi/v1/txt2img"||
              !(await msg.Content!.ReadAsStringAsync(ct)).Contains("Lunar peaks"))throw new InvalidDataException("WebUI request");
            return new(System.Net.HttpStatusCode.OK){Content=JsonContent.Create(new{images=new[]{Convert.ToBase64String(png)}})};
        }
    }
    async Task CheckCreative(Action<bool,string> check,Func<string,int,int,Task> render){
        var d=new CreativeData{Width=640,Seconds=1,Prompt="Lunar peaks"};
        var png=CreativeArt.Encode(CreativeArt.Frame(d,0,640));
        check(png.Length>6000&&png[0]==137&&!CreativeArt.Encode(CreativeArt.Frame(d,.25,640)).SequenceEqual(png),"Creative landscape PNG and moving scene");
        var music=CreativeMedia.Samples(d,"Music");var fx=CreativeMedia.Samples(d,"Effect");
        var wav=CreativeMedia.Wave(music);
        check(Encoding.ASCII.GetString(wav,8,4)=="WAVE"&&wav.Length==48044&&music.Any(x=>x!=0)&&fx.Any(x=>x!=0)&&!fx.SequenceEqual(music)
            &&CreativeMedia.Samples(d,"Music").SequenceEqual(music)&&CreativeMedia.Samples(d,"Silent").All(x=>x==0),"Original seeded music, sound effects, silence and PCM export");
        var avi=await CreativeMedia.Video(d,CancellationToken.None,_=>{});
        int idx=avi.Length-8-32*CreativeMedia.Fps;
        bool indexed=Encoding.ASCII.GetString(avi,idx,4)=="idx1";
        var movi=avi.AsSpan().IndexOf("movi"u8);
        for(int n=0;n<CreativeMedia.Fps;n++){
            var pos=movi+BitConverter.ToInt32(avi,idx+16+n*32);
            indexed&=Encoding.ASCII.GetString(avi,pos,4)=="00dc"&&avi[pos+8]==255&&avi[pos+9]==216
              &&BitConverter.ToInt32(avi,idx+36+n*32)==2*CreativeMedia.Rate/CreativeMedia.Fps;
        }
        check(indexed&&BitConverter.ToInt32(avi,4)==avi.Length-8,"Interleaved AVI with indexed motion JPEG and PCM frames");
        var still=await CreativeWeb.Generate(d,CancellationToken.None,new CreativeFixture(png));
        check(still.PixelWidth==640&&still.PixelHeight==360,"Loopback WebUI request and PNG response using offline fixture");
        using var stop=new CancellationTokenSource();stop.Cancel();
        var cancelled=false;
        try{await CreativeMedia.Video(d,stop.Token,_=>{});}catch(OperationCanceledException){cancelled=true;}
        check(cancelled,"Stopped render produces no output");
        OpenHub("Create");await render("CreativeStudio",1500,1000);
        static Button? Playback(DependencyObject root){
            if(root is Button b&&b.Content is string s&&s=="▶   Play")return b;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
                if(Playback(VisualTreeHelper.GetChild(root,i)) is Button play)return play;
            return null;
        }
        var preview=Playback(settings)??throw new InvalidOperationException("Creative preview missing");
        preview.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check(!preview.IsEnabled,"Scene playback started with editing disabled");
        StopCreative();
        check(preview.IsEnabled,"Emergency stop restored editing");
        CloseSettings();
    }
}
