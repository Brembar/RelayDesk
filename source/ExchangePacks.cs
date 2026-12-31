using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RelayDesk;

// Exchange is a portable, text-only format. Never serialise the live workspace or its Agent objects.
internal sealed record ExchangeRole(string Name,string Role,int Manager=-1);
internal sealed record ExchangeSkill(string Name,string Body);
internal sealed record ExchangePack(string Format,string Name,List<ExchangeRole> Agents,List<ExchangeSkill> Skills,string Mode,bool Verify){
    internal const string Version="RelayDesk.Exchange.1";
    internal const int MaxBytes=2_000_000;
    private static readonly JsonSerializerOptions FormatOptions=new(){
        MaxDepth=8,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,WriteIndented=true
    };
    internal static ExchangePack FromProject(Project p,IReadOnlyList<Agent> agents,IReadOnlyList<Recipe> skills,string title){
        var roster=agents.Select(a=>new ExchangeRole(a.Name,a.Role,agents.ToList().FindIndex(x=>x.Id==a.ManagerId))).ToList();
        var cards=skills.Select(x=>new ExchangeSkill(x.Name,x.Body)).ToList();
        return new(Version,title,roster,cards,p.Mode,p.Verify);
    }
    internal static ExchangePack Decode(string text){
        if(text.Length>MaxBytes)throw new InvalidDataException("Select a smaller pack.");
        var p=JsonSerializer.Deserialize<ExchangePack>(text,FormatOptions)??throw new InvalidDataException("Empty pack.");
        p.Validate();return p;
    }
    internal string Encode(){
        Validate();
        var raw=JsonSerializer.Serialize(this,FormatOptions);
        if(System.Text.Encoding.UTF8.GetByteCount(raw)>MaxBytes)throw new InvalidDataException("Export fewer items per pack. The limit is 2 MB.");
        return raw;
    }
    internal static bool Clean(string? value,int max,bool lines,bool allowEmpty=false){
        return value!=null&&value.Length<=max&&(allowEmpty||!string.IsNullOrWhiteSpace(value))
            &&!value.Any(c=>(char.IsControl(c)&&!(lines&&c is '\r' or '\n' or '\t'))||c is '\u202A' or '\u202B' or '\u202C' or '\u202D' or '\u202E' or '\u2066' or '\u2067' or '\u2068' or '\u2069');
    }
    internal void Validate(){
        if(Format!=Version||!Clean(Name,100,false)||Agents==null||Skills==null||Agents.Count>50||Skills.Count>100||
            Agents.Count+Skills.Count==0||Mode is not ("In order" or "Parallel" or "Council" or "Director"))
            throw new InvalidDataException("Choose a valid RelayDesk pack with up to 50 agents and 100 skills.");
        if(Skills.Any(x=>x==null||!Clean(x.Name,60,false)||!Clean(x.Body,24000,true)))
            throw new InvalidDataException("A skill has a missing, invalid or oversized field.");
        if(Agents.Any(a=>a==null||!Clean(a.Name,32,false)||!Clean(a.Role,6000,true,true)||a.Manager< -1||a.Manager>=Agents.Count))
            throw new InvalidDataException("Check agent names, instructions and manager references.");
        for(int i=0;i<Agents.Count;i++){
            HashSet<int> path=[];
            for(int n=i;n!=-1;n=Agents[n].Manager)if(!path.Add(n))throw new InvalidDataException("The reporting hierarchy contains a cycle.");
        }
    }
    private static string Unique(HashSet<string> names,string name,int limit){
        name=name.Trim();
        if(names.Add(name))return name;
        for(int i=2;;i++){
            string suffix=" "+i;
            string candidate=name[..Math.Min(name.Length,limit-suffix.Length)]+suffix;
            if(names.Add(candidate))return candidate;
        }
    }
    internal void AddTo(Project p,Profile host,bool join,bool workflow){
        Validate();
        var names=new HashSet<string>(p.Roster.Select(a=>a.Name),StringComparer.OrdinalIgnoreCase);
        var skills=new HashSet<string>(p.Skills.Select(s=>s.Name),StringComparer.OrdinalIgnoreCase);
        var people=Agents.Select(a=>new Agent{
            ProfileId=host.Id,Name=Unique(names,a.Name,32),Role=a.Role,InTeam=join,
            FilesAllowed=false,DesktopAllowed=false,TerminalAllowed=false,CloudAllowed=false
        }).ToList();
        for(int i=0;i<Agents.Count;i++)if(Agents[i].Manager>=0)people[i].ManagerId=people[Agents[i].Manager].Id;
        var recipes=Skills.Select(x=>new Recipe{Name=Unique(skills,x.Name,60),Body=x.Body}).ToList();
        p.Roster.AddRange(people);p.Skills.AddRange(recipes);
        if(workflow){p.Mode=Mode;p.Verify=Verify;}
    }
    internal static List<ExchangePack> Catalogue()=>[
        new(Version,"Unreal performance clinic",[
            new("Frame lead","Set a reproducible capture plan. Collect the target resolution, hardware, build type, camera route and frame-time goal. Distinguish measurements from hypotheses."),
            new("Rendering analyst","Profile frame time by pass, separating CPU and GPU limits. Request missing captures. Quantify likely gains only when measurements support them.",0),
            new("Regression tester","Propose an A/B benchmark using identical conditions, warmed shaders and repeated runs. Flag quality regressions and specify a rollback trigger.",0)
        ],[new("Build a frame budget","Review the attached timing capture. Convert the target FPS to milliseconds per frame. Identify the limiting thread or GPU pass, list missing evidence and propose three reversible experiments with one variable changed at a time.")],"Director",true),
        new(Version,"Blender asset review",[
            new("Asset lead","Summarise the intended camera distance, engine target, material requirements and budget before prioritising clean-up."),
            new("Geometry reviewer","Review scale, origins, modifiers, normals, topology and collision. Explain which checks need the source mesh.",0),
            new("Material reviewer","Review UVs, texel density, texture formats and material slots. Identify likely lighting or import artefacts and how to verify each.",0)
        ],[new("Asset handover","Use the supplied asset information to draft an import checklist for Blender to Unreal. Include transforms, unit scale, pivot, collision, naming, LODs, texture assignments and a test scene. Mark every unverified item.")],"Council",true),
        new(Version,"Release review",[
            new("Release owner","Turn acceptance criteria into a scoped release plan with a decision owner and rollback point."),
            new("Change reviewer","Inspect the supplied change set for unintended effects, error handling and backwards compatibility. Cite each affected file or feature.",0),
            new("Acceptance tester","Prioritise user-visible risks. Provide exact reproduction steps, expected outcomes, test prerequisites and blockers.",0)
        ],[new("Release decision","Compare supplied changes with the agreed acceptance criteria. Group evidence into verified, untested and blocked. End with a release recommendation, owner and rollback condition.")],"In order",true),
        new(Version,"Independent design review",[
            new("Usability critic","Walk through first use, core actions and error recovery. Identify friction and give concrete alternatives."),
            new("Accessibility critic","Assess keyboard access, labels, contrast, zoom, status feedback and reduced motion. Separate observed gaps from checks requiring a live build."),
            new("Product critic","Rank the highest-impact changes for the target audience. State which assumptions should be validated before launch.")
        ],[new("Interface audit","Inspect the supplied interface or description. Describe the first action a new user would take, where they might get stuck and how to measure whether each proposed change works.")],"Parallel",false),
        new(Version,"Studio routines",[],[
            new("Morning handover","Summarise work completed since the last update from the supplied evidence. List blocked items with the smallest next step, pending decisions and the three highest-priority tasks. Mark anything that cannot be verified."),
            new("Reproduce a bug","Turn the supplied symptom into a minimal reproduction, expected versus actual result, environment details, possible causes ordered by evidence and one discriminating test per cause."),
            new("Compare proposals","Build a decision table from the supplied proposals using the same criteria for every option. Separate one-off and recurring costs. Highlight uncertain estimates and recommend a reversible next step.")
        ],"In order",false)
    ];
}
