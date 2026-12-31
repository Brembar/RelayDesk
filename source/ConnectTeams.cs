using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using static RelayDesk.View;

namespace RelayDesk;
internal sealed record BusinessRole(string Name,string Output,string Instructions);
internal sealed record BusinessKit(string Key,string Name,string Icon,string Tone,string Goal,string Example,BusinessRole[] People){
    internal static readonly BusinessKit[] All=[
        new("studio","Game studio","\uE7FC","89F0C6","Turn a game concept into a small, testable build plan.",
            "Plan a ten-minute first-person exploration demo on a stormy coast. One artist and one developer have two weeks. Keep the first playtest small.",[
            new("Game producer","Scope the build","Define the player objective, core loop and a cut list. Separate confirmed assets from missing inputs and assign an owner to each milestone."),
            new("Level designer","Map the player journey","Draft a route with landmarks, interactions and pacing. Specify level triggers, assets and recovery points that fit the producer's constraints."),
            new("Playtest lead","Prepare the playtest","Write five reproducible playtest cases with expected outcomes, evidence to capture and a release blocker list. Never imply a build has been tested.")]),
        new("launch","Product launch","\uE768","A3C2FA","Prepare a launch page, a release decision and a feedback plan.",
            "Prepare a private beta for a Windows desktop tool aimed at independent creators. Start with ten testers and collect structured feedback.",[
            new("Product strategist","Define the audience","Identify the target user, the job they need to do and three assumptions. Define a measurable beta exit criterion."),
            new("Launch writer","Draft launch copy","Write a headline, a three-sentence pitch, a call to action and a tester invitation. Use only features supported by the supplied brief."),
            new("Launch reviewer","Check launch readiness","Flag claims that need proof and privacy or support gaps. Supply a launch checklist and a five-question feedback survey.")]),
        new("agency","Client agency","\uE821","F3C486","Convert a client request into a proposal and a practical handover.",
            "Scope a five-page portfolio website for a photographer. Define review milestones, exclusions, launch dependencies and client responsibilities.",[
            new("Account planner","Clarify the request","Restate the business goal, audience, deliverables and uncertainties. Identify the questions that could change scope."),
            new("Delivery planner","Build the work plan","Prepare a milestone schedule, responsibility matrix and rough effort ranges with assumptions. Do not invent prices or available staff."),
            new("Proposal editor","Prepare client copy","Draft a client-facing proposal covering scope, exclusions, revision limits, acceptance and next steps. List details requiring owner approval.")]),
        new("creator","Creator channel","\uE714","C5B3FF","Take a video idea from an opening hook to a shoot list.",
            "Plan a six-minute behind-the-scenes video showing how our team builds a game scene. Include an opening, a short demonstration and a closing question.",[
            new("Story producer","Find the story","Identify the viewer promise, draft three opening hooks and choose a structure with time estimates. Identify which claims need footage."),
            new("Video writer","Draft the episode","Supply a timed original narration, visual notes, transition cues and a shot list. Distinguish original assets from material requiring permission."),
            new("Channel editor","Package the release","Check pacing and claims. Deliver three title options, a thumbnail brief, a short description and a publication checklist.")]),
        new("retail","Online shop","\uE7BF","F0B5A5","Create accurate product copy and a customer support checklist.",
            "Prepare a store listing for a handmade desk organiser. Inventory, sizes, materials and shipping promises must be checked before publication.",[
            new("Catalogue planner","Check product facts","List confirmed specifications, missing measurements, variants and evidence needed for any performance claims."),
            new("Store writer","Draft the listing","Write a concise listing, specifications, image brief and FAQ using only confirmed facts. Mark missing fields clearly."),
            new("Shop reviewer","Review buyer questions","Check all claims against the supplied details. Flag likely misunderstandings and prepare a support response for common questions.")]),
        new("support","Support desk","\uE8BD","8DDAD3","Turn an incident into a response and a repeatable support process.",
            "Prepare a response to a report that a desktop application closes during export. The steps to reproduce and affected versions are still unknown.",[
            new("Support coordinator","Triage the report","Identify impact, known facts, essential questions and a provisional priority. Request only necessary diagnostic details."),
            new("Issue investigator","Design a reproduction","List minimal reproduction steps, environment variables to check, expected results and one safe diagnostic per likely cause."),
            new("Response editor","Draft a reply","Prepare a clear customer response and an internal escalation brief. Avoid unsupported fixes, private data requests and promised dates.")])
    ];
    internal WorkflowGraph? Existing(Project p)=>p.Workflows.FirstOrDefault(w=>w.Id==p.Connect.TeamFlows.GetValueOrDefault(Key));
    internal BusinessSetup Prepare(Project p,Profile host,string brief){
        if(Existing(p)!=null)throw new InvalidOperationException("This template is already installed. Open its workflow to use it again.");
        if(!ExchangePack.Clean(brief,5000,true))throw new InvalidDataException("Write a brief of up to 5,000 characters.");
        if(p.Roster.Count+People.Length>500)throw new InvalidOperationException("The project would exceed the portable backup limit of 500 agents.");
        var pack=new ExchangePack(ExchangePack.Version,Name,
            People.Select((role,i)=>new ExchangeRole(role.Name,role.Instructions,i==0?-1:0)).ToList(),
            [new ExchangeSkill(Name+" checklist",Goal+"\n"+string.Join("\n",People.Select((role,i)=>(i+1)+". "+role.Instructions))+
                "\nSeparate proposed steps from verified outcomes. Leave external delivery for manual approval.")],"In order",false);
        var staging=new Project{Roster=[..p.Roster],Skills=[..p.Skills],RequireProof=p.RequireProof};
        pack.AddTo(staging,host,false,false);
        var members=staging.Roster.Skip(p.Roster.Count).ToList();
        string title=Name+" workflow";
        for(int i=2;p.Workflows.Any(w=>w.Name.Equals(title,StringComparison.OrdinalIgnoreCase));i++)title=Name+" workflow "+i;
        var graph=new WorkflowGraph{Name=title,Brief=brief.Trim()};
        graph.Nodes.Add(new WorkflowNode{Name="Brief",Kind="Start",AgentId=members[0].Id,X=20,Y=112});
        for(int i=0;i<People.Length;i++){
            var role=People[i];var agent=members[i];agent.Staff.Title=role.Name;
            var node=new WorkflowNode{Name=role.Output,Kind=i==People.Length-1?"Review":"Task",AgentId=agent.Id,
                Detail=role.Instructions+" Use the brief and prior contributions. Provide a draft only. Do not communicate externally.",X=220+i*200,Y=112};
            graph.Wires.Add(new(graph.Nodes[^1].Id,node.Id));graph.Nodes.Add(node);
        }
        var mission=graph.Plan(staging,true).mission;mission.Paused=true;
        return new BusinessSetup(p,Key,host.Id,members,staging.Skills.Last(),graph,mission);
    }
}
internal sealed record BusinessSetup(Project Project,string Key,string ProfileId,List<Agent> Members,Recipe Skill,WorkflowGraph Flow,Mission Mission){
    internal void Install(Project p,bool confirmed,bool prepare){
        if(!confirmed||Project!=p||p.RequireProof!=Mission.RequireProof||BusinessKit.All.Single(x=>x.Key==Key).Existing(p)!=null||
            p.Workflows.Any(w=>w.Name.Equals(Flow.Name,StringComparison.OrdinalIgnoreCase))||p.Skills.Any(s=>s.Name.Equals(Skill.Name,StringComparison.OrdinalIgnoreCase))||
            Members.Any(a=>a.CloudAllowed||a.FilesAllowed||a.DesktopAllowed||a.TerminalAllowed||a.InTeam||a.ProfileId!=ProfileId||
                p.Roster.Any(old=>old.Name.Equals(a.Name,StringComparison.OrdinalIgnoreCase)||a.Id==old.Id)))
            throw new InvalidOperationException("Team setup changed. Review it again before installing.");
        p.Roster.AddRange(Members);p.Skills.Add(Skill);p.Workflows.Insert(0,Flow);p.Connect.TeamFlows[Key]=Flow.Id;
        if(prepare){p.Missions.Insert(0,Mission);p.SelectedMission=Mission.Id;}
    }
}

