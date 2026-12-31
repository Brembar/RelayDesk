using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using static RelayDesk.View;

namespace RelayDesk;
internal partial class Desk {
    ProjectStorage FileProject(){
        if(!current.FilesAllowed)throw new InvalidOperationException("Enable files for "+current.Name+" under Agents.");
        return project.Files.ForAgent(project.Id,current.Id);
    }
    bool SelectFileRoot(){
        if(project.Files.AgentFolders.ContainsKey(current.Id))throw new IOException("Only a full-project agent can change the project root. Review folder permissions first.");
        var folder=new OpenFolderDialog{Title="Choose the project folder for "+project.Name};
        if(folder.ShowDialog(this)!=true)return false;
        var store=new ProjectStorage(folder.FolderName,project.Id);
        if(!Ask("Use this folder for "+project.Name+"?\n\n"+store.Root+"\n\nFile previews stay local. Project saves create local text checkpoints. Changing the folder keeps the previous history separate."))return false;
        project.Files.Root=store.Root;Save();return true;
    }
    void RequireSameFiles(ProjectStorage selected){
        var active=FileProject();
        if(selected.Archive!=active.Archive||selected.Scoped!=active.Scoped)throw new InvalidOperationException("The project or folder permissions changed. Reopen the file.");
    }
    void ApplyOutput(Entry e)=>Guard(()=>{
        if(!current.FilesAllowed||!state.Agents.Any(a=>a.Id==e.AgentId&&a.FilesAllowed))throw new InvalidOperationException("Enable project files for the current agent and the reply’s author.");
        if(project.Files.Root==""&&!SelectFileRoot())return;
        var allowed=FileProject();
        var author=project.Files.ForAgent(project.Id,e.AgentId);
        if(allowed.Archive!=author.Archive)throw new IOException("Select the reply’s author before applying this output. The current agent uses a different folder.");
        var options=new List<string>{"Full reply"};var texts=new List<string>{e.Text};
        foreach(Match code in Regex.Matches(e.Text,@"(?ms)^ {0,3}\x60{3}([^\n]*)\n(.*?)^ {0,3}\x60{3}")){
            options.Add("Block "+texts.Count+"  ·  "+code.Groups[1].Value.Trim());
            texts.Add(code.Groups[2].Value);
        }
        FileEditor(allowed,"",null,options,texts,saved:path=>RememberOutput(job,path));
    });
    static TextBox CodePreview(string content,int height){
        var preview=Input(content,height);preview.FontFamily=new("Cascadia Mono, Consolas");preview.FontSize=13;preview.IsReadOnly=true;
        return preview;
    }
    void FileEditor(ProjectStorage selected,string relative,byte[]? existing,List<string> options,List<string> texts,ProjectVersion? restore=null,Action<string>? saved=null){
        var window=new Window{Title="Review project change",Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false,
            Width=Math.Min(860,ActualWidth*.9),Height=Math.Min(760,ActualHeight*.9),MinWidth=580,MinHeight=450};
        bool fixedTarget=relative!="";
        var name=Input(fixedTarget?relative:"reply.md");name.IsReadOnly=fixedTarget;
        var picker=Pick(options,options[0]);picker.Visibility=options.Count>1?Visibility.Visible:Visibility.Collapsed;
        var body=CodePreview(texts[0],200);body.IsReadOnly=restore!=null;body.Height=double.NaN;
        var changes=CodePreview("",220);changes.Visibility=Visibility.Collapsed;
        var status=T(fixedTarget?"Review this file before saving.":"Choose an existing subfolder or a file in the project root.",13,Soft);
        var review=B("Review changes",()=>{},"main");
        var commit=B(restore==null?"Save file":"Restore file",()=>{},"main");
        commit.Visibility=Visibility.Collapsed;
        byte[]? old=null,planned=null;
        void Reset(){
            old=null;planned=null;commit.Visibility=changes.Visibility=Visibility.Collapsed;review.Visibility=Visibility.Visible;
            status.Text="Review changes to enable saving.";
        }
        picker.SelectionChanged+=(_,_)=>{if(picker.SelectedIndex>=0)body.Text=texts[picker.SelectedIndex];};
        body.TextChanged+=(_,_)=>Reset();name.TextChanged+=(_,_)=>Reset();
        // Button factory marks routing handled. Register class-level handled events explicitly.
        review.AddHandler(Button.ClickEvent,new RoutedEventHandler((_,_)=>{
            try{
                RequireSameFiles(selected);
                old=fixedTarget?existing:selected.Read(name.Text,true);
                planned=restore==null?ProjectStorage.Encode(body.Text,old):selected.RestoreBytes(restore);
                changes.Text=ProjectStorage.Diff(old==null?"":ProjectStorage.Decode(old),ProjectStorage.Decode(planned));
                changes.Height=Math.Clamp(window.ActualHeight*.27,90,230);
                changes.Visibility=Visibility.Visible;review.Visibility=Visibility.Collapsed;commit.Visibility=Visibility.Visible;
                status.Text=old==null?"New project file. No existing file will be replaced.":"The original will be checkpointed before replacement.";
            }catch(Exception ex){status.Text=ex.Message;}
        }),true);
        commit.AddHandler(Button.ClickEvent,new RoutedEventHandler((_,_)=>{
            try{
                RequireSameFiles(selected);
                if(planned==null)return;
                string dest=selected.Resolve(name.Text,true);
                if(!Ask((old==null?"Create":"Replace")+" this project file?\n\n"+dest+"\n\n"+planned.Length.ToString("N0")+" bytes"))return;
                if(!selected.Commit(name.Text,old,planned,restore==null?"Reviewed save":"Restore")){status.Text="No changes to save.";return;}
                window.DialogResult=true;
            }catch(Exception ex){Reset();status.Text=ex.Message;}
        }),true);
        var header=Stack(T(restore==null?"Review project change":"Restore checkpoint",20,Ink,true,7),Clip(selected.Root,13,Soft),picker.M(0,10),name.M(0,10,0,10));
        var footer=Stack(changes.M(0,8),Dock(status,right:Row(B("Cancel",window.Close),review,commit).M(10)).M(0,10));
        window.Content=Dock(body,top:header,bottom:footer).M(18,16,18,16);
        if(window.ShowDialog()==true){saved?.Invoke(name.Text);Alert("Saved "+name.Text+". Open History to view its checkpoints.");}
    }
    FrameworkElement FilesPage(){
        var config=project.Files;
        var content=Stack(T("Project files",22,Ink,true,6),T(project.Name+"   /   "+current.Name,13,Soft,false,16));
        if(!current.FilesAllowed){content.Children.Add(T("File access is off for "+current.Name+". Enable files under Agents.",14,Gold));return content;}
        var panel=Stack();var status=T("",13,Gold);
        var heading=Stack();content.Children.Add(heading);
        content.Children.Add(status.M(0,0,0,8));content.Children.Add(panel);
        string folder="",section="Browse";string? selected=null;
        bool alive()=>ReferenceEquals(config,project.Files)&&current.FilesAllowed;
        void Safe(Action action){
            if(!alive())return;
            try{status.Text="";action();}catch(Exception ex){status.Text=ex.Message;}
        }
        void Draw(){
            if(!alive())return;
            heading.Children.Clear();panel.Children.Clear();
            var choose=B(config.Root.Length==0?"Choose folder":"Change",()=>Safe(()=>{if(SelectFileRoot()){folder="";selected=null;Draw();}}),"soft");
            if(config.Root==""){
                heading.Children.Add(T("Choose the local folder for this project. You can review changes to source files, save checkpoints and open the folder in your tools.",14,Soft,false,18));
                heading.Children.Add(choose);
                return;
            }
            bool scoped=config.AgentFolders.TryGetValue(current.Id,out var subtree);
            string pathLabel=scoped?"Allowed folder   /   "+subtree:config.Root;
            var permissions=B("Folder access",()=>Safe(()=>{
                var select=Pick(state.Agents,current);var relative=Input(config.AgentFolders.GetValueOrDefault(current.Id,""));
                select.SelectionChanged+=(_,_)=>{if(select.SelectedItem is Agent agent)relative.Text=config.AgentFolders.GetValueOrDefault(agent.Id,"");};
                var feedback=T("",13,Gold);
                Dialog("Folder access",Stack(Label("Agent"),select,Label("Allowed subfolder").M(0,14,0,6),relative,
                    T("Enter an existing path relative to the project root. Leave blank for the whole project. Restricted agents have separate history and cannot use terminal or MCP tools here.",13,Soft).M(0,10),
                    T("Shared conversations and external editors have separate permissions. Use separate projects to isolate sensitive information.",12,Soft).M(0,9),feedback.M(0,8)),()=>{
                    try{
                        if(!alive()||select.SelectedItem is not Agent agent)return false;
                        string value=relative.Text.Trim();
                        if(value!=""){
                            var baseStore=new ProjectStorage(config.Root,project.Id);
                            value=Path.GetRelativePath(baseStore.Root,baseStore.Resolve(value,directory:true));
                        }
                        if(!Ask("Allow "+agent.Name+" to use "+(value==""?"the full project folder":"only the folder "+value)+" in "+project.Name+"?"))return false;
                        if(value=="")config.AgentFolders.Remove(agent.Id);else config.AgentFolders[agent.Id]=value;
                        Save();return true;
                    }catch(Exception ex){feedback.Text=ex.Message;return false;}
                });
                folder="";selected=null;section="Browse";Draw();
            }),"soft");
            var controls=Row(permissions);if(!scoped)controls.Children.Add(choose.M(8));
            heading.Children.Add(Dock(Clip(pathLabel,13,scoped?Mint:Ink),right:controls.M(12)).M(0,0,0,16));
            var nav=new WrapPanel();
            foreach(var tab in new[]{"Browse","History","Apps","MCP"}){
                nav.Children.Add(B(tab,()=>Safe(()=>{section=tab;Draw();}),tab==section?"active":"").M(0,0,5,5));
            }
            heading.Children.Add(nav);
            var storage=FileProject();
            if(section=="History"){FileHistory(panel,storage);return;}
            if(section=="Apps"){FileApps(panel,storage,selected);return;}
            if(section=="MCP"){FileMcp(panel,storage);return;}
            var filter=Input("");var children=Stack();var preview=Stack();
            void Browse(){
                RequireSameFiles(storage);
                children.Children.Clear();
                int count=0;
                foreach(var item in storage.List(folder).Where(x=>Path.GetFileName(x.Relative).Contains(filter.Text,StringComparison.OrdinalIgnoreCase))
                    .Take(101).OrderByDescending(x=>x.Folder).ThenBy(x=>x.Relative,StringComparer.CurrentCultureIgnoreCase)){
                    if(++count>100){children.Children.Add(T("Filter by name to see more.",12,Soft));break;}
                    var label=Dock(Clip(Path.GetFileName(item.Relative)),Glyph(item.Folder?"\uE8B7":"\uE7C3",15,item.Folder?Mint:Soft).M(0,0,9));
                    var open=B(label,()=>Safe(()=>{
                        if(item.Folder){folder=item.Relative;selected=null;Draw();return;}
                        preview.Children.Clear();selected=item.Relative;
                        var details=new FileInfo(storage.Resolve(selected));
                        preview.Children.Add(T(details.Name,15,Ink,true,3));
                        preview.Children.Add(T($"{details.Length:N0} bytes    ·    {details.LastWriteTime:g}",12,Soft,false,7));
                        var buttons=new WrapPanel();preview.Children.Add(buttons);
                        buttons.Children.Add(B("Open in app",()=>Safe(()=>{section="Apps";Draw();}),"soft").M(0,0,6,6));
                        if(!ProjectStorage.IsText(selected)){preview.Children.Add(T("This asset is available to external editors. RelayDesk only edits text.",13,Soft));return;}
                        var original=storage.Read(selected)!;string text=ProjectStorage.Decode(original);
                        buttons.Children.Add(B("Edit",()=>Safe(()=>FileEditor(storage,item.Relative,original,["Text"],[text])),"soft").M(0,0,6,6));
                        buttons.Children.Add(B("Checkpoint",()=>Safe(()=>{
                            var bytes=storage.Read(item.Relative)!;
                            storage.SaveSnapshot(item.Relative,bytes,"Manual checkpoint");status.Text="Checkpoint saved.";
                        }),"soft").M(0,0,6,6));
                        buttons.Children.Add(B("Add to draft",()=>Safe(()=>{
                            if(job.Draft.Length+text.Length+item.Relative.Length>47500)throw new IOException("This file is too long for the draft. Copy a smaller selection.");
                            job.Draft=(job.Draft+"\n\n--- "+item.Relative+" ---\n"+text).Trim();Save();Conversation();status.Text="Added to the task draft. Review the contents before sending.";
                        }),"active").M(0,0,6,6));
                        preview.Children.Add(CodePreview(text,190));
                    }));
                    open.HorizontalContentAlignment=HorizontalAlignment.Stretch;children.Children.Add(open);
                }
                if(count==0)children.Children.Add(T("No visible matches.",13,Soft));
            }
            var path=Dock(Clip(folder==""?"Project root":folder,14,Ink,true),left:Icon("\uE74A","Parent folder",()=>Safe(()=>{folder=Path.GetDirectoryName(folder)??"";selected=null;Draw();})),right:Icon("\uE72C","Refresh",()=>Safe(Draw)));
            var files=Scroll(children);files.MaxHeight=240;
            panel.Children.Add(path);
            panel.Children.Add(Label("Filter this folder").M(0,9,0,5));panel.Children.Add(filter);
            panel.Children.Add(files.M(0,6,0,12));panel.Children.Add(preview);
            filter.TextChanged+=(_,_)=>Safe(Browse);
            Browse();
        }
        Safe(Draw);return content;
    }
    void FileHistory(StackPanel panel,ProjectStorage store){
        var status=T("",13,Gold);
        var history=Stack();var filter=Input("");var page=0;
        void Draw(){
            RequireSameFiles(store);
            history.Children.Clear();
            var entries=store.Versions().Where(x=>x.Path.Contains(filter.Text,StringComparison.OrdinalIgnoreCase)).Skip(page*25).Take(26).ToList();
            if(entries.Count==0)history.Children.Add(T("No checkpoints found.",14,Soft));
            foreach(var item in entries.Take(25)){
                var info=Stack(Clip(item.Path,14,Ink,true),Clip($"{item.Time.LocalDateTime:g}  ·  {item.Reason}",12,Soft).M(0,3));
                var compare=B("Review",()=>Guard(()=>{
                    RequireSameFiles(store);
                    var now=store.Read(item.Path,true);
                    var previous=ProjectStorage.Decode(store.RestoreBytes(item));
                    FileEditor(store,item.Path,now,["Checkpoint"],[previous],item);Draw();
                }),"soft");
                history.Children.Add(Dock(info,right:compare.M(12)).M(0,6,0,7));
            }
            var pages=Row();
            if(page>0)pages.Children.Add(B("Previous",()=>Guard(()=>{page--;Draw();})));
            if(entries.Count>25)pages.Children.Add(B("Next",()=>Guard(()=>{page++;Draw();})));
            history.Children.Add(pages);
        }
        CancellationTokenSource? active=null;
        var button=B("Snapshot text files",async ()=>{
            if(active!=null){active.Cancel();return;}
            try{
                RequireSameFiles(store);
                if(!Ask("Back up supported text files from\n"+store.Root+"\n\nto local app data? Checkpoints are readable on this Windows account. Keep sensitive files outside the project."))return;
                active=new();status.Text="Creating local checkpoints. Press the button again to cancel.";
                var token=active.Token;
                var result=await Task.Run(()=>store.Snapshot(token),token);
                status.Text=$"{result.Count:N0} files saved   ·   {result.Bytes/1_000_000.0:N2} MB   ·   {result.Skipped:N0} skipped"+(result.AtLimit?"   ·   Limit reached":"");
                page=0;Draw();
            }catch(OperationCanceledException){status.Text="Snapshot stopped. Completed checkpoints are retained.";}
            catch(Exception ex){status.Text=ex.Message;}
            finally{active?.Dispose();active=null;}
        },"soft");
        panel.Unloaded+=(_,_)=>active?.Cancel();
        panel.Children.Add(T("Saves through the project editor create a checkpoint before each replacement. Review a checkpoint to compare or restore that file.",13,Soft,false,9));
        panel.Children.Add(button);
        panel.Children.Add(T("Snapshots cover up to 1,000 UTF-8 files, 1 MB each, 32 MB total. Hidden files, links, generated folders and binary assets are excluded. External edits need a manual checkpoint.",12,Soft).M(0,8));
        panel.Children.Add(status.M(0,6));panel.Children.Add(Label("Filter by file name").M(0,12,0,6));
        panel.Children.Add(filter);panel.Children.Add(history.M(0,6));
        filter.TextChanged+=(_,_)=>Guard(()=>{page=0;Draw();});Draw();
    }
}
