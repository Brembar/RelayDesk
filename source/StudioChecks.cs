using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static RelayDesk.View;
namespace RelayDesk;
internal partial class Desk{
    async Task CheckStudio(Action<bool,string> check,Func<string,int,int,Task> render){
        static bool Blocked(Action request){try{request();return false;}catch(InvalidOperationException){return true;}}
        var previous=project;var prior=job;
        var p=State.Fresh().ActiveProject;p.Name="Coastal study";
        foreach(var a in p.Roster)a.ProfileId=state.Profiles[0].Id;
        state.Projects.Add(p);SwitchProject(p);
        var d=p.Production;d.Lead=p.Roster[0].Id;
        d.Goal="Design a coastal lookout with a sheltered entrance and a clear sightline to the beacon.";
        d.Criteria="Leave a walkable route through the shelter. Include two camera angles and list the gameplay checks that still need a human.";
        var host=new Profile{Kind="Custom",Name="Example",Url="https://example.org/v1"};
        try{
            OpenHub("Director");await render("Director",1500,990);await render("StudioCompact",1060,660);
            OpenHub("Readiness");await render("Readiness",1440,920);
            OpenHub("Screen review");await render("ScreenReview",1440,920);CloseSettings();
            var work=PrepareStudio(p,d);
            check(work.RequireProof&&work.Work.Count==5&&work.Work.Count(work.Ready)==1&&work.Studio!.LocalOnly,"Production starts in review with dependency gates and local-only routing");
            check(Blocked(()=>work.Studio!.Reserve(host,new(1,1),1000,200))&&Blocked(()=>HardwareConfig.CheckLocal(new Profile{Model="bad:cloud  "})),"Production refuses local-only escalation and padded cloud tags");
            var budget=new StudioRun{Route="Assigned models",Budget=.010m};
            check(Blocked(()=>budget.Reserve(host,null,1,1))&&Blocked(()=>StudioRun.ParseBudget("-1"))&&Blocked(()=>StudioRun.ParseBudget("0.011")),"Missing production rates and invalid GBP limits rejected");
            var held=budget.Reserve(host,new(1,1),8000,5000);
            check(held!=null&&Blocked(()=>budget.Reserve(host,new(1,1),8000,5000)),"Parallel studio charges include in-flight reserves");
            held!.Finish(4000);
            check(budget.Spent==.003m&&budget.Reserve(host,new(1,1),8000,5000)!=null&&budget.Spent==.010m,"Completed estimate releases unused tokens and failed attempts retain reserve");
            d.Strategy="Blockout";var scene=PrepareStudio(p,d);
            check(scene.Work[^1].Id==scene.Studio!.Layout&&BriefFor(scene,scene.Work[^1]).Contains("RelayDesk.Scene.1"),"Blockout routes a constrained scene brief to the final stage");
            var qa=new GameKitData{Plan=GameScene.Room(12,8,4).Json(),Frames=Enumerable.Repeat(27d,50).ToArray(),Walk=new(-4,0,2.4,0,.35,1.8)};
            check(StageProblems(qa).Count==2&&!p.Tasks.Any(j=>j.Category=="Bug"),"QA detects obstructed routes and slow frames without generating unapproved tasks");
            d.Strategy="Swarm";d.Excluded.Add(p.Roster[1].Id);
            var swarm=PrepareStudio(p,d);
            check(swarm.Work.All(x=>x.After.All(id=>swarm.Work.Any(w=>w.Id==id)))&&!swarm.Work.Any(x=>x.AgentId==p.Roster[1].Id),"Swarm fallback dependencies exclude unselected team members");
            check(ExpandPlan(p,swarm,"""{"steps":[{"agent":"Builder","title":"Draft","instruction":"Sketch only"}]}""")&&swarm.Work[1].TempRole=="Builder"&&swarm.Work[1].AgentId==d.Lead,"Unselected agent names cannot confer access through recruitment");
            d.Excluded.Clear();d.Strategy="Dream mode";d.Routing="Assigned models";
            var dream=PrepareStudio(p,d);
            check(dream.Studio!.LocalOnly&&dream.Kind=="Night"&&dream.Work.Count(dream.Ready)==3&&dream.Work.Count==5,"Dream mode prepares three independent experiments and a local review");
            var before=FingerprintShift(p,dream);p.Office.Preferences.Add("Review scale first.");
            check(before!=FingerprintShift(p,dream),"New reviewed styles invalidate scheduled production consent");
            p.Office.Preferences.Clear();d.Routing="Local only";d.Strategy="Parliament";
            check(Blocked(()=>PrepareStudio(p,d)),"Parliament requires two distinct choices");
            d.Goal="Choose the first prototype for the lookout approach.";
            d.A="A sheltered path along the cliff edge";d.B="An exposed route across the beach";
            d.Criteria="Prioritise player orientation and a readable silhouette at night.";
            var m=PrepareStudio(p,d);var run=m.Studio!;p.Missions.Add(m);
            var answers=new[]{"VOTE A\nThe ridge keeps the beacon in view and gives the player a clear line to follow.",
                "VOTE B\nThe beach needs fewer assets. We still need to measure frame time on the target PC.",
                "VOTE A\nThe cliff path reduces dead ends. Check the turn at the shelter for collision problems.",
                "Prototype the cliff path. Test whether the beacon remains visible through the turn, then compare frame times against a short beach route. A final decision still needs a playtest."};
            for(int i=0;i<4;i++){
                var x=m.Work[i];x.Answer=answers[i];x.Stage="Done";x.JobId=Guid.NewGuid().ToString("N");run.Jobs.Add(x.JobId);
                p.Results.Add(new(){AgentId=x.AgentId,JobId=x.JobId,Local=true,Success=true,Seconds=5+i,Priced=true});
            }
            check(run.Count(m).a==2&&run.Count(m).b==1&&BriefFor(m,m.Work[^1]).Contains("Majority for A")&&!BriefFor(m,m.Work[1]).Contains("ridge keeps"),"Blind ballots, application tally and independent chair context");
            check(StudioRun.Vote("I think VOTE A")=="Unclear"&&StudioRun.Vote("ABSTAIN\nNo evidence")=="Abstain","Ambiguous replies cannot cast votes");
            var member=m.Work[2].AgentId;m.Work[2].AgentId=m.Work[0].AgentId;
            check(run.Count(m).verdict=="No majority","Duplicate voters cannot create a majority");
            m.Work[2].AgentId=member;
            var backup=TeamRoom.Portable(p,state.Profiles[0].Id).Missions.Single();
            check(backup.Studio!.LocalOnly&&backup.Studio.Count(backup).a==2&&backup.Studio.Chair==backup.Work[3].Id&&backup.Studio.Chair!=run.Chair,"Backup carries ballot context to a new local-only production");
            check(m.Generated&&!m.Done&&StudioDigest(p,m).Contains("independent evidence"),"Completed production with no evidence awaits review");
            var restore=State.Read(JsonSerializer.Serialize(state)).ActiveProject;
            check(restore.Production.Strategy=="Parliament"&&restore.Missions.Single().Studio!.Count(restore.Missions.Single()).a==2,"Production state, ballot IDs and options survive reload");
            ShowStudio(p,m);await render("Parliament",1490,1000);OpenHub("Briefing");await render("Briefing",1480,1030);CloseSettings();
            EvidenceDesk.Accept(m,EvidenceDesk.Basis(m),"Synthetic","Check",[1],"Synthetic review");
            run.Criteria+=" Extra check.";check(!m.Verified,"Edited criteria invalidate existing proof");
            var raw=BitmapSource.Create(18,18,96,96,PixelFormats.Bgra32,null,Enumerable.Repeat((byte)255,18*18*4).ToArray(),72);
            var mask=CoverPixels(raw,new Rect(4,4,8,8));var masked=Bitmap(mask);var bytes=new byte[18*18*4];masked.CopyPixels(bytes,72,0);
            check(bytes[0]==255&&bytes[(8*18+8)*4]==0,"Redaction is baked into image pixels");
            var person=p.Roster[0];var draft=ReviewDraft(person,[(new(1,"A","Fixture"),mask),(new(2,"B","Fixture2"),mask)],"Compare these.");
            check(OverlayAllowed(draft,person)&&!OverlayAllowed(draft,p.Roster[1])&&draft.Target==null&&draft.Proposal==null,"Multiview draft is read-only and bound to the approved agent");
            state.Sensory.AllowedProcesses[person.Id]="Fixture";
            check(!OverlayAllowed(draft,person),"Revoking one window permission blocks the entire composite");
            state.Sensory.AllowedProcesses.Remove(person.Id);
        }finally{SwitchProject(previous);Select(prior);state.Projects.Remove(p);}
    }
}
