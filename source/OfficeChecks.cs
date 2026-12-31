using System.Text.Json;
namespace RelayDesk;
internal partial class Desk{
    async Task CheckOffice(Action<bool,string> check,Func<string,int,int,Task> render){
        var saved=state.SelectedProject;var savedJob=job;var savedSelection=officeSelection;
        var p=State.Fresh().ActiveProject;var now=DateTime.Now;
        p.Name="Harbour studio";p.Tasks.Clear();
        p.Roster.AddRange([new Agent(),new Agent(),new Agent()]);
        var names=new[]{"Piper","Atlas","Indigo","Robin","Scout","Nova"};
        var titles=new[]{"Technical lead","Environment artist","Gameplay engineer","Lighting artist","QA specialist","Sound designer"};
        var area=new[]{"Engineering","Design","Engineering","Design","Research","Design"};
        var subjects=new[]{"Review frame budget","Block out the marina","Implement buoyancy","Check water reflections","Inspect level collisions","Design a harbour soundscape"};
        var summaries=new[]{"Compare the two camera paths.","Keep the pier accessible.","Test in shallow water.","Compare the dusk pass.","Check the east stair rail.","Add a distant ferry horn."};
        for(int i=0;i<p.Roster.Count;i++){
            var a=p.Roster[i];a.Name=names[i];a.ProfileId=state.Profiles[0].Id;a.Staff.Title=titles[i];
            a.ManagerId=i==1?"":p.Roster[1].Id;
            var j=new Job{Name=subjects[i],Active=a.Id,Stage="Done"};p.Tasks.Add(j);
            j.Entries.Add(new(){Author="You",Text=subjects[i]});
            for(int t=0;t<18-i;t++){
                var result=new Performance{At=now.AddMinutes(-34+t+i*2),AgentId=a.Id,JobId=j.Id,Category=t%4==2?"Research":area[i],Success=true,Rating=t%3==0?1:0};
                p.Results.Add(result);
                j.Entries.Add(new(){AgentId=a.Id,Author=a.Name,Text=summaries[i],ResultId=result.Id});
            }
        }
        p.Results=p.Results.OrderBy(r=>r.At).ToList();
        var focus=p.Roster[1];p.Office.Review(p,focus,"Environment design","Include a scale reference in every blockout.","Use metric dimensions.",now);
        p.Office.Preferences=OfficeData.ParseStyle("Use concise headings.\nUse concise headings.\nUse British spelling.");
        check(p.Office.Preferences.Count==2&&p.Office.StyleContext().Contains("British spelling")&&new OfficeData().StyleContext()=="","Office project preferences deduplicate and stay local to the project");
        bool blocked=false;
        try{OfficeData.ParseStyle(new string('a',181));}catch(ArgumentException){blocked=true;}
        check(blocked,"Office rejects overlong instructions");
        var copy=JsonSerializer.Deserialize<Project>(JsonSerializer.Serialize(p))!;
        check(copy.Office.For(copy.Roster[1]).Specialty=="Environment design"&&copy.Roster[1].Staff.Context().Contains("Use metric dimensions.")&&
            !copy.Roster[1].Staff.Context().Contains("scale reference")&&OfficeData.Floor(copy,now)[1].Replies==17,"Office experience and reviewed memory persist without sending development goals");
        check(OfficeDraft(copy,copy.Roster[3],"Review shaders") is {Draft:"Review shaders",Stage:"Backlog",Running:null} draft&&draft.Active==copy.Roster[3].Id&&draft.Entries.Count==0,"Office assignment creates only an unsent draft");
        copy.Tasks[0].Stage="Review";copy.Results.Add(new Performance{AgentId=copy.Roster[3].Id,Success=true,Rating=-1,Category="Engineering"});
        var flagged=OfficeData.Floor(copy,now)[3];
        check(flagged.Status=="Review"&&flagged.Practice().Contains("engineering")&&flagged.Member.Staff.Memory=="","Office highlights review tasks and keeps coaching suggestions out of memory until approval");
        using var running=new CancellationTokenSource();
        p.Tasks[0].Running=running;p.Tasks[0].Stage="Working";
        p.Tasks[0].Entries.Add(new(){AgentId=p.Roster[0].Id,Source="Local / demo",Pending=true});
        p.Tasks[1].Running=running;p.Tasks[1].Stage="Working";
        p.Tasks[1].Entries.Add(new(){AgentId=focus.Id,Source="Local / demo",Pending=true});
        p.Tasks[1].Entries.Add(new(){AgentId=p.Roster[2].Id,Source="Local",Pending=true});
        var m=new Mission{Goal="Prepare a playable harbour level"};
        m.Work.Add(new Assignment{AgentId=p.Roster[0].Id,Title=subjects[0],JobId=p.Tasks[0].Id,Stage="Working"});
        m.Work.Add(new Assignment{AgentId=p.Roster[4].Id,Title=subjects[4],Stage="Review"});
        p.Missions.Add(m);
        var floor=OfficeData.Floor(p,now);
        check(floor.Select(x=>x.Status).SequenceEqual(["Working","Working","Queued","Available","Review","Available"])&&!floor[1].CanStart(now)&&
            floor[3].CanStart(now)&&floor[4].Mission==m,"Office distinguishes active requests, queued replies, review and available desks");
        check(floor[1].Fit("Design","Environment design")>floor[1].Fit("Engineering","Game code"),"Office matching uses approved specialisation and task history");
        try{
            state.Projects.Add(p);state.SelectedProject=p.Id;officeSelection=focus.Id;job=p.Tasks[0];
            Refresh();OpenHub("Office");await render("OfficeLive",1500,1020);
        }finally{
            p.Tasks[0].Running=p.Tasks[1].Running=null;state.SelectedProject=saved;state.Projects.Remove(p);job=savedJob;officeSelection=savedSelection;CloseSettings();
        }
    }
}
