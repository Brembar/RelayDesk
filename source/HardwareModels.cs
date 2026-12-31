using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using static RelayDesk.View;

namespace RelayDesk;
internal partial class Desk {
    private Process? ownedLlama;
    private DispatcherTimer? llamaTimer;
    private readonly HashSet<Profile> llamaActive=[];
    private DateTimeOffset llamaIdle;
    private int runningPort;
    private string lastServerMessage="No server started by RelayDesk.";
    private static string LlamaHost(int port)=>"http://127.0.0.1:"+port+"/v1";
    private void TouchLocalServer(Profile p){
        if(ownedLlama!=null&&Uri.TryCreate(p.Url,UriKind.Absolute,out var u)&&u.Port==runningPort)llamaActive.Add(p);
    }
    private void EndLocalRequest(Profile p){
        if(llamaActive.Remove(p))llamaIdle=DateTimeOffset.UtcNow;
    }
    private void StopOwnedLlama(string message){
        if(ownedLlama==null)return;
        try{
            if(!ownedLlama.HasExited)ownedLlama.Kill();
            ownedLlama.Dispose();
            ownedLlama=null;
            llamaActive.Clear();
            llamaTimer?.Stop();
            lastServerMessage=message;
        }catch(Exception ex){lastServerMessage=ex.Message;}
    }
    private void RegisterOwnedLlama(Process process,int port){
        ownedLlama=process;
        runningPort=port;
        llamaIdle=DateTimeOffset.UtcNow;
        if(llamaTimer==null){
            llamaTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(5)};
            llamaTimer.Tick+=(_,_)=>{
                try{
                    var h=state.Hardware;
                    if(ownedLlama==null)return;
                    if(ownedLlama.HasExited)StopOwnedLlama("Server exited with code "+ownedLlama.ExitCode+". Check the files and server settings.");
                    else if(h.IdleMinutes>0&&llamaActive.Count==0&&(DateTimeOffset.UtcNow-llamaIdle).TotalMinutes>=h.IdleMinutes)
                        StopOwnedLlama("Released the model after the idle timeout.");
                }catch(Exception ex){lastServerMessage=ex.Message;}
            };
            Closed+=(_,_)=>StopOwnedLlama("Server stopped.");
        }
        llamaTimer.Start();
    }
    private FrameworkElement HardwareLlama(){
        var h=state.Hardware;
        var form=Stack(T("llama.cpp",17,Ink,true,6),T("Run a local GGUF on one slot. Pick a trusted installation and model. RelayDesk only manages the process started here.",13,Soft,false,16));
        TextBox PathPicker(string label,string initial,string pattern){
            var field=Input(initial);field.IsReadOnly=true;
            var open=B("Browse",()=>{
                var dialog=new OpenFileDialog{Filter=pattern,CheckFileExists=true};
                if(dialog.ShowDialog(this)==true)field.Text=dialog.FileName;
            },"soft").M(8);
            var clear=Icon("\uE8BB","Clear",()=>field.Clear());
            form.Children.Add(Label(label));
            form.Children.Add(Dock(field,right:Row(open,clear)).M(0,0,0,11));
            return field;
        }
        var exe=PathPicker("Server executable",h.ServerExe,"llama-server.exe|llama-server.exe");
        var model=PathPicker("Quantised model",h.Gguf,"GGUF model|*.gguf");
        var projector=PathPicker("Vision projector  ·  optional",h.Projector,"GGUF projector|*.gguf");
        var context=Input(h.Context.ToString());
        var layers=Input(h.Layers);
        var port=Input(h.LocalPort.ToString());
        var idle=Input(h.IdleMinutes.ToString());
        form.Children.Add(HardwareFields(("Context",context),("GPU layers",layers),("Local port",port),("Idle minutes",idle)));
        form.Children.Add(T("GPU layers accepts auto, all or an integer. Set idle minutes to 0 to keep the model until exit. Other apps using the port do not reset this timer.",12,Soft).M(0,6,0,13));
        var info=T("",13,Mint);var status=T("",13,Soft);
        void Status(){
            status.Text=ownedLlama!=null?"Process "+ownedLlama.Id+"   ·   "+LlamaHost(runningPort)+"   ·   "+llamaActive.Count+" active requests":lastServerMessage;
        }
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
        timer.Tick+=(_,_)=>Status();
        form.Loaded+=(_,_)=>{Status();if(!App.Testing)timer.Start();};
        form.Unloaded+=(_,_)=>timer.Stop();
        bool Commit(){
            string gpu=layers.Text.Trim().ToLowerInvariant();
            if(!int.TryParse(context.Text,out int c)||c<256||c>2_097_152||
               !int.TryParse(port.Text,out int p)||p<1024||p>65535||
               !int.TryParse(idle.Text,out int i)||i<0||i>1440||
               (gpu is not ("auto" or "all")&&(!int.TryParse(gpu,out int g)||g<0||g>4096))){
                info.Text="Check the context, GPU layers, port (1024–65535) and idle period (0–1440).";return false;
            }
            h.ServerExe=exe.Text;h.Gguf=model.Text;h.Projector=projector.Text;h.Context=c;h.Layers=gpu;h.LocalPort=p;h.IdleMinutes=i;
            Save();info.Text="Saved server settings.";return true;
        }
        void Launch(){
            try{
                if(!Commit())return;
                if(ownedLlama!=null)throw new Exception("Stop the current managed server first.");
                if(h.PauseReason() is string why)throw new Exception(why);
                bool LocalFile(string file) => Path.IsPathFullyQualified(file)&&file.Length>=3&&file[1]==':'&&File.Exists(file);
                if(!LocalFile(h.ServerExe)||!Path.GetFileName(h.ServerExe).Equals("llama-server.exe",StringComparison.OrdinalIgnoreCase)
                   ||!LocalFile(h.Gguf)||!h.Gguf.EndsWith(".gguf",StringComparison.OrdinalIgnoreCase)
                   ||(h.Projector!=""&&(!LocalFile(h.Projector)||!h.Projector.EndsWith(".gguf",StringComparison.OrdinalIgnoreCase))))
                    throw new Exception("Choose llama-server.exe and valid local GGUF files.");
                if(!Ask("Start this executable and load the model?\n\n"+h.ServerExe+"\n"+h.Gguf+"\n"+h.Projector+"\n\n"+LlamaHost(h.LocalPort)+"\nLocal apps can access the server. It stops on exit or after the selected idle period."))return;
                var psi=new ProcessStartInfo(h.ServerExe){CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(h.ServerExe)!};
                foreach(var k in psi.Environment.Keys.Where(k=>k.StartsWith("LLAMA_ARG_",StringComparison.OrdinalIgnoreCase)).ToList())psi.Environment.Remove(k);
                foreach(var arg in new[]{"--host","127.0.0.1","--port",h.LocalPort.ToString(),"-m",h.Gguf,"-c",h.Context.ToString(),"-ngl",h.Layers,"-np","1"})psi.ArgumentList.Add(arg);
                if(h.Projector!=""){psi.ArgumentList.Add("--mmproj");psi.ArgumentList.Add(h.Projector);}
                RegisterOwnedLlama(Process.Start(psi)??throw new Exception("Windows did not start the server."),h.LocalPort);
                info.Text="Process started. Wait for loading, then check the connection in Accounts.";
                Status();
            }catch(Exception ex){info.Text=ex.Message;}
        }
        void Add(){
            if(!Commit())return;
            string url=LlamaHost(h.LocalPort);
            var present=state.Profiles.FirstOrDefault(p=>p.Url.TrimEnd('/')==url);
            if(present!=null){info.Text="Already registered as "+present.Name;return;}
            string name="llama.cpp "+h.LocalPort;
            if(state.Profiles.Any(x=>x.Name==name)){info.Text="That connection name is already taken. Rename it in Accounts first.";return;}
            state.Profiles.Add(new Profile{Name=name,Url=url,Kind="Local"});
            Save();info.Text="Saved "+name+". Assign it to an agent in Settings.";
        }
        var buttons=new WrapPanel();
        buttons.Children.Add(B("Save",()=>Commit(),"soft").M(0,0,8,8));
        buttons.Children.Add(B("Register host",Add,"soft").M(0,0,8,8));
        buttons.Children.Add(B("Start server",Launch,"main").M(0,0,8,8));
        buttons.Children.Add(B("Stop",()=>{if(ownedLlama!=null&&Ask("Stop the server and any requests using port "+runningPort+"?")){StopOwnedLlama("Stopped by user.");Status();}},"warn").M(0,0,8,8));
        form.Children.Add(buttons);form.Children.Add(status);form.Children.Add(info.M(0,6));Status();
        return form;
    }
    private FrameworkElement HardwareOllama(){
        var profiles=state.Profiles.Where(p=>p.Kind=="Ollama").ToList();
        var form=Stack(T("Ollama",17,Ink,true,6));
        if(profiles.Count==0){
            form.Children.Add(T("Add an Ollama connection in Accounts to preload or unload installed models.",13,Soft));
            return form;
        }
        var select=Pick(profiles,profiles[0]);
        var minutes=Input(state.Hardware.OllamaMinutes.ToString());
        var detail=Stack();var info=T("",13,Mint);
        form.Children.Add(T("List local models and manage VRAM on the selected server. Preloading holds the model for the selected period. Later requests may change that period.",13,Soft,false,12));
        form.Children.Add(HardwareFields(("Ollama host",select),("Keep warm for minutes",minutes)));
        async Task Operate(string? selected,bool load){
            try{
                select.IsEnabled=false;
                var p=(Profile)select.SelectedItem;
                var uri=HardwareConfig.Loopback(p.Url);
                if(uri.AbsolutePath.TrimEnd('/') is not ("" or "/v1"))throw new Exception("Use a direct Ollama loopback URL ending in /v1.");
                using var http=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false,UseCookies=false}){
                    BaseAddress=uri,Timeout=TimeSpan.FromMinutes(3)
                };
                if(p.Cipher!="")http.DefaultRequestHeaders.Authorization=new("Bearer",Providers.Unseal(p.Cipher));
                if(selected!=null){
                    if(HardwareConfig.IsCloudModel(selected))throw new Exception("Use an installed, on-device model.");
                    if(!int.TryParse(minutes.Text,out int mins)||mins<1||mins>1440)throw new Exception("Choose a duration of 1–1440 minutes.");
                    if(load&&state.Hardware.PauseReason() is string why)throw new Exception(why);
                    if(!load&&!Ask("Unload "+selected+" from "+p.Name+"? This can affect other apps using the same server."))return;
                    state.Hardware.OllamaMinutes=mins;Save();
                    info.Text=(load?"Loading ":"Unloading ")+selected+"…";
                    using var reply=await http.PostAsJsonAsync("/api/generate",new {model=selected,stream=false,keep_alive=load?mins*60:0});
                    reply.EnsureSuccessStatusCode();
                }
                detail.Children.Clear();info.Text="Reading the local server…";
                using var tags=await http.GetFromJsonAsync<JsonDocument>("/api/tags");
                using var running=await http.GetFromJsonAsync<JsonDocument>("/api/ps");
                var warm=running!.RootElement.GetProperty("models").EnumerateArray().Select(m=>m.GetProperty("name").GetString()).ToHashSet();
                foreach(var m in tags!.RootElement.GetProperty("models").EnumerateArray()){
                    var name=m.GetProperty("name").GetString();
                    if(string.IsNullOrEmpty(name)||HardwareConfig.IsCloudModel(name))continue;
                    var quant=m.TryGetProperty("details",out var d)&&d.TryGetProperty("quantization_level",out var q)?q.GetString():"";
                    bool loaded=warm.Contains(name);
                    var label=Stack(View.Clip(name,14,Ink,true),T((loaded?"Loaded":"On disk")+"   "+quant,12,loaded?Mint:Soft));
                    detail.Children.Add(Box(Dock(label,right:B(loaded?"Unload":"Preload",()=>_=Operate(name,!loaded),"soft")),"102123",10,9,Line).M(0,0,0,6));
                }
                info.Text=detail.Children.Count+" available local models";
            }catch(Exception ex){info.Text="Ollama   /   "+ex.Message;}
            finally{select.IsEnabled=true;}
        }
        select.SelectionChanged+=(_,_)=>{detail.Children.Clear();info.Text="";};
        form.Children.Add(B("Refresh local models",()=>{if(select.IsEnabled)_=Operate(null,false);},"soft").M(0,10,0,9));
        form.Children.Add(info);form.Children.Add(detail.M(0,10));return form;
    }
}
