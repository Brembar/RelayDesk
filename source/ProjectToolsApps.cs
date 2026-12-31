using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using static RelayDesk.View;

namespace RelayDesk;
internal partial class Desk {
    void FileApps(StackPanel panel,ProjectStorage store,string? selected){
        var cfg=project.Files;
        panel.Children.Add(T("Open a trusted file in a desktop app. External apps use their own permissions and can modify files outside this project.",13,Soft,false,10));
        panel.Children.Add(Clip(selected??store.Root,14,Mint,true).M(0,0,0,12));
        if(selected!=null&&AssetInspection.Supports(selected))AddAssetInspector(panel,store,selected);
        if(state.Hardware.Private){panel.Children.Add(T("External app launches and terminals are paused in private mode.",14,Gold));return;}
        foreach(var entry in new[]{
            (Name:"VS Code",Exe:"Code.exe",Extensions:"*"),
            (Name:"Visual Studio",Exe:"devenv.exe",Extensions:".sln .csproj .cs .c .cpp .h .hpp"),
            (Name:"Blender",Exe:"blender.exe",Extensions:".blend"),
            (Name:"Unreal Editor",Exe:"UnrealEditor.exe",Extensions:".uproject"),
            (Name:"Excel",Exe:"EXCEL.EXE",Extensions:".xlsx .xls .xlsb .csv .tsv"),
            (Name:"Photoshop",Exe:"Photoshop.exe",Extensions:".psd .psb .tiff .tif .png .jpg .jpeg .bmp .webp")
        }){
            var label=Clip(cfg.Editors.GetValueOrDefault(entry.Name,"Choose "+entry.Exe),12,Soft);
            var pick=B("Locate",()=>Guard(()=>{
                RequireSameFiles(store);
                var dialog=new OpenFileDialog{Title="Locate "+entry.Exe,Filter=entry.Name+"|"+entry.Exe,CheckFileExists=true};
                if(dialog.ShowDialog(this)!=true)return;
                var exe=dialog.FileName;
                ProjectStorage.LocalRoot(Path.GetDirectoryName(exe)!);
                if(!Path.GetFileName(exe).Equals(entry.Exe,StringComparison.OrdinalIgnoreCase)||File.GetAttributes(exe).HasFlag(FileAttributes.ReparsePoint))throw new IOException("Choose a local copy of "+entry.Exe);
                cfg.Editors[entry.Name]=label.Text=exe;Save();
            }));
            var launch=B("Open",()=>Guard(()=>{
                RequireSameFiles(store);
                if(state.Hardware.Private)return;
                if(!cfg.Editors.TryGetValue(entry.Name,out var executable))throw new IOException("Locate "+entry.Exe+" first.");
                if(entry.Extensions!="*"&&(selected==null||!entry.Extensions.Split(' ').Contains(Path.GetExtension(selected),StringComparer.OrdinalIgnoreCase)))throw new IOException("Select a supported file in Browse and choose Open in app.\n"+entry.Extensions);
                var path=selected==null?store.Root:store.Resolve(selected);
                ProjectStorage.LocalRoot(Path.GetDirectoryName(executable)!);
                if(!Path.GetFileName(executable).Equals(entry.Exe,StringComparison.OrdinalIgnoreCase)||File.GetAttributes(executable).HasFlag(FileAttributes.ReparsePoint))throw new IOException("Locate a valid editor.");
                if(!Ask("Open this trusted project or file?\n\n"+path+"\n\nUsing "+executable+"\n\nEditors may run project plug-ins and scripts."))return;
                var psi=new ProcessStartInfo(executable){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(executable)!};
                if(entry.Name=="Blender")psi.ArgumentList.Add("--disable-autoexec");
                psi.ArgumentList.Add(path);Process.Start(psi)?.Dispose();
            }),"soft");
            panel.Children.Add(Dock(Stack(T(entry.Name,14,Ink,true),label),right:Row(pick,launch)).M(0,6,0,10));
        }
        panel.Children.Add(T("Project terminal",16,Ink,true).M(0,14,0,6));
        if(store.Scoped){panel.Children.Add(T("The terminal is disabled for agents with a folder restriction.",13,Gold));return;}
        if(!current.TerminalAllowed){panel.Children.Add(T("Terminal access is off for this agent.",13,Gold));return;}
        panel.Children.Add(T("Opens a separate PowerShell window in the project folder. Only you enter commands. Terminal changes are outside checkpoint tracking.",13,Soft,false,10));
        panel.Children.Add(B("Open PowerShell",()=>Guard(()=>{
            RequireSameFiles(store);
            if(store.Scoped||!current.TerminalAllowed||state.Hardware.Private)return;
            if(!Ask("Open an interactive shell in "+store.Root+"?"))return;
            var psi=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe")){
                UseShellExecute=false,WorkingDirectory=store.Root,CreateNoWindow=false};
            psi.ArgumentList.Add("-NoLogo");psi.ArgumentList.Add("-NoProfile");
            Process.Start(psi)?.Dispose();
        }),"soft"));
    }
    void FileMcp(StackPanel panel,ProjectStorage store){
        var cfg=project.Files;
        panel.Children.Add(T("Local MCP tools",16,Ink,true,8));
        if(store.Scoped){panel.Children.Add(T("MCP is disabled for agents with a folder restriction.",13,Gold));return;}
        panel.Children.Add(T("Connect to a trusted Streamable HTTP server on this PC. Tool calls run with that server’s permissions, which may extend beyond this folder. No tools run automatically.",13,Soft,false,12));
        if(state.Hardware.Private||!current.TerminalAllowed){panel.Children.Add(T("Requires terminal access and private mode off.",13,Gold));return;}
        var address=Input(cfg.McpAddress);var status=T("",13,Gold);
        var actions=Stack();
        CancellationTokenSource? request=null;
        void Ready(){
            RequireSameFiles(store);
            if(store.Scoped||!current.TerminalAllowed||state.Hardware.Private||request!=null)throw new InvalidOperationException("MCP is unavailable or already busy.");
        }
        async Task Invoke(string? method,string parameters){
            try{
                Ready();
                var url=ProjectMcp.Endpoint(address.Text.Trim());
                if(method!=null&&!Ask("Call "+method+" on "+url+"?\n\nReview the full JSON shown in the form. The server may change files, run code or contact other services."))return;
                request=new(TimeSpan.FromSeconds(40));
                status.Text="Contacting local server…";
                var response=await ProjectMcp.Request(url,method,parameters,request.Token);
                RequireSameFiles(store);
                if(request.IsCancellationRequested)return;
                if(method!=null){
                    var output=JsonSerializer.Serialize(response,new JsonSerializerOptions{WriteIndented=true});
                    status.Text="Response received. Check the tool result for any errors.";
                    while(actions.Children.Count>4)actions.Children.RemoveAt(4);
                    actions.Children.Add(CodePreview(output,185).M(0,10));
                    return;
                }
                cfg.McpAddress=url.ToString();Save();actions.Children.Clear();
                var tools=response.GetProperty("tools").EnumerateArray().ToArray();
                status.Text=tools.Length+" tools returned"+(response.TryGetProperty("nextCursor",out _)?" on first page":"");
                if(tools.Length==0)return;
                var names=tools.Select(t=>t.GetProperty("name").GetString()??"").ToArray();
                var pick=Pick(names,names[0]);var schema=CodePreview("",148);var args=Input("{}",88);
                var invoke=B("Review call",async ()=>await Invoke(names[pick.SelectedIndex],args.Text),"soft");
                void Draw(){
                    schema.Text=JsonSerializer.Serialize(tools[pick.SelectedIndex],new JsonSerializerOptions{WriteIndented=true});
                    args.Text="{}";
                    while(actions.Children.Count>4)actions.Children.RemoveAt(4);
                }
                actions.Children.Add(pick);actions.Children.Add(schema.M(0,8,0,10));actions.Children.Add(Stack(Label("Arguments as JSON"),args));actions.Children.Add(invoke.M(0,10));
                pick.SelectionChanged+=(_,_)=>Draw();Draw();
            }catch(Exception ex){status.Text=ex.Message;}
            finally{request?.Dispose();request=null;}
        }
        address.TextChanged+=(_,_)=>actions.Children.Clear();
        panel.Unloaded+=(_,_)=>request?.Cancel();
        panel.Children.Add(address);
        panel.Children.Add(Row(B("Discover tools",async ()=>{if(request==null)await Invoke(null,"{}");},"soft"),B("Cancel",()=>request?.Cancel())).M(0,10));
        panel.Children.Add(status.M(0,6,0,10));panel.Children.Add(actions);
    }
}

