using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace RelayDesk;

internal static class AccountServices{
    static readonly HttpClient Network=new(new SocketsHttpHandler{
        AllowAutoRedirect=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.All,
        ConnectTimeout=TimeSpan.FromSeconds(12),PooledConnectionLifetime=TimeSpan.FromMinutes(4)
    }){Timeout=Timeout.InfiniteTimeSpan};

    internal static HttpRequestMessage Auth(Connection c,string url,string agreedBase,HttpMethod method){
        if(c.BaseUrl.TrimEnd('/')!=agreedBase||!url.StartsWith(agreedBase+"/",StringComparison.Ordinal))
            throw new ArgumentException("This connection does not use the provider's expected API address.");
        if(string.IsNullOrWhiteSpace(c.Key)||c.Key.Any(ch=>ch is <'!' or >'~'))throw new ArgumentException("Enter a valid API key first.");
        var req=new HttpRequestMessage(method,url);
        req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",c.Key);
        return req;
    }
    internal static async Task<HttpResponseMessage> Fetch(HttpRequestMessage req,CancellationToken token){
        try{
            var res=await Network.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
            if(res.IsSuccessStatusCode)return res;
            var code=(int)res.StatusCode;res.Dispose();
            string remedy=code switch{
                401 or 403=>"Check the key, permissions or account eligibility.",
                429=>"Check your provider's rate limit or credit balance.",
                400 or 404=>"Check the selected model and request format.",
                402=>"Check your provider credit balance.",
                >=300 and <400=>"Redirect refused. Check the provider address.",
                _=>"The provider did not complete the request. Retry later."
            };
            throw new InvalidOperationException($"HTTP {code}. {remedy}");
        }catch(HttpRequestException){throw new HostOfflineException("Could not contact the provider. Check your connection.");}
    }
    internal static async Task<string> Usage(Connection c,CancellationToken ct){
        if(Providers.IsCli(c.Kind))return await Providers.UsageAsync(c.Kind,ct);
        if(c.Kind=="DeepSeek"&&c.BaseUrl.TrimEnd('/')=="https://api.deepseek.com/v1")
            c=c with {BaseUrl="https://api.deepseek.com"};
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(16));
        var token=timeout.Token;
        using var request=c.Kind switch{
            "OpenRouter"=>Auth(c,"https://openrouter.ai/api/v1/key","https://openrouter.ai/api/v1",HttpMethod.Get),
            "DeepSeek"=>Auth(c,"https://api.deepseek.com/user/balance","https://api.deepseek.com",HttpMethod.Get),
            _=>throw new InvalidOperationException("View usage in your provider dashboard.")
        };
        using var response=await Fetch(request,token);
        using var doc=await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(token),cancellationToken:token);
        return FormatUsage(c.Kind,doc.RootElement);
    }
    internal static string FormatUsage(string kind,JsonElement root){
        if(kind=="OpenRouter"&&root.TryGetProperty("data",out var data)){
            string value(string field)=>data.TryGetProperty(field,out var v)&&v.ValueKind==JsonValueKind.Number&&v.TryGetDecimal(out var n)?n.ToString("0.00##",CultureInfo.InvariantCulture):"—";
            return "Key usage in USD   ·   Today "+value("usage_daily")+"   ·   This month "+value("usage_monthly")+"   ·   Total "+value("usage")+"   ·   Limit remaining "+value("limit_remaining");
        }
        if(kind=="DeepSeek"&&root.TryGetProperty("balance_infos",out var wallets)&&wallets.ValueKind==JsonValueKind.Array){
            var items=new List<string>();
            foreach(var wallet in wallets.EnumerateArray()){
                if(wallet.TryGetProperty("currency",out var currency)&&currency.ToString() is "CNY" or "USD"&&
                   wallet.TryGetProperty("total_balance",out var sum)&&decimal.TryParse(sum.ToString(),NumberStyles.Number,CultureInfo.InvariantCulture,out var amount))
                    items.Add(currency+" "+amount.ToString("0.00##",CultureInfo.InvariantCulture));
            }
            if(items.Count>0)return "Available balance   ·   "+string.Join("   /   ",items);
        }
        return "Usage was not reported. Check the provider dashboard.";
    }
    static string Base64Url(byte[] bytes)=>Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_');
    internal static async Task<string> OpenRouterLogin(CancellationToken ct){
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(4));
        var token=timeout.Token;
        var verifier=Base64Url(RandomNumberGenerator.GetBytes(48));
        var challenge=Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        // Random path binds the local return to this sign-in. The verifier never enters a URL.
        var path="/connect/"+Base64Url(RandomNumberGenerator.GetBytes(24));
        var builder=WebApplication.CreateSlimBuilder(new WebApplicationOptions{Args=[],ContentRootPath=AppContext.BaseDirectory,EnvironmentName="Production"});
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(o=>{o.AddServerHeader=false;o.Listen(IPAddress.Loopback,0);o.Limits.MaxRequestBodySize=0;o.Limits.MaxRequestHeadersTotalSize=16384;});
        await using var server=builder.Build();
        var received=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        int port=0;
        server.Run(async ctx=>{
            var request=ctx.Request;
            var response=ctx.Response;
            response.Headers.CacheControl="no-store";
            response.Headers["Content-Security-Policy"]="default-src 'none'; frame-ancestors 'none'";
            response.Headers["Referrer-Policy"]="no-referrer";
            if(!HttpMethods.IsGet(request.Method)||request.Path!=path||request.Host.Host!="localhost"||request.Host.Port!=port||
                ctx.Connection.RemoteIpAddress is not IPAddress source||!IPAddress.IsLoopback(source)){response.StatusCode=404;return;}
            var code=request.Query["code"];
            if(code.Count!=1||string.IsNullOrWhiteSpace(code[0])||code[0]!.Length>2048){
                response.StatusCode=400;await response.WriteAsync("Sign-in cancelled. Return to RelayDesk.");
                received.TrySetException(new InvalidOperationException("OpenRouter did not authorise this connection."));return;
            }
            await response.WriteAsync("Return to RelayDesk to finish connecting. This window may be closed.");
            received.TrySetResult(code[0]!);
        });
        await server.StartAsync(token);
        string result;
        try{
            port=new Uri(server.Urls.Single()).Port;
            var callback=Uri.EscapeDataString($"http://localhost:{port}{path}");
            token.ThrowIfCancellationRequested();
            Process.Start(new ProcessStartInfo($"https://openrouter.ai/auth?callback_url={callback}&code_challenge={challenge}&code_challenge_method=S256&key_label=RelayDesk"){UseShellExecute=true});
            result=await received.Task.WaitAsync(token);
        }finally{
            using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await server.StopAsync(stop.Token);
        }
        using var post=new HttpRequestMessage(HttpMethod.Post,"https://openrouter.ai/api/v1/auth/keys"){
            Content=JsonContent.Create(new{code=result,code_verifier=verifier,code_challenge_method="S256"})
        };
        using var res=await Fetch(post,token);
        using var doc=await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(token),cancellationToken:token);
        if(!doc.RootElement.TryGetProperty("key",out var key)||key.ValueKind!=JsonValueKind.String||string.IsNullOrWhiteSpace(key.GetString()))
            throw new InvalidOperationException("The provider did not return a usable key.");
        return key.GetString()!;
    }
}

