using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;

namespace RelayDesk;

// Public client for the locally hosted build. A paid/hosted service needs separate approval.
// https://developers.openai.com/siwc/token-sharing-open-source
// A connection carries a profile ID only. Credentials live exclusively in a per-user DPAPI vault.
public static partial class ChatGptAuth
{
    const string Issuer="https://auth.openai.com", Resource="https://api.openai.com/v1";
    const string StartId="dynamic_agent_client", Permission="chatgpt.tokens.use.direct";
    const string Scopes="openid profile email offline_access resource.invoke "+Permission;
    static readonly HttpClient Client=new(new SocketsHttpHandler{
        AllowAutoRedirect=false,UseCookies=false,ConnectTimeout=TimeSpan.FromSeconds(12),
        PooledConnectionLifetime=TimeSpan.FromMinutes(5)
    }){Timeout=Timeout.InfiniteTimeSpan};
    static readonly string Vault=Path.Combine(State.Folder,"ChatGPT");
    static readonly ConcurrentDictionary<string,Dictionary<string,string>> names=[];
    static readonly ConcurrentDictionary<string,CancellationTokenSource> active=[];
    static readonly object VaultLock=new();
    sealed class LoginRecord{
        public string Id{get;set;}="";
        public string ClientId{get;set;}="";
        public string Subject{get;set;}="";
        public string Email{get;set;}="";
        public string HostId{get;set;}="";
        public string IdToken{get;set;}="";
        public string Refresh{get;set;}="";
        public string Access{get;set;}="";
        public string Scope{get;set;}="";
        public long Expires{get;set;}
        public long Earliest{get;set;}
        public bool Plan=>Scope.Split(' ').Contains(Permission);
        public bool Usable=>Plan&&Access!=""&&(Expires>Now()||Refresh!="");
        public void Clear(){Access=Refresh=IdToken=Scope="";Expires=Earliest=0;}
    }
    static long Now()=>DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    static string Text(JsonElement e,string name)=>e.ValueKind==JsonValueKind.Object&&e.TryGetProperty(name,out var s)&&s.ValueKind==JsonValueKind.String?s.GetString()??"":"";
    static long Number(JsonElement e,string name)=>e.TryGetProperty(name,out var s)&&s.ValueKind==JsonValueKind.Number&&s.TryGetInt64(out var n)?n:0;
    static string Enc(byte[] bytes)=>WebEncoders.Base64UrlEncode(bytes);
    static string RandomValue()=>Enc(RandomNumberGenerator.GetBytes(32));
    static string PathFor(string id){
        if(!Guid.TryParseExact(id,"N",out var guid)||guid.ToString("N")!=id)throw new InvalidOperationException("Select a saved ChatGPT account or add a new one.");
        return Path.Combine(Vault,id+".dat");
    }
    static void Atomic(string path,string data){
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(tmp,data);File.Move(tmp,path,true);}finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    static string Host(){
        lock(VaultLock){
            Directory.CreateDirectory(Vault);
            var path=Path.Combine(Vault,"host-id");
            if(!File.Exists(path)){
                try{using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                    file.Write(Encoding.ASCII.GetBytes("urn:uuid:"+Guid.NewGuid().ToString("D")));}catch(IOException)when(File.Exists(path)){}
            }
            var host=File.ReadAllText(path);
            if(!host.StartsWith("urn:uuid:",StringComparison.Ordinal)||!Guid.TryParseExact(host[9..],"D",out _))
                throw new InvalidOperationException("The saved RelayDesk host ID is invalid.");
            return host;
        }
    }
    static LoginRecord? Read(string id){
        lock(VaultLock){
            var file=PathFor(id);
            if(!File.Exists(file))return null;
            try{
                var rec=JsonSerializer.Deserialize<LoginRecord>(Providers.Unseal(File.ReadAllText(file)));
                if(rec?.Id!=id||rec.Subject==""||rec.ClientId==""||rec.ClientId==StartId)throw new InvalidDataException();
                return rec;
            }catch(Exception){throw new InvalidOperationException("Windows could not read this ChatGPT registration. Remove it and sign in again.");}
        }
    }
    static void Store(LoginRecord rec){
        lock(VaultLock)Atomic(PathFor(rec.Id),Providers.Seal(JsonSerializer.Serialize(rec)));
    }
    static FileStream Lease(string id){
        string path=PathFor(id)+".guard";
        Directory.CreateDirectory(Vault);
        return new FileStream(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
    }
    static async Task<FileStream> LockAsync(string id,CancellationToken ct){
        for(int n=0;;n++){
            ct.ThrowIfCancellationRequested();
            try{return Lease(id);}catch(IOException)when(n<300){await Task.Delay(100,ct).ConfigureAwait(false);}
        }
    }
    public static bool Connected(string accountId){try{return Read(accountId)?.Usable==true;}catch{return false;}}
    public static string Label(string accountId){
        try{
            var r=Read(accountId);if(r==null)return "Not signed in";
            var who=(r.Email==""?"ChatGPT":r.Email)+" · "+r.Id[..6];
            return who+" · "+(r.Usable?"ChatGPT plan":r.IdToken!=""&&!r.Plan?"Plan access disabled":"Sign in again");
        }catch{return "Account unavailable";}
    }
    public static bool TakeWelcome(string accountId){
        if(!Connected(accountId))return false;
        try{using var file=new FileStream(Path.Combine(Vault,"welcome-seen"),FileMode.CreateNew,FileAccess.Write);return true;}
        catch(IOException){return false;}
    }
    public static string ModelName(string accountId,string slug)=>names.TryGetValue(accountId,out var list)?list.GetValueOrDefault(slug,slug):slug;
    static void CancelActive(string id){
        if(active.TryRemove(id,out var cts))cts.Cancel();
        names.TryRemove(id,out _);
    }
    public static void Forget(string accountId){
        using var lease=Lease(accountId);
        CancelActive(accountId);File.Delete(PathFor(accountId));
    }
    static async Task<JsonElement> ReadJson(HttpContent content,CancellationToken ct){
        await content.LoadIntoBufferAsync(2_097_152,ct).ConfigureAwait(false);
        return JsonSerializer.Deserialize<JsonElement>(await content.ReadAsByteArrayAsync(ct).ConfigureAwait(false));
    }
    static async Task<JsonElement> Discovery(CancellationToken ct){
        using var response=await Client.GetAsync(Issuer+"/.well-known/openid-configuration",HttpCompletionOption.ResponseHeadersRead,ct).ConfigureAwait(false);
        if(!response.IsSuccessStatusCode)throw new InvalidOperationException("ChatGPT sign-in discovery failed. Try again later.");
        var doc=await ReadJson(response.Content,ct).ConfigureAwait(false);
        if(Text(doc,"issuer")!=Issuer)throw new InvalidOperationException("Unexpected ChatGPT identity issuer.");
        return doc;
    }
    static Uri IdentityUrl(JsonElement doc,string field){
        if(!Uri.TryCreate(Text(doc,field),UriKind.Absolute,out var uri)||uri.GetLeftPart(UriPartial.Authority)!=Issuer||uri.UserInfo!=""||uri.Fragment!="")
            throw new InvalidOperationException("Unexpected ChatGPT identity service address.");
        return uri;
    }
    static (string subject,string email) ValidateIdentity(string jwt,JsonElement keys,string clientId,string? nonce){
        try{
            var parts=jwt.Split('.');
            if(parts.Length!=3)throw new InvalidDataException();
            var header=JsonSerializer.Deserialize<JsonElement>(WebEncoders.Base64UrlDecode(parts[0]));
            var alg=Text(header,"alg");var kid=Text(header,"kid");
            if(kid==""||alg is not ("RS256" or "ES256")||header.TryGetProperty("crit",out _))throw new InvalidDataException();
            var key=keys.GetProperty("keys").EnumerateArray().Single(k=>Text(k,"kid")==kid&&Text(k,"use") is "" or "sig"&&(Text(k,"alg")==""||Text(k,"alg")==alg));
            var signed=Encoding.ASCII.GetBytes(parts[0]+"."+parts[1]);
            var signature=WebEncoders.Base64UrlDecode(parts[2]);
            bool valid;
            if(alg=="RS256"&&Text(key,"kty")=="RSA"){
                using var rsa=RSA.Create();
                rsa.ImportParameters(new RSAParameters{Modulus=WebEncoders.Base64UrlDecode(Text(key,"n")),Exponent=WebEncoders.Base64UrlDecode(Text(key,"e"))});
                valid=rsa.KeySize>=2048&&rsa.VerifyData(signed,signature,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
            }else if(alg=="ES256"&&Text(key,"kty")=="EC"&&Text(key,"crv")=="P-256"){
                using var ec=ECDsa.Create(new ECParameters{Curve=ECCurve.NamedCurves.nistP256,
                    Q=new ECPoint{X=WebEncoders.Base64UrlDecode(Text(key,"x")),Y=WebEncoders.Base64UrlDecode(Text(key,"y"))}});
                valid=ec.VerifyData(signed,signature,HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            }else throw new InvalidDataException();
            if(!valid)throw new InvalidDataException();
            var claims=JsonSerializer.Deserialize<JsonElement>(WebEncoders.Base64UrlDecode(parts[1]));
            var audience=claims.GetProperty("aud");
            var azp=Text(claims,"azp");
            bool exact=audience.ValueKind==JsonValueKind.Array?
                audience.EnumerateArray().Any(a=>a.GetString()==clientId)&&(audience.GetArrayLength()==1||azp==clientId):audience.GetString()==clientId;
            if(!exact||azp!=""&&azp!=clientId||Text(claims,"iss")!=Issuer||Number(claims,"exp")<=Now()||
               Number(claims,"nbf")>Now()+60||Number(claims,"iat")>Now()+60||string.IsNullOrWhiteSpace(Text(claims,"sub"))||
               nonce!=null&&Text(claims,"nonce")!=nonce)throw new InvalidDataException();
            var email=Text(claims,"email");
            return (Text(claims,"sub"),email.Length<=254&&!email.Any(char.IsControl)?email:"");
        }catch(Exception){throw new InvalidOperationException("ChatGPT identity verification failed. No account was replaced.");}
    }
    internal static string ValidateCallback(string nonceState,string? original,string state,string issued,string code,string error){
        if(state!=nonceState||state.Length==0)throw new InvalidOperationException("ChatGPT sign-in state did not match. Start again.");
        if(error!="")throw new InvalidOperationException(error=="access_denied"?"ChatGPT access was declined.":"ChatGPT did not authorise this sign-in.");
        if(issued==""&&original!=null)issued=original;
        if(code==""||issued==""||issued==StartId||issued.Length>512||issued.Any(char.IsControl)||original!=null&&issued!=original)
            throw new InvalidOperationException("Incomplete or mismatched ChatGPT registration. No account was replaced.");
        return issued;
    }
    static async Task<(string code,string client,string callback)> Authorize(LoginRecord? old,string host,string verifier,string nonce,CancellationToken ct){
        var builder=WebApplication.CreateSlimBuilder(new WebApplicationOptions{Args=[],ContentRootPath=AppContext.BaseDirectory,EnvironmentName="Production"});
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k=>{k.AddServerHeader=false;k.Limits.MaxRequestBodySize=0;k.Limits.MaxConcurrentConnections=5;k.Listen(IPAddress.Loopback,0);});
        await using var app=builder.Build();
        var state=RandomValue();
        var complete=new TaskCompletionSource<(string code,string client)>(TaskCreationOptions.RunContinuationsAsynchronously);
        string callback="";
        app.Run(async ctx=>{
            var req=ctx.Request;var res=ctx.Response;
            res.Headers.CacheControl="no-store";res.Headers["Referrer-Policy"]="no-referrer";res.Headers["Content-Security-Policy"]="default-src 'none'; frame-ancestors 'none'";
            if(!HttpMethods.IsGet(req.Method)||req.Path!="/auth/callback"||req.Host.Value!=new Uri(callback).Authority||
               req.Query["state"].ToString()!=state||complete.Task.IsCompleted){res.StatusCode=400;return;}
            try{
                string code=req.Query["code"].ToString();
                string issued=ValidateCallback(state,old?.ClientId,req.Query["state"].ToString(),req.Query["client_id"].ToString(),code,req.Query["error"].ToString());
                await res.WriteAsync("Return to RelayDesk to finish sign-in. You can close this tab.");
                complete.TrySetResult((code,issued));
            }catch(InvalidOperationException e){res.StatusCode=400;complete.TrySetException(e);}
        });
        await app.StartAsync(ct).ConfigureAwait(false);
        try{
            callback=app.Urls.Single().TrimEnd('/')+"/auth/callback";
            var query=new Dictionary<string,string?>{
                ["client_id"]=old?.ClientId??StartId,["ext_agent_host_id"]=host,["response_type"]="code",
                ["redirect_uri"]=callback,["scope"]=Scopes,["resource"]=Resource,["state"]=state,["nonce"]=nonce,
                ["code_challenge_method"]="S256",["code_challenge"]=Enc(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))
            };
            if(old==null)query.Add("agent_name_hint","RelayDesk");
            else{
                if(old.IdToken!="")query.Add("id_token_hint",old.IdToken);
                if(old.IdToken!=""&&!old.Plan)query.Add("prompt","consent");
            }
            var uri=QueryHelpers.AddQueryString(Issuer+"/api/accounts/authorize",query);
            try{using var proc=Process.Start(new ProcessStartInfo(uri){UseShellExecute=true});}
            catch(Exception){throw new InvalidOperationException("Could not launch the default browser for ChatGPT sign-in.");}
            var response=await complete.Task.WaitAsync(ct).ConfigureAwait(false);
            return (response.code,response.client,callback);
        }finally{
            using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(3));
            try{await app.StopAsync(stop.Token).ConfigureAwait(false);}catch(OperationCanceledException){}
        }
    }
    public static async Task<string> LoginAsync(string accountId,CancellationToken ct){
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromMinutes(5));
        var token=deadline.Token;
        using var lease=await LockAsync(accountId,token).ConfigureAwait(false);
        var old=Read(accountId);string verifier=RandomValue(),nonce=RandomValue(),host=Host();
        if(old!=null&&old.HostId!=host)throw new InvalidOperationException("Select a new registration on this host.");
        try{
            var grant=await Authorize(old,host,verifier,nonce,token).ConfigureAwait(false);
            var reply=await Exchange(grant.client,new(){["grant_type"]="authorization_code",["code"]=grant.code,["code_verifier"]=verifier,["redirect_uri"]=grant.callback},token).ConfigureAwait(false);
            var doc=await Discovery(token).ConfigureAwait(false);
            using var jwks=await Client.GetAsync(IdentityUrl(doc,"jwks_uri"),HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
            if(!jwks.IsSuccessStatusCode)throw new InvalidOperationException("Could not verify the ChatGPT identity. Retry sign-in.");
            var keys=await ReadJson(jwks.Content,token).ConfigureAwait(false);
            var idToken=Text(reply,"id_token");
            var who=ValidateIdentity(idToken,keys,grant.client,nonce);
            if(old!=null&&old.Subject!=who.subject)throw new InvalidOperationException("This ChatGPT account differs from the selected registration. Add a new one.");
            var record=new LoginRecord{Id=accountId,ClientId=grant.client,Subject=who.subject,Email=who.email,HostId=host,IdToken=idToken};
            SetTokens(record,reply,false);
            token.ThrowIfCancellationRequested();Store(record);CancelActive(accountId);
            return Label(accountId);
        }catch(OperationCanceledException)when(!ct.IsCancellationRequested){throw new TimeoutException("ChatGPT sign-in timed out. Start again.");}
    }
    sealed class ExpiredSession():InvalidOperationException("Your ChatGPT session expired. Sign in again.");
    static async Task<JsonElement> Exchange(string issued,Dictionary<string,string> fields,CancellationToken ct){
        fields.Add("client_id",issued);fields.Add("resource",Resource);
        using var request=new HttpRequestMessage(HttpMethod.Post,Issuer+"/api/accounts/oauth/token"){Content=new FormUrlEncodedContent(fields)};
        using var response=await Client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct).ConfigureAwait(false);
        var result=await ReadJson(response.Content,ct).ConfigureAwait(false);
        if(!response.IsSuccessStatusCode){
            if(fields["grant_type"]=="refresh_token"&&Text(result,"error") is "invalid_grant" or "invalid_refresh_token" or "token_expired" or "refresh_token_expired" or "refresh_token_invalidated" or "refresh_token_reused")
                throw new ExpiredSession();
            throw new InvalidOperationException($"ChatGPT authorisation returned HTTP {(int)response.StatusCode}. Retry sign-in.");
        }
        return result;
    }
    static void SetTokens(LoginRecord r,JsonElement reply,bool refresh){
        var scope=Text(reply,"scope");
        if(scope!=""||!refresh)r.Scope=scope;
        var access=Text(reply,"access_token");var rotating=Text(reply,"refresh_token");
        long ttl=Number(reply,"expires_in");
        if(r.Plan&&(access==""||ttl<=0||ttl>86400||!Text(reply,"token_type").Equals("Bearer",StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("The ChatGPT token response was incomplete. Retry sign-in.");
        r.Access=access;r.Refresh=rotating;r.Expires=Now()+Math.Clamp(ttl,0,86400);
        r.Earliest=Number(reply,"earliest_refresh_at");
    }
    static async Task<(string access,CancellationToken stop)> Credentials(Connection c,CancellationToken ct){
        if(c.Kind!="ChatGPT"||c.BaseUrl.TrimEnd('/')!=Resource)throw new InvalidOperationException("Use the official ChatGPT provider and endpoint.");
        using var lease=await LockAsync(c.Key,ct).ConfigureAwait(false);
        var r=Read(c.Key);
        if(r==null||r.IdToken=="")throw new ExpiredSession();
        if(!r.Plan)throw new InvalidOperationException("Sign in again and enable ChatGPT plan usage or choose an API key connection.");
        if(r.Expires<=Now()+90&&r.Refresh!=""&&r.Earliest<=Now()){
            try{
                var json=await Exchange(r.ClientId,new(){["grant_type"]="refresh_token",["refresh_token"]=r.Refresh},ct).ConfigureAwait(false);
                SetTokens(r,json,true);Store(r);
            }catch(ExpiredSession){r.Clear();Store(r);CancelActive(c.Key);throw;}
        }
        if(!r.Plan||r.Access==""||r.Expires<=Now())throw new ExpiredSession();
        return (r.Access,active.GetOrAdd(c.Key,_=>new()).Token);
    }
    public static async Task<string> SignOutAsync(string accountId,CancellationToken ct){
        using var lease=await LockAsync(accountId,ct).ConfigureAwait(false);
        CancelActive(accountId);
        var r=Read(accountId);if(r==null)return "Already signed out.";
        bool confirmed=false;
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(15));
        try{
            for(int attempt=0;attempt<2&&r.Refresh!="";attempt++){
                try{
                    var doc=await Discovery(timeout.Token).ConfigureAwait(false);
                    using var payload=new FormUrlEncodedContent(new Dictionary<string,string>{
                        ["token"]=r.Refresh,["token_type_hint"]="refresh_token",["client_id"]=r.ClientId});
                    using var reply=await Client.PostAsync(IdentityUrl(doc,"revocation_endpoint"),payload,timeout.Token).ConfigureAwait(false);
                    confirmed=reply.StatusCode==HttpStatusCode.OK;
                    if(confirmed||(int)reply.StatusCode<500)break;
                }catch(HttpRequestException){}
                if(attempt==0)await Task.Delay(600,timeout.Token).ConfigureAwait(false);
            }
        }catch(Exception){}finally{r.Clear();Store(r);}
        return confirmed?"Signed out of ChatGPT.":"Signed out locally. Remote revocation was not confirmed. Disconnect RelayDesk in ChatGPT settings.";
    }
}
