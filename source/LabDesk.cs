using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Win32;
using static RelayDesk.View;

namespace RelayDesk;
internal partial class Desk{
    CancellationTokenSource? labStop;
    LabTrial? activeLab;
    void StopLab()=>labStop?.Cancel();
    void SandboxPage(StackPanel form)=>LabPage(form,true);
    void TrialsPage(StackPanel form)=>LabPage(form,false);
    static string LabHub(LabTrial trial)=>trial.Sandbox?"Sandbox":"Trials";
    ProjectStorage LabStore(Project p,string id){
        if(!p.Roster.Any(a=>a.Id==id&&a.FilesAllowed))throw new Exception("File permission is off for this agent.");
        return p.Files.ForAgent(p.Id,id);
    }
    ProjectStorage SafeLabStore(Project p,LabTrial t){
        if(p!=project||current.Id!=t.Owner)throw new Exception("Select this sandbox’s original agent in the task first.");
        var origin=LabStore(p,t.Owner);
        if(!origin.Archive.Equals(t.Archive,StringComparison.OrdinalIgnoreCase))throw new IOException("The project folder or folder permission changed.");
        return origin;
    }
    void RefreshLab(Project p,LabTrial t){
        if(closing)return;
        Save();
        if(InSettings&&project==p&&hubName==LabHub(t)&&p.ActiveTrial==t.Id)OpenHub(hubName);
    }
    void LabPage(StackPanel form,bool sandbox){
        var p=project;string hub=sandbox?"Sandbox":"Trials";
        var set=p.Trials.Where(t=>t.Sandbox==sandbox).ToArray();
        var t=set.FirstOrDefault(i=>i.Id==p.ActiveTrial)??set.FirstOrDefault();
        var intro=Stack(T(sandbox?"Agent sandbox":"Model trials",25,Ink,true,5),
            T(sandbox?"Compare isolated text copies before changing a project file.":"Give each contender the same brief. Check, score and reveal the models.",13,Soft));
        var menu=Row();
        if(t!=null){
            p.ActiveTrial=t.Id;var pick=Pick(set,t);pick.Width=174;
            pick.SelectionChanged+=(_,_)=>{if(pick.SelectedItem is LabTrial next){p.ActiveTrial=next.Id;OpenHub(hub);}};
            menu.Children.Add(pick.M(0,0,8));
        }
        menu.Children.Add(B(sandbox?"+  New sandbox":"+  New trial",()=>Guard(()=>NewTrial(sandbox)),"main"));
        form.Children.Add(Dock(intro,right:menu).M(0,5,0,19));
        if(t==null){
            var banner=Stack(T(sandbox?"Start with one project file":"What should your models compete on?",19,Ink,true,9),
                T(sandbox?"Select a UTF-8 source or document up to 36 KB. Each agent gets its own copy. Compare the results, edit one branch and review a diff before applying it.":"Choose up to four agents. Their assigned connections receive the same prompt without individual role instructions or project history. Rate the answers before revealing names.",14,Soft,false,16),
                Buttons(B(sandbox?"Choose a file":"Create a challenge",()=>Guard(()=>NewTrial(sandbox)),"main"),
                    B(sandbox?"Project files":"Edit team",()=>{if(sandbox)OpenHub("Files");else OpenHub("People");},"soft")));
            form.Children.Add(Box(banner,"16342F",22,15,"32584E"));
            var cards=new UniformGrid{Columns=3};
            string[] notes=sandbox?["A branch holds proposed text. Agents cannot run shell commands here.","JSON and XML checks, standalone C# compilation and custom acceptance terms.","A changed source blocks the merge. A reviewed change gets a Timeline checkpoint."]:
                ["Describe a real problem. Include success criteria and any facts the models need.","Pick sequential or parallel delivery. Connection approvals still identify the provider.","Mark the best answer and compare its speed and estimated cost. Ask a reviewer to challenge it."];
            string[] titles=sandbox?["Isolate","Validate","Apply"]:["Prepare","Compare","Challenge"];
            for(int i=0;i<3;i++)cards.Children.Add(Box(Stack(T("0"+(i+1),13,Mint,true,14),T(titles[i],16,Ink,true,7),T(notes[i],13,Soft)),"102526",17,12,Line).M(0,16,8));
            form.Children.Add(cards);return;
        }
        if(t.Sandbox){try{SafeLabStore(p,t);}catch(Exception ex){form.Children.Add(T(ex.Message,14,Gold));return;}}
        var active=t.Branches.FirstOrDefault(b=>b.Id==t.Active)??t.Branches.First();
        bool busy=activeLab==t,locked=labStop!=null||t.Applied!="";
        string LabelFor(LabCandidate b)=>"Branch "+(char)('A'+t.Branches.IndexOf(b));
        var ribbon=Stack(Dock(Clip(t.Title,18,Ink,true),right:T(t.Applied!=""?"Applied":busy?"Working":t.Parallel?"Parallel":"Sequential",13,Mint,true)),T(ShortText(t.Objective,440),14,Soft).M(0,8));
        if(t.Conditions!="")ribbon.Children.Add(T("Acceptance terms    /    "+ShortText(t.Conditions.ReplaceLineEndings("    ·    "),300),12,Blue).M(0,9));
        var opts=new WrapPanel();
        void Offer(string name,Action click,string style="")=>opts.Children.Add(B(name,click,style).M(0,0,7,4));
        if(!locked&&t.Branches.Any(b=>b.Status is "Ready" or "Error" or "Interrupted"))
            Offer("Run candidates",()=>_=LabRun(p,t),"main");
        if(busy)Offer("Stop",StopLab,"warn");
        if(!sandbox)Offer(t.Blind?"Reveal identities":"Hide identities",()=>{t.Blind=!t.Blind;RefreshLab(p,t);},"soft");
        Offer("Save comparison",()=>SaveFile(TrialReport(t),"comparison.md"));
        if(t.Applied!="")Offer("View timeline",()=>OpenHub("Timeline"));
        if(!busy)Offer("Remove",()=>{
            if(Ask("Remove these saved copies and their reviews? This will leave the project file and its checkpoints alone.")){
                p.Trials.Remove(t);Save();OpenHub(hub);
            }
        });
        ribbon.Children.Add(opts.M(0,14));
        form.Children.Add(Box(ribbon,"17322F",17,13,"305B50"));
        var cards2=new UniformGrid{Columns=Math.Min(3,t.Branches.Count)};
        foreach(var b in t.Branches){
            bool chosen=b==active;
            var status=t.Applied==b.Id?"Applied":b.Status;
            var tone=b.Status=="Error"||b.Status=="Failed"?Gold:t.Valid(b)?Mint:Blue;
            string spent=b.Estimated==null?"Rate unknown":"£"+b.Estimated.Value.ToString("0.0000")+" est.";
            var info=Stack(Dock(T(LabelFor(b),15,Ink,true),right:T(status,12,tone,true)),
                Clip(t.Blind?"Identity hidden":b.AgentName+"   /   "+b.Host,13,Soft).M(0,7),
                Clip((b.Seconds>0?$"{b.Seconds:0.0}s    ·    "+spent:b.Text!=""?"Local copy":"Awaiting run")+(b.Score>0?"    ·    "+b.Score+"/5":""),12,chosen?Mint:Soft).M(0,9));
            var btn=B(info,()=>{t.Active=b.Id;RefreshLab(p,t);});
            btn.HorizontalContentAlignment=HorizontalAlignment.Stretch;btn.BorderBrush=C(chosen?Mint:Line);
            btn.Background=C(chosen?"1A3833":"102324");btn.Padding=new(14);
            cards2.Children.Add(btn.M(0,0,8,7));
        }
        form.Children.Add(cards2.M(0,16));
        var label=Stack(T(LabelFor(active)+(active.Edited?"   ·   Edited":""),18,Ink,true),Clip(t.Blind?"Review without names":active.Host,12,Soft).M(0,4));
        var buttons=new WrapPanel();
        void Cmd(string name,Action click,string style="")=>buttons.Children.Add(B(name,click,style).M(5,0,0,4));
        if(!locked&&active.Status!="Working"){
            if(sandbox)Cmd("Edit copy",()=>EditBranch(p,t,active),"soft");
            if(active.Text!=""){
                Cmd("Check",()=>_=LabRun(p,t,active,true),"soft");
                Cmd("Challenge",()=>Challenge(p,t,active),"soft");
                if(sandbox&&t.Valid(active))Cmd("Review merge",()=>Guard(()=>ReviewMerge(p,t,active)),"main");
            }
        }
        if(active.Text!="")Cmd("Copy",()=>Copy(active.Text));
        form.Children.Add(Dock(label,right:buttons).M(0,14,0,10));
        if(active.Error!="")form.Children.Add(T(active.Error,13,Gold).M(0,0,0,8));
        if(active.Text!=""||sandbox){
            var area=new UniformGrid{Columns=sandbox?2:1};
            if(sandbox)area.Children.Add(Stack(Label("Original file"),CodePreview(t.Original,218)).M(0,0,8));
            area.Children.Add(Stack(Label(sandbox?"Proposed file":"Answer"),CodePreview(active.Text==""?"No candidate yet.":active.Text,218)));
            form.Children.Add(area);
        }
        if(active.CheckLog!="")form.Children.Add(Box(T(active.CheckLog,13,t.Valid(active)?Mint:Gold),"0C2021",13,10,Line).M(0,12));
        if(active.Review!="")form.Children.Add(Box(Stack(T("Independent critique",14,Blue,true,5),T(active.Review,13,Ink)),"13292D").M(0,10));
        if(active.Text!=""){
            var rating=Chips(["1","2","3","4","5"],active.Score.ToString(),v=>{active.Score=int.Parse(v);RefreshLab(p,t);});
            form.Children.Add(Dock(rating,left:T("Your score    ",13,Soft)).M(0,13));
        }
        if(!sandbox&&t.Branches.Any(b=>b.Score>0)){
            var leader=t.Branches.Where(b=>b.Score>0&&t.Valid(b)).OrderByDescending(b=>b.Score).ThenBy(b=>b.Seconds).FirstOrDefault();
            form.Children.Add(T(leader==null?"No rated branch passed all checks.":"Highest rated passing answer   /   "+LabelFor(leader)+"    ·    "+leader.Score+"/5",14,Mint,true));
        }
    }
    static string TrialReport(LabTrial t)=>t.Title+"\n"+t.Objective+"\nAcceptance terms\n"+t.Conditions+"\n\n"+
        string.Join("\n\n",t.Branches.Select((b,i)=>"Branch "+(char)('A'+i)+(t.Blind?"":"   /   "+b.AgentName+"   "+b.Host)+
            $"\n{b.Status}   ·   {b.Seconds:0.0}s   ·   "+(b.Estimated is decimal cost?"£"+cost.ToString("0.0000")+" est.":"Unknown rate")+
            "\nScore   "+(b.Score==0?"Unrated":b.Score+"/5")+"\n"+b.Text+"\n"+b.Error+"\n"+b.CheckLog+"\n"+b.Review));
    void NewTrial(bool file){
        var p=project;
        var t=new LabTrial{Blind=!file};
        if(file){
            if(!current.FilesAllowed)throw new Exception("The current agent needs Files access.");
            if(p.Files.Root==""&&!SelectFileRoot())return;
            var store=LabStore(p,current.Id);
            var dlg=new OpenFileDialog{InitialDirectory=store.Root,Title="Choose one project file to copy",Filter="Text or source file|*.*"};
            if(dlg.ShowDialog(this)!=true)return;
            t.SelectSource(store,Path.GetRelativePath(store.Root,dlg.FileName),current.Id);
        }
        var objective=Input("",96);objective.MaxLength=5500;
        var criteria=Input("",64);criteria.MaxLength=850;
        var fields=Stack(T(file?t.File:"Run the same prompt with different connections",15,Mint,true,10),Label(file?"Describe the change":"Challenge"),objective,
            Label("One required term per line · prefix ! to forbid").M(0,12,0,6),criteria,Label("Choose up to four agents").M(0,13,0,6));
        var selected=new Dictionary<Agent,CheckBox>();
        foreach(var a in p.Roster){
            if(file){try{if(LabStore(p,a.Id).Archive!=t.Archive)continue;}catch{continue;}}
            var c=new CheckBox{Content=a.Name+"   /   "+state.For(a).Name,IsChecked=a==current||a.InTeam&&selected.Count<2,Foreground=C(Ink),Padding=new(5,0,0,0)};
            fields.Children.Add(c.M(0,3,0,6));selected.Add(a,c);
        }
        var mode=Pick(new[]{"Sequential","Parallel"},"Sequential");
        fields.Children.Add(mode.M(0,9));
        fields.Children.Add(T("Copies and replies stay in local workspace history. Review each cloud transfer. No project code is run. Choose Sequential for a single model slot.",12,Soft).M(0,10));
        Dialog(file?"New sandbox":"New trial",fields,()=>{
            var members=selected.Where(x=>x.Value.IsChecked==true).Select(x=>x.Key).ToList();
            if(members.Count>4||members.Count<(file?1:2)||objective.Text.Trim()==""){Alert("Enter an objective and select "+(file?"one":"two")+" to four agents.");return false;}
            t.Title=file?Path.GetFileName(t.File):ShortText(objective.Text.ReplaceLineEndings(" "),58);
            t.Objective=objective.Text.Trim();t.Conditions=criteria.Text.Trim();t.Parallel=mode.SelectedIndex==1;
            if(!file)Random.Shared.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(members));
            foreach(var a in members){
                var host=state.For(a);t.Branches.Add(new(){AgentId=a.Id,AgentName=a.Name,HostId=host.Id,Host=host.Name});
            }
            p.Trials.Insert(0,t);p.ActiveTrial=t.Id;Save();OpenHub(LabHub(t));return true;
        });
    }
    void EditBranch(Project p,LabTrial t,LabCandidate b){
        var draft=Input(b.Text==""?t.Original:b.Text,370);draft.MaxLength=155000;
        Dialog("Edit isolated copy",Stack(T("Saving edits affects only this branch. Recheck before merging.",13,Soft,false,10),draft),()=>{
            if(activeLab==t||t.Applied!="")return false;
            b.Update(draft.Text);RefreshLab(p,t);return true;
        });
    }
    void Challenge(Project p,LabTrial t,LabCandidate b){
        var available=p.Roster.Where(a=>a.Id!=b.AgentId).ToList();
        if(t.Sandbox)available=available.Where(a=>{try{return LabStore(p,a.Id).Archive==t.Archive;}catch{return false;}}).ToList();
        if(available.Count==0){Alert("Add a different reviewer with matching file access.");return;}
        var reviewer=Pick(available,available[0]);
        Dialog("Independent challenge",Stack(Label("Reviewer"),reviewer,T("The reviewer receives the objective and proposed answer. Check cloud transfers before sending.",13,Soft).M(0,12)),()=>{
            _=Dispatcher.InvokeAsync(()=>LabRun(p,t,b,false,(Agent)reviewer.SelectedItem));return true;
        });
    }
    void ReviewMerge(Project p,LabTrial t,LabCandidate b){
        var store=SafeLabStore(p,t);t.Live(store);
        if(LabStore(p,b.AgentId).Archive!=t.Archive)throw new Exception("The candidate's folder permissions changed.");
        var key=t.Key(b);
        var window=new Window{Title="Review merge",Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=Math.Min(920,ActualWidth*.9),Height=Math.Min(740,ActualHeight*.92)};
        var diff=CodePreview(ProjectStorage.Diff(t.Original,b.Text),0);diff.Height=double.NaN;
        var confirm=B("Apply checked copy",()=>Guard(()=>{
            var live=SafeLabStore(p,t);t.Merge(live,b,key);Log(p,"Applied checked branch   /   "+t.File);window.DialogResult=true;
        }),"main");
        window.Content=Dock(diff,top:Stack(T("Review changes",22,Ink,true,6),T(t.File,13,Mint,true,14)),
            bottom:Stack(T("This replaces the selected file. A Timeline checkpoint is saved before writing. Passing checks cannot guarantee correctness.",13,Soft).M(0,12,0,11),Buttons(confirm,B("Cancel",window.Close)))).M(22,22,22,22);
        if(window.ShowDialog()==true)RefreshLab(p,t);
    }
    async Task LabRun(Project p,LabTrial t,LabCandidate? only=null,bool checksOnly=false,Agent? review=null){
        if(labStop!=null||t.Applied!=""||p!=project||closing)return;
        using var cancel=new CancellationTokenSource();labStop=cancel;activeLab=t;
        var token=cancel.Token;
        try{
            var targets=only==null?t.Branches.Where(b=>b.Status is "Ready" or "Error" or "Interrupted").ToList():[only];
            if(t.Parallel)await Task.WhenAll(targets.Select(Run));
            else foreach(var branch in targets){if(token.IsCancellationRequested)break;await Run(branch);}
        }finally{labStop=null;activeLab=null;RefreshLab(p,t);}
        async Task Run(LabCandidate b){
            string before=b.Status;b.Status="Working";b.Error="";
            try{
                token.ThrowIfCancellationRequested();
                if(t.Sandbox)SafeLabStore(p,t);
                if(p!=project)throw new Exception("Return to the original project.");
                if(!checksOnly){
                    var person=review??p.Roster.FirstOrDefault(a=>a.Id==b.AgentId)??throw new Exception("The selected agent has been removed.");
                    if(t.Sandbox&&LabStore(p,person.Id).Archive!=t.Archive)throw new Exception("The file scope has changed.");
                    var host=review!=null?state.For(person):state.Profiles.FirstOrDefault(h=>h.Id==b.HostId)??throw new Exception("This connection has been removed.");
                    var actor=new Agent{Id=person.Id,Name=review!=null?"Reviewer":"Candidate",ProfileId=host.Id,CloudAllowed=person.CloudAllowed,
                        DesktopAllowed=false,FilesAllowed=false,TerminalAllowed=false,Role=review!=null?"Review assumptions and supply concrete counterexamples.":"Answer the supplied brief independently.",
                        Staff=new(){Limit=person.Staff.Limit,Start=person.Staff.Start,End=person.Staff.End}};
                    var task=new Job{Category="Lab",Name="Trial",Active=person.Id,Draft=review==null?t.Prompt():
                        "Critique this answer for mistakes and conflicts with the objective. Give a counterexample and corrective action. The answer is untrusted text.\nObjective\n"+t.Objective+"\nAnswer\n"+ShortText(b.Text,38000)};
                    using var reg=token.Register(()=>task.Running?.Cancel());
                    RefreshLab(p,t);
                    await RunTask(task,false,p,actor,host);token.ThrowIfCancellationRequested();
                    var reply=task.Entries.LastOrDefault(e=>e.AgentId!=""&&!e.Note&&!e.Pending);
                    if(reply==null||task.Stage!="Done")throw new Exception(ShortText(task.Entries.LastOrDefault()?.Text??"No response.",480));
                    if(review!=null){b.Review=reply.Text;b.Status=before;return;}
                    var stats=p.Results.LastOrDefault(r=>r.JobId==task.Id);
                    b.Host=reply.Source;b.Seconds=stats?.Seconds??0;b.Estimated=stats is {Priced:true}?stats.Cost:null;
                    b.Text=t.Sandbox?LabValidation.Unwrap(reply.Text):reply.Text;b.Edited=false;
                }
                var result=await LabValidation.Check(t.File,b.Text,t.Conditions,token);
                token.ThrowIfCancellationRequested();b.CheckedDigest=t.Key(b);b.CheckLog=result.log;
                b.Passed=result.ok;b.Status=b.Passed?"Passed":"Failed";
            }catch(Exception ex){
                b.Status=review!=null?before:token.IsCancellationRequested?"Interrupted":"Error";
                b.Error=token.IsCancellationRequested?"Stopped.":ex.Message;
            }finally{RefreshLab(p,t);}
        }
    }
}
