using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using static RelayDesk.View;
namespace RelayDesk;

// File text and symbols are kept only in this process. Workspace serialisation
// and provider requests never include this cache.
internal sealed record LocalSource(string Path,string Text,DateTime Modified,bool Picture=false);
internal sealed class DnaSurvey(ProjectStorage store,string projectId,string agentId){
    internal readonly ProjectStorage Store=store;
    internal readonly List<LocalSource> Sources=[];
    internal readonly Dictionary<string,int> Formats=new(StringComparer.OrdinalIgnoreCase);
    internal readonly Dictionary<string,int> Folders=new(StringComparer.OrdinalIgnoreCase);
    internal readonly Dictionary<string,int> Palette=[];
    internal readonly Dictionary<string,int> Indents=[];
    internal readonly Dictionary<string,int> Naming=[];
    internal readonly Dictionary<string,string> Imports=new(StringComparer.OrdinalIgnoreCase);
    internal readonly Dictionary<string,string> Packages=new(StringComparer.OrdinalIgnoreCase);
    internal readonly Dictionary<string,string> Patterns=new(StringComparer.OrdinalIgnoreCase);
    internal int Seen,Skipped,Lines;
    internal long Bytes;
    internal bool Partial;
    internal DateTime Built;
    internal bool Valid(string project,string agent,ProjectStorage? folder)=>folder!=null&&project==projectId&&agent==agentId&&folder.Archive==Store.Archive&&folder.Scoped==Store.Scoped;
    static void Tally(Dictionary<string,int> group,string key)=>group[key]=group.GetValueOrDefault(key)+1;
    static readonly Regex Reference=new("""(?:^|\s)(?:from\s+|import\s+|using\s+|#include\s*[<"]|require\s*\(\s*["'])(?:["'])?([@\w][\w@./+-]{0,118})""",RegexOptions.CultureInvariant|RegexOptions.NonBacktracking);
    static readonly Regex Package=new("""<(?:PackageReference|ProjectReference)\s+Include\s*=\s*["']([^"']+)["']""",RegexOptions.IgnoreCase|RegexOptions.NonBacktracking);
    static readonly Regex Colour=new(@"#[a-fA-F0-9]{6}\b|#[a-fA-F0-9]{8}\b",RegexOptions.NonBacktracking);
    static readonly Regex Identifier=new(@"\b(?:class|struct|interface|def|function|const|let|var|enum|record)\s+([A-Za-z_][A-Za-z0-9_]*)",RegexOptions.NonBacktracking);
    static void Evidence(Dictionary<string,string> list,string value,string origin){
        if(list.Count<4000&&value.Length is >0 and <130&&!value.Any(char.IsControl))list.TryAdd(value,origin);
    }
    internal void Analyse(LocalSource file){
        Sources.Add(file);
        var name=Path.GetFileName(file.Path).ToLowerInvariant();
        string ext=Path.GetExtension(name);
        Tally(Formats,ext);
        var parts=file.Path.Split('\\','/');
        Tally(Folders,parts.Length==1?"Project root":parts[0]+"/");
        if(file.Picture)return;
        var text=file.Text;
        void Marks(string signature,string label){if(text.Contains(signature,StringComparison.Ordinal))Evidence(Patterns,label,file.Path);}
        if(ext is ".css" or ".scss" or ".html" or ".xaml" or ".tsx" or ".jsx" or ".vue" or ".svelte"){
            foreach(Match match in Colour.Matches(text))Tally(Palette,match.Value.ToUpperInvariant());
            Marks("--","CSS variables or custom properties");Marks("var(--","Design tokens");Marks("@media","Responsive rules");
            Marks("display: grid","CSS grid");Marks("display: flex","Flex layout");Marks("ResourceDictionary","XAML resource dictionaries");
            Marks("StaticResource","Shared XAML styles");Marks("prefers-color-scheme","System colour preference");Marks("aria-","ARIA labels and roles");
        }
        if(ext==".csproj"){
            foreach(Match match in Package.Matches(text))Evidence(Packages,match.Groups[1].Value,file.Path);
            Marks("<UseWPF>true","Windows Presentation Foundation");Marks("Microsoft.NET.Sdk.Web","ASP.NET Core");
        }
        if(ext is ".uproject" or ".uplugin")Evidence(Patterns,"Unreal Engine project",file.Path);
        if(name=="package.json"||ext is ".uproject" or ".uplugin"){
            try{
                using var doc=JsonDocument.Parse(text,new JsonDocumentOptions{AllowTrailingCommas=true,CommentHandling=JsonCommentHandling.Skip});
                var json=doc.RootElement;if(json.ValueKind==JsonValueKind.Object){
                    foreach(var key in new[]{"dependencies","devDependencies","peerDependencies"})
                        if(json.TryGetProperty(key,out var deps)&&deps.ValueKind==JsonValueKind.Object)
                            foreach(var dep in deps.EnumerateObject())Evidence(Packages,dep.Name,file.Path);
                    if(json.TryGetProperty("Plugins",out var plugins)&&plugins.ValueKind==JsonValueKind.Array)
                        foreach(var plugin in plugins.EnumerateArray())
                            if(plugin.ValueKind==JsonValueKind.Object&&plugin.TryGetProperty("Name",out var id)&&id.ValueKind==JsonValueKind.String&&
                                (!plugin.TryGetProperty("Enabled",out var on)||on.ValueKind==JsonValueKind.True))Evidence(Packages,id.GetString()!,file.Path);
                }
            }catch(JsonException){Skipped++;}
        }
        if(name=="requirements.txt")foreach(var line in text.Split('\n')){
            var pkg=Regex.Match(line,@"^\s*([A-Za-z0-9][\w.-]*)\s*(?:$|[<>=~!;\[])");if(pkg.Success)Evidence(Packages,pkg.Groups[1].Value,file.Path);
        }
        if(ext is ".cs" or ".js" or ".jsx" or ".ts" or ".tsx" or ".py" or ".cpp" or ".h" or ".java" or ".rs" or ".go" or ".swift" or ".kt" or ".css" or ".xaml"){
            foreach(Match hit in Reference.Matches(text)){
                string id=hit.Groups[1].Value;
                if(id is not ("var" or "static" or "namespace" or "type" or "new"))Evidence(Imports,id,file.Path);
            }
            foreach(Match m in Identifier.Matches(text)){
                string id=m.Groups[1].Value;
                if(id.Length<2)continue;
                Tally(Naming,id.Contains('_')?"snake_case":char.IsUpper(id[0])?"PascalCase":"camelCase");
            }
            var indent=text.Split('\n').Where(s=>s.Length>0&&!string.IsNullOrWhiteSpace(s)).ToList();Lines+=indent.Count;
            int spaces=indent.Where(s=>s[0]==' ').Select(s=>s.Length-s.TrimStart(' ').Length).Where(n=>n>=2).DefaultIfEmpty(0).Min();
            if(indent.Any(s=>s[0]=='\t'))Tally(Indents,"Tabs");
            else if(spaces>0)Tally(Indents,spaces+" spaces");
        }
    }
    internal DnaSurvey Scan(CancellationToken token){
        var folders=new Queue<string>();folders.Enqueue("");
        int textCount=0,pictures=0;
        while(folders.TryDequeue(out var parent)){
            token.ThrowIfCancellationRequested();
            try{
                foreach(var item in Store.List(parent)){
                    token.ThrowIfCancellationRequested();
                    if(++Seen>12000||textCount>=700||Bytes>=16_000_000){Partial=true;break;}
                    if(item.Folder){folders.Enqueue(item.Relative);continue;}
                    var ext=Path.GetExtension(item.Relative).ToLowerInvariant();
                    bool image=ext is ".png" or ".jpeg" or ".webp" or ".jpg" or ".bmp";
                    if(image&&pictures>=300||!image&&!ProjectStorage.IsText(item.Relative)){Skipped++;continue;}
                    try{
                        string path=Store.Resolve(item.Relative);
                        var info=new FileInfo(path);
                        if(image){pictures++;Analyse(new(item.Relative,"",info.LastWriteTime,true));continue;}
                        if(info.Length>ProjectStorage.MaxFile||Bytes+info.Length>16_000_000){Skipped++;continue;}
                        var raw=Store.Read(item.Relative)!;
                        if(Bytes+raw.Length>16_000_000){Skipped++;continue;}
                        Bytes+=raw.Length;textCount++;
                        Analyse(new(item.Relative,ProjectStorage.Decode(raw),info.LastWriteTime));
                    }catch(Exception e)when(e is IOException or UnauthorizedAccessException){Skipped++;}
                }
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException){Skipped++;}
            if(Partial)break;
        }
        Built=DateTime.Now;return this;
    }
    internal static string Totals(Dictionary<string,int> list,int limit=6)=>list.Count==0?"No clear signal":
        string.Join("   ·   ",list.OrderByDescending(k=>k.Value).Take(limit).Select(k=>k.Key+"  "+k.Value.ToString("N0")));
    internal string Summary(){
        static string List(Dictionary<string,string> items)=>items.Count==0?"None detected":string.Join(", ",items.Keys.Order().Take(28));
        return $"Local project survey   /   {Built:g}\n{Sources.Count} indexed items   ·   {Lines:N0} non-blank source lines"+(Partial?"   ·   Scan limit reached":"")+
            "\nTop folders   "+Totals(Folders)+"\nFile types   "+Totals(Formats)+"\nDeclared dependencies   "+List(Packages)+
            "\nImport hints   "+List(Imports)+"\nIndentation by file   "+Totals(Indents)+"\nIdentifier samples   "+Totals(Naming)+
            "\nDesign signals   "+List(Patterns)+"\nColour occurrences   "+Totals(Palette);
    }
}

