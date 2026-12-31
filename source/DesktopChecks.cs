using System.Net.Http;
using System.Text.Json;
using System.Windows.Media;
using static RelayDesk.View;
namespace RelayDesk;
internal partial class Desk {
    async Task CheckDesktop4(Action<bool,string> check,Func<string,int,int,Task> render){
        var old=project;var before=job;var first=state.Profiles[0];
        var demo=State.Fresh().ActiveProject;demo.Name="Northstar Studio";
        foreach(var member in demo.Roster)member.ProfileId=first.Id;
        var lead=demo.Roster[0];demo.Tasks[0].Name="Prepare the character lighting study";demo.Tasks[0].Stage="Review";
        demo.Tasks.Add(new(){Name="Review the opening sequence",Stage="Backlog",Active=lead.Id});
        var cfg=demo.Intelligence;
        cfg.Cards=[new(){Title="Graphics budget",Body="The frame target is 90 fps on the hero workstation.",Approved=true},
            new(){Title="Audio direction",Body="Soft piano and distant surf. Leave room for dialogue."},
            new(){Title="Launch plan",Body="Review the vertical slice before release.",Approved=true}];
        cfg.Include=true;
        check(RecallEngine.Find(cfg.Cards,"GPU performance")[0].Card.Title=="Graphics budget","Related topics retrieve matching project memory");
        check(RecallEngine.Excerpts(cfg,"music")=="","Search-only memories stay out of prompts");
        check(RecallEngine.Excerpts(cfg,"deployment").Contains("vertical slice"),"Approved memory context matches relevant terms");
        var compact=RecallEngine.Compress([new("user","release deadline on Friday"),new("assistant",new string('a',6000)),new("user","release date")],"release date",6000);
        check(compact.Count==1&&compact[0].Text.Contains("Friday")&&compact[0].Text.EndsWith("release date")&&compact[0].Text.Length<=6000,"Chat compression retains relevant lines and exact user request");
        var policy=new RunPolicy{Minimum=5,Terms="result\n!rejected",Json=true};
        check(policy.Failure("{\"result\":\"ok\"}")==""&&policy.Failure("{\"result\":\"rejected\"}")!=""&&policy.Failure("just result")!="","Quality gates validate structure and required and excluded terms");
        var m=MakeMission(demo,lead,"Review trailer lighting and provide a release checklist");m.Policy=new(){Minimum=250,Retry=true,Terms="Lighting\nPerformance\n!unverified",WaitForGame=true};demo.Missions.Add(m);
        state.Projects.Add(demo);
        var api=new Profile{Kind="OpenAI",Name="OpenAI  ·  example",Model="studio-model",Url=Addresses["OpenAI"]};
        var cli=new Profile{Kind="Codex CLI",Name="Codex  ·  example",Model="default",Url=""};
        var then=DateTimeOffset.Now;
        using var response=new HttpResponseMessage();
        void Header(string name,string value)=>response.Headers.TryAddWithoutValidation(name,value);
        Header("x-ratelimit-remaining-requests","46");Header("x-ratelimit-limit-requests","60");Header("x-ratelimit-reset-requests","2m1s");
        Header("x-ratelimit-remaining-tokens","28400");Header("x-ratelimit-limit-tokens","40000");Header("x-ratelimit-reset-tokens","60s");
        Header("x-unrelated-secret","must not persist");
        var rates=LimitReader.Read(response.Headers,then);
        check(rates.Count==2&&rates[0].Left==46&&rates[0].Reset==then.AddSeconds(121)&&!rates[0].Active(then.AddSeconds(122)),"Provider rate windows expire and remaining is distinct from capacity");
        using var anth=new HttpResponseMessage();
        anth.Headers.TryAddWithoutValidation("anthropic-ratelimit-input-tokens-remaining","7300");
        anth.Headers.TryAddWithoutValidation("anthropic-ratelimit-input-tokens-reset",then.AddMinutes(1).UtcDateTime.ToString("o"));
        anth.Headers.TryAddWithoutValidation("anthropic-ratelimit-tokens-remaining","not a number");
        var rate=LimitReader.Read(anth.Headers,then).Single();check(rate.Reset!=null&&rate.Left==7300&&rate.Unit=="input tokens","Anthropic ISO reset and invalid field omission");
        using var codex=JsonDocument.Parse("""{"rateLimits":{"primary":{"usedPercent":23,"windowDurationMins":300,"resetsAt":2000000000}}}""");
        var plan=Providers.CodexQuota(codex.RootElement);
        check(plan.Contains("77% left")&&plan.Contains("resets"),"Shared CLI allowance expressed as remaining and dated");
        var meter=api.Usage.Meter(api.Model);meter.KnownLeft=3;meter.Until=then.AddHours(1);
        api.Usage.Record(api.Model);api.Usage.Record("another-model");
        check(meter.KnownLeft==2&&api.Usage.Meter("another-model").KnownLeft==null,"Manual model windows tracked independently");
        meter.Until=then.AddMinutes(-1);api.Usage.Record(api.Model);
        check(!meter.ValidManual(then)&&meter.KnownLeft==2,"Expired manual window never silently renews");
        meter.KnownLeft=null;meter.Until=null;meter.MonthlyCalls=100;
        api.Usage.Models.RemoveAt(1);
        var snap=new HardwareUsage{ReportId=api.Usage.Scope,ProfileId=api.Id,Host=api.Name+" / "+api.Model,Model=api.Model,Date=DateOnly.FromDateTime(DateTime.Today),Requests=28,Cost=0.36m,Input=5500,Output=3700};
        try{
            SwitchProject(demo);state.Theme="Dark";ApplyLook();
            OpenHub("Welcome");await render("Welcome",1480,970);await render("HomeCompact",1060,700);
            state.Theme="Light";ApplyLook();await render("Light",1480,970);
            check(C(Ink).Color.R<40&&C("112123").Color.R>240,"Light theme foreground and surface contrast");
            state.Theme="Dark";ApplyLook();
            check(C(Ink).Color.R>235&&C("112123").Color.R<32&&new[]{Mint,Gold,Blue,Soft,Line}.All(s=>{var v=C(s).Color;return v.R==v.G&&v.B==v.G;}),"Monochrome dark mode and neutral accents");
            foreach(var page in new[]{"Recall","Autopilot","Personalise"}){OpenHub(page);await render(page,1500,990);}
            state.Profiles.Add(api);state.Profiles.Add(cli);state.Hardware.Ledger.Add(snap);
            var conn=WithLimits(api.Connect(),api);conn.Observe!.Invoke(response.Headers);await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            check(meter.Rates.Count==2&&!JsonSerializer.Serialize(api.Usage).Contains("must not persist"),"Usage observer persists allowlisted numbers only");
            cli.Usage.Store("Example plan    /    5h  77% left    ·    7d  54% left",then);
            check(MonthFor(api,api.Model).Single()==snap&&!MonthFor(cli,api.Model).Any(),"Model ledger scoped by stable connection and exact ID");
            RenderTasks();OpenHub("Subscriptions");await render("Usage",1500,1050);
            state.Theme="Light";ApplyLook();Settings();await render("AccountsLight",1500,960);
            state.Theme="Dark";ApplyLook();
            check(Providers.GoogleQuota("Gemini 25% used").Contains("75% remaining")&&Providers.GoogleQuota("Gemini 45% remaining").Contains("45% remaining")&&Providers.GoogleQuota("Gemini 45%").StartsWith("Usage unavailable"),"CLI labels distinguish remaining from used and reject ambiguous percentages");
            var detached=SnapshotHost(api);var saved=api.Usage;api.Usage=new();
            check(!MonthFor(api,api.Model).Any()&&WithLimits(detached.Connect(),detached).Observe==null,"A replaced account cannot inherit the prior account’s model meters or receive late headers");
            api.Usage=saved;
            var stale=new UsageBook();stale.Store("Sample",then.AddMinutes(-16));
            check(stale.Readout().Contains("Refresh to update"),"Old account readings are labelled");
            stale.Store("Usage was not reported.",then);check(stale.Readout()=="","Unavailable checks clear a superseded report");
            var roundtrip=State.Read(JsonSerializer.Serialize(state));check(roundtrip.Profiles.First(x=>x.Id==api.Id).Usage.Models[0].MonthlyCalls==100&&roundtrip.ActiveProject.Intelligence.Cards.Count==3,"Usage and project memory survive a workspace reload");
        }finally{
            state.Profiles.Remove(api);state.Profiles.Remove(cli);state.Hardware.Ledger.Remove(snap);
            SwitchProject(old);Select(before);state.Projects.Remove(demo);state.Theme="Dark";ApplyLook();
        }
    }
}
