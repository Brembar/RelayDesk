using System.Globalization;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using static RelayDesk.View;
namespace RelayDesk;

public sealed record RateReading(string Unit,long Left,long? Limit,DateTimeOffset At,DateTimeOffset? Reset){
    public bool Active(DateTimeOffset now)=>At<=now&&now<(Reset??At.AddMinutes(1));
    public string Describe(DateTimeOffset now){
        var left=Left.ToString("N0")+(Limit!=null?" / "+Limit.Value.ToString("N0"):"")+" "+Unit;
        if(!Active(now))return "Last reported   ·   "+left+" left at "+At.LocalDateTime.ToString("dd MMM HH:mm:ss")+"   ·   window elapsed";
        var end=Reset==null?"":"   ·   resets "+Reset.Value.LocalDateTime.ToString(Reset.Value.LocalDateTime.Date==now.LocalDateTime.Date?"HH:mm:ss":"dd MMM HH:mm");
        return left+" left"+end+"    /    as of "+At.LocalDateTime.ToString("HH:mm:ss");
    }
}
public sealed class ModelMeter {
    public string Model {get;set;}="";
    public List<RateReading> Rates {get;set;}=[];
    public int MonthlyCalls {get;set;}
    public long? KnownLeft {get;set;}
    public DateTimeOffset? Until {get;set;}
    public bool ValidManual(DateTimeOffset now)=>KnownLeft!=null&&Until>now;
}
public sealed class UsageBook {
    public string Scope {get;set;}=Guid.NewGuid().ToString("N");
    public static bool Available(string text)=>!string.IsNullOrWhiteSpace(text)&&!text.StartsWith("Usage unavailable")&&!text.StartsWith("Usage was not reported");
    public void ClearReport(){Report="";Checked=null;}
    public string Report {get;set;}="";
    public DateTimeOffset? Checked {get;set;}
    public List<ModelMeter> Models {get;set;}=[];
    public ModelMeter Meter(string model){
        var found=Models.FirstOrDefault(x=>x.Model==model);
        if(found!=null)return found;
        var m=new ModelMeter{Model=model};Models.Add(m);return m;
    }
    public void Record(string model){
        var m=Meter(model);if(m.ValidManual(DateTimeOffset.Now))m.KnownLeft=Math.Max(0,m.KnownLeft!.Value-1);
    }
    public void Store(string summary,DateTimeOffset at){
        if(!Available(summary)){ClearReport();return;}
        Report=summary;Checked=at;
    }
    public string Readout()=>Checked!=null&&Report!=""?
        (Checked.Value.AddMinutes(15)<DateTimeOffset.Now?"Earlier reading   ·   Refresh to update    /    ":"")+Report+"    /    "+Checked.Value.LocalDateTime.ToString("dd MMM HH:mm"):"";
}
internal static class LimitReader {
    static DateTimeOffset? ResetTime(string value,DateTimeOffset at){
        if(value==""||value.Length>48)return null;
        if(DateTimeOffset.TryParseExact(value,["yyyy-MM-dd'T'HH:mm:ssK","yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"],CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var date))
            return date>at.AddDays(31)?null:date;
        var parts=Regex.Matches(value,@"\G(\d{1,7}(?:\.\d{1,6})?)(ms|d|h|m|s)",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
        if(parts.Count==0||parts.Sum(x=>x.Length)!=value.Length)return null;
        double ms=0;
        foreach(Match match in parts)ms+=double.Parse(match.Groups[1].Value,CultureInfo.InvariantCulture)*(match.Groups[2].Value switch{"d"=>86400000,"h"=>3600000,"m"=>60000,"s"=>1000,_=>1});
        return ms>2678400000?null:at.AddMilliseconds(ms);
    }
    public static List<RateReading> Read(HttpResponseHeaders headers,DateTimeOffset at){
        var values=new List<RateReading>();
        string Field(string name)=>headers.TryGetValues(name,out var items)?items.FirstOrDefault()??"":"";
        long? Number(string name)=>long.TryParse(Field(name),NumberStyles.None,CultureInfo.InvariantCulture,out var n)&&n>=0?n:null;
        foreach(var unit in new[]{"requests","tokens","input-tokens","output-tokens","project-tokens"}){
            foreach(bool anthropic in new[]{false,true}){
                string H(string k)=>anthropic?"anthropic-ratelimit-"+unit+"-"+k:"x-ratelimit-"+k+"-"+unit;
                if(Number(H("remaining")) is not long left)continue;
                long? cap=Number(H("limit"));
                if(cap<left||cap==0)cap=null;
                values.Add(new(unit.Replace('-',' '),left,cap,at,ResetTime(Field(H("reset")),at)));
                break;
            }
        }
        return values;
    }
}
internal partial class Desk {
    int usageRevision;
    TextBlock WatchUsage(Profile profile){
        var label=Clip(UsageDigest(profile),12,Soft);
        var tick=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
        void Sync(){string value=UsageDigest(profile);if(label.Text!=value)label.Text=value;label.ToolTip=value;}
        tick.Tick+=(_,_)=>Sync();
        label.Loaded+=(_,_)=>{Sync();tick.Start();};
        label.Unloaded+=(_,_)=>tick.Stop();
        return label;
    }
    Connection WithLimits(Connection c,Profile profile){
        if(HardwareConfig.IsLocal(profile)||Providers.IsCli(c.Kind))return c;
        var real=state.Profiles.FirstOrDefault(x=>x.Id==profile.Id);
        if(real==null||real.Kind!=c.Kind||profile.Usage!=real.Usage)return c;
        var book=real.Usage;
        return c with {Observe=headers=>{
            try{
                var values=LimitReader.Read(headers,DateTimeOffset.Now);
                if(values.Count==0)return;
                _=Dispatcher.InvokeAsync(()=>{
                    if(closing||real.Usage!=book||!state.Profiles.Contains(real))return;
                    var meter=book.Meter(c.Model);
                    if(meter.Rates.Count>0&&meter.Rates[0].At>values[0].At)return;
                    meter.Rates=values;usageRevision++;Later();
                },DispatcherPriority.Normal);
            }catch(Exception e)when(e is FormatException or ArgumentException or InvalidOperationException or RegexMatchTimeoutException){}
        }};
    }
    IEnumerable<HardwareUsage> MonthFor(Profile p,string model){
        var day=DateOnly.FromDateTime(DateTime.Today);
        return state.Hardware.Ledger.Where(x=>!x.Local&&x.Date.Year==day.Year&&x.Date.Month==day.Month&&x.ProfileId==p.Id&&x.ReportId==p.Usage.Scope&&x.Model==model);
    }
    string UsageDigest(Profile p){
        var now=DateTimeOffset.Now;var m=p.Usage.Models.FirstOrDefault(x=>x.Model==p.Model);
        if(m?.Rates.FirstOrDefault(x=>x.Active(now)) is {} r)return "Rate window   ·   "+r.Describe(now);
        if(m?.ValidManual(now)==true)return $"~{m.KnownLeft:N0} calls left   ·   manual estimate";
        if(p.Usage.Checked!=null)return "Account   ·   "+p.Usage.Readout();
        long used=MonthFor(p,p.Model).Sum(x=>(long)x.Requests);
        if(m?.MonthlyCalls>0)return $"{Math.Max(0,m.MonthlyCalls-used):N0} left in your monthly target";
        return $"{used:N0} calls this month    /    Check allowance in AI usage";
    }
    static FrameworkElement Gauge4(long remaining,long capacity){
        var bar=new Grid{Height=5,Margin=new(0,7,0,5)};
        double frac=capacity<=0?0:Math.Clamp((double)remaining/capacity,0,1);
        bar.ColumnDefinitions.Add(new(){Width=new(frac,GridUnitType.Star)});bar.ColumnDefinitions.Add(new(){Width=new(1-frac,GridUnitType.Star)});
        var track=Box(null,Line,0,3);Grid.SetColumnSpan(track,2);bar.Children.Add(track);
        if(frac>0)bar.Children.Add(Box(null,Ink,0,3));
        return bar;
    }
    FrameworkElement UsageCard(Profile p,string model,ModelMeter m){
        var rows=MonthFor(p,model).ToArray();long used=rows.Sum(x=>(long)x.Requests);
        long tokens=rows.Sum(x=>x.Input+x.Output);
        var now=DateTimeOffset.Now;bool primary=model==p.Model;
        var edit=B("Set tracker",()=>EditMeter(p,model),"soft");
        var body=Stack(Dock(Stack(Clip((model==""?"Provider default":model)+(primary?"    ·    Selected":""),14,Ink,true),
            T($"{used:N0} calls this month   ·   ~{tokens:N0} tokens"+(rows.Any(r=>r.Unpriced>0)?"   ·   price unavailable":used>0?$"   ·   ~£{rows.Sum(r=>r.Cost):N4}":""),12,Soft).M(0,4)),right:edit));
        if(m.MonthlyCalls>0){
            long remaining=Math.Max(0,m.MonthlyCalls-used);
            body.Children.Add(T($"{remaining:N0} of {m.MonthlyCalls:N0} left in your monthly call target",13,Ink,true).M(0,11));
            body.Children.Add(Gauge4(remaining,m.MonthlyCalls));
        }
        if(m.KnownLeft!=null)body.Children.Add(T(m.ValidManual(now)?$"Your estimate    /    ~{m.KnownLeft:N0} calls left until {m.Until!.Value.LocalDateTime:dd MMM HH:mm}":"Manual window expired. Enter the next allowance.",13,Soft).M(0,8));
        foreach(var rate in m.Rates){
            var label=T("",13,Ink);var group=Stack(label).M(0,8);body.Children.Add(group);
            var gauge=rate.Limit>0?Gauge4(rate.Left,rate.Limit.Value):null;
            if(gauge!=null)group.Children.Add(gauge);
            void Paint(){
                var time=DateTimeOffset.Now;bool live=rate.Active(time);
                label.Text=(live?"Provider rate    /    ":"")+rate.Describe(time);label.Foreground=C(live?Ink:Soft);
                if(gauge!=null)gauge.Visibility=live?Visibility.Visible:Visibility.Collapsed;
            }
            Paint();
            var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
            timer.Tick+=(_,_)=>{Paint();if(!rate.Active(DateTimeOffset.Now))timer.Stop();};
            group.Loaded+=(_,_)=>{Paint();if(rate.Active(DateTimeOffset.Now))timer.Start();};group.Unloaded+=(_,_)=>timer.Stop();
        }
        if(m.Rates.Count==0&&m.KnownLeft==null&&m.MonthlyCalls==0)
            body.Children.Add(T("No model allowance reported. Check account usage or set a personal tracker.",12,Soft).M(0,7));
        return Box(body,"0A1719",13,9,Line).M(0,0,0,10);
    }
    void EditMeter(Profile p,string model){
        var original=p.Usage.Models.FirstOrDefault(x=>x.Model==model);
        var cap=Input(original?.MonthlyCalls.ToString()??"0");var left=Input(original?.KnownLeft?.ToString()??"");
        var end=Input((original?.Until?.LocalDateTime??DateTime.Now.AddHours(5)).ToString("yyyy-MM-dd HH:mm"));
        var body=Stack(T(p.Name+"    /    "+(model==""?"Provider default":model),15,Ink,true,12),Label("Monthly call target · 0 turns it off"),cap,
            Label("Calls remaining from your last check · clear to disable").M(0,12,0,6),left,Label("Reset in local time · yyyy-MM-dd HH:mm").M(0,12,0,6),end,
            T("Each completed model call here counts once. Other apps and provider-specific weighting can change the actual allowance. Targets are informational. Set spending limits in Compute.",13,Soft).M(0,13));
        Dialog("Track a model",body,()=>{
            if(!int.TryParse(cap.Text,out var max)||max<0){Alert("Enter a non-negative monthly target.");return false;}
            int? manual=null;DateTimeOffset? reset=null;
            if(left.Text.Trim()!=""){
                if(!int.TryParse(left.Text,out int n)||n<0||!DateTime.TryParseExact(end.Text.Trim(),"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.AssumeLocal,out var due)||due<=DateTime.Now){
                    Alert("Enter a non-negative remaining count and a future local reset date.");return false;
                }
                manual=n;reset=due;
            }
            var m=p.Usage.Meter(model);m.MonthlyCalls=max;m.KnownLeft=manual;m.Until=reset;Save();OpenHub("Subscriptions");return true;
        });
    }
}
