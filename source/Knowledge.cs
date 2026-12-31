using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using static RelayDesk.View;
namespace RelayDesk;

public sealed class ProjectAtlas{
    public List<AtlasCard> Cards {get;set;}=[];
    public List<AtlasLink> Links {get;set;}=[];
    internal void Connect(string a,string b,string relation){
        if(a==b||string.IsNullOrWhiteSpace(relation)||relation.Length>45)throw new InvalidOperationException("Choose another item and a short relationship.");
        if(Links.Any(e=>e.Other(a)==b))throw new InvalidOperationException("These items already have a link. Remove it before replacing it.");
        Links.Add(new(a,b,relation.Trim()));
    }
    internal void Remove(string key){
        Cards.RemoveAll(c=>c.Key==key);
        Links.RemoveAll(e=>e.A==key||e.B==key);
    }
}
public sealed class AtlasCard{
    public string Key {get;set;}="pin-"+Guid.NewGuid().ToString("N");
    public string Title {get;set;}="";
    public string Body {get;set;}="";
    public string Kind {get;set;}="Note";
    public string Relative {get;set;}="";
    public string Scope {get;set;}="";
}
public sealed record AtlasLink(string A,string B,string Label){
    internal string? Other(string key)=>A==key?B:B==key?A:null;
}

internal sealed record AtlasNode(string Key,string Title,string Kind,string Body,Job? Task=null,Agent? Person=null,AtlasCard? Pin=null,Mission? Run=null){
    public override string ToString()=>Kind+"   /   "+Title;
    internal string Tone=>Kind switch {
        "Project" or "Agent"=>Mint,"Decision" or "Bug" or "Solution"=>Gold,
        "File" or "Folder" or "Screenshot"=>"D6AFF9","Memory" or "Instructions"=>"F4AA9E",_=>Blue
    };
    internal bool Match(string text)=>Title.Contains(text,StringComparison.OrdinalIgnoreCase)||Body.Contains(text,StringComparison.OrdinalIgnoreCase)||
        (Task?.Entries.Any(e=>!e.Pending&&e.Text.Contains(text,StringComparison.OrdinalIgnoreCase))??false);
}
internal sealed class AtlasIndex{
    internal readonly Dictionary<string,AtlasNode> Nodes=[];
    internal readonly Dictionary<string,List<(AtlasNode Node,string Label,AtlasLink? Manual)>> Edges=[];
    internal const string Root="project";
    internal AtlasIndex(Project p,string scope){
        void Add(AtlasNode node){
            if(Nodes.TryAdd(node.Key,node))Edges[node.Key]=[];
        }
        Add(new(Root,p.Name,"Project",$"{p.Tasks.Count} task{(p.Tasks.Count==1?"":"s")} and {p.Roster.Count} agent{(p.Roster.Count==1?"":"s")}. Choose a connected item to explore its sources, or pin a note to keep it here."));
        foreach(var c in p.Atlas.Cards){
            // Path references are visible only from the same project root and permission scope.
            if(c.Relative!=""&&(scope==""||scope!=c.Scope))continue;
            Add(new(c.Key,c.Title,c.Kind,c.Relative==""?c.Body:c.Relative,Pin:c));
        }
        foreach(var run in p.Missions){
            var outline=run.Goal+"\n\n"+string.Join("\n",run.Work.Select(w=>w.Stage+"   /   "+w.Title));
            Add(new("mission-"+run.Id,run.ToString(),run.Kind=="Night"?"Night shift":run.Kind,outline,Run:run));
        }
        foreach(var j in p.Tasks.OrderByDescending(t=>t.Updated)){
            var last=j.Entries.LastOrDefault(e=>!e.Pending&&!e.Note);
            string details=j.Stage+"    /    "+j.Entries.Count+" messages"+(j.Brief==""?"":"\n\n"+j.Brief);
            if(last!=null)details+="\n\n"+last.Author+"    "+last.Time+"\n"+last.Text[..Math.Min(3600,last.Text.Length)];
            Add(new("task-"+j.Id,j.Name,j.Category,details,Task:j));
        }
        foreach(var a in p.Roster)Add(new("agent-"+a.Id,a.Name,"Agent",a.Role,Person:a));
        Add(new("memory","Project notes","Memory",p.Knowledge));
        Add(new("rules","Standing instructions","Instructions",p.Rules));

        void Pair(string a,string b,string label,string back,AtlasLink? manual=null){
            if(a==b||!Nodes.ContainsKey(a)||!Nodes.ContainsKey(b)||Edges[a].Any(e=>e.Node.Key==b))return;
            Edges[a].Add((Nodes[b],label,manual));Edges[b].Add((Nodes[a],back,manual));
        }
        foreach(var link in p.Atlas.Links)Pair(link.A,link.B,link.Label,link.Label,link);
        foreach(var run in p.Missions)foreach(var step in run.Work){
            var id="mission-"+run.Id;
            if(step.JobId!="")Pair(id,"task-"+step.JobId,step.Title,run.Kind);
            if(step.AgentId!="")Pair(id,"agent-"+step.AgentId,run.Kind=="Meeting"?"Speaker":"Assigned",run.Kind);
        }
        foreach(var a in p.Roster)if(a.ManagerId!="")Pair("agent-"+a.Id,"agent-"+a.ManagerId,"Reports to","Manages");
        foreach(var j in p.Tasks){
            var id="task-"+j.Id;
            Pair(id,"agent-"+j.Active,"Assigned to","Owns");
            foreach(var e in j.Entries.Where(e=>!e.Pending&&e.AgentId!="").Select(e=>e.AgentId).Distinct())
                Pair(id,"agent-"+e,"Contributor","Contributed");
        }
        foreach(var n in Nodes.Values.Where(n=>n.Key!=Root))Pair(Root,n.Key,n.Kind,"Workspace");
    }
}

