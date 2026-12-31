using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using static RelayDesk.View;
namespace RelayDesk;

internal partial class Desk{
    void ShowStudio(Project p,Mission? m){
        p.Production.Focused=m?.Id??"";
        if(m!=null)p.SelectedMission=m.Id;
        Save();OpenHub("Director");
    }
    void DirectorPage(StackPanel form){
        var p=project;var d=p.Production;
        var available=p.Missions.Where(x=>x.Studio!=null).ToList();
        var m=available.FirstOrDefault(x=>x.Id==d.Focused);
        var actions=Row();
        if(available.Count>0){
            var list=Pick(new[]{"Choose production"}.Concat(available.Select((v,i)=>(i+1)+"   /   "+v)), "Choose production");
            list.SelectedIndex=m==null?0:1+available.IndexOf(m);
            list.Width=198;list.SelectionChanged+=(_,_)=>{if(list.SelectedIndex>0)ShowStudio(p,available[list.SelectedIndex-1]);else ShowStudio(p,null);};
            actions.Children.Add(list.M(0,0,8));
        }
        actions.Children.Add(m==null?B("Check readiness",()=>OpenHub("Readiness"),"soft"):B("+  New brief",()=>ShowStudio(p,null),"main"));
        form.Children.Add(Dock(Stack(T("Director Mode",26,Ink,true,4),T(m==null?"Plan a production, choose the team and review the work before it runs.":"Follow the production from the first assignment to the final evidence.",13,Soft)),right:actions).M(0,4,0,17));
        if(m!=null){p.SelectedMission=m.Id;StudioProgress(form,p,m);return;}
        if(!StudioModes.Contains(d.Strategy))d.Strategy=StudioModes[0];
        var tiles=new UniformGrid{Columns=5};
        var notes=new[]{"Plan, build and review","Compare two options","Explore three ideas","Design a game scene","Recruit specialists"};
        var symbols=new[]{"\uE768","\uE8F1","\uE708","\uE809","\uE716"};
        for(int i=0;i<StudioModes.Length;i++){
            var kind=StudioModes[i];bool on=d.Strategy==kind;
            var tile=B(Stack(Glyph(symbols[i],18,on?Mint:Soft).M(0,0,0,12),T(kind,15,on?Mint:Ink,true,5),T(notes[i],12,Soft)),()=>{
                d.Strategy=kind;Save();OpenHub("Director");
            },on?"active":"soft");
            tile.HorizontalContentAlignment=HorizontalAlignment.Left;tile.VerticalContentAlignment=VerticalAlignment.Top;tile.VerticalAlignment=VerticalAlignment.Stretch;
            tile.BorderBrush=C(on?Mint:Line);tile.BorderThickness=new(1);tile.Padding=new(14,13,6,13);
            tiles.Children.Add(tile.M(0,0,7));
        }
        form.Children.Add(tiles.M(0,0,0,15));
        bool night=d.Strategy=="Dream mode";
        string example=d.Strategy switch{
            "Parliament"=>"Which lighting approach should we prototype for a rainy night scene?",
            "Dream mode"=>"Explore three ways to make the opening five minutes of a horror game tense without combat.",
            "Blockout"=>"Design a storm-battered island landing, a small shelter, a path to a lighthouse and two camera views.",
            "Swarm"=>"Split an inventory prototype into specialist tasks and agree how to test it.",
            _=>"Build an inventory feature with stack limits and item weights. Include code, edge cases and a verification plan."
        };
        TextBox Bind(string value,int height,int max,Action<string> update){
            var x=Input(value,height);x.MaxLength=max;x.TextChanged+=(_,_)=>{update(x.Text);Later();};return x;
        }
        var goal=Bind(d.Goal,88,7000,s=>d.Goal=s);
        var criteria=Bind(d.Criteria,55,3000,s=>d.Criteria=s);
        var note=T("",13,Gold);var voiceStatus=T("",12,Mint);
        void Append(string value){
            if(string.IsNullOrWhiteSpace(value)){note.Text="No material is available here yet.";return;}
            var text=(goal.Text.Trim()+"\n\n"+value).Trim();
            if(text.Length>7000){note.Text="Shorten the brief first. The maximum is 7,000 characters.";return;}
            goal.Text=text;goal.CaretIndex=goal.Text.Length;goal.ScrollToEnd();note.Text="";
        }
        var dictate=B("Dictate brief",()=>Guard(()=>{
            if(voice.Listening){StopListening();voiceStatus.Text="";return;}
            StopPlayback();voiceStatus.Text="Listening for one phrase…";
            voice.Listen(s=>{voiceStatus.Text="";if(goal.IsLoaded&&p==project)Append(s);},s=>{voiceStatus.Text="";note.Text=s;});
        }),"soft");
        form.Unloaded+=(_,_)=>{if(voiceStatus.Text!="")StopListening();};
        void Example(){
            if(goal.Text.Trim()!=""&&!Ask("Replace your current brief with the example?"))return;
            goal.Text=example;
            if(d.Strategy=="Parliament"){d.A="Baked lighting with local accents";d.B="Dynamic lighting with a frame-time budget";OpenHub("Director");}
        }
        var brief=Stack(Dock(T("Production brief",17,Ink,true),right:Row(voiceStatus.M(0,0,8),B("Use example",Example),dictate.M(8))).M(0,0,0,11),goal);
        if(d.Strategy=="Parliament")brief.Children.Add(HardwareFields(("Option A",Bind(d.A,55,1200,s=>d.A=s)),("Option B",Bind(d.B,55,1200,s=>d.B=s))).M(0,11));
        brief.Children.Add(Label("Acceptance criteria   ·   Optional").M(0,13,0,6));brief.Children.Add(criteria);
        var extras=Buttons(B("+  Current draft",()=>Append(job.Draft)),B("+  Latest reply",()=>Append(job.Entries.LastOrDefault(e=>!e.Note&&!e.Pending&&e.AgentId!="")?.Text??"")),
            B("+  Game audit",()=>Guard(()=>Append(p.GameKit.Brief()))),B("Search project",()=>OpenHub("Search")));
        brief.Children.Add(extras.M(0,8));
        form.Children.Add(Box(brief,"112A29",17,13,"34554E").M(0,0,0,15));
        var lead=Pick(p.Roster,p.Roster.FirstOrDefault(a=>a.Id==d.Lead)??current);d.Lead=((Agent)lead.SelectedItem).Id;
        var policy=Pick(StudioRoutes,night?"Local only":d.Routing);policy.IsEnabled=!night;
        var budget=Bind(d.Budget,0,10,s=>d.Budget=s);budget.IsEnabled=policy.SelectedIndex!=0;
        var slots=Pick(new[]{"1 · Sequential","2 in parallel","3 in parallel","4 in parallel"},d.Slots is >1 and <=4?d.Slots+" in parallel":"1 · Sequential");
        var people=new WrapPanel();
        void Roster(){
            people.Children.Clear();var team=StudioTeam(p,d);
            foreach(var a in p.Roster.Where(x=>x.InTeam||x==team[0])){
                var selected=team.Contains(a);var owner=a==team[0];var mark=owner?"Lead":selected?"Selected":"Off";
                var button=B(Row(Portrait(a,28).M(0,0,9),Stack(Clip(a.Name,13,selected?Mint:Ink,true),Clip(mark+"   /   "+state.For(a).Name,12,Soft))),()=>{
                    if(owner)return;
                    if(selected){if(!d.Excluded.Contains(a.Id))d.Excluded.Add(a.Id);}
                    else {if(team.Count>=8){note.Text="Choose up to eight people including the lead.";return;}d.Excluded.Remove(a.Id);}
                    note.Text="";Later();Roster();
                },selected?"active":"soft",a.Role);
                button.MaxWidth=240;people.Children.Add(button.M(0,0,8,6));
            }
        }
        lead.SelectionChanged+=(_,_)=>{d.Lead=((Agent)lead.SelectedItem).Id;Later();Roster();};
        slots.SelectionChanged+=(_,_)=>{d.Slots=slots.SelectedIndex+1;Later();};
        policy.SelectionChanged+=(_,_)=>{d.Routing=(string)policy.SelectedItem;budget.IsEnabled=policy.SelectedIndex!=0;Later();};
        Roster();
        var prepare=B("Review plan   →",()=>{
            try{
                var run=PrepareStudio(p,d);p.Missions.Insert(0,run);d.Goal=d.Criteria=d.A=d.B="";
                ShowStudio(p,run);
            }catch(Exception ex){note.Text=ex.Message;note.BringIntoView();}
        },"main");
        var hint=night?"Dream mode runs on local models. Schedule after reviewing the plan.":d.Strategy=="Swarm"?"Review the proposed assignments after the first call.":"Review creates a plan only. Cloud requests need approval and a configured rate.";
        form.Children.Add(Box(Stack(Dock(T("Crew & compute",17,Ink,true),right:B("Manage agents",()=>OpenHub("People"))).M(0,0,0,7),
            HardwareFields(("Production lead",lead),("Route",policy),("Estimate limit · GBP",budget),("Concurrent calls",slots)),
            people.M(0,15),note,Dock(T(hint,13,Soft).M(0,0,14),right:prepare).M(0,11)),"102325",17,13,Line));
        foreach(var past in available.Take(4)){
            var action=B(Dock(Clip(past.ToString(),14,Ink),right:T(past.Studio!.Mode+"    ·    "+StudioStatus(past),12,Mint)),()=>ShowStudio(p,past),"soft");
            action.HorizontalContentAlignment=HorizontalAlignment.Stretch;form.Children.Add(action.M(0,9));
        }
    }
    static string StudioStatus(Mission m)=>m.Scheduled is DateTime time?"Scheduled "+time.ToString("dd MMM HH:mm"):
        m.Run!=null?m.Paused?"Pausing":"Running":m.Verified?"Verified":m.Generated?"Ready for review":m.Paused?"Paused":"Plan ready";
    void StudioProgress(StackPanel form,Project p,Mission m){
        var run=m.Studio!;bool night=m.Kind=="Night";bool idle=m.Run==null&&m.Scheduled==null;
        int done=m.Work.Count(x=>x.Stage=="Done");
        var jobs=run.Jobs.ToHashSet();var history=p.Results.Where(x=>jobs.Contains(x.JobId)).ToList();
        var stripe=new UniformGrid{Rows=1};
        foreach(var x in m.Work){
            var segment=Box(null,x.Stage switch{"Done"=>Mint,"Working"=>Blue,"Review"=>Gold,_=>"335451"},0,3);
            segment.Height=7;segment.ToolTip=x.Title;stripe.Children.Add(segment.M(0,0,6));
        }
        var main=Stack(Dock(T(run.Mode.ToUpperInvariant()+"     /     "+run.Route,12,Mint,true),right:T(StudioStatus(m),13,m.Generated&&!m.Verified?Gold:Mint,true)),
            T(ShortText(m.Goal,500),20,Ink,true).M(0,11,0,6));
        if(run.Criteria!="")main.Children.Add(T("Acceptance   /   "+ShortText(run.Criteria,300),13,Soft));
        main.Children.Add(stripe.M(0,17,0,10));
        main.Children.Add(Dock(T($"{done} of {m.Work.Count} steps      ·      {history.Count} model calls      ·      {history.Sum(t=>t.Seconds):0.0}s model time",13,Soft),
            right:T(run.LocalOnly?"Local only":$"£{run.Spent:0.0000} estimated  /  £{run.Budget:0.00}",13,Mint,true)));
        if(m.Notice!="")main.Children.Add(T(m.Notice,13,Gold).M(0,9));
        var actions=new WrapPanel();
        void Act(string text,Action click,string style="soft")=>actions.Children.Add(B(text,()=>Guard(click),style).M(0,0,7,5));
        void Go(bool once){
            if(!m.Work.Any(m.Ready))throw new InvalidOperationException("Retry or reassign the step that needs review.");
            if(night&&!ApproveShift(p,m))return;
            _=RunMission(p,m,once);
        }
        if(m.Run!=null){
            Act("Pause after step",()=>{m.Paused=true;MissionRefresh(p,m);});Act("Stop now",()=>m.Run?.Cancel(),"warn");
        }else if(m.Scheduled!=null)Act("Disarm",()=>{m.Scheduled=null;nightConsent.Remove(m);MissionRefresh(p,m);},"warn");
        else if(!m.Generated){
            Act(m.AutoPlan?"Ask director":m.Paused?"Resume":night?"Run now":"Run production",()=>Go(false),"main");
            if(!m.AutoPlan)Act("Next step",()=>Go(true));
            if(night){Act("Schedule",()=>ArmShift(p,m));if(m.TestEvidence=="")Act(m.CheckProject==""?"Add .NET test":"Change test",()=>SelectBuild(p,m));}
            Act("Redirect",()=>EditDirection(p,m));
        }else{
            if(run.Layout!=""&&m.Work.FirstOrDefault(x=>x.Id==run.Layout) is {} proposal)
                Act("Review blockout",()=>GameKitProposal(proposal.Answer),"main");
            Act("Review evidence",()=>OpenHub("Evidence"),run.Layout==""?"main":"soft");
            Act("Open in Branches",()=>BranchFromMission(m));
        }
        Act("Briefing",()=>OpenHub("Briefing"));Act("View assignments",()=>OpenHub(PageFor(m)),"");
        if(idle&&!run.LocalOnly)Act("Edit limit",()=>{
            var amount=Input(run.Budget.ToString("0.00",System.Globalization.CultureInfo.InvariantCulture));
            Dialog("Production estimate",Stack(Label("Maximum GBP for the whole production including retries"),amount),()=>{
                try{run.Budget=StudioRun.ParseBudget(amount.Text);MissionRefresh(p,m);return true;}catch(Exception e){Alert(e.Message);return false;}
            });
        },"");
        main.Children.Add(actions.M(0,15));form.Children.Add(Box(main,"153632",19,14,"3E6559"));
        if(!run.LocalOnly)form.Children.Add(T("Cost uses configured rates and forecast tokens. Actual charges may differ. Unconfirmed attempts retain their reserve.",12,Soft).M(0,8));
        if(run.Ballots.Count>0){
            var duo=new UniformGrid{Columns=2};var votes=run.Count(m);
            foreach(var (key,text,n) in new[]{("A",run.A,votes.a),("B",run.B,votes.b)}){
                duo.Children.Add(Box(Stack(Dock(T("OPTION "+key,12,key=="A"?Mint:Blue,true),right:T(n==1?"1 vote":n+" votes",14,Ink,true)),T(text,15,Ink,true).M(0,9)),"102425",15,12,Line).M(0,0,8));
            }
            form.Children.Add(duo.M(0,13));form.Children.Add(T(run.Tally(m),14,Gold,true).M(0,9));
        }
        if(m.TestEvidence!="")form.Children.Add(T(m.TestPassed?"Local test command exited successfully. Review test coverage in Briefing.":"Local test needs attention. See Briefing.",13,Gold).M(0,10));
        form.Children.Add(Dock(T("Production line",17,Ink,true),right:T(run.Slots==1?"Sequential":$"Up to {run.Slots} concurrent calls",12,Soft)).M(0,20,0,11));
        foreach(var item in m.Work)form.Children.Add(AssignmentCard(p,m,item));
        if(idle)form.Children.Add(B("Reuse brief",()=>{
            var d=p.Production;
            if(d.Goal!=""&&!Ask("Replace your current draft?"))return;
            d.Goal=m.Goal;d.Criteria=run.Criteria;d.Strategy=run.Mode;d.A=run.A;d.B=run.B;d.Routing=run.Route;d.Slots=run.Slots;
            if(!run.LocalOnly)d.Budget=run.Budget.ToString("0.00",System.Globalization.CultureInfo.InvariantCulture);
            ShowStudio(p,null);
        },"soft").M(0,8));
    }
}