internal partial class Desk {
    void BusinessPage(StackPanel form){
        var p=project;var prefs=p.Connect;var session=ConnectFor(p);
        var kit=BusinessKit.All.FirstOrDefault(t=>t.Key==prefs.Blueprint)??BusinessKit.All[0];
        var flow=kit.Existing(p);
        var heading=Stack(T("Business in a box",25,Ink,true,5),T("Choose a ready-made team, adjust the brief and review the plan before running it.",13,Soft));
        form.Children.Add(Dock(heading,right:B("My agents",()=>OpenHub("People"),"soft")).M(0,4,0,20));
        var menu=Stack(Label("TEAM TEMPLATES"));menu.Width=242;
        foreach(var option in BusinessKit.All){
            menu.Children.Add(ConnectTile(option.Name,option.Existing(p)!=null?"Installed":"3 roles    ·    1 workflow",option.Icon,option.Tone,kit==option,
                ()=>{prefs.Blueprint=option.Key;Save();OpenHub("Teams");}).M(0,0,0,8));
        }
        menu.Children.Add(T("Templates add new roles. Your existing agents, assignments and team settings stay in place.",12,Soft).M(2,6,0,0));
        var overview=Stack(Dock(Row(Glyph(kit.Icon,20,kit.Tone),T(kit.Name,21,Ink,true).M(11)),right:
            Box(T(flow==null?"Sequential":"Installed",12,Mint,true),"204139",7,8)),
            T(kit.Goal,14,Soft).M(0,8,0,14));
        var roles=new UniformGrid{Columns=3};
        for(int i=0;i<kit.People.Length;i++){
            var role=kit.People[i];
            roles.Children.Add(Box(Stack(Dock(T($"0{i+1}",13,i==2?Gold:Mint,true),right:Glyph(i==2?"\uE73E":"\uE72A",13,i==2?Gold:Dim)),
                T(role.Name,15,Ink,true).M(0,11,0,6),T(role.Output,12,Soft)),"102526",13,10,Line).M(0,0,i==2?0:7));
        }
        overview.Children.Add(roles);
        var body=Stack(Box(overview,"17332F",17,14,"305B50"));
        if(flow!=null){
            var roster=Stack(T(flow.Name,18,Ink,true,7),T("Edit the saved workflow or use Review mission in the builder to prepare a fresh run.",13,Soft,false,12));
            foreach(var node in flow.Nodes.Where(n=>n.Kind is "Task" or "Review").Take(8)){
                var who=p.Roster.Find(a=>a.Id==node.AgentId);
                roster.Children.Add(Dock(Clip(node.Name,14,Ink,true),right:T(who?.Name??"Reassign in builder",13,who==null?Gold:Mint)).M(0,4,0,10));
            }
            roster.Children.Add(Buttons(B("Open workflow",()=>{activeWorkflows[p.Id]=flow.Id;OpenHub("Workflows");},"main"),
                B("Missions",()=>OpenHub("Missions"),"soft"),B("Draft an update",()=>OpenHub("Connect"),"soft")));
            body.Children.Add(Box(roster,"102526",17,12,Line).M(0,12));
        }else{
            var description=Stack(Dock(Label("MISSION BRIEF"),right:T("Editable example",12,Blue)));
            var text=Input(session.Briefs.GetValueOrDefault(kit.Key,kit.Example),93);text.MaxLength=5000;
            text.TextChanged+=(_,_)=>session.Briefs[kit.Key]=text.Text;
            description.Children.Add(text);
            var profiles=state.Profiles.OrderByDescending(HardwareConfig.IsLocal).ToList();
            if(profiles.Count>0){
                var host=Pick(profiles,profiles[0]);
                var feedback=T("",13,Soft);
                void Explain(){
                    if(host.SelectedItem is not Profile account)return;
                    bool local=HardwareConfig.IsLocal(account);
                    feedback.Text=local?"The workflow uses the selected local profile. Check that its model is available before running.":
                        "This profile is hosted. Cloud access starts off. Assign a local connection or review each role’s access in Settings before running.";
                    feedback.Foreground=C(local?Soft:Gold);
                }
                host.SelectionChanged+=(_,_)=>Explain();Explain();
                var choose=B("Review setup",()=>Guard(()=>{
                    if(project!=p||host.SelectedItem is not Profile connection)return;
                    var proposal=kit.Prepare(p,connection,text.Text);
                    ReviewTeam(p,kit,proposal,connection);
                }),"main");
                description.Children.Add(Label("Connection for the new agents").M(0,12,0,6));
                description.Children.Add(Dock(host,right:choose.M(12)));
                description.Children.Add(feedback.M(0,9));
            }
            description.Children.Add(T("The setup adds three agents, a checklist skill and an editable workflow. You can also prepare a paused mission.",12,Mint).M(0,10));
            body.Children.Add(Box(description,"102526",17,12,Line).M(0,12));
        }
        var security=Stack(T("Starts with limited access",14,Ink,true,6),
            T("New agents have no file, desktop, terminal or cloud access. They stay out of group chats until you opt them in. Setup makes no model requests.",13,Soft));
        if(flow==null)body.Children.Add(Box(Dock(security,left:Glyph("\uE72E",18,Mint).M(0,0,15)),"122829",14,12,Line).M(0,12));
        if(ActualWidth>0&&ActualWidth<1070){
            var compact=Pick(BusinessKit.All.Select(t=>t.Name),kit.Name);
            compact.SelectionChanged+=(_,_)=>{if(compact.SelectedIndex>=0){prefs.Blueprint=BusinessKit.All[compact.SelectedIndex].Key;Save();OpenHub("Teams");}};
            form.Children.Add(Stack(compact.M(0,0,0,14),body));
        }else form.Children.Add(Dock(body,left:menu.M(0,0,17)));
    }
    void ReviewTeam(Project p,BusinessKit kit,BusinessSetup plan,Profile host){
        var window=new Window{Title="Review team",Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Width=Math.Min(680,ActualWidth*.9),Height=Math.Min(740,ActualHeight*.91),ShowInTaskbar=false};
        var details=Stack(T("Project    /    "+p.Name+"      ·      Connection    /    "+host.Name,13,Mint,false,12),
            T(plan.Flow.Brief,14,Ink,false,15));
        foreach(var person in plan.Members){
            var manager=plan.Members.FirstOrDefault(a=>a.Id==person.ManagerId);
            details.Children.Add(Box(Stack(T(person.Name,15,Ink,true,5),
                T(manager==null?"Lead":"Reports to "+manager.Name,12,Mint,false,7),
                T(person.Role,13,Soft)),"122829",13,10,Line).M(0,0,0,8));
        }
        details.Children.Add(T("Skill    /    "+plan.Skill.Name+"\nWorkflow    /    "+plan.Flow.Name,13,Soft).M(0,9));
        var kick=new CheckBox{IsChecked=true,Content="Prepare the first mission and pause for review",Foreground=C(Ink),Padding=new(6,0,0,0)};
        var footer=Stack(T("No team chat, cloud, desktop, file or terminal grants. Nothing runs during setup. The workflow brief is saved in this project.",13,Gold).M(0,12,0,12),kick);
        var add=B("Add team",()=>Guard(()=>{
            if(closing||p!=project||!state.Profiles.Contains(host)||host.Id!=plan.ProfileId)throw new IOException("The project or connection changed.");
            bool mission=kick.IsChecked==true;
            plan.Install(p,true,mission);
            activeWorkflows[p.Id]=plan.Flow.Id;
            Log(p,"Added "+kit.Name+" team and workflow");Save();window.DialogResult=true;
        }),"main");
        footer.Children.Add(Buttons(add,B("Cancel",window.Close)).M(0,14));
        window.Content=Dock(Scroll(details),top:T("Review "+kit.Name,21,Ink,true,16),bottom:footer).M(22,22,22,22);
        if(window.ShowDialog()==true){RenderTasks();OpenHub(kick.IsChecked==true?"Missions":"Workflows");}
    }
}