internal sealed record FindSource(Project Owner,string Kind,string Title,string Body,string Author="",Job? Task=null,DateTime? Stamp=null,LocalSource? File=null,bool Screen=false,string? Key=null){
    internal string Status=>Task?.Stage??"";
}
internal sealed record LocalHit(FindSource Source,int Points,string Excerpt);
internal sealed class PlainQuery{
    internal readonly List<string> Terms=[],Exact=[];
    string type="",author="",project="",extension="",stage="";
    bool recent;
    static readonly HashSet<string> Skip=new(("find show give me my ours please is was are where did do does who what which when were how about on for the a an can you i we said say mentions mention mentioned containing related to of with in please look up at and or that search all tell last any discuss discussed").Split(' '));
    static readonly Dictionary<string,string> Types=new(){
        ["files"]="File",["file"]="File",["code"]="File",["messages"]="Message",["message"]="Message",["replies"]="Message",["reply"]="Message",
        ["conversations"]="Message",["conversation"]="Message",["screenshots"]="Screenshot",["screenshot"]="Screenshot",["images"]="Screenshot",
        ["tasks"]="Task",["bugs"]="Bug",["bug"]="Bug",["decisions"]="Decision",["decision"]="Decision",["agents"]="Agent",["meetings"]="Meeting",
        ["notes"]="Note",["memory"]="Memory",["missions"]="Mission",["solutions"]="Solution"
    };
    internal PlainQuery(string input){
        var normal=input.ToLowerInvariant().Replace('“','"').Replace('”','"');
        normal=Regex.Replace(normal,"""\b(from|by|author|project|type|ext|status)(?:\s*:\s*|\s+)("[^"]+"|[\w.-]+)""",m=>{
            string name=m.Groups[1].Value,value=m.Groups[2].Value.Trim('"');
            if(name=="from"&&value is "my" or "the" or "last" or "a")return " ";
            if(name=="type")type=Types.GetValueOrDefault(value,value);
            else if(name=="ext")extension=value.TrimStart('.');
            else if(name=="project")project=value;
            else if(name=="status")stage=value;
            else author=value;
            return " ";
        });
        normal=Regex.Replace(normal,"\"([^\"]+)\"",m=>{Exact.Add(m.Groups[1].Value);return " ";});
        foreach(Match m in Regex.Matches(normal,@"[\p{L}\p{N}_.+#-]+")){
            string word=m.Value.TrimEnd('.');
            if(Skip.Contains(word)||word=="")continue;
            if(word is "recent" or "latest" or "newest"){recent=true;continue;}
            if(word is "open" or "unresolved" or "unfinished"){stage="open";continue;}
            if(word is "done" or "resolved" or "completed"){stage="done";continue;}
            if(type==""&&Types.TryGetValue(word,out var tag)){type=tag;continue;}
            if(Terms.Count<20)Terms.Add(word);
        }
    }
    internal string Interpret()=>string.Join("    ·    ",new[]{type,stage,author==""?"":"by "+author,project==""?"":"project "+project,
        extension==""?"":"."+extension,string.Join("  ",Exact.Select(x=>"“"+x+"”").Concat(Terms)),recent?"Newest first":""}.Where(s=>s!=""));
    static bool Has(string body,string term)=>body.Contains(term,StringComparison.OrdinalIgnoreCase);
    internal List<LocalHit> Rank(IEnumerable<FindSource> documents,CancellationToken ct){
        var list=new List<LocalHit>();
        foreach(var s in documents){
            ct.ThrowIfCancellationRequested();
            if(project!=""&&!Has(s.Owner.Name,project)||author!=""&&!Has(s.Author,author)||extension!=""&&!s.Title.EndsWith("."+extension,StringComparison.OrdinalIgnoreCase))continue;
            if(stage!=""&&(s.Status==""||(stage=="open"?s.Status=="Done":!s.Status.Equals(stage,StringComparison.OrdinalIgnoreCase))))continue;
            if(type!=""&&!(type.ToLowerInvariant() switch{
                "task"=>s.Task!=null&&s.Kind!="Message","screenshot"=>s.Screen,"note"=>s.Kind is "Note" or "Memory",
                _=>s.Kind.Equals(type,StringComparison.OrdinalIgnoreCase)
            }))continue;
            if(Exact.Any(q=>!Has(s.Title,q)&&!Has(s.Body,q)))continue;
            int score=0,total=0,index=-1;
            foreach(string term in Terms.Concat(Exact)){
                var body=s.Body.IndexOf(term,StringComparison.OrdinalIgnoreCase);
                var title=Has(s.Title,term);
                if(body>=0&&index==-1)index=body;
                if(title||body>=0||Has(s.Author,term)||Has(s.Owner.Name,term)){
                    total++;score+=(title?16:0)+(body>=0?8:0)+(Has(s.Author,term)?5:0)+1;
                }
            }
            if(total<Exact.Count+(Terms.Count+1)/2)continue;
            int from=Math.Max(0,index-95),length=Math.Min(240,s.Body.Length-from);
            string snippet=(from==0?"":"…")+s.Body.Substring(from,length).ReplaceLineEndings(" ")+(from+length==s.Body.Length?"":"…");
            list.Add(new(s,score,snippet));
        }
        return (recent?list.OrderByDescending(x=>x.Source.Stamp).ThenByDescending(x=>x.Points):
            list.OrderByDescending(x=>x.Points).ThenByDescending(x=>x.Source.Stamp)).ToList();
    }
}

