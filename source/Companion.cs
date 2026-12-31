using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using static RelayDesk.View;
namespace RelayDesk;
internal partial class Desk{
    WebApplication? companion;
    X509Certificate2? certificate;
    string address="",pairCode="",phoneToken="",pairIp="";
    string pendingDevice="";
    int badPairs;
    DateTime expires;
    bool shareReplies;
    readonly Dictionary<string,string> phoneSchedules=[];
    static string PlanConsent(Project project,Plan plan)=>JsonSerializer.Serialize(new{plan.Id,plan.Team,plan.AgentId,plan.Prompt,project.Mode,project.Verify,project.Rules,project.Remember,project.Knowledge,project.Office.Preferences,project.Roster});
    DispatcherTimer? companionTimer;
    static bool LanIp(IPAddress ip){
        var b=ip.GetAddressBytes();
        return b.Length==4&&(b[0]==10||b[0]==192&&b[1]==168||b[0]==172&&b[1] is >=16 and <=31);
    }
    static List<string> LocalAddresses(){
        List<string> list=["127.0.0.1"];
        try{
            foreach(var n in NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up))
                foreach(var ip in n.GetIPProperties().UnicastAddresses.Where(a=>LanIp(a.Address)))list.Add(ip.Address.ToString());
        }catch(NetworkInformationException){}
        return list.Distinct().ToList();
    }
    void CompanionRefresh(){if(InSettings&&hubName=="Companion")OpenHub("Companion");}
    async Task StartCompanion(string bind){
        if(state.Hardware.Private||companion!=null||!LocalAddresses().Contains(bind))return;
        var ip=IPAddress.Parse(bind);
        try{
            using var key=RSA.Create(2048);
            var request=new CertificateRequest("CN=RelayDesk temporary companion",key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
            var san=new SubjectAlternativeNameBuilder();san.AddIpAddress(ip);
            request.CertificateExtensions.Add(san.Build());
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false,false,0,true));
            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection{new Oid("1.3.6.1.5.5.7.3.1")},true));
            using var temp=request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1),DateTimeOffset.UtcNow.AddHours(2));
            certificate=X509CertificateLoader.LoadPkcs12(temp.Export(X509ContentType.Pfx),null,X509KeyStorageFlags.UserKeySet);
            var builder=WebApplication.CreateSlimBuilder(new WebApplicationOptions{Args=[],ContentRootPath=AppContext.BaseDirectory,EnvironmentName="Production"});
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(k=>{
                k.AddServerHeader=false;k.Limits.MaxRequestBodySize=4096;k.Limits.MaxConcurrentConnections=12;
                k.Limits.RequestHeadersTimeout=TimeSpan.FromSeconds(8);
                k.Listen(ip,0,o=>o.UseHttps(certificate));
            });
            var app=builder.Build();companion=app;
            pairCode=RandomNumberGenerator.GetInt32(10000000,100000000).ToString();
            badPairs=0;expires=DateTime.UtcNow.AddMinutes(10);
            var owner=project;
            app.Run(async ctx=>{
                var req=ctx.Request;var res=ctx.Response;
                res.Headers.CacheControl="no-store";
                res.Headers["Content-Security-Policy"]="default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; connect-src 'self'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'";
                res.Headers["X-Content-Type-Options"]="nosniff";
                var ipRemote=ctx.Connection.RemoteIpAddress;
                if(ipRemote==null||!(LanIp(ipRemote)||IPAddress.IsLoopback(ipRemote))||req.Host.Host!=bind){res.StatusCode=403;return;}
                if(req.Path=="/"&&HttpMethods.IsGet(req.Method)){
                    res.ContentType="text/html; charset=utf-8";await res.WriteAsync(PhoneHtml);return;
                }
                if(req.Path!="/api"||!HttpMethods.IsPost(req.Method)||req.Headers["X-Relay"]!="1"||
                    (req.Headers.Origin.Count!=0&&req.Headers.Origin.ToString()!=address)){res.StatusCode=403;return;}
                PhoneRequest? data;
                try{data=await req.ReadFromJsonAsync<PhoneRequest>(ctx.RequestAborted);}catch{res.StatusCode=400;return;}
                if(data==null){res.StatusCode=400;return;}
                var response=await Dispatcher.InvokeAsync(()=>PhoneAction(app,owner,ipRemote.ToString(),data));
                await res.WriteAsJsonAsync(response);
            });
            await app.StartAsync();
            if(app!=companion)return;
            address=app.Urls.First().TrimEnd('/');
            companionTimer=new(){Interval=TimeSpan.FromSeconds(2)};
            companionTimer.Tick+=(_,_)=>{
                if(state.Hardware.Private||DateTime.UtcNow>=expires){StopCompanion();CompanionRefresh();}
            };companionTimer.Start();CompanionRefresh();
        }catch(Exception ex){StopCompanion();if(App.Testing)throw;Alert("Companion could not start. "+ex.Message);}
    }
    record PhoneRequest(string Action,string? Value,string? Token);
    object PhoneAction(WebApplication app,Project owner,string ip,PhoneRequest request){
        if(companion!=app||closing||owner!=project||state.Hardware.Private||DateTime.UtcNow>=expires)return new{error="Session ended."};
        if(request.Action=="pair"){
            if(pendingDevice!=""||phoneToken!=""||badPairs>=5||request.Value!=pairCode){
                if(++badPairs>=5&&phoneToken=="")StopCompanion();
                return new{error="Pairing unavailable. Check RelayDesk."};
            }
            pendingDevice=ip;
            try{
                if(!Ask("Allow the device at "+ip+" to see task names and status, see mission progress, pause or cancel work, mark task results reviewed and submit drafts for "+owner.Name+" for one hour?"+(shareReplies?" It will also receive recent replies.":"")+(phoneSchedules.Count>0?" It can start each approved local schedule once.":"")))return new{error="Pairing declined."};
                if(companion!=app||state.Hardware.Private||project!=owner)return new{error="Session ended."};
                pairIp=ip;phoneToken=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));pairCode="";
                expires=DateTime.UtcNow.AddHours(1);CompanionRefresh();return new{token=phoneToken};
            }finally{pendingDevice="";}
        }
        if(phoneToken.Length==0||ip!=pairIp||request.Token!=phoneToken)return new{error="Pair the device first."};
        if(request.Action=="draft"&&request.Value?.Trim() is {Length:>0 and <=1600} note){
            var draft=new Job{Name="Companion request",Draft=note,Active=owner.Roster[0].Id,Stage="Review"};
            owner.Tasks.Insert(0,draft);Log(owner,"New request from paired device");RenderTasks();Save();
        }
        if(request.Action=="stop")owner.Tasks.FirstOrDefault(x=>x.Id==request.Value)?.Running?.Cancel();
        if(request.Action is "pauseMission" or "stopMission"){
            var m=owner.Missions.FirstOrDefault(x=>x.Id==request.Value&&x.Run!=null);
            if(m==null)return new{error="Mission is no longer running."};
            m.Paused=true;
            if(request.Action=="stopMission")m.Run?.Cancel();
            MissionRefresh(owner,m);
        }
        if(request.Action=="start"){
            var plan=owner.Plans.FirstOrDefault(x=>x.Id==request.Value);
            if(plan==null||!phoneSchedules.TryGetValue(plan.Id,out var snapshot)||snapshot!=PlanConsent(owner,plan))return new{error="The plan has changed or is no longer approved."};
            if(state.PauseQueue||draining||AllTasks.Any(j=>j.Running!=null)||state.Hardware.PauseReason()!=null)return new{error="The PC is busy or paused."};
            phoneSchedules.Remove(plan.Id);
            var copy=new Plan{Name=plan.Name,Prompt=plan.Prompt,AgentId=plan.AgentId,Team=plan.Team};
            _=StartRemotePlan(owner,copy);
        }
        if(request.Action=="approve"&&owner.Tasks.FirstOrDefault(x=>x.Id==request.Value) is Job item&&item.Running==null&&item.Stage=="Review"&&!item.Interrupted&&item.Draft==""){
            item.Stage="Done";Log(owner,"Reviewed on companion   /   "+item.Name);Save();
        }
        return new{project=owner.Name,missions=owner.Missions.Take(20).Select((m,i)=>new{
            id=m.Id,name=m.Kind+" "+(i+1),active=m.Run!=null,total=m.Work.Count,finished=m.Work.Count(x=>x.Stage=="Done"),
            state=m.Verified?"Verified":m.Done?"Complete":m.Generated?"Evidence needed":m.Paused?"Paused":m.Run!=null?"Running":"Ready"
        }).ToArray(),plans=owner.Plans.Where(x=>phoneSchedules.ContainsKey(x.Id)).Select(x=>new{x.Id,x.Name}).ToArray(),tasks=owner.Tasks.Take(40).Select(x=>new{
            id=x.Id,name=x.Name,stage=x.Stage,running=x.Running!=null,
            review=x.Stage=="Review"&&!x.Interrupted&&x.Draft=="",
            text=shareReplies?string.Concat((x.Entries.LastOrDefault(e=>e.AgentId!=""&&!e.Pending&&!e.Note)?.Text??"").Take(2200)):""}).ToArray()};
    }
    async Task StartRemotePlan(Project owner,Plan plan){
        draining=true;
        try{await ExecutePlan(owner,plan);}catch(Exception ex){Log(owner,"Remote request failed   /   "+ex.Message);}
        finally{draining=false;}
    }
    void StopCompanion(){
        var app=companion;companion=null;var cert=certificate;certificate=null;
        companionTimer?.Stop();companionTimer=null;
        address=pairCode=pairIp=phoneToken=pendingDevice="";
        phoneSchedules.Clear();shareReplies=false;
        if(app!=null)_=DisposeServer(app,cert);else cert?.Dispose();
    }
    static async Task DisposeServer(WebApplication app,X509Certificate2? cert){
        try{using var cts=new CancellationTokenSource(TimeSpan.FromSeconds(3));await app.StopAsync(cts.Token);await app.DisposeAsync();}catch{}finally{cert?.Dispose();}
    }
    FrameworkElement CompanionPage(){
        var root=Stack(T("Phone companion",22,Ink,true,10),T("View this project, send drafts to the PC, mark reviewed work done or stop a running task. Desktop input approvals stay on this PC.",14,Soft,false,21));
        if(state.Hardware.Private){root.Children.Add(T("Private mode disables all companion connections.",14,Gold));return root;}
        if(companion==null){
            var ips=LocalAddresses();var select=Pick(ips,ips[0]);
            root.Children.Add(Stack(Label("Listen on"),select,T("127.0.0.1 works on this PC only. For your phone, select this PC’s address on a trusted private network. Network or firewall rules may prevent access.",13,Soft).M(0,8,0,16)));
            var opt=Stack();
            void Consent(){
                opt.Children.Clear();
                opt.Children.Add(Option("Show up to 2,200 characters from the latest reply in each task",["No","Yes"],shareReplies?"Yes":"No",s=>{shareReplies=s=="Yes";Consent();},"Task names and status are always shared after pairing."));
                if(project.Plans.Count>0){
                    opt.Children.Add(T("Allow one remote start per selected schedule",14,Ink,true,7));
                    opt.Children.Add(T("Only approved local prompts can run. Each start creates a separate task without changing its schedule.",13,Soft,false,8));
                    foreach(var plan in project.Plans){
                        var enabled=phoneSchedules.ContainsKey(plan.Id);
                        opt.Children.Add(B((enabled?"✓  ":"+  ")+plan.Name,()=>{
                            if(enabled)phoneSchedules.Remove(plan.Id);
                            else if(Ask("Allow one local text run of this schedule during this pairing?\n\n"+plan.Name+"\n\n"+plan.Prompt))phoneSchedules[plan.Id]=PlanConsent(project,plan);
                            Consent();
                        },enabled?"active":"soft").M(0,0,0,7));
                    }
                }
            }
            Consent();root.Children.Add(opt);
            root.Children.Add(B("Start pairing",async ()=>{
                if(Ask("Start a temporary HTTPS listener on "+select.SelectedItem+"? Only pair devices you control. No firewall rules will be changed."))await StartCompanion((string)select.SelectedItem);
            },"main"));
        }else{
            root.Children.Add(T(address,19,Mint,true,12));
            if(phoneToken==""){
                root.Children.Add(T("Temporary certificate   /   SHA-256",13,Soft,true,6));
                var print=Input(certificate?.GetCertHashString(HashAlgorithmName.SHA256)??"");print.IsReadOnly=true;print.TextWrapping=TextWrapping.Wrap;
                root.Children.Add(print);
                root.Children.Add(T("Open the address on your device. Verify the certificate fingerprint before entering the code. If you cannot verify it, stop pairing. Confirm the requesting IP here.",14,Soft).M(0,10,0,22));
                root.Children.Add(T(pairCode,30,Mint,true,9));
            }else root.Children.Add(T("Paired with "+pairIp,16,Mint,true,12));
            root.Children.Add(T("Expires at "+expires.ToLocalTime().ToString("HH:mm"),13,Soft,false,14));
            root.Children.Add(B("End session",()=>{StopCompanion();CompanionRefresh();},"warn"));
        }
        return root;
    }
    const string PhoneHtml="""
    <!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
    <title>RelayDesk companion</title>
    <style>body{background:#0b191b;color:#edf6f4;font:16px system-ui;margin:30px auto;max-width:560px;padding:0 16px}h3,small{color:#89f0c6}button,input,textarea,article{box-sizing:border-box;width:100%;padding:14px;border-radius:12px;color:inherit;background:#193433;border:1px solid #426459;font:inherit;margin:6px 0}button{color:#132522;background:#89f0c6;font-weight:600}p{white-space:pre-wrap;overflow-wrap:anywhere}#error{color:#ffd094}</style>
    <h3>RelayDesk &nbsp; / &nbsp; Companion</h3><h2 id="title">Pair with your PC</h2>
    <section id="login"><input id="code" maxlength=8 inputmode=numeric placeholder="8-digit code"><button id="pair">Pair</button></section>
    <div id="error"></div><section id="board" hidden><textarea id="draft" maxlength=1600 placeholder="Add a task for review"></textarea><button id="send">Send draft</button><div id="tasks"></div></section>
    <script>
    const el=id=>document.getElementById(id);let token='',busy=false;
    async function call(action,value){
      if(busy)return;busy=true;
      try{let reply=await fetch('/api',{method:'POST',headers:{'Content-Type':'application/json','X-Relay':'1'},body:JSON.stringify({action,value,token})});
        let x=await reply.json();el('error').textContent=x.error||'';if(x.error)return;
        if(x.token){token=x.token;el('login').hidden=true;el('board').hidden=false;setTimeout(()=>call('status'),10);return}
        if(action==='draft')el('draft').value='';
        el('title').textContent=x.project;el('tasks').replaceChildren();
        for(const m of x.missions||[]){
          const tile=document.createElement('article'),label=document.createElement('small'),bar=document.createElement('progress');
          label.textContent=m.name+'   /   '+m.state+'   /   '+m.finished+' of '+m.total;
          bar.style.cssText='width:100%;accent-color:#89f0c6;margin-top:10px';bar.max=Math.max(1,m.total);bar.value=m.finished;
          tile.append(label,bar);
          if(m.active)for(const [title,cmd] of [['Pause after step','pauseMission'],['Stop now','stopMission']]){
            const b=document.createElement('button');b.textContent=title;b.onclick=()=>{if(confirm(title+'?'))call(cmd,m.id)};tile.append(b);
          }
          el('tasks').append(tile);
        }
        for(const p of x.plans||[]){const b=document.createElement('button');b.textContent='Run once · '+p.name;b.onclick=()=>{if(confirm('Start '+p.name+' on the PC?'))call('start',p.id)};el('tasks').append(b)}
        for(const t of x.tasks){let card=document.createElement('article');function add(type,txt){let c=document.createElement(type);c.textContent=txt;card.append(c);return c}
          add('small',t.running?'Running':t.stage);add('h4',t.name);if(t.text)add('p',t.text);
          if(t.running)add('button','Stop task').onclick=()=>call('stop',t.id);
          if(t.review)add('button','Mark reviewed').onclick=()=>call('approve',t.id);el('tasks').append(card)}
      }catch{el('error').textContent='Connection unavailable. Check your PC.'}finally{busy=false}}
    el('pair').onclick=()=>call('pair',el('code').value);el('send').onclick=()=>call('draft',el('draft').value);
    setInterval(()=>{if(token&&!document.hidden)call('status')},6000)
    </script></html>
    """;
}
