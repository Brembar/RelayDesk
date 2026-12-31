using System.Text;
namespace RelayDesk;

internal static class ArenaStats {
    public sealed record Row(string Agent,string Host,int Rounds,int Passes,int Wins,double? Average,double? Seconds,decimal? Cost);
    public static bool Verified(LabTrial t,LabCandidate b)=>b.Status is "Passed" or "Failed"&&b.Text!=""&&b.CheckedDigest==t.Key(b);
    public static bool Judged(LabTrial t)=>!t.Sandbox&&t.Branches.Count>=2&&t.Branches.All(b=>Verified(t,b)&&b.Score is >=1 and <=5);
    public static LabCandidate[] Winners(LabTrial t){
        if(!Judged(t))return [];
        var eligible=t.Branches.Where(t.Valid).ToArray();
        if(eligible.Length==0)return [];
        var high=eligible.Max(b=>b.Score);
        return eligible.Where(b=>b.Score==high).ToArray();
    }
    public static Row[] Board(IEnumerable<LabTrial> rounds){
        var data=rounds.Where(t=>!t.Blind&&Judged(t)).SelectMany(t=>{
            var winners=Winners(t);
            return t.Branches.Select(b=>new{b,valid=t.Valid(b),won=winners.Contains(b)});
        });
        return data.GroupBy(x=>new{x.b.AgentId,x.b.HostId,x.b.Host}).Select(g=>{
            var passes=g.Where(x=>x.valid).ToArray();
            return new Row(g.First().b.AgentName,g.Key.Host,g.Count(),passes.Length,g.Count(x=>x.won),
                passes.Length==0?null:passes.Average(x=>x.b.Score),g.All(x=>x.b.Seconds>0)?g.Average(x=>x.b.Seconds):null,
                g.All(x=>x.b.Estimated!=null)?g.Average(x=>x.b.Estimated):null);
        }).OrderByDescending(r=>r.Wins).ThenByDescending(r=>r.Average).ThenByDescending(r=>r.Passes)
            .ThenBy(r=>r.Agent,StringComparer.OrdinalIgnoreCase).ToArray();
    }
    public static string LabelFor(LabTrial t,LabCandidate b)=>"Answer "+(char)('A'+t.Branches.IndexOf(b));
    public static string Price(decimal? n)=>n==null?"Unpriced":$"£{n.Value:0.0000}";
    public static string Elapsed(double? n)=>n>0?$"{n:0.0} s":"—";
    public static string Rating(double? rating)=>rating==null?"—":$"{rating:0.0} / 5";
    public static string Report(LabTrial t){
        var text=new StringBuilder().AppendLine(t.Title).AppendLine(t.Objective);
        if(t.Conditions.Length>0)text.AppendLine("Checks").AppendLine(t.Conditions);
        var winners=Winners(t);
        foreach(var b in t.Branches){
            text.AppendLine().Append(LabelFor(t,b)).Append(winners.Contains(b)?"    ★    ":"    ").AppendLine(b.Status);
            if(!t.Blind)text.AppendLine($"{b.AgentName}    /    {b.Host}    ·    {Elapsed(b.Seconds)}    ·    {Price(b.Estimated)} est.");
            text.AppendLine(b.Score==0?"Unrated":b.Score+" / 5").AppendLine(b.Text).AppendLine(b.CheckLog);
        }
        return text.ToString();
    }
    public static string Rankings(Row[] data){
        var sb=new StringBuilder("Agent Arena    /    revealed and fully rated rounds\n");
        foreach(var r in data)sb.AppendLine($"{r.Agent}   /   {r.Host}   ·   {r.Wins} wins   ·   {r.Passes}/{r.Rounds} passed   ·   {Rating(r.Average)}   ·   {Elapsed(r.Seconds)} avg   ·   {Price(r.Cost)} avg est.");
        return sb.ToString();
    }
}
