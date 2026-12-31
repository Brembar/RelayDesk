using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace RelayDesk;
internal partial class Desk {
    async Task CheckBranches(Action<bool,string> check,Func<string,int,int,Task> render){
        bool Refused(Action action){
            try{action();return false;}catch(Exception ex)when(ex is IOException or InvalidOperationException or InvalidDataException){return true;}
        }
        var p=project;var old=p.Files;var data=p.Branching;var agent=current;
        var root=Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory,"branch-"+Guid.NewGuid().ToString("N")));
        try{
            var dir=root.CreateSubdirectory("sample");
            p.Files=new(){Root=dir.FullName};p.Branching=new();
            var store=FileProject();
            const string a="storm.json",b="lighting.ini",c="playtest.md";
            string weather=Path.Combine(dir.FullName,a),lights=Path.Combine(dir.FullName,b),notes=Path.Combine(dir.FullName,c);
            const string initial="{\n  \"preset\": \"Coast\",\n  \"wind\": 20,\n  \"fog\": 0.24,\n  \"rain\": false,\n  \"lightning\": false,\n  \"visibility\": 120\n}";
            const string proposed="{\n  \"preset\": \"Night storm\",\n  \"wind\": 42,\n  \"fog\": 0.65,\n  \"rain\": true,\n  \"lightning\": true,\n  \"visibility\": 48\n}";
            File.WriteAllText(weather,initial);
            File.WriteAllText(lights,"[Exposure]\nBias = 0.8\n");File.WriteAllText(notes,"Check visibility from the beach.");
            var branch=new ProjectBranch{Name="Night storm",Owner=agent.Id,Scope=store.Archive,Scoped=store.Scoped,
                Objective="Increase fog and rain on the coast. Keep the lighthouse visible from the beach.",Items=ProjectBranch.Capture(store,[a,b,c])};
            p.Branching.Add(branch);
            check(Refused(()=>ProjectBranch.Capture(store,[a,a]))&&Refused(()=>ProjectBranch.Capture(store,["..\\outside.txt"]))&&
                Refused(()=>branch.AssertScope(store,"other")),"Branch file selection rejects duplicates, escape paths and agent changes");
            var blocked=new ProjectStorage(dir.FullName,p.Id,Path.Combine(root.FullName,"other"));
            check(Refused(()=>branch.AssertScope(blocked,agent.Id)),"Branch rejects a different checkpoint history");
            branch.Edit(branch.Items[0],proposed,"Night storm\n!debug");branch.Edit(branch.Items[1],"[Exposure]\nBias = 0.35\n","");
            var fork=branch.Fork("Sea mist");p.Branching.Add(fork);p.Branching.Active=branch.Id;
            fork.Edit(fork.Items[0],initial.Replace("Coast","Sea mist"),"");
            check(branch.Items[0].Draft==proposed&&File.ReadAllText(weather)==initial&&File.ReadAllText(lights).Contains("0.8"),
                "Branch forks and multi-file edits never touch the live project");
            await branch.CheckAll(default);
            check(branch.Ready&&branch.Review(store,agent.Id).Contains("FILE    lighting.ini"),"Branch checks and combined diff include all changed documents");
            OpenHub("Branches");await render("BranchReview",1500,1020);CloseSettings();
            var saved=JsonSerializer.Deserialize<BranchData>(JsonSerializer.Serialize(p.Branching))!;
            check(saved.Copies.Count==2&&saved.Copies.Single(x=>x.Id==branch.Id).Ready,"Branch and validation state survive workspace reload");
            check(!(await BranchDocument.Inspect(a,"{\"wind\":2,\"wind\":3}","",default)).ok&&
                !(await BranchDocument.Inspect("settings.jsonl","{}\n{","",default)).ok&&
                !(await BranchDocument.Inspect("file.txt","<<<<<<< main","",default)).ok,"Branch validation rejects duplicate JSON fields, invalid records and merge conflicts");
            var calls=new List<string>();
            var repaired=await BranchDocument.Propose(a,initial,"Apply storm","Night storm",2,prompt=>{
                calls.Add(prompt);return Task.FromResult(calls.Count==1?"{":proposed);
            },default);
            check(repaired.ok&&repaired.calls==2&&calls[1].Contains("FAIL")&&!calls[1].Contains("Exposure")&&File.ReadAllText(weather)==initial,
                "Branch repair retries a single failed draft with its diagnostics and no unrelated files");
            var limited=await BranchDocument.Propose(a,initial,"Apply storm","",2,_=>Task.FromResult("{"),default);
            check(!limited.ok&&limited.calls==2&&File.ReadAllText(weather)==initial,"Branch repair stops at two attempts without applying an invalid answer");
            await BranchLoopback(p,fork,proposed,check);
            check(File.ReadAllText(weather)==initial&&branch.Items[0].Draft==proposed,
                "Loopback repair changes only the requested branch copy");
            string key=branch.Digest();
            branch.Edit(branch.Items[1],"[Exposure]\nBias = 0.31\n","");
            await branch.CheckAll(default);
            check(Refused(()=>branch.Apply(store,agent.Id,key))&&File.ReadAllText(weather)==initial,"Edits after branch review invalidate approval");
            File.WriteAllText(notes,"Changed by another editor");
            check(Refused(()=>branch.Apply(store,agent.Id,branch.Digest()))&&File.ReadAllText(weather)==initial,
                "Branch preflight detects an externally changed baseline before the first write");
            File.WriteAllText(notes,"Check visibility from the beach.");
            // Use disposable checkpoint storage for actual test writes.
            branch.Scope=blocked.Archive;await branch.CheckAll(default);
            branch.Apply(blocked,agent.Id,branch.Digest());
            check(File.ReadAllText(weather)==proposed&&File.ReadAllText(lights).Contains("0.31")&&branch.Written.Count==2&&
                blocked.Versions().Count()==4&&Refused(()=>branch.Apply(blocked,agent.Id,branch.Digest())),"Reviewed branch merge checkpoints both sides and blocks replay");
            var reverse=branch.Fork("Revert storm",true);await reverse.CheckAll(default);reverse.Apply(blocked,agent.Id,reverse.Digest());
            check(File.ReadAllText(weather)==initial&&File.ReadAllText(lights).Contains("0.8")&&blocked.Versions().Count()==8,
                "Reverse branch restores original files with independent validation and checkpoints");
        }finally{
            p.Files=old;p.Branching=data;
            if(root.Parent?.FullName==Environment.CurrentDirectory&&root.Name.StartsWith("branch-")&&root.Name.Length==39)root.Delete(true);
        }
    }
    async Task BranchLoopback(Project p,ProjectBranch branch,string valid,Action<bool,string> check){
        using var server=new TcpListener(IPAddress.Loopback,0);server.Start();
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));var token=timeout.Token;
        var profile=new Profile{Name="Branch fixture",Model="offline-fixture",
            Url="http://127.0.0.1:"+((IPEndPoint)server.LocalEndpoint).Port+"/v1"};
        var actor=current;var oldHost=actor.ProfileId;var hardware=state.Hardware;
        var notes=p.Knowledge;var remember=p.Remember;var events=p.Events;var results=p.Results;
        var requests=new List<string>();
        async Task Serve(){
            foreach(var content in new[]{"{",valid}){
                using var client=await server.AcceptTcpClientAsync(token);
                var stream=client.GetStream();
                using var reader=new StreamReader(stream,Encoding.ASCII);
                if((await reader.ReadLineAsync(token))?.StartsWith("POST /v1/chat/completions ")!=true)throw new IOException("Unexpected branch endpoint.");
                int length=0;
                while(await reader.ReadLineAsync(token) is {Length:>0} header){
                    if(header.StartsWith("Content-Length:",StringComparison.OrdinalIgnoreCase))length=int.Parse(header.Split(':')[1]);
                }
                if(length is <1 or >100000)throw new IOException("Unexpected fixture request size.");
                char[] raw=new char[length];await reader.ReadBlockAsync(raw,token);requests.Add(new string(raw));
                var data="data: "+JsonSerializer.Serialize(new{choices=new[]{new{delta=new{content}}}})+"\n\ndata: [DONE]\n\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nContent-Length: {data.Length}\r\nConnection: close\r\n\r\n{data}"),token);
            }
        }
        try{
            p.Knowledge="Unrelated project text";p.Remember=true;p.Events=[];p.Results=[];
            state.Hardware=new(){Private=true};state.Profiles.Add(profile);actor.ProfileId=profile.Id;
            var file=branch.Items[0];var serverWork=Task.Run(Serve);
            await RunBranch(p,branch,file,"Change the weather preset","Night storm",2);
            await serverWork;
            check(branch.Ready&&file.Draft==valid&&file.Model.Contains("2 requests")&&requests.Count==2&&
                requests[0].Contains("Sea mist")&&requests[1].Contains("Repair the following validation failures")&&
                requests.All(s=>!s.Contains("Exposure")&&!s.Contains("Unrelated project text"))&&p.Results.Count==2&&labStop==null,
                "Local branch generation and one repair run through the private model route without extra project context");
        }finally{
            timeout.Cancel();actor.ProfileId=oldHost;state.Profiles.Remove(profile);state.Hardware=hardware;
            p.Knowledge=notes;p.Remember=remember;p.Events=events;p.Results=results;
            Refresh();
        }
    }
}
