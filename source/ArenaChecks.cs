using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace RelayDesk;
internal partial class Desk {
    async Task CheckArena(Action<bool,string> check,Func<string,int,int,Task> render){
        var p=project;var original=p.Trials;string selection=p.ActiveTrial;
        try{
            var round=new LabTrial{Title="Offline co-op patch notes",Objective="Write a short game update announcing offline co-op and two new maps. Avoid hype.",Conditions="offline\nmaps\n!revolutionary",Parallel=true};
            var lead=new LabCandidate{AgentId="lead",AgentName="Editor",HostId="alpha",Host="Demo A",Seconds=1.8,Estimated=.0031m,
                Text="Take a friend offline. Explore two new maps together in local co-op, from the rooftops of Beacon City to the tunnels below Tidewater.",Score=5};
            var other=new LabCandidate{AgentId="other",AgentName="Writer",HostId="beta",Host="Demo B",Seconds=2.3,Estimated=.0022m,
                Text="The update adds offline co-op. Invite a second player and jump into either of the two new maps.",Score=4};
            var third=new LabCandidate{AgentId="third",AgentName="Producer",HostId="gamma",Host="Demo C",Seconds=1.2,
                Text="Try the two new maps with a friend. Co-op is live in today's patch.",Score=3};
            round.Branches=[lead,other,third];p.Trials=[round];p.ActiveTrial=round.Id;
            foreach(var branch in round.Branches)await LabRun(p,round,branch,true);
            check(round.Prompt()==round.Objective&&round.Valid(lead)&&!round.Valid(third)&&ArenaStats.Winners(round).Single()==lead,"Arena uses shared checks and excludes answers missing a required phrase");
            string blind=ArenaStats.Report(round);
            check(!blind.Contains("Demo A")&&!blind.Contains("Editor")&&!blind.Contains("£")&&ArenaStats.Board(p.Trials).Length==0,"Blind comparison omits identities, costs and standings");
            round.Blind=false;third.Score=5;other.Score=5;
            check(ArenaStats.Winners(round).SequenceEqual(new[]{lead,other}),"Only passing answers share a tie");
            other.Score=0;
            check(!ArenaStats.Judged(round)&&ArenaStats.Board(p.Trials).Length==0,"Unscored rounds cannot bias standings");
            other.Score=4;third.Score=3;
            var rows=ArenaStats.Board(p.Trials);
            check(rows.Length==3&&rows.First().Wins==1&&rows.First().Cost==.0031m&&rows.Last().Cost==null&&rows.Last().Passes==0&&
                ArenaStats.Rankings(rows).Contains("Unpriced")&&ArenaStats.Report(round).Contains("Demo A"),"Revealed standings preserve unknown prices and export model labels");
            var hidden=new LabTrial{Title="Previous practice round",Created=round.Created.AddHours(-1),Branches=[new(),new()]};
            p.Trials.Add(hidden);
            OpenHub("Arena");await render("Arena",1500,1020);
            static Button? FindVote(DependencyObject root){
                if(root is Button b&&b.ToolTip as string=="Score 5 out of 5")return b;
                for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
                    if(FindVote(VisualTreeHelper.GetChild(root,i)) is Button candidate)return candidate;
                return null;
            }
            var vote=FindVote(settings)??throw new InvalidOperationException("Arena vote button missing.");
            vote.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(lead.Score==0&&!ArenaStats.Judged(round),"Arena vote control can clear a score");
            lead.Score=5;lead.Text+=" Edited";
            check(!ArenaStats.Judged(round)&&ArenaStats.Board(p.Trials).Length==0,"Stale check results drop out of the leaderboard");
        }finally{
            p.Trials=original;p.ActiveTrial=selection;
            if(InSettings&&hubName=="Arena")CloseSettings();
        }
    }
}
