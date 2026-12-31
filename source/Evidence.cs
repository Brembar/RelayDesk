using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using static RelayDesk.View;
namespace RelayDesk;

public sealed class Receipt{
    public string Basis {get;set;}="";
    public string Digest {get;set;}="";
    public string Kind {get;set;}="";
    public string Title {get;set;}="";
    public string Notes {get;set;}="";
    public bool Approved {get;set;}
    public DateTime When {get;set;}=DateTime.Now;
}
internal static class EvidenceDesk{
    public static string Basis(Mission m)=>LabValidation.Hash(JsonSerializer.SerializeToUtf8Bytes(new{
        m.Id,m.Goal,Instruction=m.Studio==null?m.Instruction:JsonSerializer.Serialize(new{m.Instruction,criteria=StudioEvidence(m.Studio)}),m.TestEvidence,
        steps=m.Work.Select(x=>new{x.Id,x.AgentId,x.JobId,x.Title,x.Answer,x.Instruction,x.Stage,x.WorkflowSkipped})
    }));
    static string StudioEvidence(StudioRun r)=>JsonSerializer.Serialize(new{r.Criteria,r.Mode,r.A,r.B,r.Ballots,r.Layout,r.Chair});
    public static string Summary(Mission m){
        var digest=Basis(m);
        var latest=m.Proof.Where(x=>x.Basis==digest).ToArray();
        return (m.Verified?"Evidence reviewed":m.RequireProof?"Evidence required":"Evidence optional")+
            "\n"+string.Join("\n",latest.Select(x=>$"{x.When:yyyy-MM-dd HH:mm}   {x.Kind}   {x.Title}\nSHA-256   {x.Digest}\n{x.Notes}"));
    }
    public static Receipt Accept(Mission m,string basis,string title,string kind,byte[] artifact,string notes){
        if(!m.Generated||basis!=Basis(m)||artifact.Length==0||string.IsNullOrWhiteSpace(notes))throw new InvalidOperationException("Review the latest completed revision and enter what you verified.");
        var proof=new Receipt{Basis=basis,Title=title,Kind=kind,Digest=LabValidation.Hash(artifact),Notes=notes.Trim(),Approved=true};
        m.Proof.Insert(0,proof);return proof;
    }
}
internal partial class Desk{
    void EvidencePage(StackPanel form){
        var p=project;
        form.Children.Add(T("Evidence review",25,Ink,true,7));
        form.Children.Add(T("Attach a file, screenshot or check result to the exact revision you reviewed. A rerun invalidates that approval.",14,Soft,false,15));
        form.Children.Add(Box(Dock(T("Require evidence on new missions",15,Ink,true),right:B(p.RequireProof?"Required":"Optional",()=>{p.RequireProof=!p.RequireProof;Save();OpenHub("Evidence");},p.RequireProof?"active":"soft")),"15312D",14,11,Line).M(0,0,0,18));
        if(p.Missions.Count==0){form.Children.Add(B("Create a mission",()=>OpenHub("Missions"),"soft"));return;}
        var m=p.Missions.FirstOrDefault(x=>x.Id==p.SelectedMission)??p.Missions[0];p.SelectedMission=m.Id;
        var choice=Pick(p.Missions,m);
        choice.SelectionChanged+=(_,_)=>{if(choice.SelectedItem is Mission next){p.SelectedMission=next.Id;OpenHub("Evidence");}};
        form.Children.Add(choice.M(0,0,0,14));
        var box=Stack(Dock(T(ShortText(m.Goal,360),16,Ink,true),right:T(m.Verified?"Verified":!m.Generated?"In progress":m.RequireProof?"Awaiting evidence":"Optional",13,m.Verified?Mint:Gold,true).M(10)));
        var opts=Buttons(B("Open plan",()=>OpenHub(PageFor(m)),"soft"),B("Save report",()=>SaveFile(MissionReport(m),"evidence.md")));
        if(m.Run==null&&m.Scheduled==null){
            opts.Children.Add(B(m.RequireProof?"Make optional":"Require evidence",()=>{
                if(m.RequireProof&&!Ask("Remove the evidence requirement for this plan? This will not label it verified."))return;
                m.RequireProof=!m.RequireProof;Log(p,"Evidence requirement changed   /   "+m);Save();OpenHub("Evidence");
            }).M(0,0,6,6));
        }
        box.Children.Add(opts.M(0,13));form.Children.Add(Box(box,"122729",16,12,Line));
        if(m.Generated&&m.Run==null){
            form.Children.Add(T("Review a result",17,Ink,true).M(0,20,0,9));
            var sources=Buttons(B("Choose project file or image",()=>Guard(()=>ReviewEvidenceFile(m)),"main"));
            if(m.TestPassed&&m.TestEvidence!="")sources.Children.Add(B("Review local test log",()=>ReviewProof(m,"Night shift","Test log",Encoding.UTF8.GetBytes(m.TestEvidence),m.TestEvidence),"soft").M(0,0,6,6));
            foreach(var trial in p.Trials.Where(x=>x.Sandbox&&x.Applied!=""&&x.Owner==current.Id)){
                var b=trial.Branches.FirstOrDefault(a=>a.Id==trial.Applied&&trial.Valid(a));
                if(b!=null)sources.Children.Add(B("Check "+trial.Title,()=>Guard(()=>{
                    var store=SafeLabStore(p,trial);var bytes=store.Read(trial.File)!;
                    if(ProjectStorage.Decode(bytes)!=b.Text)throw new IOException("The applied file has changed. Review it directly.");
                    ReviewProof(m,trial.Title,"Applied copy",bytes,b.CheckLog+"\n\n"+b.Text);
                }),"soft").M(0,0,6,6));
            }
            form.Children.Add(sources);
            form.Children.Add(T("Only the evidence name, digest, time and review note are stored here. Verification records a human decision. It does not prove a claim or monitor later edits.",12,Soft).M(0,4));
        }
        form.Children.Add(T("Review history",16,Ink,true).M(0,18,0,10));
        var stamp=EvidenceDesk.Basis(m);
        if(m.Proof.Count==0)form.Children.Add(T("No evidence attached yet.",13,Soft));
        foreach(var proof in m.Proof){
            var label=proof.Basis==stamp?"Current revision":"Earlier revision";
            var head=Dock(Clip(proof.Title,15,Ink,true),right:T(proof.When.ToString("dd MMM HH:mm")+"    ·    "+label,12,proof.Basis==stamp?Mint:Dim));
            var check=B("Compare file",()=>Guard(()=>{
                var file=PickProof();
                if(file!=null)Alert(LabValidation.Hash(file.Value.data)==proof.Digest?"The bytes match the reviewed evidence.":"Different content. The bytes no longer match.");
            }),"soft");
            form.Children.Add(Box(Stack(head,T(proof.Notes,14,Soft).M(0,7),Dock(Clip("SHA-256   "+proof.Digest,12,Dim),right:check).M(0,9)),"102325",13,10,Line).M(0,0,0,8));
        }
    }
    (string file,byte[] data)? PickProof(){
        if(!current.FilesAllowed)throw new Exception("Enable file access for this agent.");
        if(project.Files.Root==""&&!SelectFileRoot())return null;
        var store=LabStore(project,current.Id);
        var pick=new OpenFileDialog{Title="Review evidence from this project",InitialDirectory=store.Root,Filter="Project file or screenshot|*.*"};
        if(pick.ShowDialog(this)!=true)return null;
        var path=Path.GetRelativePath(store.Root,pick.FileName);
        var file=store.Resolve(path);using var stream=File.OpenRead(file);
        if(stream.Length is <1 or >8_000_000)throw new Exception("Select a non-empty file under 8 MB.");
        var data=new byte[stream.Length];stream.ReadExactly(data);
        return(Path.GetFileName(path),data);
    }
    void ReviewEvidenceFile(Mission m){
        var pick=PickProof();if(pick==null)return;
        var (title,data)=pick.Value;
        if(Path.GetExtension(title).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png"){
            var pic=new BitmapImage();using var memory=new MemoryStream(data);
            pic.BeginInit();pic.StreamSource=memory;pic.DecodePixelWidth=820;pic.CacheOption=BitmapCacheOption.OnLoad;pic.EndInit();
            ReviewProof(m,title,"Screenshot",data,"",pic);
        }else if(ProjectStorage.IsText(title)||Path.GetExtension(title).ToLowerInvariant() is ".log" or ".trx")
            ReviewProof(m,title,"Project file",data,ShortText(ProjectStorage.Decode(data),40000));
        else throw new Exception("Choose a supported text file, test log, PNG or JPEG.");
    }
    void ReviewProof(Mission m,string title,string kind,byte[] data,string text,ImageSource? image=null){
        var basis=EvidenceDesk.Basis(m);
        var note=Input("",82);note.MaxLength=1400;
        var preview=image!=null?(FrameworkElement)new Image{Source=image,Height=210,Stretch=Stretch.Uniform}:CodePreview(text,204);
        var fields=Stack(T(title,15,Mint,true,8),T(ShortText(m.Goal,180),13,Soft,false,10),preview,
            T("SHA-256    "+LabValidation.Hash(data),12,Dim).M(0,10),Label("What did you verify?").M(0,14,0,6),note,T("Save to approve this mission revision. The digest covers the full file, including text beyond the preview.",12,Gold).M(0,10));
        Dialog("Confirm evidence",fields,()=>{
            try{EvidenceDesk.Accept(m,basis,title,kind,data,note.Text);Log(project,"Evidence reviewed   /   "+m);Save();OpenHub("Evidence");return true;}
            catch(Exception ex){Alert(ex.Message);return false;}
        });
    }
}
