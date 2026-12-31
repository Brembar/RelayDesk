using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
namespace RelayDesk;
public static partial class ChatGptAuth
{
    static async Task<T> Request<T>(Connection c,string path,object? body,Func<HttpContent,CancellationToken,Task<T>> reader,CancellationToken ct){
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(body==null?TimeSpan.FromSeconds(35):TimeSpan.FromMinutes(15));
        try{
            var credentials=await Credentials(c,deadline.Token).ConfigureAwait(false);
            using var stopped=CancellationTokenSource.CreateLinkedTokenSource(deadline.Token,credentials.stop);
            var token=stopped.Token;
            using var request=new HttpRequestMessage(body==null?HttpMethod.Get:HttpMethod.Post,Resource+path);
            request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",credentials.access);
            if(body!=null)request.Content=JsonContent.Create(body);
            using var response=await Client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
            if(body!=null)c.Observe?.Invoke(response.Headers);
            if(!response.IsSuccessStatusCode){
                JsonElement detail=default;
                try{detail=await ReadJson(response.Content,token).ConfigureAwait(false);}catch(JsonException){}
                string id=response.Headers.TryGetValues("x-request-id",out var values)?values.FirstOrDefault()??"":"";
                throw Problem(detail,(int)response.StatusCode,id);
            }
            return await reader(response.Content,token).ConfigureAwait(false);
        }catch(OperationCanceledException)when(!ct.IsCancellationRequested){throw new TimeoutException("The ChatGPT request timed out or the account signed out.");}
        catch(HttpRequestException){throw new InvalidOperationException("ChatGPT could not be reached. Check your connection.");}
        catch(JsonException){throw new InvalidOperationException("Unexpected ChatGPT response. Check plan access and try again.");}
    }
    static string SafeTag(string value)=>value.Length<=128&&value.All(ch=>char.IsAsciiLetterOrDigit(ch)||"._-[]".Contains(ch))?value:"";
    static InvalidOperationException Problem(JsonElement item,int status=0,string requestId=""){
        if(item.ValueKind==JsonValueKind.Object&&item.TryGetProperty("error",out var err))item=err;
        string code=SafeTag(Text(item,"code")),param=SafeTag(Text(item,"param"));
        var message=code switch{
            "subscription_sharing_user_not_eligible"=>"Your ChatGPT plan or workspace is not eligible for this connection.",
            "subscription_sharing_usage_limit_exceeded"=>"Usage limit reached. Manage usage in ChatGPT settings before continuing.",
            "subscription_sharing_usage_unavailable" or "subscription_sharing_user_unavailable"=>"ChatGPT could not check usage. Try again later.",
            "subscription_sharing_invalid_user"=>"The account could not be verified. Sign in to ChatGPT again.",
            "subscription_sharing_unsupported_capability"=>"This ChatGPT model or input is unsupported. Try another model or remove attachments.",
            _=>status switch{
                401=>"Check ChatGPT sign-in and plan permissions.",403=>"ChatGPT access is restricted for this account or workspace.",
                429=>"Manage usage in ChatGPT settings or try again later.",503=>"ChatGPT plan access is temporarily unavailable.",
                _=>"ChatGPT could not process this request. Check your model, input and plan access."
            }
        };
        return new InvalidOperationException(message+(status==0?"":" HTTP "+status)+(code==""?"":" · "+code)+(param==""?"":" · "+param)+(SafeTag(requestId)==""?"":" · "+requestId));
    }
    static Dictionary<string,string> Catalogue(JsonElement response){
        if(!response.TryGetProperty("models",out var models)||models.ValueKind!=JsonValueKind.Array)
            throw new InvalidOperationException("The ChatGPT plan model catalogue was unavailable. Review your account and plan access.");
        Dictionary<string,string> map=new(StringComparer.Ordinal);
        foreach(var item in models.EnumerateArray()){
            var slug=Text(item,"slug");var name=Text(item,"display_name");
            if(Text(item,"visibility")=="list"&&!string.IsNullOrWhiteSpace(slug))map.TryAdd(slug,name==""?slug:name);
        }
        return map;
    }
    public static Task<List<string>> ModelsAsync(Connection c,CancellationToken ct)=>Request(c,"/models",null,async(content,token)=>{
        var map=Catalogue(await ReadJson(content,token).ConfigureAwait(false));
        token.ThrowIfCancellationRequested();names[c.Key]=map;
        return map.Keys.ToList();
    },ct);
    static object Input(Turn t){
        if(t.Role is not ("assistant" or "user"))throw new ArgumentException("Unexpected conversation role.");
        if(t.Image is not {Length:>0})return new{role=t.Role,content=t.Text};
        if(t.Role!="user")throw new InvalidOperationException("Attach images to user messages only.");
        var parts=new List<object>();
        if(t.Text!="")parts.Add(new{type="input_text",text=t.Text});
        parts.Add(new{type="input_image",image_url="data:image/png;base64,"+Convert.ToBase64String(t.Image)});
        return new{role=t.Role,content=parts};
    }
    public static async Task<string> ChatAsync(Connection c,string system,List<Turn> messages,Action<string> onDelta,CancellationToken ct){
        var model=c.Model.Trim();
        if(model=="")model=(await ModelsAsync(c,ct).ConfigureAwait(false)).FirstOrDefault()??throw new InvalidOperationException("This ChatGPT account has no listed models.");
        var payload=new Dictionary<string,object>{["model"]=model,["input"]=messages.Select(Input).ToArray(),["store"]=false,["stream"]=true};
        if(!string.IsNullOrEmpty(system))payload["instructions"]=system;
        if(c.Effort is "low" or "medium" or "high")payload["reasoning"]=new{effort=c.Effort};
        return await Request(c,"/responses",payload,(content,token)=>ReadStream(content,onDelta,token),ct).ConfigureAwait(false);
    }
    static async Task<string> ReadStream(HttpContent content,Action<string> onDelta,CancellationToken ct){
        using var input=await content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var lines=new StreamReader(input,Encoding.UTF8);
        var output=new StringBuilder();
        while(await lines.ReadLineAsync(ct).ConfigureAwait(false) is string line){
            if(!line.StartsWith("data:",StringComparison.Ordinal))continue;
            var raw=line[5..].Trim();
            if(raw.Length==0||raw=="[DONE]")continue;
            using var json=JsonDocument.Parse(raw);
            var item=json.RootElement;
            switch(Text(item,"type")){
                case "response.output_text.delta":
                case "response.refusal.delta":
                    var t=Text(item,"delta");if(t.Length>0){output.Append(t);onDelta(t);}break;
                case "response.failed":case "error":throw Problem(item.TryGetProperty("response",out var r)?r:item);
                case "response.incomplete":throw new InvalidOperationException("ChatGPT returned an incomplete response.");
                case "response.completed":
                    if(output.Length==0)throw new InvalidOperationException("ChatGPT returned no text.");
                    return output.ToString();
            }
        }
        throw new InvalidOperationException("ChatGPT disconnected before the response completed.");
    }
}
