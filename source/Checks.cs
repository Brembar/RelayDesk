using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;

namespace RelayDesk;
internal partial class Desk {
    public async Task Test(){
        void Check(bool result,string title){
            if(!result)throw new Exception(title);
            File.AppendAllText("test-results.txt","PASS   "+title+"\n");
        }
        File.WriteAllText("test-results.txt","RelayDesk 4.0 Desktop RC\n");
        WindowStartupLocation=WindowStartupLocation.Manual;Left=-18000;Top=-18000;
        ShowInTaskbar=false;ShowActivated=false;Opacity=0;Show();
        await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
        Check(IsLoaded&&new System.Windows.Interop.WindowInteropHelper(this).Handle!=0,"Native window startup");
        async Task Render(string name,int w=1440,int h=900){
            shell.HorizontalAlignment=HorizontalAlignment.Left;shell.VerticalAlignment=VerticalAlignment.Top;
            Width=w;Height=h;
            shell.Width=w;shell.Height=h;
            shell.Measure(new Size(w,h));shell.Arrange(new Rect(0,0,w,h));shell.UpdateLayout();
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            var frame=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);frame.Render(shell);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(frame));
            using var file=File.Create(name+".png");png.Save(file);
            Check(file.Length>10000,name+" rendered");
        }
        await Render("Workspace");
        Settings();await Render("Settings");
        static IEnumerable<DependencyObject> Widgets(DependencyObject root){
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){
                var child=VisualTreeHelper.GetChild(root,i);
                yield return child;
                foreach(var desc in Widgets(child))yield return desc;
            }
        }
        void Press(string text){
            shell.UpdateLayout();
            var button=Widgets(settings).OfType<System.Windows.Controls.Button>().Single(x=>x.Content as string==text);
            if(!button.IsEnabled)throw new InvalidOperationException(text+" disabled");
            button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        }
        var methods=Services.SelectMany(s=>s.Methods).ToList();
        Check(methods.Distinct().Count()==15&&methods.All(Addresses.ContainsKey),"Ten provider cards and 15 distinct connection methods");
        Check(UniqueAccount([new(){Name="Claude"},new(){Name="claude 2"}],"Claude")=="Claude 3","Separate account names without collisions");
        foreach(var kind in methods){
            var profile=new Profile{Kind=kind,Name=DefaultName(kind),Url=Addresses[kind]};
            Settings("Hosts",profile,true);shell.UpdateLayout();
            var buttons=Widgets(shell).OfType<System.Windows.Controls.Button>().Select(x=>x.Content as string).OfType<string>().ToList();
            Check(buttons.Contains("Check connection")&&buttons.Contains("Save connection"),kind+" connection editor");
            if(Providers.IsCli(kind)){
                var installed=Providers.Installed(kind);
                Check(installed?buttons.Any(b=>b.StartsWith("Sign in with ")):buttons.Contains(CliSetup.CanInstall(kind)?"Install CLI":kind=="Grok CLI"?"Installation guide":"Get App Installer"),kind+" setup matches installation state");
                Check(CliSetup.Locate(kind,[])==null,kind+" missing binary detection");
            }
            if(kind=="ChatGPT"){
                Check(profile.Connect().Key==profile.Id&&buttons.Contains("Continue with ChatGPT"),"ChatGPT direct sign-in uses per-account reference");
                await Render("ChatGPT");
            }
            if(kind=="Claude CLI")await Render("ClaudeSetup");
            if(kind=="Grok CLI")await Render("GrokSetup",1060,660);
            if(kind=="Google CLI")await Render("GoogleSetup");
            if(kind=="OpenRouter")await Render("OpenRouter");
        }
        foreach(var (tool,package) in new[]{("Claude CLI","Anthropic.ClaudeCode"),("Google CLI","Google.AntigravityCLI"),("Codex CLI","OpenAI.Codex")})
            Check(CliSetup.InstallArguments(tool).SequenceEqual(new[]{"install","--id",package,"--exact","--source","winget","--scope","user","--no-upgrade"}),tool+" exact user install");
        static bool Rejected(Action attempt){
            try{attempt();return false;}catch(Exception e) when(e is ArgumentException or InvalidOperationException){return true;}
        }
        Check(Rejected(()=>CliSetup.InstallArguments("Other CLI"))&&Rejected(()=>CliSetup.InstallArguments("Grok CLI")),"Only supported WinGet installers");
        Check(Rejected(()=>CheckedAddress("Local","https://example.com/v1"))&&Rejected(()=>CheckedAddress("Grok","https://example.com/v1"))&&Rejected(()=>CheckedAddress("Custom","http://example.com")),"Local isolation, provider endpoint and HTTPS requirements");
        Check(EligibleModels("Ollama",["model:cloud","local","local","other-cloud","bad\nmodel"]).SequenceEqual(new[]{"local"}),"Filter cloud-labelled and invalid local model IDs");
        Check(ChatGptAuth.ValidateCallback("state","app","state","","code","")=="app"&&Rejected(()=>ChatGptAuth.ValidateCallback("state",null,"changed","app","code",""))&&Rejected(()=>ChatGptAuth.ValidateCallback("state","app","state","other","code","")),"ChatGPT callback state and account registration");
        using(var usage=JsonDocument.Parse("""{"data":{"usage_daily":1.15,"usage":5.25,"limit_remaining":3.70}}""")){
            var display=AccountServices.FormatUsage("OpenRouter",usage.RootElement);
            Check(display.Contains("1.15")&&display.Contains("5.25")&&display.Contains("3.70"),"OpenRouter key usage");
        }
        using(var balance=JsonDocument.Parse("""{"balance_infos":[{"currency":"USD","total_balance":"8.25"}]}"""))
            Check(AccountServices.FormatUsage("DeepSeek",balance.RootElement).Contains("USD 8.25"),"DeepSeek balance");
        var grok=new Connection("Grok",GrokApi.Endpoint,"fixture","test-key");
        Check(Rejected(()=>AccountServices.Auth(grok,"https://example.com/models",GrokApi.Endpoint,HttpMethod.Get)),"Grok refuses alternate host");
        var grokBody=JsonSerializer.Serialize(GrokApi.RequestBody(grok,"instructions",[new("user","question",[1,2])]));
        Check(!grokBody.Contains("test-key")&&grokBody.Contains("input_image")&&grokBody.Contains("\"store\":false"),"Grok image turn and no key in body");
        using(var body=new StringContent("data: {\"type\":\"response.output_text.delta\",\"delta\":\"Test\"}\n\ndata: {\"type\":\"response.completed\"}\n\n")){
            var outputText=new StringBuilder();
            Check(await GrokApi.Parse(body,x=>outputText.Append(x),default)=="Test"&&outputText.ToString()=="Test","Grok streaming fixture");
        }
        Settings();
        foreach(string section in new[]{"Agents","Voice","Look","Computers","Data","Live controls","Install"}){Settings(section);shell.UpdateLayout();}
        Settings("Live controls");await Render("LiveControls");
        foreach(var page in hubs){
            OpenHub(page);shell.UpdateLayout();
            if(page=="Compute")await Task.Delay(850);
            if(page is "Exchange" or "Compute" or "Queue")await Render(page);
            if(page is "People" or "Overlay" or "Team" or "Extensions" or "Subscriptions" or "Privacy" or "Models" or "Timeline")await Render(page);
            if(page is "Workflows" or "Project DNA" or "Search" or "Workers" or "Backups" or "Bridges" or "Deployment" or "Sandbox" or "Trials" or "Offline" or "Suggestions")await Render(page,1500,990);
        }
        CloseSettings();Check(state.Profiles.Count==1,"Settings navigation");
        await CheckKnowledge(Check);await CheckSharing(Check);await CheckOverlay(Check);await CheckModels(Check);
        await CheckWorkflows(Check);await CheckNetwork(Check);await CheckDiscovery(Check);await CheckDeployment(Check);
        await CheckLab(Check,Render);
        await CheckOffice(Check,Render);
        await CheckBranches(Check,Render);
        await CheckGameKit(Check,Render);
        await CheckStudio(Check,Render);
        await CheckDesktop4(Check,Render);
        await CheckRewind(Check,Render);
        await CheckFleet(Check,Render);
        await CheckArena(Check,Render);
        await CheckCreative(Check,Render);
        await CheckDeveloper(Check,Render);
        await CheckConnect(Check,Render);
        var w=new AppWindow(1,"sample","demo");
        Check(Proposed.Parse("DESKTOP {\"action\":\"click\",\"x\":0.2,\"y\":0.8}",w,[])!=null,"Valid proposal");
        Check(Proposed.Parse("DESKTOP {\"action\":\"click\",\"x\":4,\"y\":0.8}",w,[])==null&&Proposed.Parse("DESKTOP {\"action\":\"shell\",\"value\":\"test\"}",w,[])==null,"Invalid proposals rejected");
        Check(Providers.Unseal(Providers.Seal("dummy"))=="dummy","DPAPI round trip");
        var catalogue=ExchangePack.Catalogue();
        var example=new Project();
        foreach(var pack in catalogue)ExchangePack.Decode(pack.Encode()).AddTo(example,state.Profiles[0],false,true);
        Check(example.Skills.Count>=5&&example.Roster.Count>=6&&example.Roster.All(x=>!x.CloudAllowed&&!x.DesktopAllowed&&!x.FilesAllowed&&!x.TerminalAllowed&&!x.InTeam),"Agent exchange round trip without permission grants");
        var scratch=Directory.CreateDirectory(Path.GetFullPath("check-"+Guid.NewGuid().ToString("N"))).FullName;
        try{
            var codexDir=Directory.CreateDirectory(Path.Combine(scratch,"OpenAI.Codex"+CliSetup.WinGetSuffix)).FullName;
            var hostArch=System.Runtime.InteropServices.RuntimeInformation.OSArchitecture==System.Runtime.InteropServices.Architecture.Arm64?"aarch64":"x86_64";
            var codexExe=Path.Combine(codexDir,"codex-"+hostArch+"-pc-windows-msvc.exe");
            File.WriteAllBytes(codexExe,[]);
            Check(CliSetup.Locate("Codex CLI",[codexDir])==codexExe,"Codex WinGet package detection before PATH refresh");
            File.WriteAllBytes(Path.Combine(scratch,"agent-host.exe"),[]);
            Check(CliSetup.Locate("Grok CLI",[scratch])==null,"Ignore unrelated agent-host executables");
            var cfg=new ProjectToolsConfig{Root=Directory.CreateDirectory(Path.Combine(scratch,"demo")).FullName};
            Directory.CreateDirectory(Path.Combine(cfg.Root,"Content"));
            cfg.AgentFolders[current.Id]="Content";
            var storage=cfg.ForAgent(example.Id,current.Id,Path.Combine(scratch,"cache"));
            byte[] before=Encoding.UTF8.GetBytes("first"),after=Encoding.UTF8.GetBytes("second");
            storage.Commit("notes.txt",null,before,"create");
            storage.Commit("notes.txt",before,after,"edit");
            var snapshot=storage.Versions().Single(x=>x.Reason=="Before edit"&&storage.RestoreBytes(x).SequenceEqual(before));
            storage.Commit("notes.txt",after,storage.RestoreBytes(snapshot),"restore");
            Check(storage.Read("notes.txt")!.SequenceEqual(before),"Checkpoint and restore round trip");
            bool escape=false;
            try{storage.Resolve(@"..\outside.md",true);}catch(IOException){escape=true;}
            Check(escape&&storage.Scoped,"Agent folder boundary");
        }finally{Directory.Delete(scratch,true);}
        Check(RecognizeWake("Astra, review this","Astra")=="review this"&&RecognizeWake("Astral","Astra")==null,"Wake phrase boundary");
        Check(ReleaseInstaller.Portable().Files.Count==4,"Portable runtime files");
        using var server=new TcpListener(IPAddress.Loopback,0);server.Start();
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var token=timeout.Token;
        var p=state.Profiles[0];p.Url="http://127.0.0.1:"+((IPEndPoint)server.LocalEndpoint).Port+"/v1";
        var requests=new List<string>();
        async Task Mock(int count,string[]? replies=null){
            for(int i=0;i<count;i++){
                using var socket=await server.AcceptTcpClientAsync(token);
                var stream=socket.GetStream();
                using var reader=new StreamReader(stream,Encoding.ASCII);
                string first=(await reader.ReadLineAsync(token))!;
                File.AppendAllText("test-results.txt",DateTime.Now.ToString("HH:mm:ss.fff")+" "+first+"\n");
                int length=0;
                while(await reader.ReadLineAsync(token) is {Length:>0} header)
                    if(header.StartsWith("Content-Length:",StringComparison.OrdinalIgnoreCase))length=int.Parse(header.Split(':')[1]);
                var raw=new char[length];if(length>0)await reader.ReadBlockAsync(raw,token);
                if(length>0)requests.Add(new string(raw));
                bool get=first.StartsWith("GET");
                var data=get?"{\"data\":[{\"id\":\"test-model\"}]}":"data: {\"choices\":[{\"delta\":{\"content\":\"Test response\"}}]}\n\ndata: [DONE]\n\n";
                if(!get&&replies!=null)data="data: "+JsonSerializer.Serialize(new{choices=new[]{new{delta=new{content=replies[i]}}}})+"\n\ndata: [DONE]\n\n";
                var mime=get?"application/json":"text/event-stream";
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: {mime}\r\nContent-Length: {data.Length}\r\nConnection: close\r\n\r\n{data}"),token);
            }
        }
        File.AppendAllText("test-results.txt",DateTime.Now.ToString("HH:mm:ss.fff")+"  Start loopback\n");
        var listRequest=Task.Run(()=>Mock(1));
        var found=await LocalProbe(p.Url,"Local",token);await listRequest;
        Check(found.SequenceEqual(new[]{"test-model"})&&requests.Count==0,"Local model discovery without inference");
        var localSetup=new Profile{Name="Loopback fixture",Url=p.Url};
        Settings("Hosts",localSetup,true);
        var uiServer=Task.Run(()=>Mock(1));Press("Check connection");await uiServer;
        while(accountWork!=null)await Task.Delay(20,token);
        Press("Save & use for "+current.Name);
        Check(state.For(current)==localSetup&&localSetup.Model=="test-model"&&!InSettings&&requests.Count==0,"Check connection, select a discovered model and assign it to Lead");
        var stored=State.Read(JsonSerializer.Serialize(state));
        Check(stored.For(stored.Agents[0]).Id==localSetup.Id&&stored.Profiles.Count==2,"Connection survives reload with agent assignment");
        current.ProfileId=p.Id;state.Profiles.Remove(localSetup);
        var apiSetup=new Profile{Kind="OpenAI",Name="API fixture",Url=Addresses["OpenAI"],Model="test-model"};
        Settings("Hosts",apiSetup,true);shell.UpdateLayout();
        Widgets(settings).OfType<System.Windows.Controls.PasswordBox>().Single().Password="temporary-fixture-only";
        Press("Save connection");
        Check(state.Profiles.Contains(apiSetup)&&!JsonSerializer.Serialize(state).Contains("temporary-fixture-only")&&apiSetup.Connect().Key=="temporary-fixture-only","API editor stores a protected key without contacting provider");
        Settings("Hosts",apiSetup);Press("Save connection");
        Check(apiSetup.Connect().Key=="temporary-fixture-only","Blank key edit preserves stored credentials");
        state.Profiles.Remove(apiSetup);CloseSettings();
        var mock=Task.Run(()=>Mock(36));
        job.Brief="shared project";job.Draft="Initial task";job.Team=true;state.Sequential=false;
        await Send();
        if(job.Entries.Any(x=>x.Note))throw new Exception(string.Join("\n",job.Entries.Select(e=>e.Text))+" | "+mock.Exception+" "+requests.Count);
        Check(job.Entries.Count==4&&job.Entries.Skip(1).All(x=>x.Text=="Test response"),"Parallel team via local model detection and SSE");
        SetAgent(state.Agents[1]);job.Draft="Continue";await Send();
        Check(requests.Count==4&&requests[^1].Contains("shared project")&&requests[^1].Contains("Test response")&&requests[^1].Contains("Continue"),"Shared brief and cross-agent context");
        Tab(1);await Render("Output",1060,660);
        Tab(2);shell.UpdateLayout();
        NewTask();Check(job.Entries.Count==0&&job.Brief=="","Task isolation");
        state.Sequential=true;job.Team=true;job.Draft="Run in order";await Send();
        Check(!requests[4].Contains("Test response")&&requests[5].Contains("Test response")&&requests[6].Contains("Builder")&&requests[6].Contains("Lead"),"Sequential handoff");
        project.Knowledge="Project memory signal";
        project.Mode="Council";job.Team=true;job.Draft="Compare the answers";await Send();
        Check(requests.Count==11&&requests[10].Contains("chair the council")&&requests[9].Contains("Project memory signal"),"Council comparison and persistent notes");
        project.Mode="Director";job.Team=true;job.Draft="Delegate the task";await Send();
        Check(requests.Count==15&&requests[11].Contains("Assign one concrete")&&requests[14].Contains("Review the actual"),"Director delegation and synthesis");
        job.Team=false;project.Verify=true;job.Draft="Review this";await Send();
        Check(requests.Count==17&&requests[16].Contains("Check prior answers"),"Self-review pass");project.Verify=false;
        var scheduled=new Plan{Name="Overnight review",AgentId=current.Id,Prompt="Find unresolved work"};
        project.Plans.Add(scheduled);
        await ExecutePlan(project,scheduled);await mock;
        Check(!scheduled.Enabled&&scheduled.Result=="Completed"&&Report(project).Contains("Test response"),"One-time queue and report");
        var spare=new Profile{Name="Backup",Model="test-model",Url=p.Url};
        state.Profiles.Add(spare);state.Hardware.FallbackId=spare.Id;
        using(var offline=new TcpListener(IPAddress.Loopback,0)){
            offline.Start();int port=((IPEndPoint)offline.LocalEndpoint).Port;offline.Stop();
            var original=p.Url;p.Url="http://127.0.0.1:"+port+"/v1";
            var retry=Task.Run(()=>Mock(1));
            job.Draft="Retry locally";await Send();
            Check(job.Entries.Last().Source.Contains("Backup")&&!job.Entries.Last().Note,"Offline local host retries once on local fallback");
            await retry;p.Url=original;
        }
        state.Hardware.FallbackId="";state.Profiles.Remove(spare);
        var tomorrow=new Plan{Repeat="Daily",Next=DateTime.Now.AddDays(-3)};
        tomorrow.Advance(DateTime.Now);Check(tomorrow.Next>DateTime.Now&&tomorrow.Next<=DateTime.Now.AddDays(1),"Missed-run deduplication");
        var cloud=new Profile{Kind="OpenAI",Name="Test cloud",Url="https://api.openai.com/v1"};
        state.Profiles.Add(cloud);state.Hardware.Routing=true;state.Hardware.SimpleId=cloud.Id;
        var budget=new HardwareConfig{Daily=0.006m,ReserveTokens=4000};
        budget.Prices[HardwareConfig.PricingKey(cloud)]=new HardwarePrice(1,1);
        var originalPolicy=state.Hardware;state.Hardware=budget;
        var firstHost=await RouteAsync(current,cloud,"A",false,token);
        var secondHost=await RouteAsync(current,cloud,"B",false,token);
        CheckBudget(firstHost,400);bool blockedByHold=false;
        try{CheckBudget(secondHost,400);}catch(InvalidOperationException){blockedByHold=true;}
        ReleaseBudget(firstHost);CheckBudget(secondHost,400);ReleaseBudget(secondHost);
        Check(blockedByHold,"Parallel budget reservation and release");
        state.Hardware=originalPolicy;
        var block=new Plan{Name="Restricted run",AgentId=current.Id,Prompt="Test"};
        await ExecutePlan(project,block);Check(block.Result=="Review needed"&&state.Jobs[0].Entries[0].Text.Contains("blocked"),"Scheduled cloud escalation blocked");
        state.Hardware.Routing=false;state.Hardware.Private=true;bool denied=false;
        try{await RouteAsync(current,cloud,"example",false,token);}catch(InvalidOperationException){denied=true;}
        Check(denied,"Private mode enforced");state.Hardware.Private=false;
        var legacy=JsonSerializer.Serialize(new {Agents=state.Agents,Profiles=state.Profiles,Jobs=state.Jobs});
        Check(State.Read(legacy).Jobs.Count==state.Jobs.Count,"0.1 workspace migration");
        var isolated=State.Fresh().ActiveProject;isolated.Name="Second project";
        foreach(var member in isolated.Roster)member.ProfileId=p.Id;
        state.Projects.Add(isolated);
        isolated.Tasks[0].Interrupted=true;isolated.Tasks[0].RetryText="Recover me";
        var recovered=State.Read(JsonSerializer.Serialize(state));
        Check(recovered.Projects[1].Knowledge==""&&recovered.Projects[1].Tasks[0].Draft=="Recover me","Project isolation and crash recovery");
        OpenHub("Board");await Render("Board");CloseSettings();
        await StartCompanion("127.0.0.1");
        try{
            var expected=certificate!.GetCertHashString(System.Security.Cryptography.HashAlgorithmName.SHA256);
            using var http=new HttpClient(new HttpClientHandler{UseProxy=false,ServerCertificateCustomValidationCallback=(_,cert,_,_)=>cert?.GetCertHashString(System.Security.Cryptography.HashAlgorithmName.SHA256)==expected});
            http.DefaultRequestHeaders.Add("X-Relay","1");
            var page=await http.GetStringAsync(address+"/",token);
            var refusal=await http.PostAsJsonAsync(address+"/api",new {action="status"},token);
            Check(page.Contains("RelayDesk companion")&&(await refusal.Content.ReadAsStringAsync(token)).Contains("Pair the device"),"HTTPS companion rejects unpaired request");
            pairIp="127.0.0.1";phoneToken=Guid.NewGuid().ToString();
            var paired=await http.PostAsJsonAsync(address+"/api",new {action="status",token=phoneToken},token);
            var summary=await paired.Content.ReadAsStringAsync(token);
            Check(summary.Contains("Initial task")&&!summary.Contains("Test response")&&!summary.Contains("Project memory signal"),"Paired status excludes memory and reply content");
            var unapproved=await http.PostAsJsonAsync(address+"/api",new {action="start",value=scheduled.Id,token=phoneToken},token);
            Check((await unapproved.Content.ReadAsStringAsync(token)).Contains("no longer approved"),"Unapproved companion schedule blocked");
            phoneSchedules[scheduled.Id]=PlanConsent(project,scheduled);
            var remote=Task.Run(()=>Mock(2));
            var run=await http.PostAsJsonAsync(address+"/api",new {action="start",value=scheduled.Id,token=phoneToken},token);
            await remote;
            while(draining)await Task.Delay(10,token);
            Check(!phoneSchedules.ContainsKey(scheduled.Id)&&project.Tasks[0].Stage=="Done"&&scheduled.Enabled==false,"One-use local companion job");
        }finally{StopCompanion();}
        var pilot=State.Fresh().ActiveProject;pilot.Name="Studio demo";
        foreach(var agent in pilot.Roster)agent.ProfileId=p.Id;
        state.Projects.Add(pilot);
        var home=project;var priorJob=job;var originalModel=p.Model;p.Model="test-model";
        SwitchProject(pilot);
        var lead=pilot.Roster[0];var builder=pilot.Roster[1];var reviewer=pilot.Roster[2];
        var contest=new LabTrial{Title="Release checklist",Conditions="Test\n!unsupported",Objective="List acceptance tests.",Parallel=true};
        foreach(var person in pilot.Roster.Take(2))contest.Branches.Add(new(){AgentId=person.Id,AgentName=person.Name,HostId=p.Id,Host=p.Name});
        pilot.Trials.Add(contest);pilot.ActiveTrial=contest.Id;
        var runLab=Task.Run(()=>Mock(2));
        await LabRun(pilot,contest);await runLab;
        Check(contest.Branches.All(contest.Valid)&&requests[^1]==requests[^2],"Blind trials use identical independent prompts");
        Check(!TrialReport(contest).Contains(lead.Name)&&!TrialReport(contest).Contains(builder.Name),"Blind report hides candidate identities");
        var critique=Task.Run(()=>Mock(1));await LabRun(pilot,contest,contest.Branches[0],false,reviewer);await critique;
        Check(contest.Branches[0].Review=="Test response"&&requests.Last().Contains("counterexample"),"Independent challenge on trial response");
        var workflow=WorkflowGraph.Sample(pilot,true);
        var planned=workflow.Plan(pilot,false).mission;
        var flowMock=Task.Run(()=>Mock(2));await RunMission(pilot,planned);await flowMock;
        Check(planned.Done&&planned.Work.Count==2&&requests.Last().Contains("Speed checks"),"Workflow runs through mission engine with chosen branch");
        pilot.Tasks.RemoveAll(t=>planned.Work.Any(w=>w.JobId==t.Id));
        lead.Staff.Title="Production lead";builder.Staff.Title="Gameplay engineer";reviewer.Staff.Title="Quality assurance";
        var demo=MakeMission(pilot,lead,"Design an inventory feature, review the implementation and prepare a test plan.","Mission",true);
        pilot.Missions.Add(demo);pilot.SelectedMission=demo.Id;
        demo.Work[1].Title="Implement inventory rules";demo.Work[2].Title="Define acceptance tests";
        Check(demo.Work.Count==4&&demo.Work.Count(demo.Ready)==1,"Mission dependency gates before planning");
        var teamServer=Task.Run(()=>Mock(4));await RunMission(pilot,demo,true);
        Check(demo.Paused&&demo.Work.Count(demo.Ready)==2&&demo.Work[0].Answer=="Test response","Single step and independent work ready after plan");
        OpenHub("Missions");await Render("Missions",1500,1040);await Render("Compact",1060,660);
        await RunMission(pilot,demo);await teamServer;
        Check(demo.Done&&demo.Work.All(x=>x.Answer=="Test response")&&pilot.Results.Count(r=>demo.Work.Any(w=>w.JobId==r.JobId))==4,"Mission execution with parallel specialists and final review");
        Check(requests.Last().Contains("Implement inventory rules")&&requests.Last().Contains("Define acceptance tests"),"Final reviewer receives both earlier contributions");
        Check(MissionReport(demo).Contains("Test response")&&demo.Work.All(x=>pilot.Tasks.Any(j=>j.Id==x.JobId)),"Exportable report backed by conversations");
        demo.RequireProof=true;var basis=EvidenceDesk.Basis(demo);
        Check(!demo.Done&&demo.Generated,"Required evidence prevents premature completion");
        var evidence=EvidenceDesk.Accept(demo,basis,"sample.json","Test artifact",Encoding.UTF8.GetBytes("{}"),"Reviewed the generated example against the fixture.");
        Check(demo.Done&&demo.Verified&&MissionReport(demo).Contains(evidence.Digest),"Evidence review binds the generated revision and artifact");
        OpenHub("Evidence");await Render("Evidence",1440,940);
        ResetAssignment(demo,demo.Work[1]);demo.Work[1].AgentId=reviewer.Id;
        Check(!demo.Verified&&Rejected(()=>EvidenceDesk.Accept(demo,basis,"test","log",[1],"prior")),"Old approval and pending review cannot certify a rerun");demo.RequireProof=false;
        Check(demo.Work[1].Stage=="Waiting"&&demo.Work[2].Stage=="Done"&&demo.Work[3].Stage=="Waiting"&&!demo.Ready(demo.Work[3]),"Reassignment invalidates only dependent steps");
        var resumeServer=Task.Run(()=>Mock(2));await RunMission(pilot,demo);await resumeServer;
        Check(demo.Done&&pilot.Tasks.Single(t=>t.Id==demo.Work[1].JobId).Active==reviewer.Id,"Resume with replacement reviewer");
        var draft=MakeMission(pilot,lead,"Plan a launch","Mission",false,true);
        Check(ExpandPlan(pilot,draft,"""{"steps":[{"agent":"Builder","title":"Prototype","instruction":"Draft spec"},{"agent":"Accessibility","title":"Keyboard test","instruction":"Check controls"}]}""")&&draft.Work[2].TempRole=="Accessibility"&&draft.Work[1].AgentId==builder.Id&&pilot.Roster.Count==3,"Director plans and mission-only specialist recruitment");
        draft.AutoPlan=true;
        Check(!ExpandPlan(pilot,draft,"""{"steps":[{"agent":"Builder"}]}""")&&draft.Work.Count==4,"Invalid director output keeps prior work");
        draft.Work[0].Stage="Working";draft.Recover();Check(draft.Work[0].Stage=="Review"&&draft.Paused,"Interrupted mission is recoverable");
        var round=MakeMission(pilot,lead,"Should we ship the feature?","Meeting");
        pilot.Missions.Add(round);pilot.SelectedMission=round.Id;OpenHub("Meetings");
        var meetingServer=Task.Run(()=>Mock(4));await RunMission(pilot,round);await meetingServer;
        Check(round.Done&&round.Work.Last().Title=="Meeting minutes"&&requests.Last().Contains("Discussion"),"Meeting order and minutes");
        await Render("Meetings",1440,970);
        var shift=MakeMission(pilot,lead,"Assess release risks","Night");
        pilot.Missions.Add(shift);pilot.SelectedMission=shift.Id;
        nightConsent[shift]=FingerprintShift(pilot,shift);shift.Instruction="Changed";
        await RunMission(pilot,shift);
        Check(shift.Paused&&shift.Notice.Contains("approval")&&!nightConsent.ContainsKey(shift),"Changed night shift cannot reuse approval");
        nightConsent[shift]=FingerprintShift(pilot,shift);shift.Scheduled=DateTime.Now.AddMinutes(-1);
        var shiftServer=Task.Run(()=>Mock(4));await Drain();await shiftServer;
        Check(shift.Done&&shift.Scheduled==null&&MissionReport(shift).Contains("Assess release risks"),"Approved one-time local night shift and morning report");
        Check(TestCommand(@"C:\Projects\Two words.csproj").ArgumentList[1]==@"C:\Projects\Two words.csproj"&&TestCommand(@"C:\Projects\one.csproj").ArgumentList.Contains("--no-restore"),"Trusted test project arguments remain separate");
        var card=new StaffCard{Start=22,End=6};
        Check(card.Available(DateTime.Today.AddHours(2))&&!card.Available(DateTime.Today.AddHours(14)),"Overnight agent hours");
        var sample=SnapshotHost(cloud);
        var backupRates=state.Hardware.Prices;state.Hardware.Prices=new(){[HardwareConfig.PricingKey(cloud)]=new(100,100)};
        lead.Staff.Limit=.01m;
        Check(Rejected(()=>ReserveStaff(SnapshotHost(cloud),pilot,lead,20000)),"Individual spending allowance prevents request");
        state.Hardware.Prices=backupRates;lead.Staff.Limit=0;
        Check(WorkCategory("Debug code")=="Engineering"&&WorkCategory("design a page")=="Design","Model performance categories");
        var quota=new InvalidOperationException("HTTP 429");
        Check(CanTakeOver(quota,true,0,false,false,false)&&!CanTakeOver(quota,false,0,false,false,false)&&
            !CanTakeOver(quota,true,1,false,false,false)&&!CanTakeOver(quota,true,0,true,false,false)&&
            !CanTakeOver(quota,true,0,false,false,true),"Standby needs attempted text request, no partial output or cancellation");
        state.Hardware.Private=true;
        Check(HardwareConfig.IsLocal(BestHost(pilot,lead,p,"Review",false,false))&&!ApproveTransfer(pilot,lead,sample,"test",[],token),"Private routing and suppressed transfers");
        state.Hardware.Private=false;
        Check(VisibleRequest("policy",[new Turn("user","draft",[0])]).Contains("Image attached"),"Transfer preview includes image notice");
        var testServer=Task.Run(()=>Mock(1));Settings("Hosts",p);Press("Test reply");await testServer;
        while(accountWork!=null)await Task.Delay(20,token);
        Check(requests.Last().Contains("Reply with only the word OK")&&!requests.Last().Contains("inventory feature")&&Health(p).Text.StartsWith("Replied"),"Explicit provider smoke test excludes project context");
        RememberOutput(demo.Work.Last(),@"C:\Sample\inventory.md");
        Check(MissionReport(demo).Contains("inventory.md")&&!MissionReport(demo).Contains(@"C:\Sample"),"Mission report tracks saved filenames without full paths");
        OpenHub("Graph");await Render("Graph");OpenHub("Night shift");await Render("Night");CloseSettings();
        var studioPilot=PrepareStudio(pilot,new StudioDraft{Goal="Test a local director brief",Criteria="Spot regressions.",Slots=2});
        pilot.Missions.Insert(0,studioPilot);pilot.Office.Preferences.Add("Short status reports.");
        var directorServer=Task.Run(()=>Mock(5));await RunMission(pilot,studioPilot);await directorServer;
        Check(studioPilot.Generated&&!studioPilot.Done&&studioPilot.Studio!.Jobs.Count==5&&requests[^1].Contains("Spot regressions.")&&requests[^1].Contains("Short status reports."),"Director runs a real loopback production with criteria, memory and a separate evidence gate");
        var studioTask=pilot.Tasks.First(j=>j.Id==studioPilot.Work[0].JobId);var beforeCount=requests.Count;
        Select(studioTask);studioTask.Draft="Follow-up must use the production";await Send();
        Check(hubName=="Director"&&InSettings&&requests.Count==beforeCount,"Chat cannot bypass production routing for a linked assignment");
        CloseSettings();Select(pilot.Tasks.First(j=>!studioPilot.Studio!.Jobs.Contains(j.Id)));
        var trialShift=PrepareStudio(pilot,new StudioDraft{Goal="Pitch a playable idea",Strategy="Dream mode"});
        pilot.Missions.Insert(0,trialShift);nightConsent[trialShift]=FingerprintShift(pilot,trialShift);
        var dreamStart=requests.Count;var dreamServer=Task.Run(()=>Mock(5));await RunMission(pilot,trialShift);await dreamServer;
        Check(trialShift.Generated&&!requests[dreamStart+1].Contains("Test response")&&requests[dreamStart+3].Contains("Test response")&&trialShift.Work.Last().Title=="Morning brief","Local Dream mode runs independent variations followed by critique and morning brief");
        var parliament=PrepareStudio(pilot,new StudioDraft{Goal="Choose one",Strategy="Parliament",A="Cliff",B="Beach"});
        pilot.Missions.Insert(0,parliament);var voteStart=requests.Count;
        var voters=Task.Run(()=>Mock(4,["VOTE A\nSlope argument","VOTE B\nWater access","VOTE A\nShelter","Chair report"]));
        await RunMission(pilot,parliament);await voters;
        Check(parliament.Generated&&parliament.Studio!.Count(parliament).a==2&&!requests[voteStart+2].Contains("Slope argument")&&requests[^1].Contains("Majority for A"),"Independent loopback votes feed a counted majority to the chair");
        var specialists=PrepareStudio(pilot,new StudioDraft{Goal="Plan an audit",Strategy="Swarm"});
        pilot.Missions.Insert(0,specialists);
        var recruitment=Task.Run(()=>Mock(1,["""{"steps":[{"agent":"Lighting specialist","title":"Inspect values","instruction":"Review one light"}]}"""]));
        await RunMission(pilot,specialists);await recruitment;
        Check(specialists.Paused&&specialists.Work.Count==3&&specialists.Work[1].TempRole=="Lighting specialist"&&specialists.Work[1].JobId=="","Recruitment waits for review before launching temporary specialists");
        var resumeCrew=Task.Run(()=>Mock(2));await RunMission(pilot,specialists);await resumeCrew;
        Check(specialists.Generated&&requests[^2].Contains("Temporary specialist"),"Approved recruitment completes on the local route");
        var stage=PrepareStudio(pilot,new StudioDraft{Goal="Build a test stage",Strategy="Blockout"});
        pilot.Missions.Insert(0,stage);
        var stageServer=Task.Run(()=>Mock(3,["Layout","Check doors",GameScene.Room(14,8,3).Json()]));
        await RunMission(pilot,stage);await stageServer;
        Check(stage.Generated&&GameRoute.Trace(GameScene.Parse(stage.Work[^1].Answer)).Reachable&&pilot.GameKit.Plan=="","Model blockout reaches route validation without changing the editor or the project draft");
        var qa=new Mission{Goal="Return a release check",Work=[new(){Title="Report",AgentId=lead.Id,Instruction="Give a report."}],Policy=new(){Retry=true,Json=true,Terms="verified"}};
        var firstQa=Task.Run(()=>Mock(2,["invalid","{\"verified\":true}"]));await RunMission(pilot,qa);await firstQa;
        Check(qa.Generated&&requests[^1].Contains("correct the following")&&pilot.Tasks[1].Stage=="Review","Autopilot local correction preserves failed attempt");
        var noPass=new Mission{Goal="Return a release check",Work=[new(){Title="Check",AgentId=lead.Id,Instruction="Give a report."}],Policy=new(){Retry=true,Minimum=80}};
        var secondQa=Task.Run(()=>Mock(2,["short","still short"]));await RunMission(pilot,noPass);await secondQa;
        Check(noPass.Paused&&noPass.Work[0].Stage=="Review"&&noPass.Work[0].Reason.Contains("shorter"),"Autopilot stops after one retry");
        SwitchProject(home);Select(priorJob);state.Projects.Remove(pilot);p.Model=originalModel;
        server.Stop();job.Draft="Retry me";await Send();
        Check(job.Running==null&&job.Draft=="Retry me"&&job.Entries.Last().Note,"Offline endpoint recovery");
        File.AppendAllText("test-results.txt","Complete\n");
    }
}
