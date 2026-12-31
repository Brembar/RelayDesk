using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using Microsoft.Win32;
using System.Text.RegularExpressions;
using static RelayDesk.View;
namespace RelayDesk;

internal partial class Desk {
    void Tab(int n){job.Tab=n;Workspace();}
    void Workspace(){
        string[] labels=["Agents","Output","Desktop"];
        string[] icons=["\uE716","\uE8A5","\uE7F4"];
        var tabs=Row();
        for(int i=0;i<3;i++){
            int n=i;bool on=i==job.Tab;
            var color=on?Mint:Soft;
            tabs.Children.Add(B(Row(Glyph(icons[i],14,color).M(0,0,7),T(labels[i],13,color,true)),()=>Tab(n),on?"active":"").M(0,0,3));
        }
        var header=Dock(tabs,right:Icon("\uE713","Settings",()=>Settings())).M(12,11,10,10);
        UIElement content=job.Tab switch{0=>Agents(),1=>Output(),_=>Desktop()};
        right.Child=Dock(content,top:header);
    }
    FrameworkElement Agents(){
        var list=Stack();
        list.Children.Add(Dock(T("Your team",21,Ink,true),right:B("+  Agent",()=>Settings("Agents",add:true),"soft")).M(0,6,0,9));
        list.Children.Add(T("Choose who replies next. Everyone on this task shares the brief and recent conversation.",13,Soft,false,18));
        foreach(var a in state.Agents){
            bool on=job.Team?a.InTeam:a==current;
            var p=state.For(a);
            var model=p.Model==""?(p.Kind.EndsWith("CLI")?"Default":"Auto"):p.Model;
            var edit=Icon("\uE70F","Edit "+a.Name,()=>Settings("Agents",edit:a));
            var info=Stack(Dock(Clip(a.Name,15,Ink,true),right:on?T("●  Active",11,Mint,true):null),Clip(p.Name+"   /   "+model,12,Soft).M(0,4));
            if(!HardwareConfig.IsLocal(p))info.Children.Add(WatchUsage(p).M(0,4));
            var card=B(Dock(info,Portrait(a,32).M(0,0,12),edit.M(10)),()=>SetAgent(a),"",a.Role).M(0,0,0,9);
            card.Padding=new(13,13,9,13);card.HorizontalContentAlignment=HorizontalAlignment.Stretch;card.BorderBrush=C(on?"437A69":Line);card.Background=C(on?"1B3935":"16292C");
            list.Children.Add(card);
        }
        list.Children.Add(Option("Team mode",modes,project.Mode,value=>{
            project.Mode=value;Save();Workspace();
        },project.Mode switch{
            "Council"=>"Agents answer independently. The lead compares their work and resolves disagreements.",
            "Director"=>"Select a lead before enabling Team. They assign work to direct reports, or to independent agents if none report to them.",
            "Parallel"=>"Everyone receives the same request at once.",
            _=>"Each agent gets the previous replies in the order above."
        }).M(0,12,0,0));
        list.Children.Add(Option("Final review",["On","Off"],project.Verify?"On":"Off",s=>{project.Verify=s=="On";Save();Workspace();},"Adds a check by the last team member for single, ordered and parallel runs.").M(0,12,0,0));
        var notes=Input(job.Brief,104);notes.MaxLength=8000;
        var owner=job;notes.TextChanged+=(_,_)=>{owner.Brief=notes.Text;Later();};
        list.Children.Add(Dock(T("Shared brief",15,Ink,true),right:Icon("\uE8C8","Copy brief",()=>Copy(notes.Text))).M(0,14,0,4));
        list.Children.Add(T("Add goals, constraints or project notes for every agent.",13,Soft,false,10));
        list.Children.Add(notes);
        list.Children.Add(Dock(T("Saved locally",12,Dim),right:B("Accounts & connections",()=>Settings())).M(0,6));
        return Scroll(list.M(20,6,20,18));
    }
    void OpenOutput(Entry e){job.Selected=e;Tab(1);}
    void Handoff(Entry e){
        var to=Pick(state.Agents,state.Agents.FirstOrDefault(a=>a.Id!=e.AgentId)??current);
        var instruction=Input("Review "+e.Author+"’s response and continue the task.",80);
        Dialog("Prepare a handoff",Stack(Label("Next agent"),to,Label("Instructions").M(0,15,0,7),instruction,T("The selected reply is added to your draft. Review before sending.",13,Soft).M(0,12)),()=>{
            job.Draft=(job.Draft+"\n"+instruction.Text+"\n\nFrom "+e.Author+":\n"+e.Text).Trim();
            SetAgent((Agent)to.SelectedItem);return true;
        });
    }
    FrameworkElement Output(){
        var entries=job.Entries.Where(e=>!e.Note&&e.AgentId!=""&&!e.Pending).Reverse().ToList();
        if(entries.Count==0)return Stack(T("Task output",21,Ink,true,12),T("Completed replies appear here. Copy, save or pass them to another agent.",14,Soft)).M(22,16,22);
        var e=job.Selected!=null&&entries.Contains(job.Selected)?job.Selected:entries[0];
        var items=entries.Select((a,i)=>$"{entries.Count-i}   /   {a.Author}    ·    {a.Time}").ToList();
        var select=Pick(items,items[entries.IndexOf(e)]);
        select.SelectionChanged+=(_,_)=>{if(select.SelectedIndex>=0)OpenOutput(entries[select.SelectedIndex]);};
        var content=Input(e.Text);content.AcceptsReturn=true;content.TextWrapping=TextWrapping.Wrap;content.FontSize=15;content.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;content.Background=Brushes.Transparent;content.BorderThickness=new(0);content.Padding=new(2,10,8,8);content.IsReadOnly=true;
        var actions=Row(B("Copy",()=>Copy(e.Text)),B("Save as…",()=>SaveFile(e.Text,"response.md",path=>RememberOutput(job,path)),"soft"),B("Hand off",()=>Handoff(e),"main").M(8));
        var code=Regex.Matches(e.Text,@"(?ms)^ {0,3}\x60{3}[^\n]*\n(.*?)^ {0,3}\x60{3}");
        var top=Stack(select,Clip(e.Source,12,Soft).M(3,10,0,4),
            Row(B("Remember",()=>Remember(e)),B("Create skill",()=>SkillForm(null,e.Text)),B("Apply to file",()=>ApplyOutput(e),"soft")));
        if(code.Count>0){
            var blocks=new WrapPanel();
            for(int i=0;i<code.Count;i++){
                var block=code[i].Groups[1].Value;
                blocks.Children.Add(B($"Save code {i+1}",()=>SaveFile(block,"snippet.txt"),"soft").M(0,4,5));
            }
            top.Children.Add(blocks);
        }
        return Dock(content,top:top,bottom:actions.M(0,12)).M(18,10,18,18);
    }
    void Export()=>SaveFile("# "+job.Name+"\n\n"+job.Brief+"\n\n"+string.Join("\n\n",job.Entries.Where(e=>!e.Pending).Select(e=>"## "+e.Author+"   "+e.Time+"\n\n"+e.Text)),"task.md");
    void SaveFile(string text,string name="response.md",Action<string>? saved=null)=>Guard(()=>{
        var dlg=new SaveFileDialog{FileName=name,Filter="All files|*.*",OverwritePrompt=true};
        if(dlg.ShowDialog(this)==true){File.WriteAllText(dlg.FileName,text);saved?.Invoke(dlg.FileName);}
    });
    static void ClearImage(Job j){j.Target=null;j.Image=null;j.ImageName=null;}
    void Attach()=>Guard(()=>{
        if(!current.FilesAllowed){Alert("Enable file access for this agent first.");return;}
        if(job.Running!=null)return;
        var dlg=new OpenFileDialog{Filter="Text, code or images|*.*"};
        if(dlg.ShowDialog(this)!=true)return;
        string path=dlg.FileName,name=Path.GetFileName(path);
        long size=new FileInfo(path).Length;
        if(Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".bmp"){
            if(size>12000000)throw new Exception("Choose an image under 12 MB.");
            using var stream=File.OpenRead(path);
            BitmapImage im=new();im.BeginInit();im.StreamSource=stream;im.DecodePixelWidth=1600;im.CacheOption=BitmapCacheOption.OnLoad;im.EndInit();
            if(im.PixelHeight>6000)throw new Exception("Choose a less vertical image.");
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(im));
            using var data=new MemoryStream();encoder.Save(data);
            job.Proposal=null;job.Image=data.ToArray();job.ImageName=name;job.Target=null;job.Tab=2;
        }else{
            if(size>150000)throw new Exception("Choose a smaller plain text or code file.");
            var text=File.ReadAllText(path);
            if(text.Contains('\0')||text.Contains('\uFFFD'))throw new Exception("Use UTF-8 text, PNG, JPEG or BMP.");
            job.Draft=(job.Draft+"\n\n--- "+name+" ---\n"+text).Trim();
        }
        Refresh();prompt.Focus();
    });
}
