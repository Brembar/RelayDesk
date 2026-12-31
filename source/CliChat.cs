using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace RelayDesk;

public static partial class Providers
{
    public static bool IsCli(string kind) => kind is "Claude CLI" or "Codex CLI" or "Google CLI" or "Grok CLI";
    public static bool Installed(string kind) => IsCli(kind) && CliSetup.Executable(kind) != null;
    public static void Login(string kind) => CliSetup.Login(kind);

    // Use each CLI's own authenticated transport. No prompt or credential goes
    // into the command line. Isolated cwd and CLI tool policies complement,
    // but cannot replace, Windows access controls or provider-managed policy.
    static async Task<T> RunCliAsync<T>(string kind, List<string> args, int seconds,
        Func<Process, CancellationToken, Task<T>> handle, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!IsCli(kind)) throw new ArgumentException("Choose a supported CLI.");
        var start = CliSetup.Start(kind);
        start.UseShellExecute = false;
        start.CreateNoWindow = start.RedirectStandardInput = start.RedirectStandardOutput = start.RedirectStandardError = true;
        start.StandardInputEncoding = start.StandardOutputEncoding = new UTF8Encoding(false);
        start.Environment["NO_COLOR"] = "1";
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(seconds));
        var token = deadline.Token;
        var workspace = Directory.CreateTempSubdirectory("RelayDesk-");
        start.WorkingDirectory = workspace.FullName;
        try
        {
            using var run = Process.Start(start) ?? throw new InvalidOperationException($"Could not start {kind}.");
            void Stop()
            {
                try { if (!run.HasExited) run.Kill(entireProcessTree:true); }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }
            using var cancel = token.Register(Stop);
            var diagnostics = run.StandardError.BaseStream.CopyToAsync(Stream.Null,token);
            try
            {
                var result = await handle(run,token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return result;
            }
            catch (Exception) when (token.IsCancellationRequested) { throw new OperationCanceledException(token); }
            catch (Exception e) when(e is IOException or JsonException)
            {
                throw new InvalidOperationException($"{kind} did not return a usable response. Check the installed version and sign in again.");
            }
            finally
            {
                Stop();
                try { await diagnostics.WaitAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false); } catch { }
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"{kind} timed out. Check its sign-in window and try again.");
        }
        finally
        {
            try { workspace.Delete(recursive:false); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    static async Task<string> OneShotAsync(Process p,string input,CancellationToken ct)
    {
        var answer = p.StandardOutput.ReadToEndAsync(ct);
        if (input.Length > 0) await p.StandardInput.WriteAsync(input.AsMemory(),ct).ConfigureAwait(false);
        p.StandardInput.Close();
        await Task.WhenAll(p.WaitForExitAsync(ct),answer).ConfigureAwait(false);
        var result=(await answer.ConfigureAwait(false)).Trim();
        if(p.ExitCode!=0||result.Length==0)
            throw new InvalidOperationException($"The CLI returned no usable reply (exit {p.ExitCode}). Check sign-in, model access and CLI version.");
        return result;
    }

    internal static bool ModelName(string value) => value.Length is >0 and <=128 &&
        char.IsAsciiLetterOrDigit(value[0]) &&
        value.All(ch=>char.IsAsciiLetterOrDigit(ch)||"-_./:[] +()".Contains(ch));

    internal static List<string> ChatArguments(Connection c)
    {
        var model = c.Model.Trim();
        if(model.Length>0&&!ModelName(model))throw new ArgumentException("Enter just the model name, or leave the field blank for the default.");
        var effort=c.Effort.Trim().ToLowerInvariant();
        if(effort is not ("" or "default" or "low" or "medium" or "high"))throw new ArgumentException("Choose default, low, medium or high reasoning effort.");
        List<string> args=[];
        switch(c.Kind)
        {
            case "Claude CLI":
                args.AddRange(["-p","--restricted","--safe-mode","--disable-slash-commands","--no-chrome",
                    "--strict-mcp-config","--tools","","--disallowedTools","mcp__*","--permission-mode","dontAsk",
                    "--no-session-persistence","--output-format","text","--max-turns","1"]);
                break;
            case "Codex CLI":
                args.AddRange(["exec","--sandbox","read-only","--ignore-user-config","--ephemeral","--skip-git-repo-check",
                    "--color","never","-c","approval_policy=\"never\"","-c","web_search=\"disabled\"",
                    "-c","project_doc_max_bytes=0","-c","skills.bundled.enabled=false","-c","skills.include_instructions=false",
                    "-c","plugins._default.enabled=false","-c","mcp_servers={}"]);
                foreach(var f in new[]{"shell_tool","shell_snapshot","apps","plugins","remote_plugin","hooks","view_image",
                    "multi_agent","memories","goals","code_mode.enabled","request_permissions_tool","skill_mcp_dependency_install"})
                    args.AddRange(["-c",$"features.{f}=false"]);
                break;
            case "Google CLI":
                string policy=JsonSerializer.Serialize(new{
                    modelProvider="",toolPermission="strict",allowNonWorkspaceAccess=false,enableTerminalSandbox=true,
                    permissions=new{deny=new[]{"read_file(*)","write_file(*)","read_url(*)","execute_url(*)","download_url(*)","command(*)","mcp(*)"}}
                });
                args.AddRange(["--no-server","--input-format","stream-json","--output-format","stream-json","--mode","plan",
                    "--disable-slash-commands","--sandbox","--settings",policy,"--print-timeout","14m"]);
                break;
            case "Grok CLI":
                args.AddRange(["--no-auto-update","--no-plan","--no-subagents","--no-memory","--disable-web-search",
                    "--permission-mode","dontAsk","--sandbox","strict","--tools","","--max-turns","1"]);
                foreach(string tool in new[]{"Bash","Edit","Read","Grep","MCPTool","WebFetch","WebSearch"})
                    args.AddRange(["--deny",tool]);
                break;
            default: throw new ArgumentException("Choose a supported CLI.");
        }
        if(effort is not ("" or "default")){
            if(c.Kind=="Codex CLI")args.AddRange(["-c",$"model_reasoning_effort=\"{effort}\""]);
            else args.AddRange(["--effort",effort]);
        }
        if(model.Length>0)args.AddRange(["--model",model]);
        if(c.Kind=="Codex CLI")args.Add("-");
        if(c.Kind=="Grok CLI")args.AddRange(["agent","stdio"]);
        return args;
    }

    static async Task<string> CliReply(Connection c,string system,List<Turn> messages,Action<string> onDelta,CancellationToken ct)
    {
        if(messages.Any(t=>t.Image is {Length:>0}))throw new ArgumentException($"{c.Kind} is text only here. Remove the image or choose a vision API.");
        var args=ChatArguments(c);
        var prompt="Respond to the latest user turn using only the conversation below. Text only. Do not use tools, browse, open files or run commands.\n"+
            JsonSerializer.Serialize(new{instructions=system,messages=messages.Select(m=>new{m.Role,m.Text})});
        if(c.Kind=="Grok CLI")return await GrokRpcAsync(args,prompt,onDelta,ct).ConfigureAwait(false);
        var input=c.Kind=="Google CLI"?JsonSerializer.Serialize(new{@event="user",message=new{content=prompt}})+"\n":prompt;
        var answer=await RunCliAsync(c.Kind,args,900,(p,t)=>OneShotAsync(p,input,t),ct).ConfigureAwait(false);
        if(c.Kind=="Google CLI")answer=GoogleReply(answer);
        onDelta(answer);
        return answer;
    }

    internal static string GoogleReply(string ndjson)
    {
        foreach(var line in ndjson.Split('\n',StringSplitOptions.RemoveEmptyEntries))
        {
            if(!line.TrimStart().StartsWith('{'))continue;
            using var doc=JsonDocument.Parse(line);
            if(StringField(doc.RootElement,"event")!="result")continue;
            var result=Field(doc.RootElement,"result");
            var text=StringField(result,"response").Trim();
            if(StringField(result,"status")=="SUCCESS"&&text!="")return text;
            break;
        }
        throw new InvalidOperationException("Antigravity returned no completed answer. Check your Google sign-in and model, or try the Gemini API.");
    }

    // Both ACP and Codex use one message per line. The client advertises no
    // local capabilities, rejects all inbound requests and never runs tools.
    static async Task<JsonElement> RpcAsync(Process p,object request,int id,Action<string>? delta,CancellationToken ct)
    {
        await p.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request).AsMemory(),ct).ConfigureAwait(false);
        await p.StandardInput.FlushAsync(ct).ConfigureAwait(false);
        JsonElement result=default;
        while(true)
        {
            // ACP can flush a final text chunk immediately after the prompt
            // result. Wait for a short quiet interval before closing its pipe.
            string? line;
            if(result.ValueKind==JsonValueKind.Undefined)
                line=await p.StandardOutput.ReadLineAsync(ct).ConfigureAwait(false);
            else
            {
                using var quiet=CancellationTokenSource.CreateLinkedTokenSource(ct);
                quiet.CancelAfter(300);
                try{line=await p.StandardOutput.ReadLineAsync(quiet.Token).ConfigureAwait(false);}
                catch(OperationCanceledException)when(!ct.IsCancellationRequested){return result;}
            }
            if(line==null)break;
            if(!line.TrimStart().StartsWith('{'))continue;
            using var doc=JsonDocument.Parse(line);
            var root=doc.RootElement;var msgId=Field(root,"id");
            if(StringField(root,"method") is { Length:>0 } method)
            {
                if(msgId.ValueKind is JsonValueKind.String or JsonValueKind.Number)
                    throw new InvalidOperationException("The CLI requested an unsupported action. RelayDesk only accepts text replies.");
                if(method=="session/update"){
                    var update=Field(Field(root,"params"),"update");
                    var type=StringField(update,"sessionUpdate");
                    if(type is "tool_call" or "tool_call_update")throw new InvalidOperationException("The CLI requested a tool in a text-only session.");
                    if(type=="agent_message_chunk"&&StringField(Field(update,"content"),"text") is {Length:>0} chunk)delta?.Invoke(chunk);
                }
                continue;
            }
            if(msgId.ValueKind!=JsonValueKind.Number||!msgId.TryGetInt32(out int value)||value!=id)continue;
            if(Field(root,"error").ValueKind==JsonValueKind.Object)
                throw new InvalidOperationException("The CLI declined this request. Check sign-in, account access and CLI version.");
            var response=Field(root,"result");
            if(response.ValueKind==JsonValueKind.Undefined)throw new IOException("Missing RPC result.");
            result=response.Clone();
            if(id!=4||delta==null)return result;
        }
        if(result.ValueKind!=JsonValueKind.Undefined)return result;
        throw new IOException("CLI session ended.");
    }

    public static Task<string> GrokStatusAsync(CancellationToken ct) =>
        GrokRpcAsync(["--no-auto-update","agent","stdio"],null,null,ct);

    static Task<string> GrokRpcAsync(List<string> args,string? prompt,Action<string>? onDelta,CancellationToken ct)
        =>RunCliAsync("Grok CLI",args,prompt==null?25:900,async (p,t)=>{
            var output=new StringBuilder();
            Task<JsonElement> Call(int id,string method,object body)=>
                RpcAsync(p,new{jsonrpc="2.0",id,method,@params=body},id,chunk=>{if(id==4){output.Append(chunk);onDelta?.Invoke(chunk);}},t);
            var hello=await Call(1,"initialize",new{protocolVersion=1,clientCapabilities=new{}}).ConfigureAwait(false);
            var methods=Field(hello,"authMethods");
            if(methods.ValueKind!=JsonValueKind.Array||!methods.EnumerateArray().Any(x=>StringField(x,"id")=="cached_token")){
                if(prompt==null)return "Sign in to Grok Build.";
                throw new InvalidOperationException("Sign in to Grok Build first.");
            }
            // Official ACP method name. Only the executable accesses its session.
            await Call(2,"authenticate",new{methodId="cached_token",_meta=new{headless=true}}).ConfigureAwait(false);
            if(prompt==null)return "Signed in with Grok Build.";
            var session=await Call(3,"session/new",new{cwd=p.StartInfo.WorkingDirectory,mcpServers=Array.Empty<string>()}).ConfigureAwait(false);
            var sessionId=StringField(session,"sessionId");
            if(sessionId=="")throw new IOException("Missing ACP session.");
            var finish=await Call(4,"session/prompt",new{sessionId,prompt=new[]{new{type="text",text=prompt}}}).ConfigureAwait(false);
            if(StringField(finish,"stopReason") is not ("" or "end_turn")||output.ToString().Trim()=="")
                throw new InvalidOperationException("Grok Build did not complete a text reply. Check its version and selected model.");
            return output.ToString().Trim();
        },ct);

    static Task<JsonElement> CodexInfoAsync(bool quota,CancellationToken ct)=>
        RunCliAsync("Codex CLI",["app-server","--listen","stdio://"],30,async (p,t)=>{
            await RpcAsync(p,new{method="initialize",id=1,@params=new{clientInfo=new{name="relaydesk",title="RelayDesk",version="4.0.0-rc.1"}}},1,null,t).ConfigureAwait(false);
            await p.StandardInput.WriteLineAsync("{\"method\":\"initialized\",\"params\":{}}".AsMemory(),t).ConfigureAwait(false);
            return quota?await RpcAsync(p,new{method="account/rateLimits/read",id=2},2,null,t).ConfigureAwait(false):
                await RpcAsync(p,new{method="model/list",id=2,@params=new{limit=100,includeHidden=false}},2,null,t).ConfigureAwait(false);
        },ct);

    static async Task<List<string>> CliModelsAsync(string kind,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if(kind=="Claude CLI")return [];
        if(kind=="Codex CLI"){
            var result=await CodexInfoAsync(false,ct).ConfigureAwait(false);
            var data=Field(result,"data");
            return data.ValueKind==JsonValueKind.Array?data.EnumerateArray().Select(x=>StringField(x,"model") is {Length:>0} m?m:StringField(x,"id"))
                .Where(ModelName).Distinct(StringComparer.OrdinalIgnoreCase).ToList():[];
        }
        var reply=await RunCliAsync(kind,kind=="Grok CLI"?["--no-auto-update","models"]:["models"],30,(p,t)=>OneShotAsync(p,"",t),ct).ConfigureAwait(false);
        return CliCatalog(reply);
    }

    internal static List<string> CliCatalog(string reply){
        var labels=new List<string>();
        foreach(var raw in reply.Split('\n',StringSplitOptions.RemoveEmptyEntries)){
            // Match model IDs or short model display labels, not arbitrary CLI
            // diagnostics, URLs, or status and login messages.
            var line=Regex.Replace(raw,@"\x1b\[[0-9;]*[mK]","").Trim();
            var id=Regex.Match(line,@"(?:^|[\s|\u2500-\u25ff(])((?:grok|gpt|composer|claude|gemini|antigravity|o[1-9]|deepseek|qwen|kimi|glm)[-_.][a-z0-9][a-z0-9._:/\-]{0,89})(?=[\s|\u2500-\u25ff),]|$)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
            if(id.Success){labels.Add(id.Groups[1].Value);continue;}
            var label=Regex.Match(line,@"^(?:\W|\d+\.\s+)*(?<name>(?:Gemini|Claude|Grok|GPT|Composer)\s+[\w .()+-]{1,70}?)(?:\s{2,}|\t|[│|]|$)",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
            var value=label.Groups["name"].Value.Trim();
            if(label.Success&&ModelName(value)&&!value.Contains(" CLI",StringComparison.OrdinalIgnoreCase))labels.Add(value);
        }
        return labels.Distinct(StringComparer.OrdinalIgnoreCase).Take(150).ToList();
    }

    public static async Task<string> UsageAsync(string kind,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if(kind=="Codex CLI")return CodexQuota(await CodexInfoAsync(true,ct).ConfigureAwait(false));
        if(kind=="Google CLI"){
            var text=await RunCliAsync(kind,["usage"],30,(p,t)=>OneShotAsync(p,"",t),ct).ConfigureAwait(false);
            return GoogleQuota(text);
        }
        return "Usage unavailable from this CLI.";
    }
    internal static string CodexQuota(JsonElement result)
    {
        var limits=Field(result,"rateLimits");var rows=new List<string>();
        var plan=StringField(limits,"planType").ToLowerInvariant();
        if(plan is "plus" or "pro" or "free" or "go" or "team" or "enterprise" or "business" or "edu")rows.Add("ChatGPT "+plan);
        foreach(var label in new[]{"primary","secondary"}){
            var window=Field(limits,label);
            if(Field(window,"usedPercent") is {ValueKind:JsonValueKind.Number} percent&&percent.TryGetDecimal(out decimal used)&&used is >=0 and <=100){
                string duration=Field(window,"windowDurationMins") is {ValueKind:JsonValueKind.Number} m&&m.TryGetInt32(out int mins)&&mins>0?
                    mins%1440==0?$"{mins/1440}d":mins%60==0?$"{mins/60}h":$"{mins} min":label;
                string date=Field(window,"resetsAt") is {ValueKind:JsonValueKind.Number} d&&d.TryGetInt64(out long epoch)&&epoch is >0 and <253402300799?"   ·   resets "+DateTimeOffset.FromUnixTimeSeconds(epoch).LocalDateTime.ToString("dd MMM HH:mm"):"";
                rows.Add($"{duration}  {100-used:0.#}% left ({used:0.#}% used)"+date);
            }
        }
        return rows.Count==0?"Usage unavailable from this CLI.":string.Join("  ·  ",rows);
    }
    internal static string GoogleQuota(string text){
        var rows=new List<string>();
        foreach(string line in text.Split('\n')){
            var percentage=Regex.Match(line,@"(?<![\d.])(?:100|\d{1,2})(?:\.\d{1,2})?%");
            if(!percentage.Success)continue;
            string group=line.Contains("Gemini",StringComparison.OrdinalIgnoreCase)?"Gemini":
                line.Contains("Claude",StringComparison.OrdinalIgnoreCase)?"Claude":
                line.Contains("GPT",StringComparison.OrdinalIgnoreCase)?"GPT":"Quota";
            string period=Regex.IsMatch(line,"weekly|7 ?d",RegexOptions.IgnoreCase)?" weekly":Regex.IsMatch(line,"5 ?h",RegexOptions.IgnoreCase)?" 5h":"";
            if(!decimal.TryParse(percentage.Value.TrimEnd('%'),System.Globalization.NumberStyles.AllowDecimalPoint,System.Globalization.CultureInfo.InvariantCulture,out decimal pct)||pct>100)continue;
            if(Regex.Matches(line,@"\d+(?:\.\d+)?%").Count!=1)continue;
            bool left=Regex.IsMatch(line,@"\b(left|available|remaining)\b",RegexOptions.IgnoreCase);
            bool used=Regex.IsMatch(line,@"\b(used|consumed|spent)\b",RegexOptions.IgnoreCase);
            if(used==left)continue;
            rows.Add(group+period+"  "+(used?100-pct:pct).ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)+"% remaining");
        }
        return rows.Count==0?"Usage unavailable from this CLI.":string.Join("  ·  ",rows.Take(8));
    }
}