internal static class ProjectMcp {
    internal static Uri Endpoint(string address){
        if(!Uri.TryCreate(address,UriKind.Absolute,out var url)||url.Scheme is not ("http" or "https")||url.Host!="127.0.0.1"||url.UserInfo!=""||url.Query!=""||url.Fragment!="")throw new ArgumentException("Use a local 127.0.0.1 endpoint without credentials, query or fragment.");
        return url;
    }
    internal static async Task<JsonElement> Request(Uri endpoint,string? tool,string raw,CancellationToken token){
        const string protocol="2025-06-18";
        var args=JsonSerializer.Deserialize<JsonElement>(raw);
        if(args.ValueKind!=JsonValueKind.Object)throw new ArgumentException("Arguments must be a JSON object.");
        using var http=new HttpClient(new SocketsHttpHandler{AllowAutoRedirect=false,UseCookies=false,UseProxy=false,MaxResponseHeadersLength=16});
        http.DefaultRequestHeaders.Accept.ParseAdd("application/json, text/event-stream");
        async Task<JsonElement> Send(object command,int id){
            using var req=new HttpRequestMessage(HttpMethod.Post,endpoint){Content=JsonContent.Create(command)};
            await req.Content.LoadIntoBufferAsync(token);
            using var res=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,token);
            res.EnsureSuccessStatusCode();
            if(id==1&&res.Headers.TryGetValues("Mcp-Session-Id",out var values))http.DefaultRequestHeaders.Add("Mcp-Session-Id",values.First());
            if(id==0)return default;
            using var stream=await res.Content.ReadAsStreamAsync(token);
            using var reader=new StreamReader(stream);
            bool sse=res.Content.Headers.ContentType?.MediaType=="text/event-stream";
            var data=new StringBuilder();var buffer=new char[2048];int total=0;
            while(true){
                int length=await reader.ReadAsync(buffer,token);
                if((total+=length)>500_000)throw new IOException("MCP response too large.");
                data.Append(buffer,0,length);
                if(!sse&&length>0)continue;
                var text=data.ToString().Replace("\r\n","\n");
                int end=sse?text.IndexOf("\n\n",StringComparison.Ordinal):text.Length;
                while(end>=0){
                    string payload=sse?string.Join("\n",text[..end].Split('\n').Where(x=>x.StartsWith("data:")).Select(x=>x[5..].TrimStart())):text;
                    if(!string.IsNullOrWhiteSpace(payload)){
                        var root=JsonSerializer.Deserialize<JsonElement>(payload);
                        if(root.TryGetProperty("id",out var received)&&received.ValueKind==JsonValueKind.Number&&received.GetInt32()==id){
                            if(root.TryGetProperty("error",out var error))throw new IOException(error.GetProperty("message").GetString());
                            return root.GetProperty("result");
                        }
                    }
                    if(!sse)break;
                    text=text[(end+2)..];end=text.IndexOf("\n\n",StringComparison.Ordinal);
                }
                if(length==0)throw new IOException("MCP returned no matching response.");
                data.Clear();data.Append(text);
            }
        }
        var init=await Send(new{jsonrpc="2.0",id=1,method="initialize",@params=new{protocolVersion=protocol,capabilities=new{},clientInfo=new{name="RelayDesk",version="1.0"}}},1);
        if(init.GetProperty("protocolVersion").GetString()!=protocol||!init.GetProperty("capabilities").TryGetProperty("tools",out _))throw new IOException("Requires MCP 2025-06-18 with tools support.");
        http.DefaultRequestHeaders.Add("MCP-Protocol-Version",protocol);
        await Send(new{jsonrpc="2.0",method="notifications/initialized"},0);
        if(tool==null)return await Send(new{jsonrpc="2.0",id=2,method="tools/list",@params=new{}},2);
        return await Send(new{jsonrpc="2.0",id=2,method="tools/call",@params=new{name=tool,arguments=args}},2);
    }
}
