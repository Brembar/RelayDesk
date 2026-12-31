using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;
using static RelayDesk.View;

namespace RelayDesk;

internal partial class Desk {
    ProjectBranch? runningBranch;
    string branchProgress="";
    void BranchFromMission(Mission mission)=>Guard(()=>{
        if(!project.Missions.Contains(mission))throw new IOException("Open the original mission project first.");
        string context=string.Join("\n\n",mission.Work.Where(w=>!w.WorkflowSkipped&&w.Stage=="Done"&&w.Answer!="").Reverse().Take(4)
            .Select(w=>w.Title+"\n"+ShortText(w.Answer,1000)));
        OpenHub("Branches");
        CreateBranch(ShortText(mission.Goal,1100)+(context==""?"":"\n\nMission notes for review\n"+context));
    });
    ProjectStorage OpenBranchStore(Project p,ProjectBranch b){
        if(project!=p||closing||!p.Branching.Copies.Contains(b))throw new IOException("Reopen this project branch.");
        var store=FileProject();b.AssertScope(store,current.Id);return store;
    }
    void BranchRefresh(Project p){
        if(closing)return;
        Save();
        if(p==project&&InSettings&&hubName=="Branches")OpenHub("Branches");
    }
    void CreateBranch(string brief=""){
        if(labStop!=null)throw new IOException("Finish the current lab or branch run first.");
        if(!current.FilesAllowed)throw new IOException("The current agent needs Files access.");
        if(project.Files.Root==""&&!SelectFileRoot())return;
        var p=project;var store=FileProject();var agent=current;
        var working=new ProjectBranch{Scope=store.Archive,Owner=agent.Id,Scoped=store.Scoped};
        var name=Input("Option "+(p.Branching.Copies.Count+1));name.MaxLength=48;
        var notes=Input(ShortText(brief,5500),104);notes.MaxLength=5500;
        var paths=Stack();
        void AddFiles(){
            var open=new OpenFileDialog{InitialDirectory=store.Root,Title="Select branch files",Multiselect=true,Filter="Project text files|*.*"};
            if(open.ShowDialog(this)!=true)return;
            RequireSameFiles(store);
            var extra=ProjectBranch.Capture(store,open.FileNames.Select(path=>Path.GetRelativePath(store.Root,path)));
            new ProjectBranch{Items=[..working.Items,..extra]}.ValidateSize();
            working.Items.AddRange(extra);Draw();
        }
        void Draw(){
            paths.Children.Clear();
            foreach(var f in working.Items.ToArray()){
                paths.Children.Add(Dock(Clip(f.Path,13,Mint),right:Icon("\uE711","Remove from selection",()=>{working.Items.Remove(f);Draw();})));
            }
        }
        var fields=Stack(Label("Branch name"),name,Label("Brief for proposed edits").M(0,12,0,5),notes,
            T("Choose 1–16 UTF-8 files. The limits are 64 KB each and 320 KB in total. Select more files to include another folder.",12,Soft).M(0,12,0,8),
            B("Select files",()=>Guard(AddFiles),"soft"),paths.M(0,6),
            T("Copies are saved as readable text in this local workspace. Leave out secrets. No request is sent when creating a branch.",12,Gold).M(0,12));
        Dialog("Create a branch",fields,()=>{
            try{
                RequireSameFiles(store);working.Name=name.Text.Trim();working.Objective=notes.Text.Trim();
                working.VerifySources(store,current.Id);p.Branching.Add(working);BranchRefresh(p);return true;
            }catch(Exception ex){Alert(ex.Message);return false;}
        });
    }
    void ForkBranch(Project p,ProjectBranch b,bool inverse){
        var name=Input(ShortText((inverse?"Restore ":"Fork of ")+b.Name,48));name.MaxLength=48;
        Dialog(inverse?"Prepare a reversal":"Fork working copy",Stack(Label("New branch name"),name,
            T(inverse?"Review the reverse changes in a new branch. The current files must still match the merged version.":
              "Start another independent option from these drafts. Both branches compare to the same original files.",13,Soft).M(0,12)),()=>{
            try{
                var store=OpenBranchStore(p,b);var fork=b.Fork(name.Text.Trim(),inverse);
                fork.VerifySources(store,current.Id);p.Branching.Add(fork);BranchRefresh(p);return true;
            }catch(Exception ex){Alert(ex.Message);return false;}
        });
    }
    void BranchPage(StackPanel form){
        var p=project;var data=p.Branching;
        var choices=data.Copies.Where(x=>x.Owner==current.Id).ToList();
        var b=choices.FirstOrDefault(x=>x.Id==data.Active)??choices.FirstOrDefault();
        var header=Stack(T("Project branches",25,Ink,true,5),T("Compare working copies before changing the project.",13,Soft));
        var actions=Row();
        if(b!=null){
            var picker=Pick(choices,b);picker.Width=172;
            picker.SelectionChanged+=(_,_)=>{if(picker.SelectedItem is ProjectBranch item){data.Active=item.Id;BranchRefresh(p);}};
            actions.Children.Add(picker.M(0,0,8));
        }
        actions.Children.Add(B("+  New branch",()=>Guard(()=>CreateBranch()),"main"));
        form.Children.Add(Dock(header,right:actions).M(0,5,0,19));
        void Remove(){
            if(b!=null&&runningBranch!=b&&Ask("Remove this branch and its drafts? Project files and Timeline checkpoints stay as they are.")){
                data.Copies.Remove(b);BranchRefresh(p);
            }
        }
        if(b==null){
            var banner=Stack(T("Make a change on your own terms",19,Ink,true,8),
                T("Start from up to sixteen project files. Try an idea, fork a second version and compare them. The originals stay untouched until you approve a merge.",14,Soft,false,16),
                Buttons(B("Select project files",()=>Guard(()=>CreateBranch()),"main"),B("Folder access",()=>OpenHub("Files"),"soft")));
            form.Children.Add(Box(banner,"16342F",22,14,"32584E"));
            var guide=new UniformGrid{Columns=3};
            void Tip(string title,string details,string tone){
                guide.Children.Add(Box(Stack(T(title,15,tone,true,10),T(details,13,Soft)),"102526",17,12,Line).M(0,12,7));
            }
            Tip("01    Copy","The selected agent owns the working copies. Switch to the original agent to open an existing branch.",Mint);
            Tip("02    Test","Edit locally or ask for a proposal. Set acceptance terms for each file and optionally allow one repair attempt.",Blue);
            Tip("03    Merge","Inspect the diff, recheck the originals and save checkpoints. A changed original blocks the merge.",Gold);
            form.Children.Add(guide);
            if(choices.Count<data.Copies.Count)form.Children.Add(T("Other project agents own additional branches.",13,Soft).M(0,14));
            return;
        }
        try{OpenBranchStore(p,b);b.ValidateSize();}
        catch(Exception ex){form.Children.Add(Stack(T(ex.Message,13,Gold,false,12),Buttons(B("Files",()=>OpenHub("Files")),B("Remove copy",Remove))));return;}
        var selected=b.Items.FirstOrDefault(x=>x.Path==b.Selected)??b.Items.First();
        bool busy=runningBranch==b,locked=labStop!=null||b.Locked,verified=b.Checked;
        int changed=b.Items.Count(x=>x.Changed),passed=b.Items.Count(x=>x.Passed);
        bool full=b.Locked&&b.Written.Count==changed;
        string status=busy?branchProgress:full?"Merged":b.Locked?"Partial merge":b.Ready?"Ready for review":
            verified&&passed<b.Items.Count?"Checks failed":verified?"No changes":"Awaiting checks";
        string tone=b.Ready||full?Mint:verified&&passed<b.Items.Count||b.Locked?Gold:Blue;
        var menu=new WrapPanel();
        void ActionButton(string text,Action action,string style="")=>menu.Children.Add(B(text,()=>Guard(action),style).M(0,0,7,4));
        if(!locked){
            ActionButton("Check all",()=>_=RunBranch(p,b),b.Ready?"soft":"main");
            if(b.Ready)ActionButton("Review merge",()=>ReviewBranch(p,b),"main");
            ActionButton("Fork",()=>ForkBranch(p,b,false),"soft");
        }
        if(busy)ActionButton("Stop",StopLab,"warn");
        if(full&&labStop==null)ActionButton("Prepare reversal",()=>ForkBranch(p,b,true),"soft");
        if(b.Locked)ActionButton("Timeline",()=>OpenHub("Timeline"),"soft");
        if(!busy)ActionButton("Remove",Remove);
        var banner2=Stack(Dock(Row(Glyph("\uE8D4",15,Mint),Clip(b.Name,18,Ink,true).M(9)),right:Box(T(status,12,tone,true),"102727",7,7)),
            T((b.Parent==""?"Project files":b.Parent)+"    →    "+b.Name+"      ·      "+current.Name,13,Soft).M(0,2),
            T(b.Objective==""?"No brief yet. Describe a change when you request an edit.":ShortText(b.Objective.ReplaceLineEndings(" "),190),14,Ink).M(0,10));
        var metrics=T($"{changed} of {b.Items.Count} changed"+(verified?$"     /     {passed} passed":"")+"     /     "+(b.Locked?$"{b.Written.Count} written":"Isolated copies"),13,Soft);
        banner2.Children.Add(Dock(menu,right:metrics.M(12,0,0,4)).M(0,15));
        form.Children.Add(Box(banner2,"16302E",17,14,"30564F"));
        if(b.Notice!="")form.Children.Add(T(b.Notice,13,b.Ready||full?Mint:Gold).M(0,10));
        var files=new WrapPanel();
        foreach(var f in b.Items){
            string mark=verified&&!f.Passed?"!":f.Changed?"●":"○";
            string color=verified&&!f.Passed?Gold:f.Changed?Mint:Dim;
            var text=Clip(Path.GetFileName(f.Path),13,f==selected?Ink:Soft,f==selected);text.MaxWidth=184;
            var item=B(Row(T(mark,11,color).M(0,0,8),text),()=>{b.Selected=f.Path;BranchRefresh(p);},f==selected?"active":"soft",f.Path);
            files.Children.Add(item.M(0,0,7,6));
        }
        form.Children.Add(files.M(0,16,0,8));
        var options=choices.Where(x=>x!=b&&x.Scope==b.Scope&&x.Scoped==b.Scoped&&x.Items.Any(f=>f.Path==selected.Path&&f.Baseline.AsSpan().SequenceEqual(selected.Baseline))).ToList();
        var peer=options.FirstOrDefault(x=>x.Id==b.Compare);
        var left=peer?.Items.First(f=>f.Path==selected.Path).Draft??selected.Before;
        string leftName=peer?.Name??"Original";
        var commands=new WrapPanel();
        if(options.Count!=0){
            var compare=Pick(new[]{"Original"}.Concat(options.Select(x=>"Branch   /   "+x.Name)),peer==null?"Original":"Branch   /   "+peer.Name);
            compare.Width=162;compare.SelectionChanged+=(_,_)=>{b.Compare=compare.SelectedIndex>0?options[compare.SelectedIndex-1].Id:"";BranchRefresh(p);};
            commands.Children.Add(compare.M(0,0,8,4));
        }
        if(!locked){
            commands.Children.Add(B("Edit & rules",()=>Guard(()=>BranchEdit(p,b,selected)),"soft").M(0,0,7,4));
            commands.Children.Add(B("Propose edit",()=>Guard(()=>BranchRequest(p,b,selected)),"soft").M(0,0,7,4));
        }
        commands.Children.Add(B("Diff",()=>{
            var window=new Window{Title="Compare versions",Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Width=Math.Min(840,ActualWidth*.9),Height=Math.Min(660,ActualHeight*.9),ShowInTaskbar=false};
            var content=CodePreview(ProjectStorage.Diff(left,selected.Draft),100);content.Height=double.NaN;
            window.Content=Dock(content,top:T(leftName+"   →   "+b.Name+"    /    "+selected.Path,17,Ink,true,14),
                bottom:Buttons(B("Close",window.Close,"soft")).M(0,14)).M(18,18,18,18);
            window.ShowDialog();
        }).M(0,0,0,4));
        form.Children.Add(Dock(Clip(selected.Path,16,Ink,true),right:commands).M(0,0,0,8));
        var pair=new UniformGrid{Columns=2};
        var diff=ProjectStorage.Diff(left,selected.Draft).Split('\n');
        void CompareSide(string title,string body,bool proposed){
            int count=diff.Count(row=>row.StartsWith(proposed?"+ ":"- ",StringComparison.Ordinal));
            var tint=proposed?Mint:"FFBBA8";
            var detail=Dock(Clip(title,13,proposed?Mint:Soft,true),right:T((proposed?"+":"−")+count+" lines",12,tint,true));
            FrameworkElement code;
            var lines=body.ReplaceLineEndings("\n").Split('\n');
            if(lines.Length<=140&&body.Length<15000){
                // The shared diff retains one context line before each changed block.
                var otherLines=(proposed?left:selected.Draft).ReplaceLineEndings("\n").Split('\n');
                int first=0;
                while(first<lines.Length&&first<otherLines.Length&&lines[first]==otherLines[first])first++;
                var markers=diff.Skip(1).Where(row=>row.StartsWith("  ")||row.StartsWith(proposed?"+ ":"- ")).ToArray();
                int start=Math.Max(0,first-1);
                var sheet=Stack();
                for(int i=0;i<lines.Length;i++){
                    bool marked=i>=start&&i-start<markers.Length&&markers[i-start].StartsWith(proposed?"+ ":"- ");
                    var line=T(lines[i],13,marked?tint:Ink);line.FontFamily=new("Cascadia Mono, Consolas");
                    var num=T((i+1).ToString("00")+(marked?(proposed?"  +":"  −"):""),11,marked?tint:Dim);
                    num.FontFamily=line.FontFamily;num.Width=43;
                    var row=Dock(line,left:num);row.MinHeight=21;
                    if(marked)row.Background=C(proposed?"17372E":"372B2B");
                    sheet.Children.Add(row);
                }
                var view=Scroll(sheet);view.Height=205;code=view;
            }else{
                var text=CodePreview(body,205);text.Background=C("0A191A");text.BorderThickness=new(0);text.Padding=new(4,8,4,4);
                code=text;
            }
            pair.Children.Add(Box(Stack(detail.M(4,1,4,8),code),"0A191A",11,10,proposed?"355D52":Line).M(0,0,proposed?0:8));
        }
        CompareSide(leftName,left,false);CompareSide(b.Name,selected.Draft,true);form.Children.Add(pair);
        var log=Stack(T(verified?(selected.Passed?"Checks passed":"Checks failed"):"Validation",14,verified?(selected.Passed?Mint:Gold):Ink,true,6));
        if(verified){
            var result=T(selected.Log,13,selected.Passed?Soft:Gold);var area=Scroll(result);area.MaxHeight=136;log.Children.Add(area);
        }else log.Children.Add(T("Run Check all to validate the branch before merging.",13,Soft));
        if(selected.Terms!=""&&!verified)log.Children.Add(T("Terms    "+selected.Terms.ReplaceLineEndings("   ·   "),12,Blue).M(0,7));
        if(selected.Model!="")log.Children.Add(T(selected.Model,12,Blue).M(0,7));
        form.Children.Add(Box(log,"102526",15,11,Line).M(0,12));
        form.Children.Add(T("Checks include JSON, XML, standalone C# and phrase rules. Other formats receive text checks. No project code is executed.",12,Soft).M(0,11));
    }
    void BranchEdit(Project p,ProjectBranch b,BranchDocument f){
        var draft=CodePreview(f.Draft,285);draft.IsReadOnly=false;draft.MaxLength=64000;
        var terms=Input(f.Terms,72);terms.MaxLength=650;
        var form=Stack(Label(f.Path),draft,Label("Required phrases, one per line. Use ! to forbid.").M(0,12,0,6),terms,
            T("Only this working copy will change. Recheck before merging.",12,Soft).M(0,10));
        Dialog("Edit copy",form,()=>{
            try{
                OpenBranchStore(p,b);if(labStop!=null)return false;
                b.Edit(f,draft.Text,terms.Text.Trim());BranchRefresh(p);return true;
            }catch(Exception ex){Alert(ex.Message);return false;}
        });
    }
    void BranchRequest(Project p,ProjectBranch b,BranchDocument f){
        OpenBranchStore(p,b);
        var brief=Input(b.Objective,156);brief.MaxLength=5500;
        var terms=Input(f.Terms,72);terms.MaxLength=650;
        var modes=new[]{"Single proposal","One proposal + one repair if checks fail"};
        var mode=Pick(modes,modes[0]);
        var form=Stack(T(current.Name+"    /    "+state.For(current).Name,14,Mint,true,8),Label("Branch brief"),brief,
            Label("Required phrases, one per line. Use ! to forbid.").M(0,12,0,6),terms,Label("Attempt limit").M(0,12,0,6),mode,
            T("Save to request an edit to "+f.Path+". The selected agent receives this file's draft, brief and rules. A repair includes the failed answer and diagnostics. Each cloud request needs confirmation and may cost money.",13,Soft).M(0,13),
            T("This replaces the draft in this branch only. Fork first to keep your current version.",12,Gold).M(0,10));
        Dialog("Request an edit",form,()=>{
            if(brief.Text.Trim()==""){Alert("Describe the change.");return false;}
            var count=mode.SelectedIndex+1;
            _=Dispatcher.InvokeAsync(()=>RunBranch(p,b,f,brief.Text.Trim(),terms.Text.Trim(),count));return true;
        });
    }
    async Task RunBranch(Project p,ProjectBranch b,BranchDocument? file=null,string brief="",string terms="",int limit=1){
        if(labStop!=null||closing||p!=project||b.Locked)return;
        using var cancel=new CancellationTokenSource();var token=cancel.Token;
        labStop=cancel;runningBranch=b;b.Notice="";
        try{
            OpenBranchStore(p,b);
            if(file!=null){
                var person=current;string hostId=person.ProfileId,stamp=b.Digest(),model="";
                int attempt=0;
                var proposal=await BranchDocument.Propose(file.Path,file.Draft,brief,terms,limit,async prompt=>{
                    token.ThrowIfCancellationRequested();OpenBranchStore(p,b);
                    if(person!=current||current.ProfileId!=hostId||stamp!=b.Digest())throw new IOException("Agent or draft changed. Reopen the editor.");
                    branchProgress=++attempt==1?"Generating proposal":"Repairing proposal";BranchRefresh(p);
                    var actor=new Agent{Id=person.Id,Name=person.Name,ProfileId=hostId,CloudAllowed=person.CloudAllowed,
                        DesktopAllowed=false,FilesAllowed=false,TerminalAllowed=false,Role="Edit only the supplied file. Return the complete file as plain text.",
                        Staff=new(){Limit=person.Staff.Limit,Start=person.Staff.Start,End=person.Staff.End}};
                    var task=new Job{Category="Lab",Name="Branch proposal",Active=person.Id,Draft=prompt};
                    using var reg=token.Register(()=>task.Running?.Cancel());
                    await RunTask(task,false,p,actor,state.For(person));token.ThrowIfCancellationRequested();
                    var reply=task.Entries.LastOrDefault(e=>e.AgentId!=""&&!e.Note&&!e.Pending);
                    if(reply==null||task.Stage!="Done")throw new IOException(ShortText(task.Entries.LastOrDefault()?.Text??"No response.",440));
                    model=reply.Source;return reply.Text;
                },token);
                token.ThrowIfCancellationRequested();OpenBranchStore(p,b);
                if(stamp!=b.Digest())throw new IOException("Draft changed. Request a new proposal.");
                b.Edit(file,proposal.text,terms,model+"    ·    "+proposal.calls+(proposal.calls==1?" request":" requests"));
                b.Objective=brief;
            }
            branchProgress="Checking files";BranchRefresh(p);
            await b.CheckAll(token);OpenBranchStore(p,b);
            var bad=b.Items.FirstOrDefault(x=>!x.Passed);
            if(bad!=null){b.Selected=bad.Path;b.Notice="Review the failed checks in "+bad.Path+" before merging.";}
        }catch(Exception ex){b.Notice=token.IsCancellationRequested?"Stopped. No project files were changed.":ex.Message;}
        finally{runningBranch=null;labStop=null;BranchRefresh(p);}
    }
    void ReviewBranch(Project p,ProjectBranch b){
        var store=OpenBranchStore(p,b);
        string text=b.Review(store,current.Id),digest=b.Digest();
        var window=new Window{Title="Review branch",Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Width=Math.Min(900,ActualWidth*.9),Height=Math.Min(740,ActualHeight*.92),ShowInTaskbar=false};
        var changes=CodePreview(text,0);changes.Height=double.NaN;changes.AcceptsReturn=true;
        changes.TextWrapping=TextWrapping.Wrap;changes.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        var status=T("Each file is checkpointed and replaced individually. A conflict stops the merge. Earlier writes remain recoverable in Timeline.",13,Soft);
        var apply=B("Merge reviewed files",()=>{
            try{
                if(labStop!=null||p.Tasks.Any(j=>j.Running!=null)||p.Missions.Any(m=>m.Run!=null))
                    throw new IOException("Finish work in progress before merging.");
                b.Apply(OpenBranchStore(p,b),current.Id,digest);b.Notice="Saved "+b.Written.Count+" files with Timeline checkpoints.";
                Log(p,"Merged branch    /    "+b.Name);window.DialogResult=true;
            }catch(Exception ex){
                b.Notice="Merge stopped. "+b.Written.Count+" confirmed writes. "+ex.Message+" Verify project files and Timeline.";
                Alert(b.Notice);window.DialogResult=false;
            }
        },"main");
        window.Content=Dock(changes,top:Stack(T("Review merge    /    "+b.Name,20,Ink,true,7),Clip(store.Root,13,Mint).M(0,0,0,14)),
            bottom:Stack(status.M(0,12,0,11),Buttons(B("Cancel",window.Close),apply))).M(20,20,20,20);
        window.ShowDialog();BranchRefresh(p);
    }
}
