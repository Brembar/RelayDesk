using System.IO;
using System.Text.Json;
namespace RelayDesk;
internal partial class Desk{
    async Task CheckNetwork(Action<bool,string> check){
        var temp=Directory.CreateTempSubdirectory("RelayDesk-work-");
        try{
            await Task.Run(()=>{
                static bool Blocked(Action op){
                    try{op();return false;}catch(Exception e)when(e is IOException or InvalidOperationException or InvalidDataException or ArgumentException){return true;}
                }
                const string pass="Two offline test workstations";
                using var a=TeamRoom.Connect(temp.FullName,pass,true);
                using var b=TeamRoom.Connect(temp.FullName,pass,false);
                var now=DateTimeOffset.UtcNow;
                a.Offer(WorkerOffer.New("A","Soon","Later today",now.AddHours(1)));
                check(Blocked(()=>b.Claim(b.Jobs().Items.Single(),"B")),"Future worker request unavailable until scheduled time");
                var offer=WorkerOffer.New("A","Texture review","Give 3 test steps",now.AddMinutes(-1));a.Offer(offer);
                var first=a.CurrentWork(offer.Id);
                var claim=b.Claim(first,"B");
                check(Blocked(()=>a.Claim(first,"A"))&&Blocked(()=>a.CompleteWork(first,claim.Id,"stale")),"Worker claim collision and stale submission refused");
                var taken=b.CurrentWork(offer.Id);
                check(Blocked(()=>a.CompleteWork(taken,"wrong","rejected")),"Claim mismatch refused");
                b.CompleteWork(taken,claim.Id,"");
                var next=a.CurrentWork(offer.Id);var retry=a.Claim(next,"A");
                a.CompleteWork(a.CurrentWork(offer.Id),retry.Id,"Reviewed result");
                check(next.Attempt==1&&b.CurrentWork(offer.Id).Result=="Reviewed result","Released worker claim and encrypted result round trip");
                var who=WorkerIdentity(new Profile());
                check(!who.FilesAllowed&&!who.DesktopAllowed&&!who.TerminalAllowed&&!who.CloudAllowed&&Blocked(()=>WorkerIdentity(new Profile{Kind="Custom"})),
                    "No worker cloud host or tool permissions");
                var mock=State.Fresh();var p=mock.ActiveProject;
                p.Roster[0].Staff.Photo="private-photo-path";p.Sharing.Author="private-team-name";
                p.Sharing.WorkerDrafts["draft"]="private-worker-draft";
                p.Plans.Add(new Plan{Prompt="Plan text",Name="Schedule",Enabled=true,Watched="private-path"});
                p.Missions.Add(new Mission{Goal="Team task",Scheduled=DateTime.Now,Work=[new Assignment{Account="private-account",Title="Check",AgentId=p.Roster[0].Id,JobId=p.Tasks[0].Id}]});
                p.Tasks[0].Entries.Add(new Entry{Text="Example message",AgentId=p.Roster[0].Id});
                p.Atlas.Links.Add(new AtlasLink("task-"+p.Tasks[0].Id,"memory","Related"));
                p.RequireProof=true;
                p.Workflows.Add(WorkflowGraph.Sample(p,true));
                var mission=p.Workflows[0].Plan(p,false).mission;
                mission.Work[1].WorkflowInputs=[new(mission.Work[0].Id,"required",false)];
                p.Missions.Add(mission);
                var safe=TeamRoom.Portable(p,"");
                check(!JsonSerializer.Serialize(safe).Contains("private-"),"Portable copy excludes machine paths, account IDs and team state");
                var path=Path.Combine(temp.FullName,"fixture.rdproject");
                TeamRoom.SaveProject(path,pass,safe);
                check(Blocked(()=>TeamRoom.SaveProject(path,pass,safe))&&Blocked(()=>TeamRoom.LoadProject(path,pass+"x","local")),"Backups refuse overwrite and wrong passphrases");
                var restored=TeamRoom.LoadProject(path,pass,"local");
                var steps=restored.Missions[1].Work;
                check(restored.RequireProof&&restored.Missions[1].RequireProof&&steps[1].WorkflowInputs.Single()==new WorkflowInput(steps[0].Id,"required",false)&&
                    steps[0].Id!=mission.Work[0].Id&&restored.Workflows.Single().Plan(restored,false).mission.Work.Count==2,"Backup preserves approval requirements, workflow templates and conditional dependencies with new IDs");
                check(restored.Id!=p.Id&&!restored.Plans[0].Enabled&&restored.Missions[0].Scheduled==null&&restored.Missions[0].Paused&&
                    restored.Roster.All(x=>x.ProfileId=="local"&&!x.InTeam&&!x.CloudAllowed&&!x.TerminalAllowed&&!x.DesktopAllowed&&!x.FilesAllowed),"Restored project has fresh identity, disabled schedules and no grants");
                check(restored.Tasks[0].Entries[0].Text=="Example message"&&restored.Tasks[0].Active==restored.Roster[0].Id&&
                    restored.Missions[0].Work[0].JobId==restored.Tasks[0].Id&&restored.Atlas.Links[0].A=="task-"+restored.Tasks[0].Id,"Restored task, roster, mission and graph links");
            });
        }finally{temp.Delete(true);}
    }
}
