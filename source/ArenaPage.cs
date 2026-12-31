using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using static RelayDesk.View;
namespace RelayDesk;

internal partial class Desk{
    void ArenaRound(LabTrial? previous=null,string brief="",string rules=""){
        var p=project;
        var objective=Input(previous?.Objective??brief,102);objective.MaxLength=5500;
        var criteria=Input(previous?.Conditions??rules,65);criteria.MaxLength=850;
        var mode=Pick(new[]{"Sequential","Parallel"},previous?.Parallel==true?"Parallel":"Sequential");
        var body=Stack(Label("Shared prompt"),objective,Label("Checks · one required phrase per line, ! to forbid").M(0,12,0,5),criteria,
            T("Checks run locally after each response. Put any instructions for the models in the shared prompt.",12,Soft).M(0,7),
            Label("Contenders · select two to four").M(0,16,0,7));
        var members=new List<(Agent person,Profile host,CheckBox choose)>();
        foreach(var a in p.Roster){
            var host=state.Profiles.FirstOrDefault(x=>x.Id==a.ProfileId);
            if(host==null)continue;
            var selected=previous?.Branches.Any(b=>b.AgentId==a.Id)??members.Count<2;
            var option=new CheckBox{IsChecked=selected,Padding=new(5,0,0,0),Content=Stack(
                T(a.Name,14,Ink,true),T(host.Name+(host.Model==""?"":"   /   "+host.Model),12,Soft))};
            body.Children.Add(option.M(0,4,0,6));members.Add((a,host,option));
        }
        var hint=T("",12,Gold);
        void Update(){
            var list=members.Where(m=>m.choose.IsChecked==true).ToArray();
            hint.Text=list.Length!=list.Select(m=>m.host.Id).Distinct().Count()
                ?"Some agents share a connection. Assign different models in People to compare providers.":"";
        }
        foreach(var m in members)m.choose.Click+=(_,_)=>Update();
        Update();
        body.Children.Add(hint);body.Children.Add(Label("Delivery").M(0,10,0,6));body.Children.Add(mode);
        body.Children.Add(T("Save prepares a blind round. Run sends the prompt with the same role for each agent. Cloud transfers still need approval and can identify providers.",12,Soft).M(0,9));
        Dialog(previous==null?"New arena round":"Rematch",body,()=>{
            if(project!=p)return false;
            var list=members.Where(m=>m.choose.IsChecked==true).ToArray();
            if(list.Length is <2 or >4 || string.IsNullOrWhiteSpace(objective.Text)){
                Alert("Enter a prompt and select two to four agents.");return false;
            }
            if(criteria.Text.Split('\n').Any(s=>s.Trim()=="!")){Alert("Include a phrase after each !");return false;}
            var t=new LabTrial{Title=ShortText(objective.Text.Trim().ReplaceLineEndings(" "),54),Objective=objective.Text.Trim(),
                Conditions=criteria.Text.Trim(),Parallel=mode.SelectedIndex==1,Blind=true};
            Random.Shared.Shuffle(list);
            foreach(var m in list)t.Branches.Add(new(){AgentId=m.person.Id,AgentName=m.person.Name,HostId=m.host.Id,Host=m.host.Name});
            p.Trials.Insert(0,t);p.ActiveTrial=t.Id;Save();OpenHub("Arena");return true;
        });
    }
    void ArenaPage(StackPanel form){
        var p=project;
        var rounds=p.Trials.Where(t=>!t.Sandbox&&t.Branches.Count>=2).OrderByDescending(t=>t.Created).ToArray();
        var t=rounds.FirstOrDefault(x=>x.Id==p.ActiveTrial)??rounds.FirstOrDefault();
        void Redraw(){if(!closing&&InSettings&&project==p&&hubName=="Arena")OpenHub("Arena");}
        void SelectRound(LabTrial selected){p.ActiveTrial=selected.Id;Save();Redraw();}
        var menu=Row();
        if(t!=null){
            var pick=Pick(rounds,t);pick.Width=200;
            pick.SelectionChanged+=(_,_)=>{if(pick.SelectedItem is LabTrial s)SelectRound(s);};
            menu.Children.Add(pick.M(0,0,9));
        }
        menu.Children.Add(B("+  New round",()=>ArenaRound(),"main"));
        form.Children.Add(Dock(Stack(T("Agent Arena",25,Ink,true,3),
            T("Same prompt. Shuffled answers. Score each response before revealing the models.",13,Soft)),right:menu).M(0,3,0,17));
        if(t==null){
            form.Children.Add(Box(Stack(T("Choose a challenge",20,Ink,true,9),
                T("Start with an example or write your own prompt. Select two to four agents. Each receives the same instructions, without its usual role, task history or desktop tools.",14,Soft,false,14),
                Buttons(B("Write a prompt",()=>ArenaRound(),"main"),B("Manage agents",()=>OpenHub("People"),"soft"))),"16352F",20,14,"355A50"));
            var ideas=new UniformGrid{Columns=3};
            void Preset(string id,string title,string prompt,string terms,string tone){
                var content=Stack(T(id,12,tone,true,12),T(title,17,Ink,true,9),T(prompt,13,Soft,false,17),
                    B("Use challenge",()=>ArenaRound(null,prompt,terms),"soft"));
                ideas.Children.Add(Box(content,"102425",16,12,Line).M(0,13,9));
            }
            Preset("01    /    ENGINEERING","Find a defect","An inventory export saves the file before validation. Explain the risk and propose a fix with a test.","test\nvalidation",Mint);
            Preset("02    /    PLANNING","Build a launch plan","A three-person team has two weeks to ship a desktop beta. Give three milestones and a rollback plan.","rollback\nbeta",Blue);
            Preset("03    /    EDITING","Write for a player","Write 45 words or less for a game patch note announcing offline co-op and two new maps. Avoid hype.","offline\nmaps\n!revolutionary",Gold);
            form.Children.Add(ideas);return;
        }
        var busy=activeLab==t;
        var winners=ArenaStats.Winners(t);
        var checkedCount=t.Branches.Count(b=>ArenaStats.Verified(t,b));
        var ready=t.Branches.Any(b=>b.Status is "Ready" or "Error" or "Interrupted");
        var info=Stack(Dock(T("ROUND    /    "+t.Created.ToString("dd MMM  ·  HH:mm"),11,Mint,true),
                right:T((t.Parallel?"Parallel":"Sequential")+"    ·    "+(t.Blind?"Blind":"Revealed"),12,Blue,true)),
            T(ShortText(t.Objective,400),16,Ink,true).M(0,9,0,3));
        if(t.Conditions!="")info.Children.Add(T("Checks    "+ShortText(t.Conditions.ReplaceLineEndings("    ·    "),250),13,Soft).M(0,5));
        var actions=new WrapPanel();
        void Cmd(string label,Action act,string style="soft")=>actions.Children.Add(B(label,act,style).M(0,0,7,4));
        if(labStop==null&&ready)Cmd(t.Branches.All(b=>b.Status=="Ready")?"Run round":"Run remaining",async()=>{
            try{var run=LabRun(p,t);Redraw();await run;}
            catch(Exception ex){Alert(ex.Message);}
            finally{Redraw();}
        },"main");
        if(busy)Cmd("Stop",StopLab,"warn");
        if(!busy){
            if(t.Blind&&checkedCount>0)Cmd("Reveal models",()=>{
                if(!ArenaStats.Judged(t)&&!Ask("Reveal identities before all answers have a score?"))return;
                t.Blind=false;SelectRound(t);
            },ArenaStats.Judged(t)?"main":"soft");
            if(!t.Blind)Cmd("Hide names",()=>{t.Blind=true;SelectRound(t);});
            Cmd("Rematch",()=>ArenaRound(t));
            Cmd("Copy round",()=>Copy(ArenaStats.Report(t)));
        }
        Cmd("Open trial",()=>{p.ActiveTrial=t.Id;Save();OpenHub("Trials");},"");
        info.Children.Add(actions.M(0,12));
        form.Children.Add(Box(info,"16342F",16,12,"34554D"));
        if(labStop!=null){
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(650)};
            string Signature()=>string.Join("|",t.Branches.Select(b=>b.Status))+(labStop==null?"done":"busy");
            string before=Signature();
            timer.Tick+=(_,_)=>{if(!form.IsLoaded)timer.Stop();else if(Signature()!=before){timer.Stop();Redraw();}};
            form.Unloaded+=(_,_)=>timer.Stop();timer.Start();
        }
        var status=busy?"Running    ·    "+checkedCount+" / "+t.Branches.Count+" checked":winners.Length!=0?
            (winners.Length==1?"Winner    /    ":"Tie    /    ")+string.Join("   +   ",winners.Select(b=>ArenaStats.LabelFor(t,b))):
            ArenaStats.Judged(t)?"No answer passed all checks":t.Branches.Count(b=>b.Score>0)+" / "+t.Branches.Count+" rated";
        form.Children.Add(Dock(T("Head to head",18,Ink,true),right:T(status,13,Mint,true)).M(0,18,0,10));
        var cards=new UniformGrid{Columns=t.Branches.Count==4?2:t.Branches.Count};
        cards.SizeChanged+=(_,e)=>{cards.Columns=e.NewSize.Width<590?1:t.Branches.Count==3&&e.NewSize.Width>840?3:2;};
        foreach(var b in t.Branches){
            var won=winners.Contains(b);bool ok=t.Valid(b);var tone=won?Mint:ok?Blue:b.Status is "Failed" or "Error"?Gold:Soft;
            var card=Stack(Dock(T(ArenaStats.LabelFor(t,b),15,won?Mint:Ink,true),
                right:T(won?"★    "+b.Score+" / 5":b.Status,12,tone,true)));
            card.Children.Add(Clip(t.Blind?"Identity hidden":b.AgentName+"   /   "+b.Host,13,Soft).M(0,5));
            if(!t.Blind)card.Children.Add(T(ArenaStats.Elapsed(b.Seconds)+"    ·    "+ArenaStats.Price(b.Estimated)+" est.",12,Blue).M(0,4));
            if(b.Text!=""){
                var text=Input(b.Text,137);text.IsReadOnly=true;text.FontSize=14;text.Padding=new(10);
                card.Children.Add(text.M(0,11,0,8));
                if(!ok&&b.CheckLog!="")card.Children.Add(T(ShortText(string.Join("  ·  ",b.CheckLog.Split('\n').Where(x=>x.StartsWith("FAIL"))),140),12,Gold,false,8));
                var votes=new WrapPanel();
                for(int n=1;n<=5;n++){
                    int value=n;
                    var btn=B(value.ToString(),()=>{b.Score=b.Score==value?0:value;SelectRound(t);},b.Score==value?"main":"soft","Score "+value+" out of 5");
                    btn.Padding=new(10,6,10,6);btn.IsEnabled=!busy&&ArenaStats.Verified(t,b);votes.Children.Add(btn.M(0,0,4));
                }
                card.Children.Add(Dock(votes,right:Icon("\uE8C8","Copy answer",()=>Copy(b.Text))));
            }else card.Children.Add(T(b.Status switch{
                "Error"=>t.Blind?"Could not complete. Open trial for connection details.":ShortText(b.Error,250),
                "Working"=>"Waiting for response…","Interrupted"=>"Stopped. Run remaining to retry.",_=>"Ready for the shared prompt."
            },13,tone).M(0,17,0,8));
            cards.Children.Add(Box(card,won?"15362F":"102324",14,12,won?"5EB498":Line).M(0,0,8,8));
        }
        form.Children.Add(cards);
        var board=ArenaStats.Board(rounds);
        var bar=Dock(T("Project standings",18,Ink,true));
        if(board.Length>0)bar=Dock(T("Project standings",18,Ink,true),right:B("Copy standings",()=>Copy(ArenaStats.Rankings(board)),"soft"));
        form.Children.Add(bar.M(0,14,0,7));
        form.Children.Add(T("Only fully scored, revealed rounds count. Tied winners share first place. Ratings average passing answers. Time and estimated cost average all checked answers.",12,Soft,false,11));
        if(board.Length>0){
            var table=new Grid();foreach(double w in new[]{2.55,.82,.85,1.22,.95,1.17})table.ColumnDefinitions.Add(new(){Width=new(w,GridUnitType.Star)});
            void LineOf(string[] cells,string color,bool heading=false){
                int n=table.RowDefinitions.Count;table.RowDefinitions.Add(new(){Height=GridLength.Auto});
                for(int i=0;i<cells.Length;i++){
                    var cell=Clip(cells[i],heading?12:14,i==0||heading?color:Ink,heading||i==0).M(1,6,9,6);
                    cell.ToolTip=cells[i];Grid.SetRow(cell,n);Grid.SetColumn(cell,i);table.Children.Add(cell);
                }
            }
            LineOf(["Agent  /  connection","Wins","Passed","Rating","Time","Cost est."],Soft,true);
            foreach(var r in board)LineOf([r.Agent+"   /   "+r.Host,r.Wins.ToString(),r.Passes+" / "+r.Rounds,ArenaStats.Rating(r.Average),ArenaStats.Elapsed(r.Seconds),ArenaStats.Price(r.Cost)],r.Wins>0?Mint:Ink);
            form.Children.Add(Box(table,"102324",13,11,Line));
        }
        form.Children.Add(T("Round history",18,Ink,true).M(0,20,0,11));
        foreach(var item in rounds.Take(30)){
            var detail=Dock(Clip(item.Title,14,item==t?Mint:Ink,true),left:T(item.Created.ToString("dd MMM  HH:mm"),12,Soft).M(0,0,18),
                right:T(item.Branches.Count+" agents    ·    "+(item.Blind?"Blind":"Revealed"),12,Soft));
            var entry=B(detail,()=>SelectRound(item),item==t?"active":"soft");
            entry.HorizontalContentAlignment=HorizontalAlignment.Stretch;form.Children.Add(entry.M(0,0,0,4));
        }
    }
}
