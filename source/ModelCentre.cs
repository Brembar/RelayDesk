using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using static RelayDesk.View;
namespace RelayDesk;

internal partial class Desk{
    CancellationTokenSource? modelTransfer;
    double lastFreeVram,modelRam;
    string modelBench="";
    const double GiB=1073741824d;
    static readonly string[] ModelSuggestions=["qwen3:1.7b","qwen3:4b","qwen3:8b","qwen3:14b","qwen3:32b"];
    static double WeightEstimate(string label){
        var size=Regex.Match(label,@"(?i)(?<![a-z0-9.])(\d{1,4}(?:\.\d{1,2})?)\s*b(?![a-z0-9])",RegexOptions.CultureInvariant);
        if(!size.Success)return 0;
        double billions=double.Parse(size.Groups[1].Value,CultureInfo.InvariantCulture);
        var q=Regex.Match(label,@"(?i)(?:i?q)([2-8])(?:[_\-.]|$)");
        double bits=label.Contains("f16",StringComparison.OrdinalIgnoreCase)||label.Contains("fp16",StringComparison.OrdinalIgnoreCase)?16:
            q.Success?int.Parse(q.Groups[1].Value):4;
        return billions*1e9*(bits+.9)/8/GiB+.17;
    }
    static double EstimateModel(string label){
        var weights=WeightEstimate(label);
        return weights==0?0:weights*1.15+1.6;
    }
    static string RecommendedModel(double free)=>ModelSuggestions.LastOrDefault(x=>EstimateModel(x)<=free*.85)??"";
    static bool ValidPullTag(string name)=>Regex.IsMatch(name,@"\A[a-zA-Z0-9][a-zA-Z0-9_-]{0,70}(?::[a-zA-Z0-9][a-zA-Z0-9_.-]{0,70})?\z",RegexOptions.CultureInvariant)
        &&!name.Contains("cloud",StringComparison.OrdinalIgnoreCase)&&!name.Contains("..");
    static double AvailableGiB(MachineStats.Gauge gauge){
        var parts=gauge.Value.Split(" / ");
        if(parts.Length!=2||gauge.Load==null||!double.TryParse(parts[1].Split(" GiB")[0],out var total))return 0;
        return Math.Max(0,total*(1-gauge.Load.Value));
    }
    static double MemorySpeed(){
        var a=new byte[8*1024*1024];var b=new byte[a.Length];Array.Fill(a,(byte)1);a.CopyTo(b,0);
        int copies=0;var clock=Stopwatch.StartNew();
        do{a.CopyTo(b,0);(a,b)=(b,a);copies++;}while(clock.ElapsedMilliseconds<180&&copies<4096);
        return (double)a.Length*copies/GiB/clock.Elapsed.TotalSeconds;
    }
    sealed class LayerMeter(long limit){
        readonly Dictionary<string,long> layers=[];
        public double? Fraction;
        public string Detail="Requesting the model manifest.";
        public bool Success;
        public void Accept(string line){
            if(line.Length>16384)throw new InvalidDataException("Unexpected download response.");
            using var data=JsonDocument.Parse(line);
            var r=data.RootElement;
            if(r.TryGetProperty("error",out _))throw new InvalidDataException("Ollama reported an error. Check the tag, internet connection and free disk space.");
            string status=r.GetProperty("status").GetString()??"";
            if(status=="success"){Success=true;Fraction=1;Detail="Download complete. Use the model or check the connection in Accounts.";return;}
            if(!r.TryGetProperty("total",out var bytes)||!bytes.TryGetInt64(out var total)||total<=0){
                Fraction=null;Detail=status.StartsWith("pulling")?"Reading model manifest.":"Ollama is verifying or registering files.";return;
            }
            string id=r.TryGetProperty("digest",out var digest)?digest.GetString()??"":status;
            if(id.Length>200||layers.Count>2048)throw new InvalidDataException("Unexpected layer count.");
            layers[id]=total;
            if(layers.Values.Sum()>limit)throw new InvalidDataException("Stopped because the model exceeds your reported size limit. Ollama may retain partial files.");
            long progress=r.TryGetProperty("completed",out var completed)&&completed.TryGetInt64(out var count)?Math.Clamp(count,0,total):0;
            Fraction=(double)progress/total;
            Detail=$"Layer {layers.Count}   ·   {progress/GiB:N2} of {total/GiB:N2} GiB   ·   {Fraction:P0}";
        }
    }
    static readonly HttpClient OllamaPullClient=new(new SocketsHttpHandler{UseProxy=false,UseCookies=false,AllowAutoRedirect=false,ConnectTimeout=TimeSpan.FromSeconds(5)}){
        Timeout=Timeout.InfiniteTimeSpan,BaseAddress=new Uri("http://127.0.0.1:11434/")
    };
    static async Task PullLocal(string tag,long limit,Action<LayerMeter> show,CancellationToken ct){
        if(App.Testing||!ValidPullTag(tag))throw new InvalidOperationException("Enter an Ollama library tag for an on-device model.");
        using var request=new HttpRequestMessage(HttpMethod.Post,"api/pull"){Content=JsonContent.Create(new{model=tag,stream=true})};
        using var response=await OllamaPullClient.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
        if(!response.IsSuccessStatusCode)throw new InvalidDataException("Ollama could not start this download. Check the library tag and local server.");
        using var stream=await response.Content.ReadAsStreamAsync(ct);
        using var reader=new StreamReader(stream);
        var layers=new LayerMeter(limit);
        var watch=Stopwatch.StartNew();
        while(await reader.ReadLineAsync(ct) is string line){
            if(string.IsNullOrWhiteSpace(line))continue;
            layers.Accept(line);
            if(watch.ElapsedMilliseconds>=125||layers.Success){show(layers);watch.Restart();}
            if(layers.Success)return;
        }
        throw new InvalidDataException("The download ended before Ollama confirmed success. Retry the same tag to request remaining layers.");
    }
    static double ModelStorage(){
        var root=Environment.GetEnvironmentVariable("OLLAMA_MODELS");
        if(string.IsNullOrWhiteSpace(root))root=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if(root.Length<3||root[1]!=':'||!Path.IsPathFullyQualified(root))return 0;
        try{
            var drive=new DriveInfo(Path.GetPathRoot(root)!);
            return drive.DriveType==DriveType.Fixed?drive.AvailableFreeSpace/GiB:0;
        }catch{return 0;}
    }
    void ModelPage(StackPanel form){
        var tag=Input("qwen3:8b");tag.MaxLength=142;
        var cap=Input("24");cap.MaxLength=3;
        var estimate=T("",13,Soft);
        var bench=T(modelBench==""?"Measure free RAM, NVIDIA memory and local memory copy speed to size a model.":modelBench,13,Soft);
        var choices=new WrapPanel();
        var recommendation=T("",14,Mint,true);
        var action=B("Use suggestion",()=>{var choice=RecommendedModel(lastFreeVram>0?lastFreeVram:modelRam);if(choice!="")tag.Text=choice;},"soft");
        double space=App.Testing?0:ModelStorage();
        void Update(){
            var model=tag.Text.Trim();
            double required=EstimateModel(model);
            estimate.Text=required>0?$"Estimated weights   {WeightEstimate(model):N1} GiB      ·      Working memory   {required:N1} GiB":"No size estimate. Include a parameter count such as 8b in the tag.";
            if(space>0)estimate.Text+=$"      ·      Estimated drive space free   {space:N1} GiB";
            var fit=lastFreeVram>0?lastFreeVram:modelRam;
            var suggested=RecommendedModel(fit);
            recommendation.Text=fit<=0?"Run the benchmark to see a suggestion.":suggested==""?"Free more memory before loading a model.":"Suggested for "+(lastFreeVram>0?"one GPU":"system RAM")+"   ·   "+suggested;
            action.IsEnabled=suggested!="";
        }
        var probe=B("Run benchmark",()=>{},"main");
        probe.AddHandler(Button.ClickEvent,new RoutedEventHandler(async (_,_)=>{
            if(App.Testing||!probe.IsEnabled)return;
            probe.IsEnabled=false;
            try{
                if(state.Hardware.PauseReason() is string issue)throw new InvalidOperationException(issue);
                bench.Text="Measuring copy speed and sampling available memory.";
                var stats=await Task.Run(MachineStats.Read);
                var speed=await Task.Run(MemorySpeed);
                if(closing||!form.IsLoaded)return;
                modelRam=stats.Where(x=>x.Name=="System RAM").Select(AvailableGiB).DefaultIfEmpty().Max();
                lastFreeVram=stats.Where(x=>x.Name.StartsWith("VRAM")).Select(AvailableGiB).DefaultIfEmpty().Max();
                bench.Text=modelBench=$"RAM free   {modelRam:N1} GiB      ·      "+(lastFreeVram>0?$"Best free VRAM   {lastFreeVram:N1} GiB":"No free VRAM reported")+$"      ·      Memory copy   {speed:N1} GiB/s";
                Update();
            }catch(Exception e){bench.Text=e.Message;}finally{probe.IsEnabled=true;}
        }),true);
        form.Children.Add(T("Local models",22,Ink,true,12));
        form.Children.Add(Box(Stack(Dock(T("Hardware benchmark",16,Ink,true),right:probe),bench.M(0,10,0,10),Dock(recommendation,right:action)),
            "15332F",16,12,"315B51").M(0,0,0,13));
        form.Children.Add(T("Sizing allows 15% spare memory and assumes 4-bit weights unless the name specifies a quantisation. Context, cache, architecture and other processes affect fit. Copy speed measures memory throughput, not generation speed.",12,Soft,false,18));
        form.Children.Add(T("Download with Ollama",17,Ink,true,8));
        form.Children.Add(T("Start Ollama on this PC at port 11434. Choose a preset or type an official library tag.",13,Soft,false,11));
        foreach(var choice in ModelSuggestions)choices.Children.Add(B(choice,()=>tag.Text=choice,"soft").M(0,0,7,6));
        form.Children.Add(choices);
        var fields=HardwareFields(("Ollama model",tag),("Reported size limit in GiB",cap));
        form.Children.Add(fields.M(0,8,0,8));
        form.Children.Add(estimate);
        form.Children.Add(T("The drive estimate uses OLLAMA_MODELS or your Windows profile drive. The server controls storage. RelayDesk stops on reported layer sizes over your limit. This is not a hard network or disk cap.",12,Soft).M(0,9,0,12));
        var status=T(state.Hardware.Private?"Downloads are off in Private mode.":"Stay on this page during the download. Cancelling may leave partial files.",13,Soft);
        var progress=new ProgressBar{Minimum=0,Maximum=1,Height=6,Foreground=C(Mint),Background=C(Line),BorderThickness=new(0)};
        var start=B("Download model",()=>{},"main");start.IsEnabled=!state.Hardware.Private;
        var cancel=B("Cancel",()=>modelTransfer?.Cancel(),"warn");cancel.IsEnabled=false;
        var connect=B("Set up model",()=>Settings("Hosts",new Profile{Kind="Ollama",Name=UniqueAccount(state.Profiles,"Ollama "+tag.Text.Trim()),Url=Addresses["Ollama"],Model=tag.Text.Trim()},true),"soft");
        connect.Visibility=Visibility.Collapsed;
        tag.TextChanged+=(_,_)=>{connect.Visibility=Visibility.Collapsed;Update();};
        CancellationTokenSource? own=null;
        form.Unloaded+=(_,_)=>own?.Cancel();
        start.AddHandler(Button.ClickEvent,new RoutedEventHandler(async (_,_)=>{
            if(App.Testing||state.Hardware.Private||modelTransfer!=null||closing)return;
            var model=tag.Text.Trim();
            if(!ValidPullTag(model)){status.Text="Use a local library tag, for example qwen3:8b. Registry URLs and cloud tags are unavailable.";return;}
            if(!int.TryParse(cap.Text,out var max)||max<1||max>256){status.Text="Choose a limit from 1 to 256 GiB.";return;}
            if(WeightEstimate(model)>max){status.Text="Estimated size exceeds your limit. Choose a smaller tag or review the limit.";return;}
            if(!Ask("Ask the local Ollama server to download or update "+model+" from the internet?\n\nReported size limit "+max+" GiB. Ollama may start transferring before sizes are reported. Review the model licence before using it."))return;
            if(closing||state.Hardware.Private||!form.IsLoaded||modelTransfer!=null)return;
            using var cts=new CancellationTokenSource(TimeSpan.FromHours(4));own=modelTransfer=cts;
            cancel.IsEnabled=true;fields.IsEnabled=choices.IsEnabled=start.IsEnabled=action.IsEnabled=probe.IsEnabled=false;
            connect.Visibility=Visibility.Collapsed;progress.IsIndeterminate=true;status.Text="Contacting local Ollama.";
            try{
                await PullLocal(model,(long)(max*GiB),m=>{
                    status.Text=m.Detail;progress.IsIndeterminate=m.Fraction==null;progress.Value=m.Fraction??0;
                },cts.Token);
                cts.Token.ThrowIfCancellationRequested();
                connect.Visibility=Visibility.Visible;
            }catch(OperationCanceledException){status.Text="Request cancelled or timed out. Ollama can retain partially downloaded layers.";}
            catch(HttpRequestException){status.Text="Cannot reach Ollama. Start the server at 127.0.0.1 on port 11434 and retry.";}
            catch(Exception e){status.Text=e.Message;}
            finally{
                if(modelTransfer==cts)modelTransfer=null;own=null;
                progress.IsIndeterminate=false;cancel.IsEnabled=false;fields.IsEnabled=choices.IsEnabled=probe.IsEnabled=true;
                start.IsEnabled=!state.Hardware.Private;space=ModelStorage();Update();
            }
        }),true);
        form.Children.Add(Row(start,cancel.M(6),connect.M(6)).M(0,5));
        form.Children.Add(progress.M(0,13,0,9));form.Children.Add(status);
        var tools=new WrapPanel();
        tools.Children.Add(B("Open local servers",()=>{hardwareSection=2;OpenHub("Compute");},"soft").M(0,0,7,8));
        tools.Children.Add(B("Find local models",()=>Settings(),"soft").M(0,0,7,8));
        if(!state.Hardware.Private){
            tools.Children.Add(B("Install Ollama ↗",()=>AccountLink("https://ollama.com/download/windows")).M(0,0,7,8));
            tools.Children.Add(B("Browse library ↗",()=>AccountLink("https://ollama.com/library")).M(0,0,7,8));
        }
        form.Children.Add(tools.M(0,16));Update();
    }

