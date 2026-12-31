using System.Windows;
using System.Windows.Controls;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Shapes;
using static RelayDesk.View;
namespace RelayDesk;

public record Proposed(AppWindow Window,byte[] Frame,string Action,string Value,double X,double Y){
    public string Description=>Action=="click"?$"Click at {X:P1} across, {Y:P1} down":Action=="type"?"Type “"+Value+"”":"Press "+Value;
    public static Proposed? Parse(string text,AppWindow w,byte[] frame){
        string last=text.Trim().Split('\n').LastOrDefault()?.Trim()??"";
        if(!last.StartsWith("DESKTOP "))return null;
        try{
            using var doc=JsonDocument.Parse(last[8..]);
            var root=doc.RootElement;
            var act=root.GetProperty("action").GetString();
            if(act=="click"){
                var x=root.GetProperty("x").GetDouble();var y=root.GetProperty("y").GetDouble();
                if(x>=0&&x<=1&&y>=0&&y<=1)return new(w,frame,act,"",x,y);
            }else if(act is "type" or "press"){
                string value=root.GetProperty("value").GetString()??"";
                if(value.Length is 0 or >1024||value.Any(c=>char.IsControl(c)||char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format))return null;
                if(act=="press"&&value is not ("Enter" or "Tab" or "Escape" or "Backspace" or "Space" or "Left" or "Right" or "Up" or "Down"))return null;
                return new(w,frame,act,value,0,0);
            }
        }catch(Exception){return null;}
        return null;
    }
}
internal partial class Desk {
    List<InstalledApp>? apps;
    bool loadingApps;
    async Task LoadApps(StackPanel panel){
        if(loadingApps)return;
        loadingApps=true;
        try{
            apps=await Task.Run(DesktopTools.Apps);
            if(job.Tab==2&&!closing)Workspace();
        }catch(Exception ex){panel.Children.Add(T(ex.Message,13,Gold));}
        finally{loadingApps=false;}
    }
    FrameworkElement Desktop(){
        var list=Stack(T("Desktop",21,Ink,true,9));
        var scroller=Scroll(list.M(19,10,19,20));
        if(job.Proposal!=null&&(!CanUseWindow||!CanAccessWindow(current,job.Proposal.Window)||proposalAgents.TryGetValue(job.Proposal,out var actor)&&actor!=current.Id))job.Proposal=null;
        if(job.Target!=null&&(!CanUseWindow||!CanAccessWindow(current,job.Target)))ClearImage(job);
        AddSurveyPreview(list);
        if(job.Image!=null||job.Proposal!=null){
            var action=job.Proposal;
            var bitmap=Bitmap(action?.Frame??job.Image!);
            list.Children.Add(Clip(action?.Window.Title??job.ImageName??"Preview",13,Mint,true).M(0,2,0,9));
            var preview=new Grid{Width=bitmap.Width,Height=bitmap.Height,Children={new Image{Source=bitmap}}};
            if(recording!=null&&action==null&&job.Target!=null&&job.Image!=null){
                preview.Cursor=System.Windows.Input.Cursors.Cross;
                preview.MouseLeftButtonDown+=(_,e)=>{
                    var p=e.GetPosition(preview);
                    if(job.Target is AppWindow w&&job.Image is byte[] bytes)
                        Guard(()=>QueueStep(w,bytes,new("click","",p.X/preview.Width,p.Y/preview.Height)));
                };
            }
            if(action?.Action=="click"){
                var ring=new Ellipse{Stroke=Brushes.OrangeRed,Fill=C("45FE5412"),StrokeThickness=5,Width=44,Height=44,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top};
                preview.Children.Add(ring.M(action.X*bitmap.Width-22,action.Y*bitmap.Height-22));
            }
            list.Children.Add(new Viewbox{Child=preview,MaxHeight=290,Stretch=Stretch.Uniform});
            if(action!=null){
                list.Children.Add(T(action.Description,15,Gold,true).M(0,13,0,8));
                list.Children.Add(T("Verify the window and action before approving. The app may have changed since capture.",13,Soft,false,10));
                if(replay!=null)list.Children.Add(T($"Replay step {replayIndex+1} of {replay.Actions.Count}   ·   {replay.Title}",13,Mint,true,7));
                list.Children.Add(Row(B("Approve action",()=>Apply(action),"main"),B("Dismiss",()=>{job.Proposal=null;ResetGuide();Workspace();}).M(9)).M(0,0,0,18));
            }else{
                list.Children.Add(Dock(T("Attached once",13,Soft),right:Row(B("Mark up",AnnotateCapture,"soft"),B("Remove",()=>{ClearImage(job);ResetGuide();Refresh();}))).M(0,8,0,18));
            }
        }
        if(!state.DesktopEnabled){
            list.Children.Add(B("Enable in Settings",()=>Settings("Computers"),"soft"));return scroller;
        }
        if(!CanUseWindow){
            list.Children.Add(T(job.Team?"Choose a single agent to use a window.":"This agent does not have desktop permission.",13,Gold));
            return scroller;
        }
        if(guideOwner==job){
            list.Children.Add(Dock(T($"Guided run   ·   {guideLeft} actions left",13,Mint,true),right:B("End run",()=>{ResetGuide();Workspace();},"soft")).M(0,4,0,10));
        }
        list.Children.Add(Dock(T("Open windows",15,Ink,true),right:Icon("\uE72C","Refresh",()=>{apps=null;Workspace();})).M(0,6,0,4));
        if(state.Sensory.AllowedProcesses.TryGetValue(current.Id,out var allowed))
            list.Children.Add(T("Window access is limited to "+allowed+". Edit this list in Settings → Live controls.",13,Gold,false,8));
        list.Children.Add(T("Capture one window. Check the preview before sending it to a vision model.",13,Soft,false,12));
        try{
            var windows=DesktopTools.Windows().Where(w=>CanAccessWindow(current,w)).ToList();
            if(windows.Count>0){
                WindowPicker(list,windows);
            }else list.Children.Add(T("No eligible windows found.",13,Gold,false,12));
        }catch(Exception ex){list.Children.Add(T(ex.Message,13,Gold));}
        list.Children.Add(T("Launch an app",15,Ink,true,8));
        if(apps==null){
            list.Children.Add(T("Reading Windows Start menu…",13,Soft));
            if(!App.Testing)_=LoadApps(list);
        }else{
            var filter=Input("");
            var results=Stack();
            void Draw(){
                results.Children.Clear();
                var matched=apps.Where(a=>a.Name.Contains(filter.Text.Trim(),StringComparison.OrdinalIgnoreCase)).ToList();
                results.Children.Add(T(matched.Count+" matches",12,Dim).M(0,9,0,6));
                foreach(var app in matched.Take(50)){
                    var open=B(Dock(Clip(app.Name),right:Glyph("\uE8A7",14)),async ()=>{
                        try{await Task.Run(()=>DesktopTools.Launch(app));}catch(Exception ex){Alert(ex.Message);}
                    },"",app.Name);
                    open.HorizontalContentAlignment=HorizontalAlignment.Stretch;results.Children.Add(open);
                }
                if(matched.Count>50)results.Children.Add(T("Refine the search to see more.",12,Soft));
            }
            filter.TextChanged+=(_,_)=>Draw();Draw();
            list.Children.Add(Label("Search Start menu"));list.Children.Add(filter);list.Children.Add(results);
        }
        return scroller;
    }
    async Task Capture(AppWindow w,bool guided=false){
        if(!CanUseWindow||!CanAccessWindow(current,w))return;
        var owner=job;
        StopSurvey();
        var stamp=surveyGeneration;
        try{
            var bytes=await Task.Run(()=>DesktopTools.Capture(w.Handle));
            if(job!=owner||stamp!=surveyGeneration||!CanUseWindow||owner.Running!=null)return;
            if(guided){guideOwner=owner;guideLeft=Math.Clamp(state.Sensory.Steps,1,10);}
            job.Proposal=null;job.Target=w;job.Image=bytes;job.ImageName=w.Title;job.Team=false;job.Tab=2;Refresh();prompt.Focus();
        }catch(Exception ex){Alert(ex.Message);}
    }
    void Apply(Proposed p){
        if(!CanUseWindow||!CanAccessWindow(current,p.Window)||job.Proposal!=p||job.Running!=null||proposalAgents.TryGetValue(p,out var actor)&&actor!=current.Id)return;
        Guard(()=>{
            var target=DesktopTools.Windows().FirstOrDefault(w=>w==p.Window);
            if(target==null)throw new Exception("The window changed. Capture it again.");
            var h=target.Handle;
            job.Proposal=null;Workspace();
            switch(p.Action){
                case "click":DesktopTools.Click(h,p.X,p.Y);break;
                case "type":DesktopTools.TypeText(h,p.Value);break;
                case "press":DesktopTools.Press(h,p.Value);break;
                default:throw new InvalidOperationException();
            }
            job.Entries.Add(new(){Author="Desktop",Text="Approved input sent to "+target.Process+". "+(p.Action=="type"?"Typed text omitted.":p.Description)+". Verify the result in the app."});
            ActionCompleted(p);
            Save();Refresh();
        });
    }
}
