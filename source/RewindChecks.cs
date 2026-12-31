using System.IO;
using System.Text.Json;
namespace RelayDesk;
internal partial class Desk{
    async Task CheckRewind(Action<bool,string> check,Func<string,int,int,Task> render){
        var sample=State.Fresh().ActiveProject;
        sample.Name="Release rehearsal";sample.Intelligence.Include=true;
        sample.Rules="Review a fresh install on Windows before approving the release.";
        sample.Knowledge="Keep the offline tutorial available on the first launch.\nRecord each tester’s notes under the matching milestone.";
        sample.Tasks[0].Name="Review setup flow";sample.Tasks[0].Entries.Add(new(){Author="Editor",Text="Check the offline tutorial."});
        sample.Intelligence.Cards.Add(new(){Title="First launch",Body="Show setup choices before importing a profile.",Approved=true});
        sample.Intelligence.FleetHosts.Add("private-machine-id");
        sample.Plans.Add(new(){Name="Morning review",Enabled=true});
        sample.Missions.Add(new(){Goal="Desktop beta",Paused=false});
        sample.Files.Root=@"C:\unavailable";
        var first=TimeCapsule.Capture(sample,"Initial brief");first.Created=DateTime.Now.AddDays(-2);
        sample.Intelligence.Capsules.Add(first);
        sample.Tasks.Add(new(){Name="Run a fresh installation",Active=sample.Roster[0].Id});
        var second=TimeCapsule.Capture(sample,"Before the Windows build");second.Created=DateTime.Now.AddHours(-3);
        var serial=JsonSerializer.Serialize(second);
        var clone=JsonSerializer.Deserialize<TimeCapsule>(serial)!;
        var restored=clone.Restore("local-fixture");
        check(restored.Tasks.Count==2&&restored.Id!=sample.Id&&restored.Tasks[0].Id!=sample.Tasks[0].Id&&
            restored.Roster.Any(a=>a.Id==restored.Tasks[0].Active)&&first.Restore("").Tasks.Count==1,"Rewind preserves snapshots and remaps identities on each independent restore");
        check(restored.Roster.All(a=>a.ProfileId=="local-fixture"&&!a.InTeam&&!a.CloudAllowed&&!a.FilesAllowed&&!a.DesktopAllowed&&!a.TerminalAllowed)&&
            restored.Files.Root==""&&!restored.Plans.Single().Enabled&&restored.Missions.Single().Paused,"Restored copies strip permissions, folder access and active work");
        check(!restored.Intelligence.Include&&!restored.Intelligence.Cards.Single().Approved&&restored.Intelligence.Cards[0].Body==sample.Intelligence.Cards[0].Body&&
            restored.Intelligence.FleetHosts.Count==0&&restored.Intelligence.Capsules.Count==0,"Rewind keeps search-only Recall content without nesting snapshots or carrying host lists");
        restored.Tasks[0].Name="Changed";check(sample.Tasks[0].Name=="Review setup flow"&&clone.Restore("").Tasks[0].Name=="Review setup flow","Restored edits leave source project and snapshot intact");
        bool Refused(Action act){try{act();return false;}catch(Exception e)when(e is InvalidDataException or InvalidOperationException){return true;}}
        clone.Digest="invalid";
        check(Refused(()=>clone.Restore("")),"Rewind detects damaged snapshot data");
        sample.Intelligence.Cards[0].Body="api_key = fixture";
        check(Refused(()=>TimeCapsule.Capture(sample,"Test")),"Rewind blocks potential credentials in copied text");
        sample.Intelligence.Cards[0].Body="Clean";
        sample.Intelligence.Capsules=Enumerable.Repeat(first,TimeCapsule.MaxCopies).ToList();
        check(Refused(()=>TimeCapsule.Capture(sample,"Test")),"Rewind respects its retention limit without evicting history");
        var p=project;var original=p.Intelligence.Capsules;
        try{
            p.Intelligence.Capsules=[second,first];
            OpenHub("Rewind");await render("Rewind",1500,997);
        }finally{
            p.Intelligence.Capsules=original;
            if(InSettings&&hubName=="Rewind")CloseSettings();
        }
    }
}
