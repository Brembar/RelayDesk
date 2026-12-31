using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static RelayDesk.View;
namespace RelayDesk;
public sealed record DispatchNote(DateTime At,string Agent,string Host,string Model,int Characters,bool HasImage,bool Allowed);
internal partial class Desk{
    static string VisibleRequest(string system,IEnumerable<Turn> history)=>"INSTRUCTIONS\n"+system+
        string.Concat(history.Select(turn=>"\n\n"+turn.Role.ToUpperInvariant()+"\n"+turn.Text+(turn.Image==null?"":"\n[Image attached below]")));
    bool ApproveTransfer(Project p,Agent a,Profile host,string system,List<Turn> history,CancellationToken ct){
        if(ct.IsCancellationRequested||App.Testing||closing||state.Hardware.Private||!a.CloudAllowed)return false;
        var dest=host.Kind=="ChatGPT"?"Using ChatGPT plan":Providers.IsCli(host.Kind)?Method(host.Kind)+" · Windows session":host.Url;
        var payload=VisibleRequest(system,history);
        var read=Input(payload,256);read.IsReadOnly=true;
        var img=history.LastOrDefault(t=>t.Image!=null)?.Image;
        var form=Stack(T("Allow this request?",23,Ink,true,7),T(a.Name+"    →    "+host.Name+"    /    "+(host.Model==""?"Default model":host.Model),15,Mint,true,5),
            T(dest,13,Soft,false,14),T("Review the text RelayDesk will send to this provider. Charges may apply. External tools may add their own instructions.",13,Soft,false,12),read);
        if(img!=null)form.Children.Add(new Image{Source=Bitmap(img),Height=165,Stretch=Stretch.Uniform}.M(0,10));
        var win=new Window{Title="Review transfer",Width=680,MaxHeight=Math.Max(440,SystemParameters.WorkArea.Height-50),Owner=this,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.CenterOwner,SizeToContent=SizeToContent.Height};
        var send=B("Send once",()=>win.DialogResult=true,"main");
        var back=B("Cancel",()=>win.DialogResult=false,"soft");back.IsCancel=true;
        win.Content=Dock(Scroll(form),bottom:Dock(T($"{payload.Length:N0} characters   ·   "+(img==null?"Text only":"Includes image"),12,Soft),right:Row(back,send.M(8))).M(0,16)).M(22,22,22,22);
        using var registration=ct.Register(()=>Dispatcher.InvokeAsync(()=>{if(win.IsVisible)win.Close();}));
        bool ok=win.ShowDialog()==true&&!ct.IsCancellationRequested&&!state.Hardware.Private&&a.CloudAllowed&&!closing;
        p.Dispatches.Insert(0,new(DateTime.Now,a.Name,host.Name,host.Model,payload.Length,img!=null,ok));
        if(p.Dispatches.Count>300)p.Dispatches.RemoveRange(300,p.Dispatches.Count-300);
        Save();return ok;
    }
    void PrivacyPage(StackPanel form){
        var p=project;
        form.Children.Add(Dock(T("Privacy & recovery",24,Ink,true),right:B("Emergency stop",()=>{Panic();OpenHub("Privacy");},"warn")).M(0,6,0,12));
        form.Children.Add(Box(Stack(T(state.Hardware.Private?"Private mode is on":"Review before cloud dispatch",17,Mint,true,8),
            T("Every cloud model call from a task opens a review of its instructions, messages and any attached image. The log below records your decision, not delivery. Speech, companion, downloads, account checks and external apps are separate.",14,Soft,false,12),
            Buttons(B("Compute & private mode",()=>OpenHub("Compute"),"soft"),B("Agent permissions",()=>Settings("Agents"),"soft"),B("Timeline & restore",()=>OpenHub("Timeline"),"soft"))),"14302D",17,12,"32584D"));
        form.Children.Add(T("Project access",17,Ink,true).M(0,20,0,10));
        foreach(var a in p.Roster){
            var grants=new[]{a.CloudAllowed?"Cloud":"",a.DesktopAllowed?"Desktop":"",a.FilesAllowed?"Files":"",a.TerminalAllowed?"Terminal":""}.Where(s=>s!="").ToList();
            form.Children.Add(Box(Dock(Clip(a.Name+"    /    "+state.For(a).Name,14,Ink,true),right:T(grants.Count==0?"No grants":string.Join("    ·    ",grants),13,Soft)),"102325",13,9,Line).M(0,0,0,6));
        }
        form.Children.Add(T("Recent cloud decisions",17,Ink,true).M(0,19,0,9));
        form.Children.Add(T("Metadata only. The latest 300 approvals or declines stay in this project. Task history is stored separately.",13,Soft,false,12));
        if(p.Dispatches.Count==0)form.Children.Add(T("No transfers reviewed yet.",13,Soft));
        foreach(var x in p.Dispatches){
            string details=x.Host+"    /    "+(x.Model==""?"Default":x.Model)+"    ·    "+x.Characters.ToString("N0")+" characters"+(x.HasImage?" + image":"");
            form.Children.Add(Box(Dock(Stack(Clip(x.At.ToString("dd MMM HH:mm")+"    "+x.Agent,14,Ink,true),Clip(details,13,Soft).M(0,5)),right:T(x.Allowed?"Approved":"Declined",13,x.Allowed?Mint:Gold,true)),"112627",12).M(0,0,0,5));
        }
    }
}
