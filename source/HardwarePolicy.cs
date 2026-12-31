using System.Diagnostics;
using System.Net;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace RelayDesk;

public record HardwarePrice(decimal Input, decimal Output) {
    public decimal Cost(long inputTokens, long outputTokens) =>
        (Input*inputTokens + Output*outputTokens)/1_000_000m;
}

public sealed class HardwareUsage {
    public string ProfileId {get;set;}="";
    public string ReportId {get;set;}="";
    public string Model {get;set;}="";
    public DateOnly Date { get; set; }
    public string Project { get; set; } = "";
    public string Host { get; set; } = "";
    public bool Local { get; set; }
    public int Requests { get; set; }
    public int Unpriced { get; set; }
    public long Input { get; set; }
    public long Output { get; set; }
    public decimal Cost { get; set; }
    public decimal Saved { get; set; }
}

public sealed class HardwareConfig {
    public bool Private { get; set; }
    public bool Routing { get; set; }
    public bool Gaming { get; set; }
    public bool PauseLocal { get; set; }
    public string Games { get; set; } = "";
    public string SimpleId { get; set; } = "";
    public string ComplexId { get; set; } = "";
    public string VisionId { get; set; } = "";
    public string FallbackId { get; set; } = "";
    public int Threshold { get; set; } = 2000;
    public string Triggers { get; set; } = "architecture,debug,optimise,refactor,deep analysis";
    public decimal Daily { get; set; }
    public decimal Monthly { get; set; }
    public int ReserveTokens { get; set; } = 4096;
    public Dictionary<string,HardwarePrice> Prices { get; set; } = [];
    public List<HardwareUsage> Ledger { get; set; } = [];
    public string ServerExe { get; set; } = "";
    public string Gguf { get; set; } = "";
    public int LocalPort { get; set; } = 8080;
    public int Context { get; set; } = 32768;
    public string Layers { get; set; } = "auto";
    public int IdleMinutes { get; set; } = 30;
    public int OllamaMinutes { get; set; } = 10;
    public string Projector { get; set; } = "";
    public static bool IsLocal(Profile p) => p.Kind is "Local" or "Ollama";
    public static bool IsCloudModel(string model) =>
        model.Trim().EndsWith(":cloud",StringComparison.OrdinalIgnoreCase) ||
        model.Trim().EndsWith("-cloud",StringComparison.OrdinalIgnoreCase);
    public static Uri Loopback(string address) {
        if (!Uri.TryCreate(address,UriKind.Absolute,out var uri) ||
            uri.Scheme is not ("http" or "https") ||
            uri.UserInfo!="" || uri.Query!="" || uri.Fragment!="" ||
            !(uri.Host.Equals("localhost",StringComparison.OrdinalIgnoreCase) ||
              IPAddress.TryParse(uri.Host,out var ip) && IPAddress.IsLoopback(ip)))
            throw new InvalidOperationException("Set a local server to an HTTP or HTTPS loopback address in Accounts.");
        return uri;
    }
    public static void CheckLocal(Profile p){
        Loopback(p.Url);
        if (IsCloudModel(p.Model))
            throw new InvalidOperationException("Choose an on-device model. Cloud-tagged models require a cloud connection.");
    }
    public static long Tokens(int chars) => (Math.Max(0,(long)chars)+3L)/4L;
    public static string PricingKey(Profile p)=>p.Id+"|"+p.Kind+"|"+p.Model;
    public Profile Choose(IReadOnlyList<Profile> profiles, Profile assigned, string question, bool vision) {
        Profile? Find(string id)=>profiles.FirstOrDefault(p=>p.Id==id);
        bool advanced = (Threshold>0 && question.Length>=Threshold) ||
            Triggers.Split([',','\n'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)
                .Any(word=>question.Contains(word,StringComparison.OrdinalIgnoreCase));
        string key=vision?VisionId:advanced?ComplexId:SimpleId;
        var p=Routing&&key!="" ? Find(key)??throw new InvalidOperationException("A routing host is missing. Review routing before sending.") : assigned;
        if(Private&&!IsLocal(p)){
            if(vision)throw new InvalidOperationException("Private mode requires a local vision host.");
            if(Routing&&Find(SimpleId) is Profile simple&&IsLocal(simple))p=simple;
            else if(IsLocal(assigned))p=assigned;
            else throw new InvalidOperationException("Private mode blocks cloud hosts. Choose a local connection.");
        }
        if(IsLocal(p))CheckLocal(p);
        return p;
    }
    public string? PauseReason(){
        if(PauseLocal)return "Local inference is paused. Resume it on the hardware page.";
        if(!Gaming)return null;
        try{
            if(SHQueryUserNotificationState(out var result)==0 && result==3)
                return "Gaming mode paused new local requests while Direct3D is full screen.";
        }catch(EntryPointNotFoundException){}
        foreach(string game in Games.Split([',','\n'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)){
            var name=game.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?game[..^4]:game;
            if(name.Length==0)continue;
            try{
                var processes=Process.GetProcessesByName(name);
                foreach(var process in processes)process.Dispose();
                if(processes.Length>0)return "Gaming mode paused new local requests while "+name+" is running.";
            }catch(InvalidOperationException){}
        }
        return null;
    }
    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);
}

internal partial class Desk {
    private sealed record RunEstimate(string Project, HardwarePrice? Rates, HardwarePrice? Reference);
    private readonly ConditionalWeakTable<Profile,RunEstimate> estimates = new();
    private readonly Dictionary<Profile, decimal> spendingHolds = new();
    private RunEstimate Quote(Profile p){
        var h=state.Hardware;
        var rates=h.Prices.GetValueOrDefault(HardwareConfig.PricingKey(p));
        var reference=state.Profiles.FirstOrDefault(x=>x.Id==h.ComplexId&&!HardwareConfig.IsLocal(x));
        var comparison=reference==null?null:h.Prices.GetValueOrDefault(HardwareConfig.PricingKey(reference));
        return new(state.ProjectName,rates,comparison);
    }
    private Task<Profile> RouteAsync(Agent a,Profile assigned,string question,bool vision,CancellationToken token){
        token.ThrowIfCancellationRequested();
        var p=state.Hardware.Choose(state.Profiles,assigned,question,vision);
        // Bind the exact host for approval and keep independent reservations per in-flight request.
        var result=new Profile{Usage=p.Usage,Id=p.Id,Name=p.Name,Kind=p.Kind,Url=p.Url,Model=p.Model,Cipher=p.Cipher,Effort=p.Effort};
        estimates.Add(result,Quote(p));
        return Task.FromResult(result);
    }
    private void CheckBudget(Profile p,int inputChars){
        var h=state.Hardware;
        if(HardwareConfig.IsLocal(p)){
            HardwareConfig.CheckLocal(p);
            if(h.PauseReason() is string msg)throw new InvalidOperationException(msg);
            TouchLocalServer(p);
            return;
        }
        if(h.Private)throw new InvalidOperationException("Private mode blocks cloud requests.");
        var quote=estimates.GetValue(p,Quote);
        if(h.Daily<=0&&h.Monthly<=0)return;
        if(quote.Rates is null)throw new InvalidOperationException("Enter a price for "+p.Name+" before sending with spending limits enabled.");
        var today=DateOnly.FromDateTime(DateTime.Today);
        var pending=spendingHolds.Where(x=>x.Key!=p).Sum(x=>x.Value);
        var forecast=quote.Rates.Cost(HardwareConfig.Tokens(inputChars),h.ReserveTokens);
        var month=h.Ledger.Where(x=>x.Date.Year==today.Year&&x.Date.Month==today.Month&&!x.Local).ToList();
        if(h.Daily>0&&month.Where(x=>x.Date==today).Sum(x=>x.Cost)+pending+forecast>h.Daily)
            throw new InvalidOperationException("The estimated charge would exceed your daily limit.");
        if(h.Monthly>0&&month.Sum(x=>x.Cost)+pending+forecast>h.Monthly)
            throw new InvalidOperationException("The estimated charge would exceed your monthly limit.");
        spendingHolds[p]=forecast;
    }
    private void ReleaseBudget(Profile p){
        spendingHolds.Remove(p);
        if(HardwareConfig.IsLocal(p))EndLocalRequest(p);
    }
    private void RecordUsage(Profile p,int inputChars,int outputChars){
        var h=state.Hardware;
        bool local=HardwareConfig.IsLocal(p);
        var quote=estimates.GetValue(p,Quote);
        var date=DateOnly.FromDateTime(DateTime.Today);
        string host=p.Name+" / "+(p.Model==""?"Auto":p.Model);
        var row=h.Ledger.FirstOrDefault(x=>x.Date==date && x.Project==quote.Project && x.Host==host && x.Local==local && x.ProfileId==p.Id && x.ReportId==p.Usage.Scope && x.Model==p.Model);
        if(row==null){
            row=new HardwareUsage{Date=date,Project=quote.Project,Host=host,Local=local,ProfileId=p.Id,ReportId=p.Usage.Scope,Model=p.Model};
            h.Ledger.Add(row);
        }
        long input=HardwareConfig.Tokens(inputChars),output=HardwareConfig.Tokens(outputChars);
        row.Input+=input;row.Output+=output;row.Requests++;
        if(!local&&state.Profiles.Any(x=>x.Id==p.Id&&p.Usage==x.Usage)){p.Usage.Record(p.Model);usageRevision++;}
        if(local)row.Saved+=quote.Reference?.Cost(input,output)??0;
        else if(quote.Rates is null)row.Unpriced++;
        else row.Cost+=quote.Rates.Cost(input,output);
        ReleaseBudget(p);
        Later();
    }
}