internal partial class Desk{
    static FrameworkElement AtlasDiagram(AtlasNode focus,List<(AtlasNode Node,string Label,AtlasLink? Manual)> links,Action<string> jump){
        var canvas=new Canvas{Width=842,Height=284,ClipToBounds=true};
        void Pin(AtlasNode n,string label,double x,double y,bool centre=false){
            var hue=n.Tone;
            var tag=Clip(label,12.5,hue,true);
            var title=Clip(n.Title,15,Ink,true);
            var body=Stack(tag,title.M(0,4));
            var btn=B(body,()=>jump(n.Key),"",n.ToString());
            btn.Width=216;btn.Height=66;btn.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            btn.Background=C(centre?"20483F":"162D2D");btn.BorderBrush=C(centre?Mint:"385653");
            btn.Padding=new(14,8,14,8);
            Canvas.SetLeft(btn,x-108);Canvas.SetTop(btn,y-33);canvas.Children.Add(btn);
        }
        var glow=new System.Windows.Shapes.Ellipse{Width=480,Height=284,
            Fill=new RadialGradientBrush(C("2638C795").Color,C("0038C795").Color)};
        Canvas.SetLeft(glow,181);canvas.Children.Add(glow);
        for(int i=0;i<links.Count;i++){
            var (other,label,manual)=links[i];
            int column=i%2;int row=i/2;
            int count=column==0?(links.Count+1)/2:links.Count/2;
            double x=column==0?128:714,y=142+(row-(count-1)/2d)*92;
            double s=column==0?313:529,edge=column==0?236:606;
            var curve=new BezierSegment(new((s+edge)/2,142),new((s+edge)/2,y),new(edge,y),true);
            var figure=new PathFigure(new(s,142),[curve],false);
            canvas.Children.Add(new System.Windows.Shapes.Path{Stroke=C(manual==null?"536F6F":Mint),StrokeThickness=manual==null?1.5:2.2,Data=new PathGeometry([figure])});
            Pin(other,label,x,y);
        }
        Pin(focus,focus.Kind+"    /    Selected",421,142,true);
        return Box(new Viewbox{Child=canvas,Stretch=Stretch.Uniform,MaxHeight=324},"0B1C1D",6,14,Line);
    }