internal partial class Desk{
    DnaSurvey? discovery;
    ProjectStorage? SurveyAccess(){
        if(current.FilesAllowed&&project.Files.Root!="")try{return FileProject();}catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException){}
        return null;
    }
    DnaSurvey? SurveyNow(){
        if(discovery!=null&&!discovery.Valid(project.Id,current.Id,SurveyAccess()))discovery=null;
        return discovery;
    }
    void SearchDraft(string value){
        if(job.Running!=null)throw new InvalidOperationException("Wait for the current request to finish.");
        var text=(job.Draft+"\n\n"+value).Trim();
        if(text.Length>48000)throw new InvalidOperationException("Shorten the draft before adding this result.");
        job.Draft=text;Save();CloseSettings();
    }
    static IEnumerable<FindSource> Corpus(IEnumerable<Project> projects,Project active,string scope,DnaSurvey? survey){
        foreach(var p in projects){
            yield return new(p,"Project",p.Name,p.Tasks.Count+" task"+(p.Tasks.Count==1?"":"s")+"    /    "+p.Roster.Count+" agent"+(p.Roster.Count==1?"":"s"));
            if(p.Knowledge!="")yield return new(p,"Memory","Project notes",p.Knowledge);
            foreach(var style in p.Office.Preferences)yield return new(p,"Memory","Approved preference",style);
            foreach(var member in p.Roster.Where(a=>a.Staff.Memory!=""))yield return new(p,"Agent",member.Name+" · Reviewed memory",member.Staff.Memory,member.Name,Key:member.Id);
            foreach(var run in p.Missions.Where(m=>m.Studio!=null))
                yield return new(p,run.Kind,run.Studio!.Mode+" · "+run,run.Studio.Summary(run)+"\n"+string.Join("\n",run.Proof.Select(x=>x.Title+"\n"+x.Notes)),Key:run.Id);
            if(p.Rules!="")yield return new(p,"Memory","Standing instructions",p.Rules);
            foreach(var a in p.Roster)yield return new(p,"Agent",a.Name,a.Role,a.Name,Key:a.Id);
            foreach(var task in p.Tasks){
                var owner=p.Roster.FirstOrDefault(a=>a.Id==task.Active)?.Name??"";
                yield return new(p,task.Category,task.Name,task.Brief,owner,task,task.Updated);
                foreach(var entry in task.Entries.Where(x=>!x.Pending).Reverse())yield return new(p,"Message",task.Name+"   /   "+entry.Author,
                    entry.Text,entry.Author,task,task.Updated,Screen:entry.Image);
            }
            foreach(var c in p.Atlas.Cards){
                if(c.Relative!=""&&(p!=active||scope==""||scope!=c.Scope))continue;
                yield return new(p,c.Kind,c.Title,c.Relative==""?c.Body:c.Relative,Screen:c.Kind=="Screenshot",Key:c.Key);
            }
            foreach(var m in p.Missions)yield return new(p,m.Kind,m.ToString(),m.Goal+"\n"+string.Join("\n",m.Work.Select(x=>x.Title+"    "+x.Answer)),Key:m.Id);
        }
        if(survey!=null&&scope==Path.GetFileName(survey.Store.Archive))
            foreach(var f in survey.Sources)yield return new(active,f.Picture?"Screenshot":"File",f.Path,f.Text,Stamp:f.Modified,File:f,Screen:f.Picture);
    }
    void DnaPage(StackPanel form){
        var scan=SurveyNow();
        var storage=SurveyAccess();
        var info=T("",13,Soft);
        var header=Stack(T("Project DNA",24,Ink,true,5),T("Explore the structure, dependencies and design choices in your project.",13,Soft));
        var start=B(storage==null?"Set up files":scan==null?"Build local index":"Rebuild index",()=>{},"main");
        form.Children.Add(Dock(header,right:Row(B("Search",()=>OpenHub("Search"),"soft"),start.M(8))).M(0,0,0,16));
        var area=Stack();
        var details=Stack(Clip(storage?.Root??"Choose a local project folder in Files.",14,Ink,true),
            T("The index stays in memory and follows the selected agent’s folder permissions. Up to 700 UTF-8 files, 1 MB each and 16 MB total. Images are indexed by name only.",12,Soft).M(0,6));
        if(scan!=null)details.Children.Add(B("Forget index",()=>{discovery=null;OpenHub("Project DNA");}).M(0,8));
        form.Children.Add(Box(details,"122824",14,10,Line));form.Children.Add(info.M(0,9,0,8));form.Children.Add(area);
        CancellationTokenSource? working=null;
        start.AddHandler(Button.ClickEvent,new RoutedEventHandler(async (_,_)=>{
            if(working!=null){working.Cancel();return;}
            if(storage==null){OpenHub("Files");return;}
            using var source=new CancellationTokenSource();working=source;
            try{
                RequireSameFiles(storage);
                var id=project.Id;var member=current.Id;
                info.Text="Reading supported text in this folder…";start.Content="Cancel";
                var survey=new DnaSurvey(storage,id,member);
                await Task.Run(()=>survey.Scan(source.Token),source.Token);
                source.Token.ThrowIfCancellationRequested();
                if(!survey.Valid(project.Id,current.Id,SurveyAccess())||closing)return;
                discovery=survey;OpenHub("Project DNA");
            }catch(OperationCanceledException){info.Text="Indexing stopped.";}
            catch(Exception e){info.Text=e.Message;info.Foreground=C(Gold);}
            finally{working=null;start.Content=scan==null?"Build local index":"Rebuild index";}
        }),true);
        form.Unloaded+=(_,_)=>working?.Cancel();
        var counts=new UniformGrid{Columns=3};
        void Stat(string title,string value)=>counts.Children.Add(Box(Stack(T(title,12,Soft,true,7),Clip(value,21,Mint,true)),"102223",16,12,Line).M(0,0,9));
        if(scan==null){
            Stat("Project tasks",project.Tasks.Count.ToString());Stat("Graph pins",project.Atlas.Cards.Count(x=>x.Relative=="").ToString());Stat("Team members",project.Roster.Count.ToString());
            area.Children.Add(counts);
            area.Children.Add(T("Recorded design decisions",16,Ink,true).M(0,20,0,8));
            var decisions=project.Tasks.Where(x=>x.Category=="Decision").Select(x=>x.Name).Concat(project.Atlas.Cards.Where(x=>x.Kind=="Decision"&&x.Relative=="").Select(x=>x.Title)).Take(10).ToList();
            foreach(var label in decisions)area.Children.Add(T("•   "+label,14,Soft,false,6));
            if(decisions.Count==0)area.Children.Add(T("Add a Decision to the graph or board. Build a local index to inspect source files.",14,Soft));
            return;
        }
        info.Text=$"Indexed {scan.Built:g}    ·    {scan.Bytes/1_000_000d:N2} MB    ·    {scan.Skipped} skipped"+(scan.Partial?"    ·    Scan limit reached":"");
        Stat("Indexed items",scan.Sources.Count.ToString("N0"));Stat("Non-blank source lines",scan.Lines.ToString("N0"));Stat("Declared dependencies",scan.Packages.Count.ToString("N0"));
        area.Children.Add(counts);
        var summary=Stack();
        void Metric(string label,Dictionary<string,int> values){
            var caption=Clip(label,13,Soft,true);caption.Width=165;
            summary.Children.Add(Dock(T(DnaSurvey.Totals(values),13,Ink),left:caption).M(0,4,0,6));
        }
        Metric("Top folders",scan.Folders);Metric("File types",scan.Formats);Metric("Indentation by file",scan.Indents);Metric("Naming samples",scan.Naming);
        var palette=new WrapPanel();
        foreach(var colour in scan.Palette.OrderByDescending(x=>x.Value).Take(7)){
            var chip=Box(null,colour.Key[1..],0,5,Line);chip.Width=chip.Height=21;
            palette.Children.Add(Row(chip,Clip(colour.Key,12,Soft).M(6)).M(0,5,16,0));
        }
        summary.Children.Add(palette);
        area.Children.Add(Box(summary,"152B2B",14,12,Line).M(0,13,0,13));
        area.Children.Add(Dock(T("Evidence",16,Ink,true),right:Row(B("Export",()=>SaveFile(scan.Summary(),"project-dna.txt"),"soft"),
            B("Review in draft",()=>Guard(()=>{RequireSameFiles(scan.Store);SearchDraft(scan.Summary());}),"active").M(7))));
        area.Children.Add(T("Static patterns are estimates. Select a finding to check its source. Files may have changed since indexing.",12,Soft).M(0,6,0,10));
        var evidence=Stack();var sourceView=Stack();
        void Evidence(string title,Dictionary<string,string> values){
            if(values.Count==0)return;
            evidence.Children.Add(T(title+"    /    "+values.Count,13,Mint,true).M(0,6,0,5));
            foreach(var pair in values.OrderBy(x=>x.Key)){
                var button=B(Clip(pair.Key+"    ·    "+pair.Value,13,Ink),()=>Guard(()=>{
                    RequireSameFiles(scan.Store);var raw=scan.Store.Read(pair.Value)!;
                    var text=ProjectStorage.Decode(raw);int spot=Math.Max(0,text.IndexOf(pair.Key,StringComparison.OrdinalIgnoreCase)-250);
                    sourceView.Children.Clear();sourceView.Children.Add(T(pair.Value,13,Blue,true,7));
                    sourceView.Children.Add(CodePreview(text.Substring(spot,Math.Min(3500,text.Length-spot)),164));
                }),"",pair.Key);
                button.HorizontalContentAlignment=HorizontalAlignment.Stretch;evidence.Children.Add(button);
            }
        }
        Evidence("Design signals",scan.Patterns);Evidence("Declared packages",scan.Packages);Evidence("Import hints",scan.Imports);
        if(evidence.Children.Count==0)evidence.Children.Add(T("No supported imports or design markers detected.",13,Soft));
        var scroll=Scroll(evidence);scroll.MaxHeight=200;area.Children.Add(scroll);area.Children.Add(sourceView.M(0,10));
    }

    void SearchPage(StackPanel form){
        var local=SurveyNow();
        var query=Input("");query.MaxLength=240;query.ToolTip="Search by phrase, project, stage, file extension or author.";
        var scope=Pick(new[]{"This project","All projects"},"This project");scope.Width=147;
        var go=B("Search",()=>{},"main");
        var status=T("",13,Soft);var results=Stack();var preview=Stack();
        form.Children.Add(Dock(Stack(T("Universal search",24,Ink,true,4),
            T("Find tasks, conversations, notes, pins, missions and indexed project files.",13,Soft)),
            right:B(local==null?"Index files":"Project DNA",()=>OpenHub("Project DNA"),"soft")));
        form.Children.Add(Dock(query,right:Row(scope,go.M(8)).M(8)).M(0,18,0,10));
        var samples=new WrapPanel();
        form.Children.Add(samples);
        form.Children.Add(T("Use quotes for exact phrases or filters such as project:\"Game art\" and from:Lead. All projects includes saved records. Files and pinned paths stay scoped to the current agent and project.",12,Soft).M(0,5));
        form.Children.Add(status.M(0,12,0,11));
        var layoutGrid=new Grid();
        layoutGrid.ColumnDefinitions.Add(new(){Width=new(.47,GridUnitType.Star)});
        layoutGrid.ColumnDefinitions.Add(new(){Width=new(.53,GridUnitType.Star)});
        var detail=Box(preview,"102223",16,12,Line).M(12);detail.VerticalAlignment=VerticalAlignment.Top;Grid.SetColumn(detail,1);
        layoutGrid.Children.Add(results);layoutGrid.Children.Add(detail);form.Children.Add(layoutGrid);
        List<LocalHit> hits=[];int page=0;CancellationTokenSource? work=null;
        void Preview(LocalHit hit){
            preview.Children.Clear();
            var s=hit.Source;
            string text=s.Body;
            preview.Children.Add(T(s.Title,16,Ink,true,5));
            preview.Children.Add(T(s.Owner.Name+"   /   "+s.Kind+(s.Author!=""?"   /   "+s.Author:""),13,Mint,false,10));
            if(s.Stamp!=null)preview.Children.Add(T((s.File!=null?"File modified ":"Task updated ")+s.Stamp.Value.ToString("g"),12,Soft,false,8));
            if(text.Length>0){
                int match=hit.Excerpt==""?0:text.ReplaceLineEndings(" ").IndexOf(hit.Excerpt.Trim('…'),StringComparison.Ordinal);
                int start=Math.Max(0,match-600);
                text=text.Substring(start,Math.Min(text.Length-start,5500));
                preview.Children.Add(CodePreview(text,210));
            }
            if(s.Screen)preview.Children.Add(T("Image reference only. Search uses the name or message text.",12,Soft).M(0,8));
            var actions=new WrapPanel();preview.Children.Add(actions.M(0,12));
            void Button(string title,Action callback)=>actions.Children.Add(B(title,()=>Guard(callback),"soft").M(0,0,6,6));
            if(s.File!=null&&!s.File.Picture&&local!=null){
                Button("Open file",()=>{
                    RequireSameFiles(local.Store);var raw=local.Store.Read(s.File.Path)!;
                    FileEditor(local.Store,s.File.Path,raw,["Current file"],[ProjectStorage.Decode(raw)]);
                });
            }else Button(s.Task!=null?"Open task":s.Owner==project?"Open source":"Switch project",()=>{
                if(s.Owner!=project)SwitchProject(s.Owner);
                if(s.Task!=null){Select(s.Task);return;}
                if(s.Kind=="Agent"){Settings("Agents",edit:s.Owner.Roster.FirstOrDefault(a=>a.Id==s.Key)??current);return;}
                if(s.Kind is "Mission" or "Night" or "Meeting"){
                    s.Owner.SelectedMission=s.Key??"";OpenHub(s.Kind=="Night"?"Night shift":s.Kind=="Meeting"?"Meetings":"Missions");return;
                }
                OpenHub(s.Kind switch{"Project"=>"Board","Memory"=>"Memory",_=>"Graph"});
            });
            if(text!=""&&s.Owner==project&&s.Kind!="Folder"&&s.Kind!="Screenshot")
                Button("Add preview to draft",()=>{
                    if(s.File!=null&&local!=null){
                        RequireSameFiles(local.Store);
                        if(ProjectStorage.Decode(local.Store.Read(s.File.Path)!)!=s.File.Text)throw new IOException("The file changed. Rebuild the index before adding it.");
                    }
                    SearchDraft(s.Title+"\n"+text);
                });
            if(s.Owner!=project)preview.Children.Add(T("Open the source project to work with this item.",12,Soft).M(0,6));
        }
        void Draw(){
            results.Children.Clear();preview.Children.Clear();
            var entries=hits.Skip(page*5).Take(5).ToList();
            if(entries.Count==0){
                results.Children.Add(T("No results. Try fewer terms or choose All projects.",14,Soft));
                preview.Children.Add(T("Index a permitted project folder to search its code, documents and image names.",13,Soft));return;
            }
            foreach(var hit in entries){
                var item=hit.Source;
                var b=B(Stack(Clip(item.Kind+"   /   "+item.Owner.Name,12,Mint,true),Clip(item.Title,14,Ink,true).M(0,4),Clip(hit.Excerpt==""?item.Status:hit.Excerpt,12,Soft).M(0,3)),
                    ()=>Preview(hit),"soft",item.Title);
                b.HorizontalContentAlignment=HorizontalAlignment.Stretch;results.Children.Add(b.M(0,0,0,6));
            }
            if(hits.Count>5){
                var nav=Row();
                if(page>0)nav.Children.Add(B("Previous",()=>{page--;Draw();}));
                nav.Children.Add(T($"{page+1} / {(hits.Count+4)/5}",12,Soft).M(12,0,12));
                if((page+1)*5<hits.Count)nav.Children.Add(B("Next",()=>{page++;Draw();}));
                results.Children.Add(nav);
            }
            Preview(entries[0]);
        }
        async Task Search(){
            work?.Cancel();using var cts=new CancellationTokenSource();work=cts;
            try{
                var parsed=new PlainQuery(query.Text.Trim());
                var active=project;var root=SurveyAccess();var key=root==null?"":Path.GetFileName(root.Archive);
                var docs=Corpus(scope.SelectedIndex==1?state.Projects:[active],active,key,SurveyNow()).ToList();
                status.Text="Searching saved records…";status.Foreground=C(Soft);
                var found=await Task.Run(()=>parsed.Rank(docs,cts.Token),cts.Token);
                if(cts.IsCancellationRequested||project!=active||closing)return;
                hits=found;page=0;
                var hint=parsed.Interpret();
                status.Text=hits.Count.ToString("N0")+(hits.Count==1?" match":" matches")+(hint==""?"    ·    All records":"    ·    "+hint);
                Draw();
            }catch(OperationCanceledException){}
            catch(Exception ex){status.Text=ex.Message;status.Foreground=C(Gold);}
            finally{if(work==cts)work=null;}
        }
        foreach(var example in new[]{"Open bugs","Recent messages","Decisions","Screenshots","Files ext:cs","Messages from "+current.Name}){
            samples.Children.Add(B(example,()=>{query.Text=example;_=Search();},"soft").M(0,0,7,6));
        }
        form.Unloaded+=(_,_)=>work?.Cancel();
        query.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;_=Search();}};
        go.AddHandler(Button.ClickEvent,new RoutedEventHandler((_,_)=>_=Search()),true);
        scope.SelectionChanged+=(_,_)=>{results.Children.Clear();preview.Children.Clear();_=Search();};
        _=Search();
    }

    async Task CheckDiscovery(Action<bool,string> check){
        var a=State.Fresh().ActiveProject;var b=State.Fresh().ActiveProject;
        a.Name="Example";b.Name="Other workspace";
        a.Tasks[0].Entries.Add(new(){Author="Lead",Text="Fog over the dunes",Image=true});
        a.Tasks[0].Entries.Add(new(){Author="Builder",Text="Fog over the harbour"});
        a.Tasks.Add(new(){Name="Missing lighting",Category="Bug"});
        a.Tasks.Add(new(){Name="Fixed lighting",Category="Bug",Stage="Done"});
        b.Knowledge="Use the storm lighting";
        b.Atlas.Cards.Add(new(){Kind="Screenshot",Title="Hidden screenshot",Relative="never.png",Scope="foreign"});
        var docs=Corpus([a,b],a,"",null).ToList();
        List<LocalHit> Find(string query)=>new PlainQuery(query).Rank(docs,default);
        check(Find("Show me messages from Lead about fog").Single().Source.Author=="Lead","Search interprets message and author filters");
        check(Find("Find open bugs about lighting").Single().Source.Title=="Missing lighting","Search resolves outstanding bugs");
        check(Find("project:\"Other workspace\" \"storm lighting\"").Single().Source.Owner==b,"Project and exact phrase search");
        check(Find("screenshots").Single().Source.Owner==a&&!docs.Any(x=>x.Title=="Hidden screenshot"),"Foreign file pins excluded from workspace search");
        await Task.Run(()=>{
            var folder=Directory.CreateDirectory(Path.GetFullPath("survey-fixture-"+Guid.NewGuid().ToString("N"))).FullName;
            try{
                var root=Directory.CreateDirectory(Path.Combine(folder,"source")).FullName;
                var area=Directory.CreateDirectory(Path.Combine(root,"ui")).FullName;
                File.WriteAllText(Path.Combine(area,"package.json"),"""{"dependencies":{"vue":"3"}}""");
                File.WriteAllText(Path.Combine(area,"screen.ts"),"import { ref } from 'vue';\n  const fogLevel = 2;");
                File.WriteAllText(Path.Combine(area,"screen.css"),".header { display: grid; color:#112233; }");
                File.WriteAllText(Path.Combine(area,"auth.json"),"excluded");
                File.WriteAllText(Path.Combine(root,"other.cs"),"outside");
                var cfg=new ProjectToolsConfig{Root=root};var id=a.Roster[0].Id;cfg.AgentFolders[id]="ui";
                var store=cfg.ForAgent(a.Id,id,Path.Combine(folder,"cache"));
                var survey=new DnaSurvey(store,a.Id,id).Scan(default);
                check(survey.Sources.Count==3&&survey.Sources.All(x=>x.Text!="excluded"&&x.Text!="outside"),"Project DNA respects folder scope and excluded file names");
                check(survey.Packages.ContainsKey("vue")&&survey.Imports.ContainsKey("vue")&&survey.Indents.ContainsKey("2 spaces"),"Dependency and style evidence from local sources");
                check(survey.Palette.ContainsKey("#112233")&&survey.Patterns.ContainsKey("CSS grid"),"Project DNA detects design tokens and layout rules");
                check(!survey.Valid(a.Id,id+"changed",store)&&!survey.Valid(b.Id,id,store)&&!survey.Valid(a.Id,id,null),"File index invalidates outside the original agent, project and folder");
                var found=new PlainQuery("files ext:ts fogLevel").Rank(Corpus([a],a,Path.GetFileName(store.Archive),survey),default);
                check(found.Single().Source.Title=="screen.ts","Local source search ranks by extension and content");
            }finally{
                if(Path.GetDirectoryName(folder)==Path.GetFullPath(".").TrimEnd(Path.DirectorySeparatorChar)&&Path.GetFileName(folder).StartsWith("survey-fixture-",StringComparison.Ordinal))
                    Directory.Delete(folder,true);
            }
        });
    }
}
