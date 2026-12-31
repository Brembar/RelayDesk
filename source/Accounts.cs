using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using static RelayDesk.View;
namespace RelayDesk;

internal partial class Desk{
    const string PlanUsage="https://chatgpt.com/settings/usage";
    record Service(string Brand,string Initials,string Accent,string Caption,string[] Methods);
    static readonly Service[] Services=[
        new("ChatGPT","C","86E8C3","ChatGPT plan, Codex or API key",["ChatGPT","Codex CLI","OpenAI"]),
        new("Claude","Cl","FFB98D","Claude Code or Anthropic API key",["Claude CLI","Anthropic"]),
        new("Google Gemini","G","91BAFF","Antigravity or Gemini API key",["Google CLI","Gemini"]),
        new("Grok","x","E6F4F4","Grok Build or API key",["Grok CLI","Grok"]),
        new("OpenRouter","OR","B7B6FF","Browser sign-in or API key",["OpenRouter"]),
        new("DeepSeek","D","82B8FF","API key and account balance",["DeepSeek"]),
        new("Fireworks AI","F","DFACFF","API key and model catalogue",["Fireworks"]),
        new("Bionic","B","7AE1C6","Local OpenAI-compatible server",["Local"]),
        new("Ollama","O","F2CF97","On-device models",["Ollama"]),
        new("Custom API","+","8BD4DF","Other compatible HTTPS providers",["Custom"])
    ];
    static readonly Dictionary<string,string> Addresses=new(){
        ["Local"]="http://127.0.0.1:1235/v1",["Ollama"]="http://127.0.0.1:11434/v1",
        ["Codex CLI"]="",["Claude CLI"]="",["Google CLI"]="",["Grok CLI"]="",
        ["ChatGPT"]="https://api.openai.com/v1",["OpenAI"]="https://api.openai.com/v1",
        ["Anthropic"]="https://api.anthropic.com/v1",["Gemini"]="https://generativelanguage.googleapis.com/v1beta/openai",
        ["Grok"]=GrokApi.Endpoint,["Fireworks"]="https://api.fireworks.ai/inference/v1",["DeepSeek"]="https://api.deepseek.com",
        ["OpenRouter"]="https://openrouter.ai/api/v1",["Custom"]=""
    };
    static readonly Dictionary<string,string> Portals=new(){
        ["OpenAI"]="https://platform.openai.com/api-keys",["Anthropic"]="https://console.anthropic.com/settings/keys",
        ["Gemini"]="https://aistudio.google.com/apikey",["Fireworks"]="https://fireworks.ai/account/api-keys",
        ["DeepSeek"]="https://platform.deepseek.com/api_keys",["Grok"]="https://console.x.ai/",
        ["OpenRouter"]="https://openrouter.ai/settings/keys"
    };
    static readonly Dictionary<string,string> UsageSites=new(){
        ["ChatGPT"]=PlanUsage,["Codex CLI"]=PlanUsage,["Google CLI"]="https://antigravity.google/",
        ["Claude CLI"]="https://claude.ai/settings/usage",["Grok CLI"]="https://grok.com/",
        ["OpenAI"]="https://platform.openai.com/usage",["Anthropic"]="https://console.anthropic.com/settings/usage",
        ["Gemini"]="https://aistudio.google.com/usage",["Grok"]="https://console.x.ai/",
        ["Fireworks"]="https://fireworks.ai/account",["DeepSeek"]="https://platform.deepseek.com/usage",
        ["OpenRouter"]="https://openrouter.ai/activity"
    };
    static readonly (string Name,string Url,string Kind)[] Loopbacks=[
        ("Bionic",Addresses["Local"],"Local"),("Ollama",Addresses["Ollama"],"Ollama"),
        ("LM Studio","http://127.0.0.1:1234/v1","Local"),("llama.cpp","http://127.0.0.1:8080/v1","Local")
    ];
    static Service ServiceFor(string kind)=>Services.FirstOrDefault(s=>s.Methods.Contains(kind))??Services[^1];
    static string Method(string kind)=>kind switch{
        "ChatGPT"=>"ChatGPT plan","Claude CLI"=>"Claude Code","Google CLI"=>"Antigravity CLI","Grok CLI"=>"Grok Build",
        "Codex CLI"=>"Codex CLI","OpenAI"=>"OpenAI API key","Anthropic"=>"Anthropic API key","Gemini"=>"Gemini API key",
        "Grok"=>"Grok API key","OpenRouter"=>"OpenRouter","Local" or "Ollama"=>"Local server",_=>"API key"
    };
    static string DefaultName(string kind)=>kind switch{
        "ChatGPT"=>"ChatGPT","OpenAI"=>"OpenAI API","Claude CLI"=>"Claude Code","Codex CLI"=>"Codex",
        "Grok CLI"=>"Grok Build","Google CLI"=>"Google Antigravity","Grok"=>"Grok API","Gemini"=>"Gemini API",
        "Local"=>"Bionic","Custom"=>"Custom API",_=>kind
    };
    static string ProviderName(string kind)=>kind=="ChatGPT"?"ChatGPT":ServiceFor(kind).Brand;
    static string UniqueAccount(IEnumerable<Profile> profiles,string name){
        var existing=profiles.Select(p=>p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if(!existing.Contains(name))return name;
        for(int i=2;;i++)if(!existing.Contains(name+" "+i))return name+" "+i;
    }
    static FrameworkElement ServiceIcon(Service s){
        var txt=T(s.Initials,16,s.Accent,true);txt.HorizontalAlignment=HorizontalAlignment.Center;
        var frame=Box(txt,"18"+s.Accent,0,10);frame.Width=frame.Height=38;frame.VerticalAlignment=VerticalAlignment.Center;
        return frame.M(0,0,12);
    }
    CancellationTokenSource? accountWork;
    readonly Dictionary<string,(string Label,bool Good,DateTime At)> accountHealth=[];
    void EndAccountWork(){
        var work=accountWork;accountWork=null;work?.Cancel();
    }
    void AccountLink(string url){
        if(state.Hardware.Private){Alert("Turn off Private mode in Compute to open external account pages.");return;}
        if(!App.Testing&&url.StartsWith("https://",StringComparison.Ordinal))
            Guard(()=>Process.Start(new ProcessStartInfo(url){UseShellExecute=true}));
    }
    void WriteHealth(Profile p,string label,bool ok){
        accountHealth[p.Id]=(label,ok,DateTime.Now);
    }
    (string Text,string Tint) Health(Profile p){
        if(state.Hardware.Private&&!HardwareConfig.IsLocal(p))return ("Private mode",Gold);
        if(accountHealth.TryGetValue(p.Id,out var h)&&(DateTime.Now-h.At).TotalMinutes<30)
            return (h.Label+"  ·  "+h.At.ToString("HH:mm"),h.Good?Mint:Gold);
        if(Providers.IsCli(p.Kind)&&!Providers.Installed(p.Kind))return ("CLI required",Gold);
        if(p.Kind=="ChatGPT")return ChatGptAuth.Connected(p.Id)?("Plan linked",Mint):("Sign in",Gold);
        if(!HardwareConfig.IsLocal(p)&&!Providers.IsCli(p.Kind)&&p.Kind!="Custom"&&p.Cipher=="")return ("Key needed",Gold);
        return ("Not checked",Dim);
    }
    static async Task<List<string>> LocalProbe(string url,string kind,CancellationToken ct){
        var c=new Connection(kind,url,"","");
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);limit.CancelAfter(TimeSpan.FromSeconds(3));
        var models=await Providers.ModelsAsync(c,limit.Token);
        return models.Where(x=>!HardwareConfig.IsCloudModel(x)).ToList();
    }
    void Accounts(StackPanel form,Profile? selected,bool add){
        if(selected!=null){Editor(form,selected,add);return;}
        var intro=Stack(T("Choose how each agent connects. You can use several accounts in one project.",14,Soft,false,17));
        form.Children.Add(intro);
        if(state.Hardware.Private)intro.Children.Add(Box(Dock(T("Private mode is on. Only local servers are available.",13,Gold),right:B("Compute",()=>OpenHub("Compute"),"soft")),"322D20",10).M(0,0,0,13));
        var localResults=Stack();
        var saved=Stack();
        var scan=B("Find local servers",()=>{},"soft");
        void Start(string kind,string? name=null,string? url=null,string? model=null){
            var p=new Profile{Name=UniqueAccount(state.Profiles,name??DefaultName(kind)),Kind=kind,Url=url??Addresses[kind],Model=model??""};
            Settings("Hosts",p,true);
        }
        scan.AddHandler(Button.ClickEvent,new RoutedEventHandler(async (_,_)=>{
            if(accountWork!=null)return;
            using var source=new CancellationTokenSource();accountWork=source;
            scan.IsEnabled=false;localResults.Children.Clear();
            localResults.Children.Add(T("Checking local model lists on this PC…",13,Soft,false,10));
            try{
                var endpoints=Loopbacks.Append(("llama.cpp","http://127.0.0.1:"+state.Hardware.LocalPort+"/v1","Local")).DistinctBy(e=>e.Item2).ToList();
                var checks=await Task.WhenAll(endpoints.Select(async item=>{
                    try{return(item,models:await LocalProbe(item.Item2,item.Item3,source.Token));}
                    catch{return(item,models:(List<string>?)null);}
                }));
                if(source.IsCancellationRequested)return;
                localResults.Children.Clear();
                foreach(var (item,models) in checks.Where(x=>x.models!=null)){
                    var existing=state.Profiles.FirstOrDefault(p=>HardwareConfig.IsLocal(p)&&p.Url.TrimEnd('/')==item.Item2);
                    if(existing!=null)WriteHealth(existing,"Reachable",true);
                    var info=Stack(T(item.Item1+"   ·   "+models!.Count+(models.Count==1?" model":" models"),14,Mint,true),Clip(item.Item2,12,Soft));
                    localResults.Children.Add(Box(Dock(info,right:B(existing==null?"Add":"Manage",()=>{
                        if(existing!=null)Settings("Hosts",existing);else Start(item.Item3,item.Item1,item.Item2,models.FirstOrDefault());
                    },"soft")),"16312E",12).M(0,0,0,8));
                }
                if(localResults.Children.Count==0)localResults.Children.Add(T("No model lists found. Start your server, then retry or enter a local address below.",13,Gold,false,10));
                ListSaved();
            }catch(Exception ex){if(!source.IsCancellationRequested)localResults.Children.Add(T(ex.Message,13,Gold));}
            finally{if(accountWork==source)accountWork=null;scan.IsEnabled=true;}
        }),true);
        void ListSaved(){
            saved.Children.Clear();
            foreach(var p in state.Profiles){
                var h=Health(p);var assigned=state.For(current)==p;
                var tag=Clip(h.Text,12,h.Tint,true);
                var label=Stack(Clip(p.Name,15,Ink,true),Clip(Method(p.Kind)+"   /   "+(p.Model==""?"Default":p.Model),12,Soft).M(0,4));
                if(!HardwareConfig.IsLocal(p))label.Children.Add(WatchUsage(p).M(0,5));
                var edit=B("Manage",()=>Settings("Hosts",p),"soft");
                var use=B(assigned?"Selected":"Use",()=>{current.ProfileId=p.Id;job.Team=false;Save();CloseSettings();},assigned?"active":"");
                use.ToolTip="Use for "+current.Name;
                var actions=Row(tag.M(0,0,10),use,edit.M(7));
                saved.Children.Add(Box(Dock(label,ServiceIcon(ServiceFor(p.Kind)),actions),"102223",13,12,assigned?"3B6F5F":Line).M(0,0,0,7));
            }
        }
        ListSaved();
        var savedHeader=Dock(T("Saved connections",16,Ink,true),right:Row(B("AI usage",()=>OpenHub("Subscriptions"),"soft"),scan.M(8)));
        form.Children.Add(savedHeader.M(0,0,0,9));form.Children.Add(saved);form.Children.Add(localResults);
        form.Children.Add(Dock(T("Add an account",16,Ink,true),right:Clip("For "+current.Name,13,Soft)).M(0,15,0,12));
        var cards=new UniformGrid{Columns=2};
        foreach(var service in Services){
            var kind=service.Methods[0];
            var description=Stack(Clip(service.Brand,15,Ink,true),T(service.Caption,12,Soft).M(0,3));
            var button=B(Dock(description,ServiceIcon(service),Glyph("\uE710",14,Soft).M(10)),()=>Start(kind),"",service.Caption);
            button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            button.Background=C("172D2D");button.BorderBrush=C("304946");button.Padding=new(14,13,14,13);
            button.IsEnabled=!state.Hardware.Private||kind is "Local" or "Ollama";
            cards.Children.Add(button.M(0,0,9,9));
        }
        form.Children.Add(cards);
        form.Children.Add(T("CLI connections use the signed-in Windows tool. API keys and ChatGPT plan connections can have separate profiles.",12,Soft).M(0,7));
    }
}
