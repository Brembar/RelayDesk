using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static RelayDesk.View;
namespace RelayDesk;

internal partial class Desk{
    const string AppInstaller="https://apps.microsoft.com/detail/9nblggh4nns1";

    static string CheckedAddress(string kind,string entered){
        var value=entered.Trim().TrimEnd('/');
        if(Providers.IsCli(kind))return "";
        if(!Uri.TryCreate(value,UriKind.Absolute,out var uri)||uri.UserInfo!=""||uri.Query!=""||uri.Fragment!=""||uri.Host=="")
            throw new ArgumentException("Enter an API base address without credentials or query parameters.");
        if(kind is "Local" or "Ollama")HardwareConfig.Loopback(value);
        else if(uri.Scheme!="https")throw new ArgumentException("Remote services require HTTPS.");
        else if(kind!="Custom"&&value!=Addresses[kind]&&!(kind=="DeepSeek"&&value==Addresses[kind]+"/v1"))
            throw new ArgumentException("Choose the standard provider address, or use Custom API to connect to a different host.");
        return value;
    }
    static List<string> EligibleModels(string kind,List<string> names){
        var valid=names.Where(x=>!string.IsNullOrWhiteSpace(x)&&x.Length<=350&&!x.Any(char.IsControl)).Distinct().ToList();
        if(kind is "Local" or "Ollama")return valid.Where(x=>!HardwareConfig.IsCloudModel(x)).ToList();
        if(kind=="ChatGPT"||Providers.IsCli(kind))return valid;
        return valid.OrderBy(x=>new[]{"embed","moderation","tts","transcrib","realtime","whisper","audio","image","video","rerank","search","sora"}.Any(w=>x.Contains(w,StringComparison.OrdinalIgnoreCase)))
            .ThenByDescending(x=>x.StartsWith("gpt-",StringComparison.OrdinalIgnoreCase)||x.StartsWith("gemini-",StringComparison.OrdinalIgnoreCase)||x.StartsWith("grok-",StringComparison.OrdinalIgnoreCase))
            .ThenBy(x=>x,StringComparer.OrdinalIgnoreCase).ToList();
    }
    void Editor(StackPanel form,Profile p,bool add){
        var id=p.Id;var kind=p.Kind;
        var service=ServiceFor(kind);
        var cli=Providers.IsCli(kind);var local=HardwareConfig.IsLocal(p);
        bool plan=kind=="ChatGPT",custom=kind=="Custom",router=kind=="OpenRouter";
        bool blocked=state.Hardware.Private&&!local;
        var name=Input(p.Name);name.MaxLength=42;
        var model=Input(p.Model);model.MaxLength=350;
        var url=Input(p.Url);
        var effort=p.Effort;
        var key=new PasswordBox{Padding=new(10,8,10,8),Foreground=C(Ink),Background=C("0A1719"),BorderBrush=C(Line),CaretBrush=C(Mint)};
        var keep=p.Cipher!="";
        UsageBook pendingUsage=new();
        key.PasswordChanged+=(_,_)=>pendingUsage=new();
        url.TextChanged+=(_,_)=>pendingUsage=new();
        UsageBook ForSession(Connection connection)=>key.Password==""&&p.Url==connection.BaseUrl?p.Usage:pendingUsage;
        async Task<string> ReadUsage(Connection c,CancellationToken ct){
            var book=ForSession(c);
            try{
                var result=await AccountServices.Usage(c,ct);ct.ThrowIfCancellationRequested();
                book.Store(result,DateTimeOffset.Now);
                if(!add&&p.Usage==book)Save();
                return result;
            }catch(Exception)when(!ct.IsCancellationRequested){
                book.ClearReport();if(!add&&p.Usage==book)Save();throw;
            }
        }
        var keyLabel=Label(keep?"API key   ·   Saved on this Windows account. Leave blank to keep it.":local||custom?"API key   ·   Optional":"API key");
        var auth=Stack();var choices=Stack();var end=Stack();var details=Stack();
        var status=T("",13,Soft);
        var stop=B("Cancel",()=>accountWork?.Cancel(),"warn");stop.Visibility=Visibility.Collapsed;
        var statusBox=Box(Dock(status,right:stop.M(8)),"0E2122",11,9,Line).M(0,14,0,15);
        var inputs=new StackPanel();
        var editing=new StackPanel();
        var actions=new WrapPanel();
        FrameworkElement? methodChoice=null;
        void Info(string s,string colour=Soft){status.Text=s;status.Foreground=C(colour);}
        void CheckRemote(){
            if(!local&&state.Hardware.Private)throw new InvalidOperationException("Private mode blocks remote connections.");
        }
        void RefreshStatus(){
            var h=Health(p);
            Info(h.Text=="Not checked"?"Use Check connection to verify access and find available models.":h.Text,h.Tint==Dim?Soft:h.Tint);
        }
        void ValidateName(){
            if(name.Text.Trim()==""||name.Text.Any(char.IsControl)||state.Profiles.Any(other=>other.Id!=p.Id&&other.Name.Equals(name.Text.Trim(),StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Enter a unique connection name.");
        }
        Connection Read(){
            var baseUrl=CheckedAddress(kind,url.Text);
            var token=plan?id:cli?"":key.Password==""&&keep?Providers.Unseal(p.Cipher):key.Password.Trim();
            if(!cli&&!local&&!custom&&!plan&&token=="")throw new InvalidOperationException("Enter your API key or sign in first.");
            if(token.Any(ch=>ch<'!'||ch>'~'))throw new InvalidOperationException("Check the key for spaces or non-printing characters.");
            var selected=model.Text.Trim();
            if(selected.Any(char.IsControl))throw new InvalidOperationException("Enter a single model ID.");
            if(local&&HardwareConfig.IsCloudModel(selected))throw new InvalidOperationException("Choose an on-device model.");
            return new(kind,baseUrl,selected,token,effort);
        }
        void Commit(bool assign,bool stay=false){
            ValidateName();
            var c=Read();
            if(plan&&!stay&&!ChatGptAuth.Connected(id))throw new InvalidOperationException("Continue with ChatGPT and grant plan access first.");
            if(cli&&!Providers.Installed(kind))throw new InvalidOperationException("Install the CLI before saving this profile.");
            if(!local&&!cli&&!plan&&!stay&&c.Model=="")throw new InvalidOperationException("Select a model or enter the model ID.");
            if(!add&&AllTasks.Any(j=>j.Running!=null)&&p.Url!=c.BaseUrl)throw new InvalidOperationException("Finish active requests before changing this address.");
            p.Usage=ForSession(c);
            var sealedKey=plan||cli||c.Key==""?"":Providers.Seal(c.Key);
            p.Name=name.Text.Trim();p.Url=c.BaseUrl;p.Model=c.Model;p.Cipher=sealedKey;p.Effort=effort;
            if(add){
                state.Profiles.Add(p);add=false;
                if(methodChoice!=null)methodChoice.Visibility=Visibility.Collapsed;
            }
            if(assign){current.ProfileId=p.Id;job.Team=false;}
            Save();
            if(stay){
                keep=sealedKey!="";key.Clear();keyLabel.Text="API key   ·   Saved on this Windows account.";
                return;
            }
            if(assign)CloseSettings();else Settings();
        }
        async Task Work(string label,Func<CancellationToken,Task> action){
            if(accountWork!=null||closing)return;
            using var work=new CancellationTokenSource();accountWork=work;
            stop.Visibility=Visibility.Visible;inputs.IsEnabled=details.IsEnabled=actions.IsEnabled=false;
            Info(label,Mint);
            try{
                CheckRemote();
                await action(work.Token);
            }catch(OperationCanceledException){
                Info(work.IsCancellationRequested?"Stopped waiting. A separate installation or sign-in window may still be open.":"This took too long. Check your connection and retry.",Gold);
            }catch(Exception ex){
                if(!work.IsCancellationRequested){
                    Info(ex.Message,Gold);if(!add)WriteHealth(p,"Check connection",false);
                }
            }finally{
                if(accountWork==work)accountWork=null;
                inputs.IsEnabled=details.IsEnabled=actions.IsEnabled=true;stop.Visibility=Visibility.Collapsed;
            }
        }
        void ShowModels(List<string> all){
            choices.Children.Clear();
            if(all.Count==0)return;
            var filter=Input("");var pick=new ComboBox{FontSize=13};
            bool drawing=false;
            void Filter(){
                drawing=true;
                var list=all.Where(x=>x.Contains(filter.Text.Trim(),StringComparison.OrdinalIgnoreCase)||
                    plan&&ChatGptAuth.ModelName(id,x).Contains(filter.Text.Trim(),StringComparison.OrdinalIgnoreCase)).ToList();
                pick.ItemsSource=list.Select(x=>plan?ChatGptAuth.ModelName(id,x):x).ToArray();
                pick.SelectedIndex=list.IndexOf(model.Text);pick.Tag=list;
                drawing=false;
            }
            pick.SelectionChanged+=(_,_)=>{
                if(!drawing&&pick.SelectedIndex>=0&&pick.Tag is List<string> list)model.Text=list[pick.SelectedIndex];
            };
            if(model.Text=="")model.Text=all[0];
            if(all.Count>15){
                filter.TextChanged+=(_,_)=>Filter();
                choices.Children.Add(Label("Filter models by name").M(0,10,0,6));choices.Children.Add(filter);
            }
            choices.Children.Add(pick.M(0,8));Filter();
        }
        async Task Probe(CancellationToken token,bool justLogged=false){
            CheckRemote();var c=Read();string session="";
            if(cli){
                session=await CliSetup.StatusAsync(kind,token);token.ThrowIfCancellationRequested();
                if(session=="Not installed"||session=="Not signed in"){
                    Info(session+". Complete setup, then check again.",Gold);WriteHealth(p,session,false);DrawLogin();return;
                }
                if(kind=="Claude CLI"){
                    Info(session+". Use the CLI default, a model alias or your own model ID.",session=="Signed in"?Mint:Gold);
                    WriteHealth(p,session,session=="Signed in");DrawLogin();return;
                }
            }
            if(plan&&!ChatGptAuth.Connected(id))throw new InvalidOperationException("Connect a ChatGPT account with plan access.");
            if(router||kind is "DeepSeek" or "Google CLI" or "Codex CLI"){
                string info;
                try{info=await ReadUsage(c,token);}
                catch(Exception)when(!token.IsCancellationRequested){info="No account reading available. Check your provider dashboard.";}
                token.ThrowIfCancellationRequested();
                end.Children.Clear();end.Children.Add(T(info,13,Soft).M(0,12));
            }
            var all=EligibleModels(kind,await Providers.ModelsAsync(c,token));token.ThrowIfCancellationRequested();
            ShowModels(all);
            var prefix=session!=""?session+"   ·   ":plan||justLogged?"Signed in   ·   ":"";
            var summary=all.Count==0?local?"Server responded. Load a local model.":"Connected. Enter your model ID manually.":all.Count+" models found.";
            bool selected=model.Text==""||all.Contains(model.Text)||all.Count==0;
            if(!selected)summary+=" Current ID was not listed. Choose another or verify access.";
            Info(prefix+summary,selected&&all.Count>0?Mint:Gold);
            WriteHealth(p,cli&&session!="Signed in"?"Models listed":all.Count==0?"No models":selected?"Models listed":"Verify model",selected&&all.Count>0);
            if(justLogged&&(plan||router))Commit(false,true);
        }
        async Task TestReply(CancellationToken ct){
            var c=Read();
            if(string.IsNullOrEmpty(c.Model)&&!cli&&!plan)throw new Exception("Check connection and select a model first.");
            var test=new Profile{Usage=ForSession(c),Id=id,Name=name.Text.Trim(),Kind=kind,Model=c.Model,Url=c.BaseUrl};
            const string question="Reply with only the word OK.";
            const string instruction="This is a connection test. Do not use tools.";
            var turns=new List<Turn>{new("user",question)};
            var workspace=project;var agent=current;
            if(!local){
                if(!agent.CloudAllowed)throw new Exception("Cloud permission is off for "+agent.Name+".");
                if(!ApproveTransfer(workspace,agent,test,instruction,turns,ct)){Info("Test cancelled.");return;}
            }
            ct.ThrowIfCancellationRequested();
            const int chars=70;
            try{
                CheckBudget(test,chars);ReserveStaff(test,workspace,agent,chars);
                var elapsed=Stopwatch.StartNew();
                string reply=await Providers.ChatAsync(WithLimits(c,test),instruction,turns,_=>{},ct);
                ct.ThrowIfCancellationRequested();
                if(string.IsNullOrWhiteSpace(reply))throw new Exception("Empty test reply.");
                Track(workspace,agent,test,new Entry(),"connection-test",question,chars,reply.Length,elapsed.Elapsed,true);
                RecordUsage(test,chars,reply.Length);
                WriteHealth(p,"Replied",true);Save();
                Info("Test reply in "+elapsed.Elapsed.TotalSeconds.ToString("0.0")+"s   ·   "+ShortText(reply.ReplaceLineEndings(" "),100),Mint);
            }finally{staffHolds.Remove(test);ReleaseBudget(test);}
        }
        void ClearKey(){
            if(!Ask("Forget the key on this Windows account? All agents using this connection will need a replacement. Revoke the key on the provider’s site to disable it there."))return;
            p.Cipher="";p.Usage=new();keep=false;key.Clear();accountHealth.Remove(id);Save();Settings("Hosts",p,add);
        }
        async Task LoginCli(CancellationToken ct){
            ValidateName();
            if(AllTasks.Any(x=>x.Running!=null))throw new Exception("Wait for running tasks to finish before switching CLI accounts.");
            var other=state.Profiles.Count(x=>x.Kind==kind&&x.Id!=id);
            if(other>0&&!Ask($"This CLI uses one Windows session shared by {other} other connection(s). Continue with provider sign-in?")){RefreshStatus();return;}
            CliSetup.Login(kind);
            foreach(var item in state.Profiles.Where(x=>x.Kind==kind)){accountHealth.Remove(item.Id);item.Usage=new();}Save();
            Info("Complete sign-in in the provider window. RelayDesk will check for a session for up to two minutes.",Mint);
            for(int i=0;i<20;i++){
                await Task.Delay(i==0?4500:5500,ct);
                string stateText=await CliSetup.StatusAsync(kind,ct);
                ct.ThrowIfCancellationRequested();
                if(stateText=="Signed in"){await Probe(ct,true);return;}
                if(stateText.StartsWith("Installed")&&i>1)break;
            }
            Info("Finish provider sign-in, then press Check connection.",Gold);
        }
        void DrawLogin(){
            auth.Children.Clear();
            if(cli){
                bool installed=Providers.Installed(kind);
                bool canInstall=CliSetup.CanInstall(kind);
                string product=Method(kind);
                var title=Stack(T(product,16,Ink,true,5),T(installed?"Installed on this PC. Profiles for this tool share one Windows sign-in.":"This connection uses "+product+". Install it once, then sign in with your provider.",13,Soft));
                var area=Stack(Dock(title,right:T(installed?"Installed":"Setup required",12,installed?Mint:Gold,true).M(12)));
                var buttons=new WrapPanel();
                if(!installed){
                    var start=B("Install CLI",()=>Guard(()=>{
                        CheckRemote();
                        if(!CliSetup.CanInstall(kind)){AccountLink(AppInstaller);return;}
                        if(!Ask(CliSetup.InstallDescription(kind)+"\n\nContinue?"))return;
                        _=Work("Installing "+product+"…",async ct=>{
                            var result=await CliSetup.InstallAsync(kind,ct);
                            ct.ThrowIfCancellationRequested();
                            DrawLogin();Info(result,Mint);
                        });
                    }),"main");
                    if(!canInstall)start.Content=kind=="Grok CLI"?"Installation guide":"Get App Installer";
                    if(!canInstall&&kind=="Grok CLI")start=B("Installation guide",()=>AccountLink(CliSetup.Guide(kind)),"main");
                    buttons.Children.Add(start.M(0,0,7,6));
                }else{
                    string brand=kind=="Codex CLI"?"ChatGPT":kind=="Google CLI"?"Google":service.Brand;
                    buttons.Children.Add(B("Sign in with "+brand,()=>_=Work("Opening sign-in…",LoginCli),"main").M(0,0,7,6));
                    if(CliSetup.CanLogout(kind))buttons.Children.Add(B("Sign out",()=>Guard(()=>{
                        CheckRemote();
                        if(AllTasks.Any(j=>j.Running!=null))throw new Exception("Finish running tasks before signing out.");
                        if(!Ask("Sign out of "+product+" for this Windows user? This also affects other profiles and apps using this tool."))return;
                        CliSetup.Logout(kind);
                        foreach(var item in state.Profiles.Where(x=>x.Kind==kind)){accountHealth.Remove(item.Id);item.Usage=new();}Save();
                        Info("Finish signing out in the provider window.",Soft);
                    })).M(0,0,7,6));
                }
                buttons.Children.Add(B("Refresh",()=>{DrawLogin();Info(Providers.Installed(kind)?"Installed. Continue with sign-in or check the current session.":"CLI was not detected. Use the installation guide if setup failed.");},"soft").M(0,0,7,6));
                buttons.Children.Add(B("Setup guide ↗",()=>AccountLink(CliSetup.Guide(kind))).M(0,0,0,6));
                area.Children.Add(buttons.M(0,14));
                if(!installed)area.Children.Add(T(CliSetup.InstallDescription(kind),12,Soft).M(0,4));
                auth.Children.Add(Box(area,"152E2D",15,12,Line));
            }else if(plan){
                var linked=ChatGptAuth.Connected(id);
                var planArea=Stack(T("Use your ChatGPT plan",16,Ink,true,6),
                    T("Eligible requests use your ChatGPT plan or credits. Authorise this local app in your browser.",13,Soft,false,9));
                var account=ChatGptAuth.Label(id);
                if(!add&&account!="")planArea.Children.Add(T(account,13,linked?Mint:Gold,false,8));
                var buttons=new WrapPanel();
                if(!linked)buttons.Children.Add(B("Continue with ChatGPT",()=>_=Work("Complete sign-in in your browser…",async ct=>{
                    ValidateName();
                    var result=await ChatGptAuth.LoginAsync(id,ct);ct.ThrowIfCancellationRequested();p.Usage=new();pendingUsage=new();
                    Commit(false,true);DrawLogin();BuildActions();
                    Info(result,Mint);
                    if(ChatGptAuth.TakeWelcome(id))Alert("You're using your ChatGPT plan.\n\nEligible requests in RelayDesk use your plan or credits. Manage usage in ChatGPT settings.");
                    if(ChatGptAuth.Connected(id))await Probe(ct,true);
                    else Info("Signed in without plan permission. Enable plan access or use an API key.",Gold);
                }),"main").M(0,0,7,6));
                if(!add)buttons.Children.Add(B("Sign out",()=>{
                    if(AllTasks.Any(j=>j.Running!=null)){Alert("Finish active requests before signing out.");return;}
                    if(!Ask("Sign out of this ChatGPT connection?"))return;
                    _=Work("Signing out…",async token=>{
                        var summary=await ChatGptAuth.SignOutAsync(id,token);token.ThrowIfCancellationRequested();
                        accountHealth.Remove(id);p.Usage=new();Save();Info(summary);DrawLogin();
                    });
                },"soft").M(0,0,7,6));
                buttons.Children.Add(B("Manage usage ↗",()=>AccountLink(PlanUsage)).M(0,0,0,6));
                planArea.Children.Add(buttons);
                auth.Children.Add(Box(planArea,"15302C",15,12,"31594E"));
            }else{
                if(local||custom){
                    auth.Children.Add(Label("API base URL"));auth.Children.Add(url.M(0,0,0,10));
                    if(local){
                        var localActions=new WrapPanel();
                        foreach(var preset in Loopbacks.Where(x=>x.Kind==kind)){
                            localActions.Children.Add(B(preset.Name,()=>{url.Text=preset.Url;if(add)name.Text=UniqueAccount(state.Profiles,preset.Name);},"soft").M(0,0,7,4));
                        }
                        localActions.Children.Add(B(kind=="Ollama"?"Launch Ollama":"Launch Bionic",()=>_=Work("Finding the app…",async ct=>{
                            string wanted=kind=="Ollama"?"Ollama":"Bionic";
                            var apps=await Task.Run(DesktopTools.Apps,ct);ct.ThrowIfCancellationRequested();
                            var app=apps.FirstOrDefault(x=>x.Name.Equals(wanted,StringComparison.OrdinalIgnoreCase))??throw new InvalidOperationException("Start the server manually, then check the connection.");
                            await Task.Run(()=>DesktopTools.Launch(app),ct);Info("Start the model server, then check the connection.");
                        })).M(0,0,0,4));
                        auth.Children.Add(localActions.M(0,0,0,9));
                    }
                }
                if(router){
                    auth.Children.Add(T("Approve in your browser to issue an OpenRouter API key for RelayDesk, or paste an existing key below. OpenRouter usage can cost credits.",13,Soft,false,10));
                    var connect=B("Connect OpenRouter",()=>_=Work("Approve the OpenRouter connection in your browser…",async ct=>{
                        ValidateName();
                        string value=await AccountServices.OpenRouterLogin(ct);ct.ThrowIfCancellationRequested();
                        key.Password=value;
                        Commit(false,true);DrawLogin();BuildActions();await Probe(ct,true);
                    }),"main");
                    connect.HorizontalAlignment=HorizontalAlignment.Left;
                    auth.Children.Add(connect.M(0,0,0,12));
                }
                auth.Children.Add(keyLabel);auth.Children.Add(key);
                var links=new WrapPanel();
                if(Portals.TryGetValue(kind,out var portal))links.Children.Add(B("Get API key ↗",()=>AccountLink(portal)));
                if(keep)links.Children.Add(B("Forget key",ClearKey));
                auth.Children.Add(links.M(0,3));
            }
        }
        void BuildActions(){
            actions.Children.Clear();
            void Btn(string text,Action action,string style="")=>actions.Children.Add(B(text,action,style).M(0,0,6,7));
            if(!blocked){
                Btn("Save & use for "+current.Name,()=>Guard(()=>Commit(true)),"main");
                Btn("Save connection",()=>Guard(()=>Commit(false)),"soft");
            }
            if(!add){
                Btn("Remove",()=>Guard(()=>{
                    if(state.Projects.Any(proj=>proj.Roster.Any(a=>a.ProfileId==id))){Alert("Reassign agents using this connection before removing it.");return;}
                    if(AllTasks.Any(j=>j.Running!=null)){Alert("Finish active tasks first.");return;}
                    if(!Ask("Remove "+p.Name+" from this PC? This forgets local credentials. Provider access and shared CLI sessions are managed separately."))return;
                    if(plan)ChatGptAuth.Forget(id);
                    state.Profiles.Remove(p);
                    var h=state.Hardware;
                    if(h.SimpleId==id)h.SimpleId="";if(h.ComplexId==id)h.ComplexId="";if(h.VisionId==id)h.VisionId="";if(h.FallbackId==id)h.FallbackId="";
                    if(state.Sensory.VoiceHost==id)state.Sensory.VoiceHost="";
                    accountHealth.Remove(id);Save();Settings();
                }),"warn");
            }
        }
        void Reset(){
            choices.Children.Clear();end.Children.Clear();accountHealth.Remove(id);
            Info("Check this connection to discover its models.");
        }
        url.TextChanged+=(_,_)=>{keep=false;key.Clear();keyLabel.Text="API key   ·   Re-enter after changing the address";Reset();};
        key.PasswordChanged+=(_,_)=>{if(accountWork==null)Reset();};
        var back=B("‹  All accounts",()=>Settings(),"soft");
        form.Children.Add(Dock(Stack(T(service.Brand,19,Ink,true),T(add?"New connection":"Manage connection",12,Soft)),ServiceIcon(service),back).M(0,6,0,18));
        if(add&&service.Methods.Length>1){
            methodChoice=Chips(service.Methods.Select(Method),Method(kind),value=>{
                var next=service.Methods.First(x=>Method(x)==value);
                if(next!=kind)Settings("Hosts",new Profile{Kind=next,Name=UniqueAccount(state.Profiles,DefaultName(next)),Url=Addresses[next]},true);
            });
            inputs.Children.Add(methodChoice.M(0,0,0,8));
        }
        if(!add&&service.Methods.Length>1)inputs.Children.Add(T(Method(kind)+"    /    Add another account to change sign-in method.",13,Soft,false,12));
        inputs.Children.Add(auth);
        var tools=new WrapPanel();
        tools.Children.Add(B("Check connection",()=>_=Work("Checking access and looking up models…",ct=>Probe(ct)),"soft").M(0,0,6,4));
        if(router||kind is "DeepSeek" or "Google CLI" or "Codex CLI")tools.Children.Add(B("Check usage",()=>_=Work("Checking provider usage…",async ct=>{
            var result=await ReadUsage(Read(),ct);ct.ThrowIfCancellationRequested();Info(result,Mint);
        })).M(0,0,5,4));
        if(!plan&&UsageSites.TryGetValue(kind,out var usage))tools.Children.Add(B("Provider dashboard ↗",()=>AccountLink(usage)).M(0,0,0,4));
        inputs.Children.Add(tools.M(0,10));
        var testReply=B("Test reply",()=>_=Work("Waiting for a short test reply.",TestReply),"soft","Sends a short test prompt without project data. Provider usage may be billed.");
        tools.Children.Add(testReply.M(5,0,0,4));
        details.Children.Add(Label("Connection name"));details.Children.Add(name);
        details.Children.Add(Label(cli?"Model ID   ·   Leave blank for the CLI default":local||plan?"Model ID   ·   Leave blank for automatic selection":"Model ID   ·   Choose a detected model or enter one manually").M(0,13,0,6));
        details.Children.Add(model);details.Children.Add(choices);
        if(kind=="Claude CLI")details.Children.Add(Chips(["Default","sonnet","opus","haiku"],model.Text==""?"Default":model.Text,val=>model.Text=val=="Default"?"":val).M(0,9));
        if(kind is "ChatGPT" or "Codex CLI" or "Claude CLI"){
            var select=Pick(new[]{"default","low","medium","high"},effort==""?"default":effort);select.Width=135;select.HorizontalAlignment=HorizontalAlignment.Left;
            select.SelectionChanged+=(_,_)=>effort=(string)select.SelectedItem;
            details.Children.Add(Dock(select,left:T("Reasoning effort",13,Soft).M(0,0,14)).M(0,11));
        }
        details.Children.Add(end);
        if(blocked)form.Children.Add(T("Private mode is on. Turn it off under Compute to use this connection.",14,Gold,false,10));
        DrawLogin();BuildActions();RefreshStatus();
        editing.Children.Add(inputs);editing.Children.Add(statusBox);editing.Children.Add(details);
        editing.IsEnabled=!blocked;form.Children.Add(editing);
        form.Children.Add(actions.M(0,17));
        form.Children.Add(T(cli?"Text only. Subscription eligibility and limits are set by the provider. You can use an API key through a separate connection.":plan?"Use a separate connection for each account. Sign-out removes its local session.":"Credentials are protected for your Windows account. Checking the model list does not run inference or guarantee access to every model.",12,Soft).M(0,3));
    }
}
