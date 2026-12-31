using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;
using static RelayDesk.View;

namespace RelayDesk;
internal partial class Desk {
    readonly ConditionalWeakTable<Project,ConnectSession> connectSessions=new();
    ConnectSession ConnectFor(Project p)=>connectSessions.GetValue(p,_=>new ConnectSession());
    static Button ConnectTile(string title,string hint,string glyph,string tint,bool selected,Action click){
        var detail=Stack(Clip(title,14,selected?Mint:Ink,true),Clip(hint,12,Soft).M(0,4));
        var icon=Box(Glyph(glyph,16,tint),"0B2022",9,9);
        var button=B(Dock(detail,left:icon.M(0,0,11)),click,"",title);
        button.Background=C(selected?"1B3C37":"112728");button.BorderBrush=C(selected?Mint:Line);
        button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.Padding=new(13,12,11,12);
        return button;
    }
    void ConnectPage(StackPanel form){
        var p=project;var prefs=p.Connect;var session=ConnectFor(p);
        var active=ConnectChannel.Resolve(prefs.Channel);
        bool email=active.Name=="Email",calendar=active.Name=="Calendar";
        var draft=session.For(active.Name);bool privacy=state.Hardware.Private;
        var header=Stack(T("Communication centre",25,Ink,true,5),T("Prepare a draft here and choose what leaves this project.",13,Soft));
        var pill=Box(Row(Glyph("\uE72E",14,Mint),T(privacy?"Private mode":"Review required",12,Mint,true).M(8)),"183932",10,10);
        form.Children.Add(Dock(header,right:pill).M(0,4,0,18));
        var channels=new UniformGrid{Columns=3};
        foreach(var ch in ConnectChannel.Channels){
            channels.Children.Add(ConnectTile(ch.Name,ch.Hint,ch.Icon,ch.Tint,ch==active,()=>{
                prefs.Channel=ch.Name;Save();OpenHub("Connect");
            }).M(0,0,9,9));
        }
        form.Children.Add(channels);
        var note=T("Drafts live in memory until cleared or the app closes. Keep credentials out of messages.",12,Soft);
        var body=Input(draft.Body,180);body.MaxLength=active.Name=="Discord"?2000:12000;
        var title=Input(draft.Title);title.MaxLength=160;
        var to=Input(draft.To);to.MaxLength=300;
        var count=T("",12,Soft);
        void Count(){count.Text=body.Text.Length.ToString("N0")+" / "+body.MaxLength.ToString("N0");}
        Count();body.TextChanged+=(_,_)=>{draft.Body=body.Text;Count();};
        to.TextChanged+=(_,_)=>draft.To=to.Text;title.TextChanged+=(_,_)=>draft.Title=title.Text;
        var clear=Icon("\uE74D","Clear this draft",()=>{
            if(Ask("Clear this "+active.Name+" draft, including its destination?")){
                session.Drafts.Remove(active.Name);OpenHub("Connect");
            }
        });
        var editor=Stack(Dock(Row(Glyph(active.Icon,18,active.Tint),T(active.Name+" draft",18,Ink,true).M(10)),right:clear).M(0,0,0,12));
        if(calendar){
            var start=Input(draft.LocalStart);start.MaxLength=16;
            var duration=Pick(new[]{15,30,45,60,90,120,180,240},draft.Minutes);duration.Width=124;
            var location=Input(draft.Location);location.MaxLength=250;
            start.TextChanged+=(_,_)=>draft.LocalStart=start.Text;
            duration.SelectionChanged+=(_,_)=>{if(duration.SelectedItem is int minutes)draft.Minutes=minutes;};
            location.TextChanged+=(_,_)=>draft.Location=location.Text;
            editor.Children.Add(Stack(Label("Event title"),title,
                Dock(Stack(Label("Local start    ·    yyyy-MM-dd HH:mm"),start),right:Stack(Label("Minutes"),duration).M(12)).M(0,12),
                T(TimeZoneInfo.Local.Id+"    ·    Exported in UTC",12,Soft).M(0,6),
                Label("Location    ·    optional").M(0,12,0,6),location));
        }else{
            editor.Children.Add(Stack(Label("Destination"),to,T(active.Instructions,12,Soft).M(0,6)));
            if(email)editor.Children.Add(Stack(Label("Subject"),title).M(0,12));
        }
        editor.Children.Add(Stack(Dock(Label(calendar?"Description":"Message"),right:count),body).M(0,14));
        void Review(){
            if(closing||p!=project||prefs.Channel!=active.Name)return;
            try{
                var stamp=DateTime.UtcNow;var zone=TimeZoneInfo.Local;
                var plan=ConnectAction.Plan(active.Name,draft,zone,stamp);
                ReviewConnection(p,plan,()=>prefs.Channel==active.Name&&draft==session.For(active.Name)&&ConnectAction.Plan(active.Name,draft,zone,stamp)==plan,
                    result=>{note.Text=result;note.Foreground=C(Mint);});
            }catch(Exception ex){note.Text=ex.Message;note.Foreground=C(Gold);}
        }
        editor.Children.Add(Dock(note,right:B(calendar?"Review event":"Review draft",Review,"main").M(12)).M(0,15));
        var extras=Stack(T("Add context",16,Ink,true,6),T("Insert a selected excerpt into the draft. Nothing is attached automatically.",12,Soft,false,15));
        var sources=new List<(string title,string text)>();
        foreach(var task in p.Tasks.OrderByDescending(j=>j.Updated).Take(50)){
            var answer=task.Entries.LastOrDefault(e=>!e.Note&&!e.Pending&&e.AgentId!=""&&e.Text.Length!=0);
            if(answer!=null)sources.Add(("Task   /   "+ShortText(task.Name,60),answer.Text));
        }
        foreach(var mission in p.Missions.Take(25)){
            var answer=mission.Work.LastOrDefault(x=>x.Stage=="Done"&&!x.WorkflowSkipped&&x.Answer!="");
            if(answer!=null)sources.Add(("Mission   /   "+ShortText(mission.Goal.ReplaceLineEndings(" "),50),answer.Answer));
        }
        if(sources.Count>0){
            var labels=sources.Select((s,i)=>(i+1)+". "+s.title).ToList();
            var picker=Pick(labels,labels[0]);
            var sample=T("",13,Soft);sample.MaxHeight=89;sample.TextTrimming=TextTrimming.CharacterEllipsis;
            void Preview(){if(picker.SelectedIndex>=0)sample.Text=ShortText(sources[picker.SelectedIndex].text,180);}
            picker.SelectionChanged+=(_,_)=>Preview();Preview();
            extras.Children.Add(Stack(picker,sample.M(0,10,0,10),B("Select excerpt",()=>{
                if(picker.SelectedIndex<0)return;
                var text=Input(ShortText(sources[picker.SelectedIndex].text,12000),270);
                var status=T("Keep only the text you want to append. The preview is limited to 12,000 characters.",12,Soft);
                Dialog("Add to draft",Stack(text,status.M(0,12)),()=>{
                    string content=(body.Text.TrimEnd()+"\n\n"+text.Text.Trim()).Trim();
                    if(content.Length>body.MaxLength||text.Text.Trim()==""){
                        status.Text="Shorten the excerpt to fit or enter text.";status.Foreground=C(Gold);return false;
                    }
                    body.Text=content;return true;
                });
            },"soft")));
        }else extras.Children.Add(T("Completed task replies and mission outputs will appear here.",13,Blue));
        var templates=Stack(T("Quick starts",16,Ink,true,6));
        void Insert(string caption,string text){
            templates.Children.Add(B(caption,()=>{
                if((body.Text+text).Length+2>body.MaxLength){note.Text="Shorten the draft before appending a template.";note.Foreground=C(Gold);return;}
                if((email||calendar)&&title.Text=="")title.Text=caption;
                body.Text=(body.Text.TrimEnd()+"\n\n"+text).Trim();body.Focus();body.CaretIndex=body.Text.Length;
            },"soft").M(0,5));
        }
        Insert("Project update","What changed\n\nWhat needs review\n\nNext step and owner");
        Insert("Review meeting","Objective\n\nEvidence to review\n\nDecisions and follow-up");
        Insert("Handover","Completed work\n\nKnown issues\n\nHow to continue");
        var side=Stack(Box(extras,"122829",16,12,Line),Box(templates,"122829",16,12,Line).M(0,11));
        side.Width=268;
        var editPanel=Box(editor,"102324",18,13,Line);
        if(ActualWidth>0&&ActualWidth<1070){
            side.Width=double.NaN;form.Children.Add(Stack(editPanel,side.M(0,12)).M(0,7,9));
        }else form.Children.Add(Dock(editPanel,right:side.M(12)).M(0,7,9));
        form.Children.Add(T(privacy?"Private mode disables the Open and Copy buttons. For local exports, choose an unsynced folder.":
            "No account access or automatic sending. Check the final recipient, channel and mentions in the destination app.",12,privacy?Gold:Soft).M(0,12));
    }
    void ReviewConnection(Project p,ConnectAction plan,Func<bool> unchanged,Action<string> onComplete){
        bool email=plan.Channel=="Email",calendar=plan.Channel=="Calendar";
        var window=new Window{Title="Review "+plan.Channel,Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Width=Math.Min(670,ActualWidth*.9),Height=Math.Min(650,ActualHeight*.94),ShowInTaskbar=false};
        var headline=Stack(T("Review "+(calendar?"calendar event":plan.Channel+" draft"),21,Ink,true,13),
            T(plan.Recipient,15,Mint,true,7),T(plan.Details,13,Soft,false,9));
        if(!calendar&&!email)headline.Children.Add(T(plan.Address,12,Blue,false,9));
        if(plan.Title!="")headline.Children.Add(T(plan.Title,15,Ink,true,10));
        var preview=CodePreview(plan.Message,100);preview.Height=double.NaN;
        var status=T(state.Hardware.Private?"External actions are disabled. Export only to a private local folder.":
            calendar?"Export a calendar file and import it in your preferred app. No invitations are sent.":
            email?"Mail applications can retain copies of drafts. Nothing is automatically sent.":
            "Copy puts the entire draft on your system clipboard, which may be synced. Open shares the destination with the service, without message content.",13,Soft);
        var actions=new WrapPanel();
        void Add(string label,bool external,Func<string> click,string style=""){
            if(external&&state.Hardware.Private)return;
            actions.Children.Add(B(label,()=>{
                try{
                    bool active=!closing&&p==project&&InSettings&&hubName=="Connect"&&unchanged();
                    if(!active||App.Testing||(external&&!ConnectAction.CanExit(state.Hardware.Private,App.Testing,active)))
                        throw new InvalidOperationException("Review the current draft and privacy settings again.");
                    var result=click();if(result=="")return;status.Text=result;status.Foreground=C(Mint);onComplete(result);
                }catch(Exception ex){status.Text=ex.Message;status.Foreground=C(Gold);}
            },style).M(0,0,7,6));
        }
        if(plan.Address!="")Add(email?"Open mail draft":"Open "+plan.Channel,true,()=>{
            Process.Start(new ProcessStartInfo(plan.Address){UseShellExecute=true});
            return "Open requested. Check the destination in "+(email?"your mail app.":plan.Channel+".");
        },"main");
        if(!calendar)Add("Copy message",true,()=>{Clipboard.SetText(plan.Message);return "Draft copied to the clipboard.";},email?"":"soft");
        Add("Export "+Path.GetExtension(plan.File),false,()=>{
            var ext=Path.GetExtension(plan.File);
            var dialog=new SaveFileDialog{AddExtension=true,DefaultExt=ext,FileName=plan.File,Filter="Draft|*"+ext};
            if(dialog.ShowDialog(window)!=true)return "";
            if(!unchanged()||closing||project!=p)throw new IOException("The draft changed. Review again.");
            if(!Path.GetExtension(dialog.FileName).Equals(ext,StringComparison.OrdinalIgnoreCase))
                throw new IOException("Choose a file ending with "+ext+".");
            if(state.Hardware.Private)ProjectStorage.LocalRoot(Path.GetDirectoryName(dialog.FileName)!);
            if(File.Exists(dialog.FileName))throw new IOException("Choose a new filename to keep the previous export.");
            using var output=new FileStream(dialog.FileName,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            output.Write(Encoding.UTF8.GetBytes(plan.Content));output.Flush(true);
            return "Exported "+Path.GetFileName(dialog.FileName)+".";
        },calendar||state.Hardware.Private?"main":"soft");
        actions.Children.Add(B("Close",window.Close));
        window.Content=Dock(preview,top:headline,bottom:Stack(status.M(0,14,0,12),actions)).M(22,22,22,22);
        window.ShowDialog();
    }
}
