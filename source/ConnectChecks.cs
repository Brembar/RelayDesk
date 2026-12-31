using System.IO;
using System.Text;
using System.Text.Json;

namespace RelayDesk;
internal partial class Desk {
    async Task CheckConnect(Action<bool,string> check,Func<string,int,int,Task> render){
        static bool Block(Action action){
            try{action();return false;}catch(Exception e)when(e is InvalidDataException or InvalidOperationException or ArgumentException){return true;}
        }
        var when=new DateTime(2027,1,1,8,0,0,DateTimeKind.Utc);
        ConnectAction Build(string channel,ConnectDraft draft)=>ConnectAction.Plan(channel,draft,TimeZoneInfo.Utc,when);
        var letter=new ConnectDraft{To="alex+studio@example.org",Title="Review & feedback",Body="Line one\nOptional &cc=bob@example.org"};
        var mail=Build("Email",letter);
        check(mail.Address.StartsWith("mailto:alex+studio@example.org?subject=Review%20%26%20feedback&body=")&&
            mail.Address.Contains("%0D%0A")&&!mail.Address.Contains("&cc=")&&mail.Content.StartsWith("X-Unsent: 1\r\n")&&
            Encoding.UTF8.GetString(Convert.FromBase64String(mail.Content.Split("\r\n\r\n")[1]))==mail.Message,
            "Email draft uses an encoded body and an unsent UTF-8 message file");
        check(Block(()=>Build("Email",new(){To="alex@example.org?bcc=other@example.org",Title="Test",Body="Draft"}))&&
            Block(()=>Build("Email",new(){To=letter.To,Title="Test\r\nBcc: x@example.org",Body="Draft"}))&&
            Block(()=>Build("Teams",new(){To="alex@example.org;bob@example.org",Body="Draft"})),
            "Draft destinations and header fields reject extra recipients and injected headers");
        letter.Body=new string('a',2200);
        check(Build("Email",letter) is {Address:"",File:"draft.eml"},"Oversized mail URI falls back to a file");
        var calendar=new ConnectDraft{Title="Roadmap, briefing",Location="Room A; B",LocalStart="2027-03-02 23:45",
            Minutes=45,Body=new string('é',140)+"\nATTENDEE:outside@example.org"};
        var zone=TimeZoneInfo.CreateCustomTimeZone("Testing",TimeSpan.FromHours(2),"Fixed","Fixed");
        var appointment=ConnectAction.Plan("Calendar",calendar,zone,when);
        check(appointment.Content.Contains("DTSTART:20270302T214500Z")&&appointment.Content.Contains("DTEND:20270302T223000Z")&&
            appointment.Content.Contains(@"SUMMARY:Roadmap\, briefing")&&appointment.Content.Contains(@"LOCATION:Room A\; B")&&
            appointment.Content.Replace("\r\n ","").Contains(@"\nATTENDEE:outside")&&!appointment.Content.Contains("\r\nATTENDEE:")&&
            appointment.Content.Split("\r\n").All(line=>Encoding.UTF8.GetByteCount(line)<=75)&&appointment.Address=="",
            "Calendar event converts local time, escapes text and folds UTF-8 lines without invitations");
        calendar.LocalStart="2027-02-29 09:00";
        check(Block(()=>Build("Calendar",calendar)),"Invalid calendar date rejected");
        var spring=TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1,1,1,2,0,0),3,28);
        var autumn=TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1,1,1,2,0,0),10,31);
        var shift=TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(new DateTime(2027,1,1),new DateTime(2027,12,31),TimeSpan.FromHours(1),spring,autumn);
        var testZone=TimeZoneInfo.CreateCustomTimeZone("Seasonal",TimeSpan.Zero,"Seasonal","Standard","Summer",[shift]);
        calendar.LocalStart="2027-03-28 02:30";
        bool gap=Block(()=>ConnectAction.Plan("Calendar",calendar,testZone,when));
        calendar.LocalStart="2027-10-31 01:30";
        check(gap&&Block(()=>ConnectAction.Plan("Calendar",calendar,testZone,when)),"Calendar rejects missing and repeated local times around clock changes");
        var ids=new[]{("Discord","111111111111111111/222222222222222222","discord.com"),("Slack","T12345678/C12345678","app.slack.com"),
            ("Teams","alex@example.org","teams.microsoft.com"),("WhatsApp","+44 7700 900123","wa.me")};
        foreach(var (name,target,domain) in ids){
            var plan=Build(name,new(){To=target,Body="OnlyInTheDraft"});
            check(new Uri(plan.Address) is {Scheme:"https"} parsed&&parsed.Host==domain&&!plan.Address.Contains("OnlyInTheDraft")&&
                plan.Content=="OnlyInTheDraft"&&Block(()=>Build(name,new(){To="https://other.example/"+target,Body="Invalid"})),
                name+" opens only its expected destination without including the draft");
        }
        check(!ConnectAction.CanExit(true,false,true)&&!ConnectAction.CanExit(false,false,false)&&!ConnectAction.CanExit(false,true,true)
            &&ConnectAction.CanExit(false,false,true),"Private mode, self-tests and stale reviews block external launch and copy actions");
        var sample=State.Fresh();var demo=sample.ActiveProject;var host=sample.Profiles[0];var original=demo.Roster.ToArray();
        demo.RequireProof=true;demo.Mode="Council";demo.Verify=true;
        var first=BusinessKit.All[0];var pending=first.Prepare(demo,host,first.Example);
        check(Block(()=>pending.Install(demo,false,true))&&Block(()=>pending.Install(new Project(),true,true))&&
            demo.Roster.SequenceEqual(original)&&demo.Skills.Count==0&&demo.Missions.Count==0,"Cancelled and cross-project team installs leave the roster untouched");
        pending.Members[1].CloudAllowed=true;
        check(Block(()=>pending.Install(demo,true,true))&&demo.Roster.Count==original.Length,"Team installs reject unreviewed grant changes");
        var optional=State.Fresh().ActiveProject;
        var workflowOnly=first.Prepare(optional,host,first.Example);
        workflowOnly.Install(optional,true,false);
        check(optional.Workflows.Count==1&&optional.Missions.Count==0&&optional.Plans.Count==0&&optional.Tasks.Count==1,
            "Installing a reusable team without a mission starts no work and creates no schedule");
        demo.Roster.Add(new Agent{Name=first.People[0].Name,ProfileId=host.Id});
        foreach(var kit in BusinessKit.All){
            var plan=kit.Prepare(demo,host,kit.Example);
            plan.Install(demo,true,true);
            var m=plan.Mission;var staff=plan.Members;
            check(staff.Count==3&&staff.All(a=>!a.CloudAllowed&&!a.DesktopAllowed&&!a.TerminalAllowed&&!a.FilesAllowed&&!a.InTeam&&a.ProfileId==host.Id)&&
                staff.Skip(1).All(a=>a.ManagerId==staff[0].Id)&&m.RequireProof&&m.Paused&&m.Run==null&&m.Scheduled==null&&m.Work.Count==3&&
                m.Work.Count(m.Ready)==1&&m.Work.Select(x=>x.AgentId).SequenceEqual(staff.Select(a=>a.Id))&&kit.Existing(demo)==plan.Flow&&
                Block(()=>plan.Install(demo,true,false)),kit.Name+" installs restricted roles, an editable workflow and a paused mission exactly once");
        }
        check(demo.Roster.Take(original.Length).SequenceEqual(original)&&demo.Mode=="Council"&&demo.Verify&&
            demo.Roster.DistinctBy(x=>x.Name,StringComparer.OrdinalIgnoreCase).Count()==demo.Roster.Count&&demo.Skills.Count==BusinessKit.All.Length&&
            State.Read(JsonSerializer.Serialize(sample)).ActiveProject.Connect.TeamFlows.Count==BusinessKit.All.Length,
            "Team templates preserve existing people, mode and proof settings, avoid name collisions and survive reload");
        var active=project;var old=active.Connect;
        try{
            active.Connect=new();var session=ConnectFor(active);var draft=session.For("Email");
            draft.To="review@example.org";draft.Title="Coastal demo | Friday playtest";
            draft.Body="Hi team,\n\nPlease try the new route from the beach to the lighthouse. Note the first point where you lose the path and capture a screenshot.\n\nWe’ll review the results together on Friday.";
            check(!JsonSerializer.Serialize(active).Contains("review@example.org")&&ConnectFor(demo).For("Email").Body==""&&session.For("Discord").Body=="",
                "Draft contacts and content stay outside persisted state and other project or channel drafts");
            OpenHub("Connect");await render("ConnectCenter",1490,985);
            OpenHub("Teams");await render("BusinessTeams",1490,985);
            CloseSettings();
        }finally{active.Connect=old;connectSessions.Remove(active);}
    }
}
