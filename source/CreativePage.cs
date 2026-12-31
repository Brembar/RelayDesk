using System.IO;
using System.Diagnostics;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using static RelayDesk.View;
using static RelayDesk.CreativeMedia;
namespace RelayDesk;

internal partial class Desk {
    Action? creativeCancel;
    void StopCreative()=>creativeCancel?.Invoke();
    void CreativePage(StackPanel form){
        StopCreative();
        var p=project;var agent=current;
        var d=p.Creative??=new();
        var palette=Pick(CreativeArt.Palettes,d.Palette);
        var seconds=Pick(new[]{3,6,9,12},d.Seconds);
        var width=Pick(new[]{640,960,1280,1920},d.Width);
        var score=Pick(Scores,d.Score);
        var effect=Pick(Effects,d.Effect);
        var tempo=Pick(new[]{60,75,90,105,120,135,150},d.Tempo);
        var mix=Pick(Tracks,d.Mix);
        var seed=Input(Math.Clamp(d.Seed,0,999999).ToString());seed.MaxLength=6;seed.Height=34;seed.Padding=new(9,5,9,5);
        var prompt=Input(d.Prompt??"",68);prompt.MaxLength=1600;
        var port=Input(d.Port.ToString());port.MaxLength=5;port.Width=82;port.Height=34;port.Padding=new(9,5,9,5);
        var status=T("Ready",12,Soft);
        var picture=new Image{Stretch=Stretch.Uniform};
        var wave=new Image{Stretch=Stretch.Fill,Height=35};
        var stamp=Clip("",12,Mint,true);
        var time=Clip("",12,Soft,true);
        var parameters=Stack();var outputs=Stack();var model=Stack();
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1d/Fps)};
        var clock=new Stopwatch();
        SoundPlayer? player=null;MemoryStream? audio=null;
        CancellationTokenSource? cancel=null;
        BitmapSource? webImage=null;
        var webPreview=new Image{Stretch=Stretch.Uniform,MaxHeight=360};
        var webStatus=T("",12,Gold);
        short[] samples=[];
        var stop=B("Stop",StopCreative,"soft");
        Button play=null!;
        play=B("▶   Play",PlayScene,"active");
        var webExport=B("Save still",async()=>await Export("WebUI","png"),"soft");
        webExport.IsEnabled=false;
        bool Active()=>current==agent&&p==project&&form.IsLoaded;
        void Busy(bool active){
            parameters.IsEnabled=outputs.IsEnabled=model.IsEnabled=play.IsEnabled=!active;
            stop.IsEnabled=active;
            play.Content=clock.IsRunning?"Playing…":"▶   Play";
        }
        void Stop(){
            timer.Stop();clock.Reset();
            player?.Stop();player?.Dispose();player=null;audio?.Dispose();audio=null;
            cancel?.Cancel();
            if(cancel==null)Busy(false);
        }
        creativeCancel=Stop;
        form.Unloaded+=(_,_)=>{Stop();if(creativeCancel==Stop)creativeCancel=null;};
        void Show(double t){
            picture.Source=CreativeArt.Frame(d,t/d.Seconds,800);
            time.Text=$"{t:00.0}   /   {d.Seconds:00} s";
        }
        void RefreshCreative(){
            if(cancel!=null)return;
            Stop();
            d.Palette=(string)palette.SelectedItem;d.Width=(int)width.SelectedItem;
            d.Seconds=(int)seconds.SelectedItem;d.Score=(string)score.SelectedItem;
            d.Effect=(string)effect.SelectedItem;d.Tempo=(int)tempo.SelectedItem;
            d.Mix=(string)mix.SelectedItem;
            if(!int.TryParse(seed.Text,out var value)||value<0||value>999999){
                status.Text="Enter a seed from 0 to 999999.";play.IsEnabled=outputs.IsEnabled=false;return;
            }
            d.Seed=value;
            stamp.Text=$"{d.Width} × {d.Width*9/16}    ·    {Fps} fps    ·    {d.Mix}";
            samples=Samples(d,d.Mix);
            var graph=new DrawingVisual();
            using(var g=graph.RenderOpen()){
                g.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,600,40));
                for(int i=0;i<150;i++){
                    int k=i*samples.Length/150, end=(i+1)*samples.Length/150;
                    double v=1;
                    for(;k<end;k++)v=Math.Max(v,Math.Abs(samples[k])/1100d);
                    g.DrawRoundedRectangle(C(i%25==0?Gold:Mint),null,new Rect(4*i,20-v,2,v*2),1,1);
                }
            }
            var bitmap=new RenderTargetBitmap(600,40,96,96,PixelFormats.Pbgra32);bitmap.Render(graph);
            wave.Source=bitmap;
            Show(0);status.Text="Ready   ·   Generated on this PC";
        }
        foreach(var picker in new[]{palette,seconds,width,score,effect,tempo,mix})
            picker.SelectionChanged+=(_,_)=>{RefreshCreative();Later();};
        seed.TextChanged+=(_,_)=>{RefreshCreative();Later();};
        timer.Tick+=(_,_)=>{
            if(!Active()||clock.Elapsed.TotalSeconds>=d.Seconds){Stop();Show(0);return;}
            Show(clock.Elapsed.TotalSeconds);
        };
        void PlayScene(){
            if(!Active()||cancel!=null)return;
            try{
                if(d.Mix!="Silent"&&!App.Testing){audio=new MemoryStream(Wave(samples));player=new SoundPlayer(audio);player.Load();player.Play();}
                clock.Start();timer.Start();Busy(true);
            }catch(Exception ex){Stop();status.Text=ex.Message;}
        }
        void Access(string path){
            if(!Active()||!agent.FilesAllowed)throw new InvalidOperationException("Select an agent with Files permission.");
            if(p.Files.Scope(agent.Id)!=""){
                var store=LabStore(p,agent.Id);
                var resolved=store.Resolve(Path.GetRelativePath(store.Root,path),true);
                if(!string.Equals(path,resolved,StringComparison.OrdinalIgnoreCase))throw new IOException("Select a location in the project.");
            }
            if(path.StartsWith('\\')||path[2..].Contains(':')||new DriveInfo(Path.GetPathRoot(path)!).DriveType!=DriveType.Fixed)
                throw new IOException("Choose a regular file on a local fixed drive.");
            for(var dir=new FileInfo(path).Directory;dir!=null;dir=dir.Parent)
                if(dir.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException("Linked folders are unavailable.");
            if(File.Exists(path))throw new IOException("Choose a new file name. Existing files are preserved.");
        }
        async Task Export(string kind,string ext){
            if(cancel!=null||!Active())return;
            Stop();
            var info=kind=="WebUI"?webStatus:status;
            try{
                if(!agent.FilesAllowed)throw new InvalidOperationException("Select an agent with Files permission.");
                var dialog=new SaveFileDialog{FileName=$"{kind}-{d.Seed}.{ext}",Filter=$"{kind} (*.{ext})|*.{ext}",DefaultExt="."+ext,OverwritePrompt=false};
                if(p.Files.Scope(agent.Id)!="")dialog.InitialDirectory=LabStore(p,agent.Id).Root;
                if(dialog.ShowDialog(this)!=true)return;
                var path=dialog.FileName;Access(path);
                if(!path.EndsWith("."+ext,StringComparison.OrdinalIgnoreCase))throw new IOException("Use a ."+ext+" extension.");
                cancel=new();Busy(true);var ct=cancel.Token;
                var cfg=d with{};
                var bytes=kind switch{
                    "Landscape"=>CreativeArt.Encode(CreativeArt.Frame(cfg,0,cfg.Width)),
                    "WebUI"=>CreativeArt.Encode(webImage!),
                    "Scene"=>await Video(cfg,ct,percent=>info.Text=$"Rendering motion JPEG   ·   {percent}%"),
                    _=>Wave(Samples(cfg,kind))
                };
                ct.ThrowIfCancellationRequested();Access(path);
                using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    stream.Write(bytes);
                }
                info.Text=$"Saved {Path.GetFileName(path)}   ·   {bytes.Length/1024:N0} KB";
            }catch(OperationCanceledException){info.Text="Export cancelled.";}
             catch(Exception ex){info.Text=ex.Message;}
             finally{cancel?.Dispose();cancel=null;Busy(false);}
        }
        Button ExportButton(string label,string kind,string ext,string style="soft"){
            return B(label,async()=>await Export(kind,ext),style);
        }
        var shuffle=B("Shuffle",()=>seed.Text=Random.Shared.Next(1,999999).ToString(),"soft");
        parameters.Children.Add(T("Landscape",16,Ink,true,11));
        parameters.Children.Add(HardwareFields(("Colour",palette),("Width · px",width)));
        parameters.Children.Add(HardwareFields(("Seed",seed),("Variation",shuffle)).M(0,8));
        parameters.Children.Add(T("Sound design",16,Ink,true).M(0,15,0,10));
        parameters.Children.Add(HardwareFields(("Instrument",score),("Tempo · BPM",tempo)));
        parameters.Children.Add(HardwareFields(("Effect",effect),("Length · sec",seconds)).M(0,8));
        parameters.Children.Add(Label("Preview and video soundtrack").M(0,10));
        parameters.Children.Add(mix);
        outputs.Children.Add(T("Export",16,Ink,true).M(0,16,0,11));
        outputs.Children.Add(Buttons(ExportButton("Image · PNG","Landscape","png"),ExportButton("Video · AVI","Scene","avi","main"),
            ExportButton("Music · WAV","Music","wav"),ExportButton("Effect · WAV","Effect","wav")));
        var transport=Dock(wave.M(14,0,14),left:Row(play,stop.M(6)),right:time);
        var preview=Box(Stack(picture,transport.M(12,12,12,10),Dock(stamp).M(14,0,14,12)),"0D1D20",1,8,Line);
        var left=Stack(preview,status.M(4,11,0,0));
        var right=Box(Stack(parameters,outputs),"122527",16,12,Line);
        var grid=new Grid();
        grid.ColumnDefinitions.Add(new());grid.ColumnDefinitions.Add(new(){Width=new GridLength(333)});
        grid.RowDefinitions.Add(new(){Height=GridLength.Auto});grid.RowDefinitions.Add(new(){Height=GridLength.Auto});
        grid.Children.Add(left);grid.Children.Add(right);Grid.SetColumn(right,1);right.Margin=new(16,0,0,0);
        grid.SizeChanged+=(_,e)=>{
            bool narrow=e.NewSize.Width<775;
            Grid.SetColumn(right,narrow?0:1);Grid.SetRow(right,narrow?1:0);
            Grid.SetColumnSpan(left,narrow?2:1);Grid.SetColumnSpan(right,narrow?2:1);
            right.Margin=narrow?new(0,14,0,0):new(16,0,0,0);
        };
        form.Children.Add(Dock(T("Creative studio",23,Ink,true),right:T("PROCEDURAL    /    LOCAL",11,Mint,true)).M(0,0,0,15));
        form.Children.Add(grid);
        var generate=B("Generate still",async()=>{
            if(!Active()||cancel!=null)return;
            Stop();cancel=new();Busy(true);var ct=cancel.Token;
            try{
                if(!int.TryParse(port.Text,out var n))throw new ArgumentException("Enter the WebUI port.");
                webStatus.Text="Waiting for the local WebUI…";
                var result=await CreativeWeb.Generate(d with{Port=n,Prompt=prompt.Text},ct);
                ct.ThrowIfCancellationRequested();if(!Active())return;
                webPreview.Source=webImage=result;webExport.IsEnabled=true;webStatus.Text="Generated still   ·   Save before leaving this page";
            }catch(OperationCanceledException){webStatus.Text=ct.IsCancellationRequested?"Stopped waiting. WebUI may finish locally.":"WebUI timed out.";}
            catch(Exception ex){webStatus.Text="WebUI   ·   "+ex.Message;}
            finally{cancel.Dispose();cancel=null;Busy(false);}
        },"active");
        prompt.TextChanged+=(_,_)=>{d.Prompt=prompt.Text;Later();};
        port.TextChanged+=(_,_)=>{if(int.TryParse(port.Text,out var n)){d.Port=n;Later();}};
        model.Children.Add(T("Stable Diffusion WebUI   ·   optional",16,Ink,true,6));
        model.Children.Add(T("Describe an original still. Generate sends this prompt and seed to AUTOMATIC1111 on 127.0.0.1. Start WebUI with --api first.",13,Soft,false,10));
        model.Children.Add(prompt);
        model.Children.Add(Buttons(T("Port",12,Soft),port,generate,webExport).M(0,10));
        model.Children.Add(webStatus);model.Children.Add(webPreview);
        form.Children.Add(Box(model,"102224",15,12,Line).M(0,17));
        RefreshCreative();
    }
}