internal static class GrokApi{
    internal const string Endpoint="https://api.grok.com/v1";
    internal static async Task<List<string>> ModelsAsync(Connection c,CancellationToken ct){
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));var token=deadline.Token;
        using var request=AccountServices.Auth(c,Endpoint+"/models",Endpoint,HttpMethod.Get);
        using var response=await AccountServices.Fetch(request,token);
        using var doc=await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(token),cancellationToken:token);
        if(!doc.RootElement.TryGetProperty("data",out var data)||data.ValueKind!=JsonValueKind.Array)throw new InvalidDataException("Enter a Grok model ID manually.");
        return data.EnumerateArray().Select(x=>Text(x,"id")).Where(x=>x!=""&&x.Length<300).Distinct().OrderBy(x=>x).ToList();
    }
    internal static object RequestBody(Connection c,string instructions,List<Turn> turns){
        if(string.IsNullOrWhiteSpace(c.Model))throw new ArgumentException("Choose a Grok model.");
        var input=new List<object>();
        if(instructions!="")input.Add(new{role="system",content=instructions});
        foreach(var t in turns){
            if(t.Role is not ("assistant" or "user"))throw new ArgumentException("Unknown role.");
            if(t.Image==null)input.Add(new{role=t.Role,content=t.Text});
            else{
                if(t.Role!="user")throw new ArgumentException("Images belong on user messages.");
                input.Add(new{role="user",content=new object[]{new{type="input_text",text=t.Text},new{type="input_image",image_url="data:image/png;base64,"+Convert.ToBase64String(t.Image)}}});
            }
        }
        return new{model=c.Model,store=false,stream=true,input};
    }
    static string Text(JsonElement obj,string field)=>obj.ValueKind==JsonValueKind.Object&&obj.TryGetProperty(field,out var item)&&item.ValueKind==JsonValueKind.String?item.GetString()!:"";
    internal static async Task<string> ChatAsync(Connection c,string system,List<Turn> messages,Action<string> onDelta,CancellationToken ct){
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);deadline.CancelAfter(TimeSpan.FromMinutes(15));var token=deadline.Token;
        using var request=AccountServices.Auth(c,Endpoint+"/responses",Endpoint,HttpMethod.Post);
        request.Content=JsonContent.Create(RequestBody(c,system,messages));
        using var response=await AccountServices.Fetch(request,token);
        c.Observe?.Invoke(response.Headers);
        return await Parse(response.Content,onDelta,token);
    }
    internal static async Task<string> Parse(HttpContent body,Action<string> emit,CancellationToken token){
        var output=new StringBuilder();
        bool finished=false;
        void Add(string value){if(value.Length>0){output.Append(value);emit(value);}}
        void Complete(JsonElement response){
            if(Text(response,"status") is "incomplete" or "cancelled" or "failed")throw new InvalidDataException("Grok stopped before completing its response.");
            if(output.Length==0&&response.TryGetProperty("output",out var messages)&&messages.ValueKind==JsonValueKind.Array)
                foreach(var message in messages.EnumerateArray())
                    if(Text(message,"type")=="message"&&message.TryGetProperty("content",out var content)&&content.ValueKind==JsonValueKind.Array)
                        foreach(var part in content.EnumerateArray())Add(Text(part,"type")=="refusal"?Text(part,"refusal"):Text(part,"text"));
            finished=true;
        }
        using var stream=await body.ReadAsStreamAsync(token);
        if(body.Headers.ContentType?.MediaType=="application/json"){
            using var doc=await JsonDocument.ParseAsync(stream,cancellationToken:token);Complete(doc.RootElement);
        }else{
            using var reader=new StreamReader(stream);
            while(await reader.ReadLineAsync(token) is string line){
                if(!line.StartsWith("data:",StringComparison.Ordinal))continue;
                var payload=line[5..].Trim();
                if(payload=="[DONE]")break;
                if(payload.Length==0)continue;
                using var doc=JsonDocument.Parse(payload);var ev=doc.RootElement;
                switch(Text(ev,"type")){
                    case "response.output_text.delta":case "response.refusal.delta":Add(Text(ev,"delta"));break;
                    case "response.completed":Complete(ev.TryGetProperty("response",out var data)?data:ev);break;
                    case "error":case "response.failed":case "response.incomplete":throw new InvalidOperationException("Grok did not complete the request. Check the model and input limits.");
                }
                if(finished)break;
            }
        }
        if(!finished||output.Length==0)throw new InvalidDataException("Grok returned no complete text response. Check your access to this model.");
        return output.ToString();
    }
}