    void KnowledgePage(StackPanel form){
        var p=project;var atlas=p.Atlas;
        ProjectStorage? store=null;
        if(current.FilesAllowed&&p.Files.Root!=""){try{store=FileProject();}catch(IOException){}catch(UnauthorizedAccessException){}}
        string scope=store==null?"":Path.GetFileName(store.Archive);
        var index=new AtlasIndex(p,scope);
        string selected=AtlasIndex.Root;int page=0;
        var search=Input("");search.MaxLength=180;search.ToolTip="Search item titles, notes and conversation text";
        var mode=Pick(new[]{"All items"}.Concat(index.Nodes.Values.Select(n=>n.Kind).Distinct().Order()),"All items");mode.Width=143;
        var pane=Stack();var matches=Stack();
        void Jump(string key){
            selected=index.Nodes.ContainsKey(key)?key:AtlasIndex.Root;page=0;
            search.Text="";mode.SelectedIndex=0;Draw();
        }
        void RefreshAtlas(string key){
            Save();index=new AtlasIndex(p,scope);
            mode.ItemsSource=new[]{"All items"}.Concat(index.Nodes.Values.Select(n=>n.Kind).Distinct().Order()).ToList();
            Jump(key);
        }
        void Append(AtlasCard card){
            atlas.Cards.Insert(0,card);
            if(selected!=AtlasIndex.Root)atlas.Connect(selected,card.Key,"Related");
            RefreshAtlas(card.Key);
        }
        void Edit(AtlasCard? original=null,Job? source=null){
            var candidate=original??new AtlasCard();
            var title=Input(source?.Name??candidate.Title);title.MaxLength=110;
            var text=Input(candidate.Body,174);text.MaxLength=8000;
            var kind=Pick(new[]{"Note","Decision","Solution","Bug","Research","Conversation"},source==null?candidate.Kind:"Conversation");
            var fields=Stack(T("Pins stay in this project. Use Add to draft or Remember to share a copy with agents.",13,Soft,false,11));
            if(source!=null){
                var choices=source.Entries.Where(e=>!e.Pending&&e.Text!="").Reverse().ToList();
                if(choices.Count==0){Alert("There are no messages to pin yet.");return;}
                var item=Pick(choices.Select((e,i)=>(choices.Count-i)+"   /   "+e.Author+"   /   "+e.Time),"");
                void SetText(){var e=choices[item.SelectedIndex];text.Text=e.Text[..Math.Min(e.Text.Length,8000)];}
                item.SelectionChanged+=(_,_)=>{if(item.SelectedIndex>=0)SetText();};SetText();
                fields.Children.Add(Label("Message excerpt   ·   First 8,000 characters"));fields.Children.Add(item.M(0,0,0,11));
            }
            fields.Children.Add(Stack(Label("Title"),title,Label("Type").M(0,12,0,6),kind,Label("Note").M(0,12,0,6),text));
            Dialog(original==null?"Pin to graph":"Edit pin",fields,()=>{
                if(title.Text.Trim()==""||text.Text.Trim()==""){Alert("Give your pin a title and some text.");return false;}
                candidate.Title=title.Text.Trim();candidate.Kind=(string)kind.SelectedItem;candidate.Body=text.Text.Trim();
                if(original==null)Append(candidate);else RefreshAtlas(candidate.Key);
                return true;
            });
        }
        void Reference(bool folder){
            if(store==null){OpenHub("Files");return;}
            RequireSameFiles(store);
            string absolute;
            if(folder){
                var d=new OpenFolderDialog{InitialDirectory=store.Root,Title="Pin a folder inside the permitted project"};
                if(d.ShowDialog(this)!=true)return;
                absolute=d.FolderName;
            }else{
                var d=new OpenFileDialog{InitialDirectory=store.Root,Title="Pin a project file or screenshot",CheckFileExists=true};
                if(d.ShowDialog(this)!=true)return;
                absolute=d.FileName;
            }
            var relative=Path.GetRelativePath(store.Root,absolute);
            RequireSameFiles(store);store.Resolve(relative,directory:folder);
            var old=atlas.Cards.FirstOrDefault(c=>c.Scope==scope&&c.Relative.Equals(relative,StringComparison.OrdinalIgnoreCase));
            if(old!=null){Jump(old.Key);return;}
            var kind=folder?"Folder":Path.GetExtension(relative).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".webp"?"Screenshot":"File";
            Append(new(){Title=Path.GetFileName(relative),Relative=relative,Scope=scope,Kind=kind});
        }
        void Link(){
            var available=index.Nodes.Values.Where(n=>n.Key!=selected&&n.Key!=AtlasIndex.Root&&!atlas.Links.Any(l=>l.Other(selected)==n.Key)).ToList();
            if(available.Count==0){Alert("Each available item is already linked.");return;}
            var target=Pick(available,available[0]);
            var label=Input("Related");label.MaxLength=45;
            Dialog("Link items",Stack(T(index.Nodes[selected].Title,16,Mint,true,16),Label("Link with"),target,
                Label("Relationship shown on both items").M(0,12,0,7),label),()=>{
                    try{atlas.Connect(selected,((AtlasNode)target.SelectedItem).Key,label.Text);RefreshAtlas(selected);return true;}
                    catch(Exception e){Alert(e.Message);return false;}
                });
        }
        void Search(){
            matches.Children.Clear();var term=search.Text.Trim();var filter=mode.SelectedItem as string??"All items";
            if(term==""&&filter=="All items")return;
            var hits=index.Nodes.Values.Where(n=>(filter=="All items"||filter==n.Kind)&&n.Match(term)).ToList();
            var list=Stack();var scroll=Scroll(list);scroll.MaxHeight=145;
            matches.Children.Add(T($"{hits.Count:N0} matches",12,Soft,false,4));matches.Children.Add(scroll);
            foreach(var hit in hits.Take(120)){
                var link=B(Clip(hit.ToString(),13,hit.Tone),()=>Jump(hit.Key),"",hit.Title);
                link.HorizontalContentAlignment=HorizontalAlignment.Left;list.Children.Add(link);
            }
            if(hits.Count>120)matches.Children.Add(T("Showing the first 120 matches. Narrow your search for more.",12,Soft));
        }
        void Draw(){
            if(!index.Nodes.TryGetValue(selected,out var n))return;
            pane.Children.Clear();
            var links=index.Edges[selected];var strip=new WrapPanel();
            void Act(string text,Action action,string style="soft")=>strip.Children.Add(B(text,()=>Guard(action),style).M(0,0,6,5));
            if(n.Key==AtlasIndex.Root)Act("Project memory",()=>OpenHub("Memory"));
            else{Act("All items",()=>Jump(AtlasIndex.Root));Act("Link item",Link,"active");}
            if(n.Task!=null){
                Act("Open task",()=>Select(n.Task),"main");
                if(n.Task.Entries.Any(e=>!e.Pending))Act("Pin message",()=>Edit(source:n.Task));
            }
            if(n.Person!=null)Act("Agent settings",()=>Settings("Agents",edit:n.Person));
            if(n.Run is Mission run)Act("Open "+n.Kind.ToLowerInvariant(),()=>{
                p.SelectedMission=run.Id;
                OpenHub(run.Kind switch{"Night"=>"Night shift","Meeting"=>"Meetings",_=>"Missions"});
            },"main");
            if(n.Key is "memory" or "rules")Act("Edit memory",()=>OpenHub("Memory"));
            if(n.Pin!=null){
                var card=n.Pin;
                if(card.Relative==""){
                    Act("Edit pin",()=>Edit(card));
                    Act("Remember",()=>Remember(new(){Text=card.Title+"\n"+card.Body,Author="Graph"}));
                }else if(store!=null){
                    Act("Check reference",()=>{
                        RequireSameFiles(store);store.Resolve(card.Relative,directory:card.Kind=="Folder");
                        Alert("Reference available in the selected folder.\n\n"+card.Relative);
                    });
                    if(card.Kind=="File"&&ProjectStorage.IsText(card.Relative)){
                        Act("Preview file",()=>{
                            RequireSameFiles(store);var bytes=store.Read(card.Relative)!;
                            FileEditor(store,card.Relative,bytes,["Text"],[ProjectStorage.Decode(bytes)]);
                        });
                    }
                    if(card.Kind=="Screenshot")Act("View screenshot",()=>{
                        RequireSameFiles(store);
                        string path=store.Resolve(card.Relative);
                        if(Path.GetExtension(path).ToLowerInvariant() is not (".png" or ".jpg" or ".jpeg" or ".webp"))throw new IOException("Choose a supported image file.");
                        using var file=File.OpenRead(path);
                        if(file.Length>12_000_000)throw new IOException("Choose an image under 12 MB.");
                        var frame=BitmapFrame.Create(file,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
                        if(frame.PixelWidth<=0||frame.PixelHeight<=0||(long)frame.PixelWidth*frame.PixelHeight>40_000_000)
                            throw new IOException("Choose a smaller image.");
                        var scale=Math.Min(1d,1600d/Math.Max(frame.PixelWidth,frame.PixelHeight));
                        BitmapSource source=scale<1?new TransformedBitmap(frame,new ScaleTransform(scale,scale)):frame;
                        var preview=new Image{Source=source,Stretch=Stretch.Uniform,Height=243};
                        var fields=Stack(T(card.Relative,13,Soft,false,10),preview,
                            T("Save attaches this preview to your draft for review. Cancel leaves the draft as it is.",13,Soft).M(0,12));
                        Dialog("Review screenshot",fields,()=>{
                            try{
                                RequireSameFiles(store);
                                if(job.Running!=null)throw new InvalidOperationException("Finish the active task before attaching an image.");
                                if(job.Image!=null&&!Ask("Replace the draft image?"))return false;
                                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(source));
                                using var data=new MemoryStream();encoder.Save(data);
                                job.Image=data.ToArray();job.ImageName=card.Title;job.Target=null;job.Proposal=null;job.Tab=2;
                                CloseSettings();return true;
                            }catch(Exception error){Alert(error.Message);return false;}
                        });
                    });
                }
                Act("Unpin",()=>{if(Ask("Remove this graph item and its links? Source files, messages and project notes will stay in place.")){
                    atlas.Remove(card.Key);RefreshAtlas(AtlasIndex.Root);
                }},"warn");
            }
            if(n.Body!=""&&n.Key!=AtlasIndex.Root&&n.Pin?.Scope is null or ""){
                Act("Add to draft",()=>{
                    if(job.Running!=null)throw new InvalidOperationException("Wait for the current task to finish.");
                    var next=(job.Draft+"\n\n"+n.Title+"\n"+n.Body).Trim();
                    if(next.Length>48000)throw new InvalidOperationException("Shorten this note or the current task draft first.");
                    job.Draft=next;CloseSettings();Save();
                });
            }
            var pager=Row();
            if(page>0)pager.Children.Add(B("Previous",()=>{page--;Draw();}));
            if(links.Count>6){
                pager.Children.Add(T($"{page+1} / {(links.Count+5)/6}",12,Soft).M(7,0,7));
                if((page+1)*6<links.Count)pager.Children.Add(B("Next",()=>{page++;Draw();}));
            }
            var meta=Clip($"{index.Nodes.Count:N0} items    /    {index.Edges.Values.Sum(x=>x.Count)/2:N0} links    /    Select an item to follow its connections",12,Soft);
            pane.Children.Add(Dock(meta,right:pager).M(0,3,0,8));
            pane.Children.Add(AtlasDiagram(n,links.Skip(page*6).Take(6).ToList(),Jump));
            var detail=Stack(Clip(n.Title,17,Ink,true),Scroll(T(n.Body==""?"No text yet.":n.Body,13,Soft)).M(0,7,0,12),strip);
            ((ScrollViewer)detail.Children[1]).MaxHeight=125;
            foreach(var e in links.Where(x=>x.Manual!=null)){
                detail.Children.Add(Dock(Clip(e.Label+"    /    "+e.Node.Title,13,Mint),
                    right:B("Unlink",()=>{if(Ask("Remove this link? Both items will stay in the graph.")){atlas.Links.Remove(e.Manual!);RefreshAtlas(selected);}})));
            }
            pane.Children.Add(Box(detail,"132929",15,11,Line).M(0,12));
        }
        var buttons=Row(B("Pin file",()=>Guard(()=>Reference(false)),"soft"),B("Pin folder",()=>Guard(()=>Reference(true)),"soft").M(7),
            B("+  Note",()=>Edit(),"main").M(7));
        form.Children.Add(Dock(T("Knowledge graph",22,Ink,true),right:buttons));
        form.Children.Add(Dock(search,left:Label("Search").M(0,0,12),right:mode.M(10)).M(0,14,0,9));
        form.Children.Add(matches);form.Children.Add(pane);
        form.Children.Add(T("Graph pins stay local. File and screenshot pins store relative paths only and follow the selected agent’s folder permissions.",12,Soft).M(0,10));
        search.TextChanged+=(_,_)=>Search();mode.SelectionChanged+=(_,_)=>Search();Draw();
    }
}
