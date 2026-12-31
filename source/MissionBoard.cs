using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using System.IO;
using static RelayDesk.View;
namespace RelayDesk;
internal partial class Desk{
    void MissionPage(StackPanel form)=>ControlRoom(form,"Mission");
    void NightPage(StackPanel form)=>ControlRoom(form,"Night");
    void MeetingPage(StackPanel form)=>ControlRoom(form,"Meeting");
    static WrapPanel Buttons(params FrameworkElement[] widgets){
        var bar=new WrapPanel();foreach(var b in widgets)bar.Children.Add(b.M(0,0,7,6));return bar;
    }
    void ControlRoom(StackPanel form,string type){
        var p=project;bool night=type=="Night",meeting=type=="Meeting";
        string key=night?"Night shift":meeting?"Meetings":"Missions";
        var list=p.Missions.Where(t=>t.Kind==type).ToList();
        var m=list.FirstOrDefault(t=>t.Id==p.SelectedMission)??list.FirstOrDefault();
        p.SelectedMission=m?.Id??"";
        string heading=night?"Night shift":meeting?"Team meeting":"Mission Control";
        var head=Stack(T(heading,26,Ink,true,5),T(night?"Queue local assignments and optionally run a trusted .NET project check.":meeting?"Take turns, ask follow-ups and keep minutes with the task history.":"Set an objective, assign specialists and follow their work.",13,Soft));
        var menu=Row();
        if(!night&&!meeting)menu.Children.Add(B("Director",()=>OpenHub("Director"),"soft").M(0,0,9));
        if(m!=null){
            var choice=Pick(list,m);choice.Width=180;
            choice.SelectionChanged+=(_,_)=>{if(choice.SelectedItem is Mission selected){p.SelectedMission=selected.Id;OpenHub(key);}};
            menu.Children.Add(choice.M(0,0,10));
        }
        menu.Children.Add(B("+  New "+type.ToLowerInvariant(),()=>MissionForm(type),"main"));
        form.Children.Add(Dock(head,right:menu).M(0,4,0,21));
        if(m==null){
            var text=Input(job.Draft,78);text.MaxLength=7000;
            var aims=night?new[]{"Review open risks","Write a test plan","Audit a design"}:meeting?new[]{"Design review","Team stand-up","Release decision"}:new[]{"Build a feature","Review a project","Plan a launch"};
            string[] examples=night?["Review project risks and propose mitigations ranked by urgency.","Write a reproducible test plan for our latest changes.","Audit the supplied design against project constraints."]:meeting?["Review the design, debate alternatives and agree the next milestone.","Summarise progress, identify blockers and assign next steps.","Should we release? Compare known defects and acceptance criteria."]:["Design an inventory feature with a concrete implementation and tests.","Review the supplied project brief. Identify gaps and propose fixes.","Prepare a launch plan with owners, deadlines and measurable acceptance tests."];
            var quick=Buttons(aims.Select((title,i)=>B(title,()=>text.Text=examples[i],"soft")).ToArray());
            var setup=B(meeting?"Choose speakers":night?"Prepare shift":"Create plan",()=>MissionForm(type,text.Text),"main");
            form.Children.Add(Box(Stack(T(meeting?"What should the team discuss?":"What should the team deliver?",18,Ink,true,12),text,
                Dock(quick,right:setup).M(0,14)),"142F2D",20,15,"345851"));
            var cards=new UniformGrid{Columns=3};
            var flow=meeting?new[]{("Open","Start with the chair."),("Discuss","Each speaker builds on the conversation."),("Decide","Keep minutes and add follow-ups.")}:
                new[]{("Plan","Choose the lead and review assignments."),("Delegate","Run one step or let the team work through the plan."),("Review","Open replies, hand off or rerun an assignment.")};
            for(int i=0;i<3;i++)cards.Children.Add(Box(Stack(T("0"+(i+1),13,Mint,true,14),T(flow[i].Item1,17,Ink,true,7),T(flow[i].Item2,13,Soft)),"102425",17,12,Line).M(0,18,9,0));
            form.Children.Add(cards);form.Children.Add(StaffStrip(p,null));return;
        }
        bool running=m.Run!=null;
        int complete=m.Work.Count(x=>x.Stage=="Done"),active=m.Work.Count(x=>x.Stage=="Working");
        var color=m.Work.Any(x=>x.Stage=="Review")?Gold:running?Blue:Mint;
        string stateLabel=m.Scheduled is DateTime next?"Queued · "+next.ToString("dd MMM HH:mm"):m.Generated?"Complete":running?"In progress":m.Paused?"Paused":"Ready";
        var title=T(ShortText(m.Goal,260),19,Ink,true);title.ToolTip=m.Goal;
        if(m.Generated&&m.RequireProof&&!m.Verified){stateLabel="Awaiting evidence";color=Gold;}
        if(m.Verified){stateLabel="Verified";color=Mint;}
        var band=Stack(Dock(title,right:T(stateLabel,14,color,true).M(18)));
        if(m.Studio is {} studio)band.Children.Add(Dock(T(studio.Mode+"    /    "+studio.Route,13,Mint,true),right:B("Open in Director",()=>{p.Production.Focused=m.Id;OpenHub("Director");},"soft")).M(0,9));
        var track=new UniformGrid{Rows=1};
        foreach(var item in m.Work){
            var segment=Box(null,item.Stage switch{"Working"=>Blue,"Done"=>Mint,"Review"=>Gold,_=>"2A4946"},0,3);segment.Height=6;
            segment.ToolTip=item.Title;track.Children.Add(segment.M(0,0,5));
        }
        band.Children.Add(track.M(0,17,0,10));
        var jobIds=m.Work.Select(x=>x.JobId).ToHashSet();
        var usage=p.Results.Where(r=>jobIds.Contains(r.JobId)).ToArray();
        string spend=usage.Any(x=>!x.Priced)?"Some rates missing":usage.Any(x=>!x.Local)?"Est. £"+usage.Sum(r=>r.Cost).ToString("0.000"):"Local";
        if(usage.Length==0)spend="No requests yet";
        band.Children.Add(Dock(T($"{complete} of {m.Work.Count} complete       {active} working       {m.Work.Count(m.Ready)} ready",13,Soft),right:T(spend,13,Soft,true)));
        if(m.Instruction!="")band.Children.Add(T("Direction   /   "+ShortText(m.Instruction,240),13,Blue).M(0,10));
        if(m.Notice!="")band.Children.Add(T(m.Notice,13,Gold).M(0,12));
        var actions=new WrapPanel();
        void ActionButton(string label,Action click,string style="")=>actions.Children.Add(B(label,click,style).M(0,0,6,5));
        if(m.Generated)ActionButton(m.Verified?"View evidence":"Review evidence",()=>OpenHub("Evidence"),m.RequireProof&&!m.Verified?"main":"soft");
        if(running){
            ActionButton(m.Paused?"Pausing…":"Pause after step",()=>{m.Paused=true;MissionRefresh(p,m);},"soft");
            ActionButton("Stop now",()=>{m.Run?.Cancel();StopPlayback();},"warn");
        }else if(m.Scheduled!=null){
            ActionButton("Disarm",()=>{m.Scheduled=null;MissionRefresh(p,m);},"warn");
        }else if(!m.Generated){
            void Go(bool one){
                if(!m.Work.Any(m.Ready)){Alert("Choose Retry or reassign the step marked Review.");return;}
                if(night&&!ApproveShift(p,m))return;
                _=RunMission(p,m,one);
            }
            ActionButton(m.AutoPlan?"Ask director":m.Paused?"Resume":meeting?"Start meeting":night?"Run now":"Run mission",()=>Go(false),"main");
            if(!m.AutoPlan)ActionButton("Run next step",()=>Go(true),"soft");
            if(night)ActionButton("Schedule",()=>ArmShift(p,m),"soft");
        }
        if(!m.Generated&&m.Scheduled==null)ActionButton("Redirect",()=>EditDirection(p,m));
        if(!running&&m.Scheduled==null){
            if(meeting)ActionButton("Ask a follow-up",()=>AddDiscussion(p,m),"soft");
            if(!meeting&&!m.Generated&&!m.AutoPlan&&m.Studio?.Mode is not ("Parliament" or "Blockout"))ActionButton("+ Assignment",()=>EditAssignment(p,m,null));
            if(night&&m.TestEvidence=="")ActionButton(m.CheckProject==""?"Add .NET test":"Change test",()=>SelectBuild(p,m));
            if(meeting)ActionButton(m.Voice?"Voice on":"Voice off",()=>{m.Voice=!m.Voice;MissionRefresh(p,m);},m.Voice?"active":"");
        }
        if(complete>0||m.TestEvidence!="")ActionButton(meeting?"Save minutes":night?"Morning report":"Export report",()=>SaveFile(MissionReport(m)),m.Generated?"main":"");
        band.Children.Add(actions.M(0,17));
        form.Children.Add(Box(band,"153330",18,13,"376158"));
        if(night){
            string build=m.CheckProject==""?"No build step. This shift runs local text tasks only.":"Trusted .NET test project   /   "+Path.GetFileName(m.CheckProject);
            form.Children.Add(T(build+"   ·   Keep RelayDesk open. Restarting disarms scheduled shifts.",12,Soft).M(0,10));
            if(m.TestEvidence!="")form.Children.Add(new Expander{Header=m.TestPassed?"Check passed":"Check failed",Content=T(m.TestEvidence,13,Soft),Foreground=C(Ink)});
        }
        form.Children.Add(StaffStrip(p,m));
        var caption=meeting?"Speaker order":"Assignments";
        form.Children.Add(Dock(T(caption,17,Ink,true),right:T(m.Concurrent?"Parallel when ready":"In sequence",12,Soft)).M(0,21,0,10));
        foreach(var x in m.Work)form.Children.Add(AssignmentCard(p,m,x));
        if(!running&&m.Scheduled==null)form.Children.Add(B("Remove from "+key,()=>{
            if(Ask("Remove this plan? Its individual task conversations will stay in this project.")){p.Missions.Remove(m);Save();OpenHub(key);}
        }).M(0,16));
    }
    FrameworkElement StaffStrip(Project p,Mission? m){
        var row=new WrapPanel();
        foreach(var agent in p.Roster){
            var pill=B(Row(Portrait(agent,27).M(0,0,8),T(agent.Name,13,Ink,true)),()=>StaffForm(agent),"soft",agent.Role);
            if(m!=null&&m.Run==null&&m.Scheduled==null){
                Point? origin=null;
                pill.PreviewMouseLeftButtonDown+=(_,e)=>origin=e.GetPosition(pill);
                pill.PreviewMouseMove+=(_,e)=>{
                    if(origin is Point start&&e.LeftButton==MouseButtonState.Pressed&&(e.GetPosition(pill)-start).Length>7){
                        origin=null;DragDrop.DoDragDrop(pill,new DataObject("RelayDesk.Assignment",agent.Id),DragDropEffects.Move);
                    }
                };
            }
            row.Children.Add(pill.M(0,0,8,6));
        }
        row.Children.Add(B("+  Agent",()=>Settings("Agents",add:true)).M(0,0,0,6));
        return Stack(Dock(T("Team",16,Ink,true),right:m is {Generated:false,Run:null,Scheduled:null}?T("Drag an agent onto a waiting assignment",12,Soft):null).M(0,20,0,10),row);
    }
    Border AssignmentCard(Project p,Mission m,Assignment x){
        int number=m.Work.IndexOf(x)+1;
        var agent=p.Roster.FirstOrDefault(a=>a.Id==x.AgentId);
        var host=state.Profiles.FirstOrDefault(h=>h.Id==(x.Account==""?agent?.ProfileId:x.Account));
        string assignee=x.TempRole!=""?x.TempRole+" · temporary":agent?.Name??"Reassign";
        var status=x.WorkflowSkipped?"Skipped":m.Ready(x)?"Ready":x.Stage;
        var tone=status switch{"Done"=>Mint,"Ready"=>Blue,"Working"=>"9CECDD","Review"=>Gold,_=>Dim};
        var info=Stack(Clip(x.Title,15,Ink,true),Clip(assignee+"    /    "+(x.Auto?"Adaptive":host?.Name??"Missing connection")+
            (x.After.Count==0?"":"    ·    After "+string.Join(", ",x.After.Select(id=>"#"+(m.Work.FindIndex(t=>t.Id==id)+1)))),12,Soft).M(0,5));
        var actions=Row();
        var j=p.Tasks.FirstOrDefault(q=>q.Id==x.JobId);
        if(j!=null)actions.Children.Add(B("Open",()=>Select(j),"soft").M(5));
        if(x.Stage=="Done"){
            actions.Children.Add(Icon("\uE74E","Save contribution",()=>SaveFile(x.Answer,"contribution.md",path=>{
                RememberOutput(x,path);MissionRefresh(p,m);
            })).M(4));
            if(m.Kind=="Meeting")actions.Children.Add(Icon("\uE767","Read aloud",()=>ReadFor(x.AgentId,x.Answer)));
        }
        bool change=m.Run==null&&m.Scheduled==null;
        if(change){
            if(x.Stage is "Review" or "Done")actions.Children.Add(B(x.Stage=="Review"?"Retry":"Rerun",()=>{
                if(x.Stage=="Done"&&!Ask("Reset this result and all dependent assignments? Past conversations will remain."))return;
                ResetAssignment(m,x);MissionRefresh(p,m);
            }).M(4));
            if(x.Stage!="Done")actions.Children.Add(Icon("\uE70F","Edit assignment or switch model",()=>EditAssignment(p,m,x)).M(4));
        }
        if(x.Stage=="Working")actions.Children.Add(Icon("\uE71A","Interrupt",()=>j?.Running?.Cancel(),Gold));
        var index=Box(T(number.ToString("00"),13,tone,true),"203737",9,9);
        var stamp=T(status,12,tone,true);stamp.MinWidth=57;
        var line=Stack(Dock(info,index.M(0,0,12),Row(stamp,actions).M(7)));
        if(x.Reason!="")line.Children.Add(T(x.Reason,13,Gold).M(48,8));
        if(x.Stage=="Working"&&j!=null){
            var live=Clip("Waiting for response…",12,Soft);line.Children.Add(live.M(48,8));
            var tick=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(500)};
            tick.Tick+=(_,_)=>{if(!live.IsLoaded){tick.Stop();return;}var reply=j.Entries.LastOrDefault(e=>e.Pending)?.Text;
                live.Text=((DateTime.Now-x.Started.GetValueOrDefault(DateTime.Now)).TotalSeconds).ToString("0")+"s   ·   "+(string.IsNullOrEmpty(reply)?"Waiting for response…":reply.ReplaceLineEndings(" "));};
            live.Loaded+=(_,_)=>tick.Start();live.Unloaded+=(_,_)=>tick.Stop();
        }
        if(x.Stage=="Done"&&x.Answer!="")line.Children.Add(Clip(x.Answer.ReplaceLineEndings(" "),12,Soft).M(48,8));
        if(x.Outputs.Count>0)line.Children.Add(T("Files    /    "+string.Join("    ·    ",x.Outputs),12,Blue).M(48,8));
        var frame=Box(line,status=="Working"?"193B37":"112527",13,11,status=="Working"?"5D9E8B":Line).M(0,0,0,8);
        frame.ToolTip=x.Instruction;
        if(change&&x.Stage!="Done"){
            frame.AllowDrop=true;
            frame.DragOver+=(_,e)=>{e.Effects=e.Data.GetDataPresent("RelayDesk.Assignment")?DragDropEffects.Move:DragDropEffects.None;e.Handled=true;};
            frame.Drop+=(_,e)=>{
                if(e.Data.GetData("RelayDesk.Assignment") is string id&&p.Roster.Any(a=>a.Id==id)&&m.Run==null&&m.Scheduled==null){
                    x.AgentId=id;x.TempRole=x.Account="";ResetAssignment(m,x);MissionRefresh(p,m);
                }
            };
        }
        return frame;
    }
    void MissionForm(string type,string objective=""){
        var p=project;
        var input=Input(objective,112);input.MaxLength=7000;
        var lead=Pick(p.Roster,current);
        bool meeting=type=="Meeting",night=type=="Night";
        var modes=meeting?new[]{"Text only","Read each reply"}:night?new[]{"In sequence","Parallel"}:new[]{"In sequence","Parallel","Director proposes steps"};
        var mode=Pick(modes,modes[0]);
        Dialog("New "+type.ToLowerInvariant(),Stack(Label(meeting?"Agenda":"Objective and constraints"),input,Label("Lead").M(0,14,0,6),lead,
            Label("Workflow").M(0,14,0,6),mode,T("Includes agents marked Team in Settings. You can review and reassign each step before running.",13,Soft).M(0,12)),()=>{
            if(string.IsNullOrWhiteSpace(input.Text))return false;
            var m=MakeMission(p,(Agent)lead.SelectedItem,input.Text.Trim(),type,!meeting&&mode.SelectedIndex==1,mode.SelectedIndex==2);
            m.Voice=meeting&&mode.SelectedIndex==1;m.Work.ForEach(x=>x.Auto=p.Adaptive&&!night);
            p.Missions.Insert(0,m);p.SelectedMission=m.Id;Save();OpenHub(PageFor(m));return true;
        });
    }
    void EditAssignment(Project p,Mission m,Assignment? old){
        var x=old??new Assignment{AgentId=current.Id,Title="Additional review",Instruction="Review the work so far and identify issues."};
        var agent=Pick(p.Roster,p.Roster.FirstOrDefault(a=>a.Id==x.AgentId)??current);
        var title=Input(x.Title);title.MaxLength=75;
        var note=Input(x.Instruction,100);note.MaxLength=3500;
        var profiles=state.Profiles.ToArray();var options=new[]{"Agent default","Adaptive"}.Concat(profiles.Select(h=>h.Name)).ToArray();
        int index=Array.FindIndex(profiles,h=>h.Id==x.Account);
        var choice=Pick(options,options[x.Auto?1:index<0?0:index+2]);
        int at=old==null?m.Work.Count-1:m.Work.IndexOf(x);
        var prior=m.Work.Take(at).ToList();
        var deps=new[]{"Keep dependencies","No dependencies","All previous steps"}.Concat(prior.Select((w,i)=>$"{i+1}. {w.Title}")).ToArray();
        var after=Pick(deps,deps[old==null?2:0]);
        if(m.Studio?.Mode=="Parliament")after.IsEnabled=false;
        var panel=Stack(Label("Assignment"),title,Label("Deliverable").M(0,12,0,6),note,Label("Agent").M(0,12,0,6),agent,Label("Connection").M(0,12,0,6),choice,Label("Wait for").M(0,12,0,6),after);
        if(x.TempRole!="")panel.Children.Add(T("Saving assigns this temporary role to the selected team member.",12,Gold).M(0,10));
        if(x.WorkflowInputs.Count>0)panel.Children.Add(T("Changing dependencies removes this assignment's workflow conditions.",12,Gold).M(0,10));
        Dialog(old==null?"Add assignment":"Edit assignment",panel,()=>{
            if(m.Run!=null||m.Scheduled!=null||title.Text.Trim()==""||note.Text.Trim()=="")return false;
            x.Title=title.Text.Trim();x.Instruction=note.Text.Trim();x.AgentId=((Agent)agent.SelectedItem).Id;x.TempRole="";
            x.Auto=choice.SelectedIndex==1;x.Account=choice.SelectedIndex>=2?profiles[choice.SelectedIndex-2].Id:"";
            x.After=after.SelectedIndex switch{0=>x.After,1=>[],2=>prior.Select(w=>w.Id).ToList(),_=>[prior[after.SelectedIndex-3].Id]};
            if(after.SelectedIndex>0)x.WorkflowInputs.Clear();
            if(old==null){m.Work.Insert(at,x);m.Work.Last().After.Add(x.Id);}
            ResetAssignment(m,x);MissionRefresh(p,m);return true;
        });
    }
    void EditDirection(Project p,Mission m){
        var input=Input(m.Instruction,110);input.MaxLength=3500;
        Dialog("Direct remaining work",Stack(T("This changes the brief for steps that have not started.",13,Soft,false,10),input),()=>{
            m.Instruction=input.Text;MissionRefresh(p,m);return true;
        });
    }
    void AddDiscussion(Project p,Mission m){
        var input=Input("",105);input.MaxLength=3000;
        var to=Pick(p.Roster,current);
        var mic=B("Dictate",()=>Guard(()=>{StopPlayback();voice.Listen(s=>Dispatcher.InvokeAsync(()=>input.AppendText(" "+s)),s=>Dispatcher.InvokeAsync(()=>Alert(s)));}),"soft");
        input.Unloaded+=(_,_)=>StopListening();
        Dialog("Ask a follow-up",Stack(Label("Speaker"),to,Label("Question").M(0,12,0,6),input,mic.M(0,8)),()=>{
            if(input.Text.Trim()=="")return false;
            var last=m.Work.Last();
            var extra=new Assignment{AgentId=((Agent)to.SelectedItem).Id,Instruction=input.Text,Title=ShortText(input.Text,60),After=last.After.ToList()};
            m.Work.Insert(m.Work.Count-1,extra);last.After=[extra.Id];ResetAssignment(m,last);MissionRefresh(p,m);return true;
        });
    }
    void RememberOutput(Assignment x,string path){
        string name=Path.GetFileName(path);
        if(!x.Outputs.Contains(name))x.Outputs.Add(name);
        Save();
    }
    void RememberOutput(Job task,string path){
        var item=project.Missions.SelectMany(m=>m.Work).FirstOrDefault(x=>x.JobId==task.Id);
        if(item!=null)RememberOutput(item,path);
    }
    static string MissionReport(Mission m)=>m.Kind+"  /  "+m.Goal+"\n\n"+(m.Studio==null?"":m.Studio.Summary(m)+"\n\n")+EvidenceDesk.Summary(m)+"\n\n"+m.TestEvidence+"\n"+m.Notice+"\n\n"+
        string.Join("\n\n",m.Work.Select(x=>x.Title+"   ·   "+x.Stage+"\n"+x.Instruction+"\n\n"+x.Answer+x.Reason+
            (x.Outputs.Count==0?"":"\nSaved files   /   "+string.Join(", ",x.Outputs))));
}
