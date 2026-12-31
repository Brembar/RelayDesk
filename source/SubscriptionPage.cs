using System.Windows;
using System.Windows.Controls;
using static RelayDesk.View;
namespace RelayDesk;

internal partial class Desk{
    void SubscriptionPage(StackPanel form){
        var remote=state.Profiles.Where(p=>!HardwareConfig.IsLocal(p)).ToList();
        bool locked=state.Hardware.Private;
        static bool Reports(Profile p)=>p.Kind is "OpenRouter" or "DeepSeek" or "Codex CLI" or "Google CLI";
        static bool Ready(Profile p)=>Reports(p)&&(Providers.IsCli(p.Kind)?Providers.Installed(p.Kind):p.Cipher!="");
        var eligible=remote.Where(Ready).ToList();
        int version=usageRevision;
        var pulse=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
        var deadline=DateTimeOffset.Now.AddMinutes(15);
        foreach(var point in remote.SelectMany(x=>x.Usage.Models).Where(x=>x.Until.HasValue&&x.Until>DateTimeOffset.Now))
            if(point.Until!.Value<deadline)deadline=point.Until.Value;
        foreach(var account in remote.Where(x=>x.Usage.Checked!=null)){
            var stale=account.Usage.Checked!.Value.AddMinutes(15);
            if(stale>DateTimeOffset.Now&&stale<deadline)deadline=stale;
        }
        pulse.Tick+=(_,_)=>{
            if(!InSettings||hubName!="Subscriptions"||closing){pulse.Stop();return;}
            if(accountWork!=null||version==usageRevision&&DateTimeOffset.Now<deadline)return;
            var offset=(settings.Child as DockPanel)?.Children.OfType<ScrollViewer>().FirstOrDefault()?.VerticalOffset??0;
            pulse.Stop();OpenHub("Subscriptions");
            (settings.Child as DockPanel)?.Children.OfType<ScrollViewer>().FirstOrDefault()?.ScrollToVerticalOffset(offset);
        };
        form.Loaded+=(_,_)=>pulse.Start();form.Unloaded+=(_,_)=>pulse.Stop();
        var progress=T("",13,Soft);
        var refresh=new List<Button>();
        var lines=new Dictionary<Profile,TextBlock>();
        var cancel=B("Cancel",()=>accountWork?.Cancel(),"warn");
        cancel.Visibility=Visibility.Collapsed;
        bool Live()=>InSettings&&!closing&&hubName=="Subscriptions"&&!state.Hardware.Private;
        async Task Fetch(List<Profile> requested){
            if(locked||!Live()||accountWork!=null||App.Testing||requested.Count==0)return;
            if(requested.Count>1&&!Ask("Check usage for these connections?\n\n"+string.Join("\n",requested.Select(p=>p.Name+"   /   "+Method(p.Kind)))+"\n\nThis queries the provider or its signed-in CLI. No task content will be sent."))return;
            using var work=new CancellationTokenSource();
            accountWork=work;cancel.Visibility=Visibility.Visible;
            foreach(var button in refresh)button.IsEnabled=false;
            int success=0;
            try{
                for(int i=0;i<requested.Count;i++){
                    var p=requested[i];
                    if(!Live()||work.IsCancellationRequested)break;
                    progress.Text=$"Checking {i+1} of {requested.Count}   ·   {p.Name}";
                    var row=lines[p];
                    try{
                        var summary=await AccountServices.Usage(p.Connect(),work.Token);
                        work.Token.ThrowIfCancellationRequested();
                        bool available=UsageBook.Available(summary);
                        row.Text=summary+"   /   "+DateTime.Now.ToString("HH:mm");
                        row.Foreground=C(available?Mint:Soft);
                        p.Usage.Store(summary,DateTimeOffset.Now);Save();if(available)success++;
                    }catch(OperationCanceledException)when(work.IsCancellationRequested){break;}
                    catch(Exception error){
                        p.Usage.ClearReport();Save();
                        row.Text=error is OperationCanceledException or TimeoutException?"Timed out. Check the provider dashboard.":error is InvalidOperationException?error.Message:"Unable to read usage. Check access in Accounts and retry.";
                        row.Foreground=C(Gold);
                    }
                }
                progress.Text=work.IsCancellationRequested?"Stopped checking usage.":$"Usage reported for {success} of {requested.Count} selected connections.";
            }finally{
                if(accountWork==work)accountWork=null;
                cancel.Visibility=Visibility.Collapsed;
                foreach(var button in refresh)button.IsEnabled=!state.Hardware.Private;
            }
        }

        var h=state.Hardware;var day=DateOnly.FromDateTime(DateTime.Today);
        var month=h.Ledger.Where(x=>!x.Local&&x.Date.Year==day.Year&&x.Date.Month==day.Month).ToList();
        var check=B("Refresh all",()=>_=Fetch(eligible),"main");
        check.IsEnabled=!locked&&eligible.Count>0;refresh.Add(check);
        var head=Row(B("Accounts",()=>Settings(),"soft"),check.M(7));
        form.Children.Add(Dock(T("AI usage",21,Ink,true),right:head));
        form.Children.Add(T("Refresh checks supported accounts. Plan allowances and balances can be shared across models. Rate windows come from response headers. Personal trackers count completed calls on this PC.",13,Soft).M(0,7,0,15));
        var stats=new System.Windows.Controls.Primitives.UniformGrid{Columns=3};
        void Stat(string title,decimal amount,decimal cap){
            var quota=cap>0?$"£{cap:N2} spending limit":"No spending limit";
            stats.Children.Add(Box(Stack(T(title,12,Soft,true,5),T($"£{amount:N2}",22,cap>0&&amount>=cap?Gold:Mint,true,4),T(quota,12,Soft)),"102223",14,12,Line).M(0,0,8,0));
        }
        Stat("Today   /   estimate",month.Where(x=>x.Date==day).Sum(x=>x.Cost),h.Daily);
        Stat(day.ToString("MMMM")+"   /   estimate",month.Sum(x=>x.Cost),h.Monthly);
        stats.Children.Add(Box(Stack(T("Cloud calls this month",12,Soft,true,5),T(month.Sum(x=>x.Requests).ToString("N0"),22,Blue,true,4),T($"{month.Sum(x=>x.Unpriced):N0} unpriced calls excluded",12,Soft)),"102223",14,12,Line));
        form.Children.Add(stats);
        form.Children.Add(Dock(T("Estimates use your GBP rates across all projects. Review pricing in Compute under Usage & limits.",12,Soft),
            right:B("Compute",()=>OpenHub("Compute"),"soft").M(8)).M(0,8,0,20));
        form.Children.Add(Dock(T("Cloud connections   ·   "+remote.Count,16,Ink,true),right:cancel));
        progress.Text=locked?"Usage requests and external links are paused in Private mode.":eligible.Count+" connections ready for a manual usage check.";
        if(locked)progress.Foreground=C(Gold);
        form.Children.Add(progress.M(0,6,0,12));
        foreach(var p in remote.OrderByDescending(Reports)){
            var service=ServiceFor(p.Kind);
            var actions=new WrapPanel();
            if(Reports(p)){
                var button=B("Refresh",()=>_=Fetch([p]),"soft").M(0,0,7,5);
                button.IsEnabled=!locked&&eligible.Contains(p);
                if(eligible.Contains(p))refresh.Add(button);
                actions.Children.Add(button);
            }
            if(UsageSites.TryGetValue(p.Kind,out var site)){
                var link=B(p.Kind=="ChatGPT"?"Manage usage ↗":"Dashboard ↗",()=>AccountLink(site)).M(0,0,6,5);
                link.IsEnabled=!locked;actions.Children.Add(link);
            }
            actions.Children.Add(B("Manage",()=>Settings("Hosts",p)).M(0,0,0,5));
            var details=p.Kind switch{
                "ChatGPT"=>"Check your ChatGPT plan and remaining allowance in Manage usage.",
                "Codex CLI"=>"Check the plan and reported quota windows.",
                "Google CLI"=>"Check available model quotas.",
                "OpenRouter"=>"Check key usage and remaining allowance in USD.",
                "DeepSeek"=>"Check available balances in the reported currencies.",
                "Custom"=>"Check billing and limits directly with your gateway.",
                _=>"Use the provider dashboard for billing, quotas and reset times."
            };
            if(Reports(p)&&!eligible.Contains(p))details=Providers.IsCli(p.Kind)?"Install the CLI in Manage before checking usage.":"Save an API key in Manage before checking usage.";
            var health=Health(p);
            var card=Stack(Dock(Stack(Clip(p.Name,15,Ink,true),Clip(service.Brand+"   /   "+Method(p.Kind),12,Soft).M(0,3)),
                ServiceIcon(service),T(health.Text,12,health.Tint,true).M(7)));
            var reported=p.Usage.Readout();
            var line=T(reported==""?details:"Account   /   "+reported,13,Soft);lines[p]=line;card.Children.Add(line.M(0,11,0,10));
            foreach(string model in new[]{p.Model}.Concat(p.Usage.Models.Select(x=>x.Model)).Concat(month.Where(x=>x.ProfileId==p.Id&&x.ReportId==p.Usage.Scope).Select(x=>x.Model)).Distinct())
                card.Children.Add(UsageCard(p,model,p.Usage.Models.FirstOrDefault(m=>m.Model==model)??new(){Model=model}));
            card.Children.Add(actions);
            form.Children.Add(Box(card,"132829",14,12,Line).M(0,0,0,9));
        }
        if(remote.Count==0){
            form.Children.Add(Box(Stack(T("Local connections only",16,Mint,true,6),
                T("Add a cloud connection to see its account controls here. OpenRouter, DeepSeek, Codex and Google Antigravity can report usage or balances.",13,Soft,false,11),
                Row(B("Add an account",()=>Settings(),"soft"))),"132829",17,12,Line));
        }
    }
}
