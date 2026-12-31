using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Polygon=System.Windows.Shapes.Polygon;
using static RelayDesk.View;

namespace RelayDesk;
internal partial class Desk {
    readonly Dictionary<string,string> activeWorkflows=[];
    void WorkflowPage(StackPanel form){
        var p=project;
        var graph=p.Workflows.FirstOrDefault(x=>x.Id==activeWorkflows.GetValueOrDefault(p.Id))??
            p.Workflows.FirstOrDefault()??WorkflowGraph.Sample(p,true);
        var selected=graph.Nodes.FirstOrDefault(x=>x.Kind=="Condition")??graph.Nodes.First();
        string port="";
        const int W=158,H=86;
        var status=T(p.Workflows.Contains(graph)?"Changes save to this project.":"Example workflow. Edit or save it to keep a copy.",12,Soft);
        var canvas=new Canvas{Width=840,Height=320};
        var links=new Canvas{IsHitTestVisible=false};
        var inspector=Stack();
        var panel=new ScrollViewer{Content=canvas,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Height=338};
        canvas.Background=new DrawingBrush(new GeometryDrawing(C("294241"),null,new EllipseGeometry(new Point(1,1),1,1))){
            TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,20,20),Stretch=Stretch.None
        };
        var cards=new Dictionary<WorkflowNode,Border>();
        void Info(string text,string tone=Soft){status.Text=text;status.Foreground=C(tone);}
        void Persist(){
            if(project!=p)return;
            if(!p.Workflows.Contains(graph))p.Workflows.Add(graph);
            activeWorkflows[p.Id]=graph.Id;Later();Info("Changes save to this project.");
        }
        void Switch(WorkflowGraph next){
            activeWorkflows[p.Id]=next.Id;
            if(!p.Workflows.Contains(next))p.Workflows.Insert(0,next);
            Save();OpenHub("Workflows");
        }
        var options=p.Workflows.Contains(graph)?p.Workflows.ToList():new List<WorkflowGraph>{graph};
        var picker=Pick(options,graph);picker.Width=175;
        picker.SelectionChanged+=(_,_)=>{if(picker.SelectedItem is WorkflowGraph next&&next!=graph)Switch(next);};
        var create=B("+ New",()=>Switch(WorkflowGraph.Sample(p,false)),"soft");
        var delete=Icon("\uE74D","Delete this workflow",()=>{
            if(!p.Workflows.Contains(graph)||!Ask("Remove this workflow? Missions already created from it are kept."))return;
            p.Workflows.Remove(graph);Save();OpenHub("Workflows");
        },Gold);
        var head=Stack(T("Workflow builder",24,Ink,true),T("Drag a step to move it. Select one to edit its instructions and connections.",13,Soft));
        form.Children.Add(Dock(head,right:Row(picker,create.M(8),delete.M(4))).M(0,3,0,15));
        var name=Input(graph.Name);name.MaxLength=60;name.Width=192;
        name.TextChanged+=(_,_)=>{graph.Name=name.Text;Persist();};
        name.LostKeyboardFocus+=(_,_)=>picker.Items.Refresh();
        var brief=Input(graph.Brief,63);brief.MaxLength=7000;
        brief.TextChanged+=(_,_)=>{graph.Brief=brief.Text;Persist();};
        form.Children.Add(Dock(Stack(Label("Mission brief"),brief),Stack(Label("Workflow name"),name).M(0,0,12)));
        void LinkLines(){
            links.Children.Clear();
            foreach(var edge in graph.Wires){
                var a=graph.Nodes.Find(n=>n.Id==edge.From);var b=graph.Nodes.Find(n=>n.Id==edge.To);
                if(a==null||b==null)continue;
                var colour=edge.Port=="No"?Gold:edge.Port=="Yes"?Mint:"6A9E9F";
                var start=new Point(a.X+W,a.Y+(edge.Port=="Yes"?28:edge.Port=="No"?61:H/2));
                var end=new Point(b.X,b.Y+H/2);
                double dx=Math.Max(32,Math.Abs(end.X-start.X)*.47);
                var line=new PathGeometry();
                var curve=new PathFigure{StartPoint=start};
                curve.Segments.Add(new BezierSegment(new(start.X+dx,start.Y),new(end.X-dx,end.Y),end,true));
                line.Figures.Add(curve);
                links.Children.Add(new System.Windows.Shapes.Path{Data=line,Stroke=C(colour),StrokeThickness=2});
                links.Children.Add(new Polygon{Points=[end,new(end.X-9,end.Y-4),new(end.X-9,end.Y+4)],Fill=C(colour)});
                if(edge.Port!="Next"){
                    var chip=Box(T(edge.Port,10,colour,true),"102424",3,4);
                    Canvas.SetLeft(chip,start.X+4);Canvas.SetTop(chip,start.Y-18);links.Children.Add(chip);
                }
            }
        }
        void Extent(){
            canvas.Width=Math.Max(840,graph.Nodes.Max(n=>n.X)+W+30);
            canvas.Height=Math.Max(320,graph.Nodes.Max(n=>n.Y)+H+28);
        }
        void ClickNode(WorkflowNode n){
            if(port==""){selected=n;Draw();return;}
            string side=port;port="";
            if(n==selected||n.Kind=="Start"||graph.Reaches(n.Id,selected.Id)){
                Draw();Info("Choose another step. Loops and incoming links to Start are blocked.",Gold);return;
            }
            var edge=new WorkflowWire(selected.Id,n.Id,side);
            if(!graph.Wires.Contains(edge)){
                if(graph.Wires.Count>=90){Info("Use up to 90 links.",Gold);return;}
                if(side!="Next")graph.Wires.RemoveAll(w=>w.From==selected.Id&&w.Port==side);
                graph.Wires.Add(edge);Persist();
            }
            Draw();Info("Connected "+selected.Name+" to "+n.Name+".",Mint);
        }
        void DrawCards(){
            cards.Clear();canvas.Children.Clear();canvas.Children.Add(links);
            Extent();LinkLines();
            foreach(var n in graph.Nodes){
                var tone=n.Kind switch{"Start"=>Mint,"Task"=>Blue,"Review"=>"D3B5FA",_=>Gold};
                string description=n.Kind switch{"Start"=>"User objective","Condition"=>n.Rule,_=>p.Roster.Find(a=>a.Id==n.AgentId)?.Name??"Select an agent"};
                var type=Dock(Clip(n.Kind.ToUpperInvariant(),10,tone,true),right:Glyph("\uE700",12,Dim));
                var card=Box(Stack(type,Clip(n.Name,14,Ink,true).M(0,5),Clip(description,12,Soft).M(0,4)),n==selected?"1D3C39":"172E30",11,10,n==selected?Mint:"3A5556");
                card.Width=W;card.Height=H;card.Cursor=port==""?Cursors.SizeAll:Cursors.Cross;
                card.ToolTip=n.Kind=="Start"?graph.Brief:n.Detail;
                Canvas.SetLeft(card,n.X);Canvas.SetTop(card,n.Y);canvas.Children.Add(card);cards.Add(n,card);
                Point? down=null;Point origin=default;bool moved=false;
                card.MouseLeftButtonDown+=(_,e)=>{
                    e.Handled=true;down=e.GetPosition(canvas);origin=new(n.X,n.Y);moved=false;card.CaptureMouse();
                };
                card.MouseMove+=(_,e)=>{
                    if(down is not Point anchor||port!=""||e.LeftButton!=MouseButtonState.Pressed)return;
                    var offset=e.GetPosition(canvas)-anchor;
                    if(!moved&&offset.Length<4)return;
                    moved=true;n.X=Math.Clamp(Math.Round((origin.X+offset.X)/5)*5,4,4000);n.Y=Math.Clamp(Math.Round((origin.Y+offset.Y)/5)*5,4,2500);
                    Canvas.SetLeft(card,n.X);Canvas.SetTop(card,n.Y);Extent();LinkLines();
                };
                card.MouseLeftButtonUp+=(_,e)=>{
                    if(down==null)return;
                    down=null;card.ReleaseMouseCapture();e.Handled=true;
                    if(moved)Persist();ClickNode(n);
                };
                card.LostMouseCapture+=(_,_)=>{if(down!=null&&moved)Persist();down=null;};
            }
        }
        void Draw(){
            DrawCards();inspector.Children.Clear();
            var n=selected;
            var connect=new WrapPanel();
            foreach(string side in n.Kind=="Condition"?new[]{"Yes","No"}:new[]{"Next"}){
                var button=B(port==side?"Cancel link":side=="Next"?"Connect":"Connect "+side,()=>{
                    port=port==side?"":side;Draw();
                    Info(port==""?"Link cancelled.":"Select the destination for "+n.Name+" · "+side+(side=="Next"?".":". This replaces the existing branch."),Mint);
                },port==side?"active":"soft");
                connect.Children.Add(button.M(0,0,6));
            }
            if(n.Kind!="Start")connect.Children.Add(Icon("\uE74D","Delete step",()=>{
                if(!Ask("Delete "+n.Name+" and its links?"))return;
                graph.Nodes.Remove(n);graph.Wires.RemoveAll(w=>w.To==n.Id||w.From==n.Id);selected=graph.Nodes.First(x=>x.Kind=="Start");port="";Persist();Draw();
            },Gold));
            var title=Input(n.Name);title.MaxLength=48;
            title.TextChanged+=(_,_)=>{n.Name=title.Text;Persist();DrawCards();};
            var fields=Stack(Label(n.Kind+" name"),title);
            if(n.Kind=="Condition"){
                var rule=Pick(WorkflowNode.Rules,n.Rule);
                rule.SelectionChanged+=(_,_)=>{if(rule.SelectedItem is string v){n.Rule=v;Persist();Draw();}};
                inspector.Children.Add(Dock(fields,right:Stack(Label("Evaluate"),rule).M(12)));
            }else if(n.Kind!="Start"){
                var agent=Pick(p.Roster,p.Roster.FirstOrDefault(a=>a.Id==n.AgentId)??p.Roster[0]);
                agent.Width=175;
                if(p.Roster.All(a=>a.Id!=n.AgentId))agent.SelectedIndex=-1;
                agent.SelectionChanged+=(_,_)=>{if(agent.SelectedItem is Agent a){n.AgentId=a.Id;Persist();DrawCards();}};
                inspector.Children.Add(Dock(fields,right:Stack(Label("Agent"),agent).M(12)));
            }else inspector.Children.Add(fields);
            if(n.Kind!="Start"&&(n.Kind!="Condition"||n.Rule is "Brief contains" or "Reply contains")){
                var details=Input(n.Detail,n.Kind=="Condition"?0:76);
                details.MaxLength=n.Kind=="Condition"?180:3000;
                details.TextChanged+=(_,_)=>{n.Detail=details.Text;Persist();};
                inspector.Children.Add(Label(n.Kind=="Condition"?"Search text   ·   Case-insensitive":"Instructions").M(0,12,0,5));inspector.Children.Add(details);
            }
            if(n.Kind=="Condition")inspector.Children.Add(T(n.Rule=="Reply contains"?"A reply condition needs one incoming task or review. Its answer selects the branch during the run.":"The branch is chosen when the mission is created.",12,Soft).M(0,7));
            var outgoing=new WrapPanel();
            foreach(var w in graph.Wires.Where(e=>e.From==n.Id)){
                var dest=graph.Nodes.Find(item=>item.Id==w.To);
                outgoing.Children.Add(B(w.Port+" → "+ShortText(dest?.Name??"Missing",23)+"   ×",()=>{
                    graph.Wires.Remove(w);port="";Persist();Draw();
                },"soft","Remove this link").M(0,0,7,5));
            }
            inspector.Children.Add(Stack(Label("Outgoing links   ·   Click × to remove"),outgoing,connect).M(0,12));
        }
        void Add(string kind){
            if(graph.Nodes.Count>=30){Info("This workflow already has 30 steps.",Gold);return;}
            var n=new WorkflowNode{Kind=kind,Name=kind+" "+(graph.Nodes.Count+1),AgentId=current.Id};
            for(int index=0;index<120;index++){
                n.X=20+index%5*210;n.Y=20+index/5*127;
                if(!graph.Nodes.Any(old=>Math.Abs(n.X-old.X)<W+10&&Math.Abs(n.Y-old.Y)<H+10))break;
            }
            graph.Nodes.Add(n);selected=n;port="";Persist();Draw();
            panel.ScrollToHorizontalOffset(Math.Max(0,n.X-180));panel.ScrollToVerticalOffset(Math.Max(0,n.Y-84));
            Info("Added "+kind+". Connect it from another step.");
        }
        void Arrange(){
            var tiers=new Dictionary<string,int>();
            foreach(var n in graph.Nodes)tiers[n.Id]=0;
            for(int i=0;i<graph.Nodes.Count;i++)foreach(var w in graph.Wires)
                if(tiers.ContainsKey(w.From)&&tiers.ContainsKey(w.To))tiers[w.To]=Math.Min(18,Math.Max(tiers[w.To],tiers[w.From]+1));
            foreach(var group in graph.Nodes.GroupBy(n=>tiers[n.Id])){
                var nodes=group.ToArray();
                for(int i=0;i<nodes.Length;i++){nodes[i].X=20+group.Key*213;nodes[i].Y=nodes.Length==1?115:15+i%21*117;}
            }
            Persist();Draw();
        }
        void Review(){
            try{
                var (mission,decisions)=graph.Plan(p,state.Hardware.Private);
                var lines=new List<string>{mission.Goal,mission.Concurrent?"Independent steps can run together.":"Steps run in sequence."};
                lines.AddRange(decisions);
                foreach(var work in mission.Work){
                    var a=p.Roster.First(x=>x.Id==work.AgentId);
                    var assigned=state.For(a);
                    string requires=work.After.Count==0?"Start":string.Join(", ",work.WorkflowInputs.Select(i=>{
                        var title=mission.Work.FirstOrDefault(x=>x.Id==i.Parent)?.Title??"Start";
                        return title+(i.Contains==""?"":i.Match?" [Yes]":" [No]");
                    }));
                    lines.Add($"\n{work.Title}   ·   {a.Name}   /   {assigned.Name}\nAfter {requires}\n{work.Instruction}");
                }
                var plan=CodePreview(string.Join("\n",lines),340);
                var notice=T("Saving creates a new mission. Review permissions and choose Run in Mission Control when ready. Cloud calls still require confirmation.",13,Soft,false,12);
                Dialog("Review workflow",Stack(notice,plan),()=>{
                    if(project!=p||closing)return false;
                    Persist();p.Missions.Insert(0,mission);p.SelectedMission=mission.Id;Save();OpenHub("Missions");return true;
                });
                Info("Validated "+mission.Work.Count+" possible assignments.",Mint);
            }catch(Exception ex){Info(ex.Message,Gold);}
        }
        var runMode=Pick(new[]{"Sequential","Parallel when ready"},graph.Parallel?"Parallel when ready":"Sequential");
        runMode.SelectionChanged+=(_,_)=>{graph.Parallel=runMode.SelectedIndex==1;Persist();};
        var tools=Buttons(B("+ Task",()=>Add("Task"),"soft"),B("+ Condition",()=>Add("Condition"),"soft"),B("+ Review",()=>Add("Review"),"soft"),
            B("Arrange",Arrange),runMode,B("Save",()=>{Persist();Save();Info("Saved in "+p.Name+".",Mint);}),B("Review mission",Review,"main"));
        form.Children.Add(tools.M(0,13,0,3));form.Children.Add(status.M(1,0,0,9));
        form.Children.Add(Box(panel,"0D1E20",1,12,Line));
        form.Children.Add(Box(inspector,"122829",15,12,Line).M(0,12));
        Draw();
    }
}
