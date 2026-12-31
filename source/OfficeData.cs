namespace RelayDesk;

public sealed class OfficeData {
    public Dictionary<string,OfficeDevelopment> Development {get;set;}=[];
    public List<string> Preferences {get;set;}=[];
    public string StyleContext()=>Preferences.Count==0?"":"\nApproved project style preferences\n"+string.Join("\n",Preferences.Select(x=>"- "+x));
    internal static List<string> ParseStyle(string text){
        var lines=text.ReplaceLineEndings("\n").Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if(lines.Count>12||lines.Any(x=>x.Length>180||x.Any(char.IsControl)))
            throw new ArgumentException("Enter up to 12 preferences, with at most 180 characters on each line.");
        return lines;
    }

    internal OfficeDevelopment For(Agent member)=>Development.GetValueOrDefault(member.Id)??new();
    internal void Review(Project project,Agent member,string specialty,string goal,string memory,DateTime now){
        specialty=specialty.Trim();goal=goal.Trim();memory=memory.Trim();
        if(project.Office!=this||!project.Roster.Contains(member))throw new InvalidOperationException("Choose a current member of this project.");
        if(specialty.Length>54||specialty.Any(char.IsControl)||goal.Length>500||memory.Length>4800)
            throw new ArgumentException("Check the length of the specialism, goal and reviewed memory.");
        if(specialty==""&&goal=="")Development.Remove(member.Id);
        else Development[member.Id]=new(){Specialty=specialty,Goal=goal,Reviewed=now};
        member.Staff.Memory=memory;
    }

    internal static OfficeSeat[] Floor(Project project,DateTime now){
        var progress=project.Results.ToLookup(x=>x.AgentId);
        var pending=new Dictionary<string,(Job Task,bool Responding)>();
        foreach(var job in project.Tasks.Where(t=>t.Running!=null)){
            var waiting=job.Entries.Where(e=>e.Pending).ToList();
            if(waiting.Count==0)pending.TryAdd(job.Active,(job,false));
            foreach(var entry in waiting){
                bool live=entry.Source.Contains(" / ")||entry.Text.Length>0;
                if(live||!pending.ContainsKey(entry.AgentId))pending[entry.AgentId]=(job,live);
            }
        }
        var assignments=project.Missions.SelectMany(m=>m.Work
            .Where(step=>step.Stage is "Working" or "Waiting" or "Review")
            .Select(step=>(mission:m,step))).ToLookup(t=>t.step.AgentId);
        var drafts=project.Tasks.Where(t=>t.Stage=="Backlog"&&t.Running==null&&(t.Draft!=""||t.Brief!="")).ToLookup(t=>t.Active);
        var flagged=project.Tasks.Where(t=>t.Stage=="Review"&&t.Running==null).ToLookup(t=>t.Active);
        return project.Roster.Select(member=>{
            var queue=assignments[member.Id].OrderBy(x=>x.step.Stage switch{"Working"=>0,"Review"=>1,_=>2}).ToArray();
            var (mission,step)=queue.FirstOrDefault();
            var available=member.Staff.Available(now);
            var (job,answering)=pending.GetValueOrDefault(member.Id);
            if(job!=null&&step?.JobId!=job.Id){mission=null;step=null;}
            if(job==null&&step!=null&&step.JobId!="")job=project.Tasks.FirstOrDefault(t=>t.Id==step.JobId);
            Job? review=job==null&&step==null?flagged[member.Id].FirstOrDefault():null;
            Job? draft=step==null&&job==null&&review==null?drafts[member.Id].FirstOrDefault():null;
            string status=answering?"Working":pending.ContainsKey(member.Id)?"Queued":step?.Stage=="Working"?"Working":
                step?.Stage=="Review"||review!=null?"Review":!available?"Off shift":step!=null?"Waiting":draft!=null?"Draft":"Available";
            string title=step?.Title??job?.Name??review?.Name??draft?.Name??(available?"Ready for a task":"Outside working hours");
            return new OfficeSeat(member,project.Office.For(member),status,title,job??review??draft,mission,progress[member.Id].ToArray(),queue.Length);
        }).ToArray();
    }
}
public sealed class OfficeDevelopment {
    public string Specialty {get;set;}="";
    public string Goal {get;set;}="";
    public DateTime Reviewed {get;set;}
}
internal sealed record OfficeSeat(Agent Member,OfficeDevelopment Plan,string Status,string Subject,Job? Task,Mission? Mission,Performance[] Attempts,int Queue){
    public string Area=>Plan.Specialty!=""?Plan.Specialty:Member.Staff.Title!=""?Member.Staff.Title:Member.Role;
    public int Replies=>Attempts.Count(r=>r.Success);
    public int Helpful=>Attempts.Count(r=>r.Success&&r.Rating>0);
    public bool CanStart(DateTime now)=>Member.Staff.Available(now)&&Status is not ("Working" or "Queued");
    public string Practice(){
        var recent=Attempts.TakeLast(30).ToArray();
        var weak=recent.Where(x=>x.Rating<0).GroupBy(x=>x.Category).OrderByDescending(g=>g.Count()).FirstOrDefault();
        if(weak!=null)return $"For {weak.Key.ToLowerInvariant()} work, check each requirement against the deliverable and explain any gaps.";
        if(recent.Any(x=>!x.Success))return "If a request fails, preserve partial results and explain the next recovery step.";
        var top=recent.Where(x=>x.Success&&x.Rating>0).GroupBy(x=>x.Category).OrderByDescending(g=>g.Count()).FirstOrDefault();
        return top?.Key switch{
            "Design"=>"Compare the design against the approved references. Label proposed changes separately.",
            "Engineering"=>"Include a reproducible test case and distinguish successful checks from untested assumptions.",
            "Research"=>"State the sources behind each conclusion and flag conflicting or uncertain evidence.",
            _=>"List one concrete acceptance check for each deliverable."
        };
    }
    public int Fit(string category,string brief){
        var recent=Attempts.Where(r=>r.Category==category).TakeLast(20);
        var matching=Plan.Specialty.Equals(category,StringComparison.OrdinalIgnoreCase)||
            (Plan.Specialty!=""&&brief.Contains(Plan.Specialty,StringComparison.OrdinalIgnoreCase));
        return (matching?20:0)+recent.Sum(r=>!r.Success?-1:r.Rating<0?-2:r.Rating>0?4:1)-Math.Min(Queue,6);
    }
    public string Color=>Status switch{
        "Working"=>"89F0C6","Review"=>"FFAC96","Draft" or "Waiting" or "Queued"=>"F3C486",
        "Off shift"=>"819294",_=>"A3C2FA"
    };
}
