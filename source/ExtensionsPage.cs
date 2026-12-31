using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using static RelayDesk.View;

namespace RelayDesk;

public sealed record ExtensionField(string Key,string Label,bool Multiline=false);
public sealed record DeskExtension(string Format,string Id,string Name,string Author,string Version,string Description,
    string Output,List<ExtensionField> Fields,string Template){
    internal const string Schema="RelayDesk.Extension.1";
    static readonly JsonSerializerOptions Options=new(){MaxDepth=6,WriteIndented=true,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
    static readonly Regex Slot=new(@"\{\{([a-z][a-z0-9_]{0,31})\}\}",RegexOptions.CultureInvariant|RegexOptions.NonBacktracking);
    internal static DeskExtension Example=>new(Schema,"studio.repro","Reproduction brief","RelayDesk","1.0.0",
        "Turn a report into a reproducible bug card with a clear acceptance test.","Bug",
        [new("build","Application and version"),new("steps","Steps to reproduce",true),new("expected","Expected result"),new("actual","Observed result")],
        "Test {{build}}\n\nSteps\n{{steps}}\n\nObserved\n{{actual}}\n\nAcceptance test\nRepeat the same steps and confirm {{expected}}");
    internal static DeskExtension Review=>new(Schema,"studio.compare","Compare proposals","RelayDesk","1.0.0",
        "Build a decision prompt from two proposals and your evaluation criteria.","Draft",
        [new("first","First proposal",true),new("second","Second proposal",true),new("criteria","What matters most")],
        "Compare both proposals against {{criteria}}. Separate evidence from assumptions and explain a reversible next step.\n\nProposal A\n{{first}}\n\nProposal B\n{{second}}");
    internal void Validate(){
        if(Format!=Schema||!ExchangePack.Clean(Id,60,false)||!Regex.IsMatch(Id,@"\A[a-z][a-z0-9.-]+\z")||
           !ExchangePack.Clean(Name,60,false)||!ExchangePack.Clean(Author,50,false)||!ExchangePack.Clean(Description,400,true)||
           !ExchangePack.Clean(Version,32,false)||!Regex.IsMatch(Version,@"\A[0-9]+\.[0-9]+\.[0-9]+\z")||
           Output is not ("Draft" or "Task" or "Bug" or "Research" or "Decision" or "Milestone")||
           Fields==null||Fields.Count is <1 or >8||!ExchangePack.Clean(Template,6000,true))
            throw new InvalidDataException("Unsupported extension format. Check the example and version.");
        var names=new HashSet<string>();
        foreach(var f in Fields){
            if(f==null||!ExchangePack.Clean(f.Key,32,false)||!Regex.IsMatch(f.Key,@"\A[a-z][a-z0-9_]*\z")||
               !names.Add(f.Key)||!ExchangePack.Clean(f.Label,80,false))throw new InvalidDataException("Check the input keys and labels.");
        }
        var fields=Slot.Matches(Template).Select(m=>m.Groups[1].Value).ToHashSet();
        var rest=Slot.Replace(Template,"");
        if(!fields.SetEquals(names)||rest.Contains("{{")||rest.Contains("}}"))
            throw new InvalidDataException("Every input must match a template slot.");
    }
    internal string Render(IReadOnlyDictionary<string,string> values){
        Validate();
        foreach(var f in Fields)if(!values.TryGetValue(f.Key,out var v)||!ExchangePack.Clean(v,f.Multiline?4000:500,f.Multiline))
            throw new InvalidDataException("Enter a valid value for "+f.Label+".");
        var text=Slot.Replace(Template,m=>values[m.Groups[1].Value]);
        if(text.Length>8000)throw new InvalidDataException("Shorten the inputs to stay within 8,000 output characters.");
        return text;
    }
    internal string Encode(){Validate();return JsonSerializer.Serialize(this,Options);}
    internal static DeskExtension Parse(string text){
        if(text.Length>65536)throw new InvalidDataException("Use an extension under 64 KB.");
        var spec=JsonSerializer.Deserialize<DeskExtension>(text,Options)??throw new InvalidDataException("Empty extension.");
        spec.Validate();return spec;
    }
}

internal partial class Desk{
    void PluginPage(StackPanel form){
        var p=project;var installed=p.Sharing.Extensions;
        var examples=new[]{DeskExtension.Example,DeskExtension.Review};
        void Reset()=>form.Children.Clear();
        void Export(DeskExtension spec){
            var dialog=new SaveFileDialog{Filter="RelayDesk extension|*.json",DefaultExt=".json",FileName=spec.Id+".json"};
            if(dialog.ShowDialog(this)==true)File.WriteAllText(dialog.FileName,spec.Encode(),new UTF8Encoding(false));
        }
        void Read(){
            var dialog=new OpenFileDialog{Filter="RelayDesk extension|*.json",CheckFileExists=true};
            if(dialog.ShowDialog(this)!=true)return;
            using var file=File.OpenRead(dialog.FileName);
            if(file.Length>65536)throw new InvalidDataException("Choose an extension up to 64 KB.");
            var data=new byte[file.Length];file.ReadExactly(data);
            var spec=DeskExtension.Parse(new UTF8Encoding(false,true).GetString(data).TrimStart('\uFEFF'));
            if(examples.Any(i=>i.Id==spec.Id))throw new InvalidDataException("Use a unique ID for your extension.");
            Inspect(spec,true);
        }
        void Inspect(DeskExtension spec,bool add){
            Reset();
            var preview=Input(spec.Encode(),280);preview.IsReadOnly=true;
            var currentItem=installed.FirstOrDefault(e=>e.Id==spec.Id);
            var actions=new WrapPanel();
            if(add)actions.Children.Add(B(currentItem==null?"Add to project":"Replace v"+currentItem.Version,()=>Guard(()=>{
                if(!Ask("Save these form instructions in "+p.Name+"? Review them before using with sensitive information."))return;
                if(currentItem!=null)installed.Remove(currentItem);
                installed.Add(spec);Log(p,"Installed form   /   "+spec.Name);Save();Home();
            }),"main").M(0,0,8,6));
            else actions.Children.Add(B("Open form",()=>Launch(spec),"main").M(0,0,8,6));
            actions.Children.Add(B("Export JSON",()=>Guard(()=>Export(spec)),"soft").M(0,0,8,6));
            if(!add&&currentItem!=null)actions.Children.Add(B("Remove",()=>{
                if(Ask("Remove this extension from the project? Existing drafts and tasks will remain.")){installed.Remove(currentItem);Save();Home();}
            },"warn"));
            form.Children.Add(Dock(T(spec.Name,22,Ink,true),right:B("Back",Home)));
            form.Children.Add(T("Review the complete definition. Publisher names and version numbers are supplied by the author.",13,Gold).M(0,10,0,13));
            form.Children.Add(preview);form.Children.Add(actions.M(0,15));
        }
        void Launch(DeskExtension spec){
            spec.Validate();Reset();
            var controls=new Dictionary<string,TextBox>();
            form.Children.Add(Dock(T(spec.Name,21,Ink,true),right:B("Back",Home)));
            form.Children.Add(T(spec.Description,14,Soft).M(0,8,0,15));
            var name=Input(spec.Name);name.MaxLength=100;
            form.Children.Add(Label("Title"));form.Children.Add(name);
            foreach(var f in spec.Fields){
                var box=Input("",f.Multiline?75:0);box.MaxLength=f.Multiline?4000:500;
                controls.Add(f.Key,box);form.Children.Add(Label(f.Label).M(0,11,0,6));form.Children.Add(box);
            }
            var action=B("Review result",()=>Guard(()=>{
                var title=name.Text.Trim();
                if(!ExchangePack.Clean(title,100,false))throw new InvalidDataException("Enter a title.");
                var text=spec.Render(controls.ToDictionary(x=>x.Key,x=>x.Value.Text.Trim()));
                var draft=spec.Output=="Draft";var body=Input(text,225);body.MaxLength=8000;
                Dialog(draft?"Review draft":"Review "+spec.Output.ToLowerInvariant(),Stack(
                    T(title,15,Mint,true,8),body,T("Check the text first. Saving creates a local item. Nothing runs automatically.",13,Soft).M(0,10)),()=>{
                    if(!ExchangePack.Clean(body.Text,8000,true)){Alert("Enter valid text.");return false;}
                    var task=new Job{Name=title,Active=current.Id,Category=draft?"Task":spec.Output,
                        Draft=draft?body.Text:"",Brief=draft?"":body.Text};
                    p.Tasks.Insert(0,task);Log(p,"Created from form   /   "+spec.Name);find.Text="";Select(task);
                    if(!draft)OpenHub("Board");return true;
                });
            }),"main");action.HorizontalAlignment=HorizontalAlignment.Left;form.Children.Add(action.M(0,16));
        }
        void Home(){
            Reset();
            form.Children.Add(Dock(T("Extensions",22,Ink,true),right:Row(
                B("Get example",()=>Guard(()=>Export(DeskExtension.Example)),"soft"),B("Import JSON",()=>Guard(Read),"main").M(7))));
            form.Children.Add(T("Turn a reusable form into an editable prompt or board card. Extensions have no access to files, tools or accounts.",14,Soft).M(0,9,0,16));
            foreach(var spec in installed.Concat(examples)){
                var detail=Stack(T(spec.Name,16,Ink,true,5),T((examples.Contains(spec)?"Built in":"Project form")+"   ·   "+spec.Author+"   /   "+spec.Version+"    ·    "+spec.Output,12,Mint));
                var controls=Row(B("Inspect",()=>Guard(()=>Inspect(spec,false))),B("Open form",()=>Guard(()=>Launch(spec)),"soft").M(7));
                form.Children.Add(Box(Stack(Dock(detail,right:controls.M(10)),T(spec.Description,13,Soft).M(0,9)),"132829",16,12,Line).M(0,0,0,10));
            }
            form.Children.Add(Box(Stack(T("Build a form",16,Blue,true,8),
                T("Export an example, change its ID and labels, then edit the template in a text editor. Use {{field}} to insert each answer. Import the JSON to inspect the full definition before installation.",13,Soft)),"102223",15,11,Line).M(0,8));
        }
        Home();
    }
}