    Task CheckModels(Action<bool,string> check){
        check(EstimateModel("qwen3:32b")>EstimateModel("qwen3:8b")&&EstimateModel("Qwen-27B-Q8_0.gguf")>EstimateModel("Qwen-27B-Q4_K_M.gguf")&&EstimateModel("unknown")==0,"Model size and quantisation estimates");
        check(RecommendedModel(32)=="qwen3:32b"&&RecommendedModel(1)==""&&RecommendedModel(8)=="qwen3:4b","Benchmark suggestions with capacity margin");
        check(ValidPullTag("qwen3:8b")&&!ValidPullTag("https://example.com/test")&&!ValidPullTag("example:cloud")&&!ValidPullTag("../../test"),"Ollama library tags only");
        var layers=new LayerMeter(1000);
        layers.Accept("""{"digest":"a","total":500,"completed":250,"status":"pulling"}""");
        layers.Accept("""{"digest":"a","total":500,"completed":375,"status":"pulling"}""");
        check(layers.Fraction==.75&&!layers.Success,"Ollama layer progress without double-counting");
        var blocked=false;
        try{layers.Accept("""{"digest":"b","total":600,"status":"pulling"}""");}catch(InvalidDataException){blocked=true;}
        check(blocked,"Ollama cumulative layer size limit");
        layers=new LayerMeter(2000);layers.Accept("""{"status":"success"}""");
        check(layers.Success&&layers.Fraction==1,"Ollama explicit completion");
        return Task.CompletedTask;
    }
}
