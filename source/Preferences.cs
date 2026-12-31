using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Diagnostics;
using static RelayDesk.View;
namespace RelayDesk;

internal partial class Desk {
    FrameworkElement Chips(IEnumerable<string> values,string active,Action<string> choose){
        var wrap=new WrapPanel();
        foreach(var v in values){
            bool yes=active==v;
            var b=B(v,()=>choose(v),yes?"active":"").M(0,0,7,7);
            b.BorderBrush=C(yes?"A8EFD6":"45605D");b.Foreground=C(yes?Ink:"B3C9C6");
            b.Padding=new(12,6,12,6);wrap.Children.Add(b);
        }
        return wrap;
    }
    FrameworkElement Option(string title,IEnumerable<string> values,string active,Action<string> change,string desc=""){
        var children=Stack(T(title,14,Ink,true,10),Chips(values,active,change));
        if(desc!="")children.Children.Add(T(desc,13,Soft).M(0,4));
        return children.M(0,0,0,21);
    }
    void CloseSettings(){EndAccountWork();settings.Child=null;settings.Visibility=Visibility.Collapsed;Refresh();prompt.Focus();}
    void Settings(string section="Hosts",Profile? profile=null,bool add=false,Agent? edit=null){
        EndAccountWork();StopSession();StopListening();hubName="";
        settings.Visibility=Visibility.Visible;
        var nav=Stack(T("Settings",21,Ink,true,30));
        foreach(string v in new[]{"Hosts","Agents","Voice","Live controls","Computers","Look","Data","Install"}){
            var b=B(v=="Hosts"?"Accounts":v,()=>Settings(v),v==section?"active":"").M(0,0,0,4);
            b.HorizontalContentAlignment=HorizontalAlignment.Left;b.Height=38;nav.Children.Add(b);
        }
        nav.Width=153;
        StackPanel form=Stack(T(section=="Hosts"?"Accounts & connections":section,23,Ink,true,10));
        void Update(){ApplyLook();Save();Settings(section);}
        void Toggle(string label,bool value,Action<bool> assign,string desc=""){
            form.Children.Add(Option(label,["On","Off"],value?"On":"Off",v=>{assign(v=="On");Update();},desc));
        }
        switch(section){
            case "Live controls":form.Children.Add(SensoryPage());break;
            case "Install":form.Children.Add(InstallPage());break;
            case "Hosts":Accounts(form,profile,add);break;
            case "Agents":EditAgent(form,edit??current,add);break;
            case "Look":
                form.Children.Add(T("Choose a frame for this workspace.",14,Soft,false,28));
                form.Children.Add(Option("Appearance",["Dark","Light"],state.Theme,x=>{state.Theme=x;Update();}));
                Toggle("Animate the voice indicator",state.Motion,x=>state.Motion=x);
                form.Children.Add(Option("Pane opacity",["75%","85%","95%","100%"],state.Tint+"%",x=>{state.Tint=int.Parse(x.TrimEnd('%'));Update();}));
                form.Children.Add(Row(B("Choose background",()=>{
                    var dlg=new Microsoft.Win32.OpenFileDialog{Filter="Picture|*.png;*.jpg;*.jpeg;*.bmp"};
                    if(dlg.ShowDialog(this)==true){state.BackgroundImage=dlg.FileName;Update();}
                },"soft"),B("Clear picture",()=>{state.BackgroundImage="";Update();})));
                break;
            case "Voice":
                form.Children.Add(T("Dictation and playback use Windows speech on this PC.",14,Soft,false,26));
                Toggle("Read replies aloud",state.SpeakReplies,x=>state.SpeakReplies=x,"Only replies in the open task are spoken. Use the stop button beside the microphone to interrupt.");
                form.Children.Add(Option("Voice",new[]{"Windows default"}.Concat(voice.Voices()),state.VoiceName==""?"Windows default":state.VoiceName,x=>{state.VoiceName=x=="Windows default"?"":x;Update();}));
                form.Children.Add(Option("Playback volume",["25%","50%","75%","100%"],state.Volume+"%",x=>{state.Volume=int.Parse(x.TrimEnd('%'));Update();},"Applies to the assistant only."));
                form.Children.Add(Option("Speaking rate",["-4","-2","0","2","4"],state.Rate.ToString(),x=>{state.Rate=int.Parse(x);Update();}));
                form.Children.Add(Row(B("Play sample",()=>Speak("Welcome to RelayDesk. Your team is ready."),"soft"),B("Stop",voice.Stop)));break;
            case "Computers":
                form.Children.Add(T("This PC   /   "+Environment.MachineName,14,Soft,false,26));
                Toggle("Desktop tools",state.DesktopEnabled,x=>{
                    state.DesktopEnabled=x;
                    if(!x)foreach(var j in state.Jobs){if(j.Target!=null)ClearImage(j);j.Proposal=null;}
                },"Choose one open window at a time. Each capture is previewed locally. Send it to a vision model to request a click, key press or line of text.");
                form.Children.Add(T("Each proposed action needs your approval. Check the target and action before running it. Protected, elevated or graphics-intensive windows can reject capture or input.",14,Soft));break;
            case "Data":
                form.Children.Add(T("Local workspace",15,Ink,true,8));
                form.Children.Add(T(State.Folder,14,Mint,false,18));
                form.Children.Add(T("Tasks, briefs, attachments pasted as text, drafts and replies are saved as readable JSON on this computer. API keys are encrypted for your Windows account. Image attachments are kept in memory only.",14,Soft,false,24));
                form.Children.Add(T("Agents receive project instructions, enabled memory, the task brief and up to 48,000 recent characters of conversation. RelayDesk asks before sending this to cloud agents. To keep separate memory, create a new project.",14,Soft,false,24));
                form.Children.Add(B("Open workspace folder",()=>{Save();Guard(()=>Process.Start(new ProcessStartInfo(State.Folder){UseShellExecute=true}));},"soft"));break;
        }
        nav.Children.Add(B("Mission Control",()=>OpenHub("Missions"),"soft").M(0,10));
        form.MaxWidth=950;form.HorizontalAlignment=HorizontalAlignment.Stretch;
        settings.Child=Dock(Scroll(form.M(20,8,20,26)),left:nav.M(24,17,18),top:Dock(new Border(),right:Icon("\uE8BB","Return to task  ·  Esc",CloseSettings)).M(0,10,10,0));
    }
    void EditAgent(StackPanel form,Agent agent,bool add){
        var a=add?new Agent{ProfileId=state.For(current).Id}:agent;
        form.Children.Add(T("Give each specialist a name, a role and its own connection.",14,Soft,false,20));
        form.Children.Add(Dock(Chips(state.Agents.Select(x=>x.Name),a.Name,v=>Settings("Agents",edit:state.Agents.First(x=>x.Name==v))),right:B("+  Add agent",()=>Settings("Agents",add:true),"soft").M(12,0,0,7)));
        var name=Input(a.Name);name.MaxLength=32;
        var role=Input(a.Role,129);role.MaxLength=6000;
        var profiles=Pick(state.Profiles,state.For(a));
        var flags=Stack();
        var membership=a.InTeam;var see=a.DesktopAllowed;var files=a.FilesAllowed;var shell=a.TerminalAllowed;var cloud=a.CloudAllowed;
        void Permissions(){
            flags.Children.Clear();
            var options=new WrapPanel();
            void Flag(string title,bool on,Action<bool> set)=>options.Children.Add(B((on?"✓  ":"○  ")+title,()=>{set(!on);Permissions();},on?"active":"soft").M(0,0,7,6));
            Flag("Team",membership,x=>membership=x);Flag("Cloud",cloud,x=>cloud=x);Flag("Desktop",see,x=>see=x);Flag("Files",files,x=>files=x);Flag("Terminal",shell,x=>shell=x);
            flags.Children.Add(options);
        }
        Permissions();
        var eligible=state.Agents.Where(x=>x!=a).ToList();
        var manager=Pick(new[]{"Independent"}.Concat(eligible.Select(x=>x.Name)),eligible.FirstOrDefault(x=>x.Id==a.ManagerId)?.Name??"Independent");
        form.Children.Add(Stack(Label("Name"),name,Label("Role and instructions").M(0,18,0,7),role,Label("Runs on").M(0,18,0,7),profiles).M(0,18,0,22));
        form.Children.Add(Stack(Label("Reports to"),manager,Label("Participation and permissions").M(0,16,0,8),flags).M(0,0,0,12));
        var actions=Row(B("Save agent",()=>{
            var n=name.Text.Trim();
            if(n==""||state.Agents.Any(x=>x!=a&&x.Name.Equals(n,StringComparison.OrdinalIgnoreCase))){Alert("Choose a unique name.");return;}
            var boss=manager.SelectedIndex>0?eligible[manager.SelectedIndex-1]:null;
            var visited=new HashSet<string>{a.Id};
            for(var x=boss;x!=null;x=state.Agents.FirstOrDefault(y=>y.Id==x.ManagerId))
                if(!visited.Add(x.Id)){Alert("This reporting line creates a cycle.");return;}
            a.ManagerId=boss?.Id??"";a.InTeam=membership;a.FilesAllowed=files;a.DesktopAllowed=see;a.CloudAllowed=cloud;a.TerminalAllowed=shell;
            a.Name=n;a.Role=role.Text.Trim();a.ProfileId=((Profile)profiles.SelectedItem).Id;
            if(add)state.Agents.Add(a);
            job.Active=a.Id;job.Team=false;Save();CloseSettings();
        },"main"));
        if(!add&&state.Agents.Count>1)actions.Children.Add(B("Remove agent",()=>{
            if(state.Jobs.Any(j=>j.Running!=null)){Alert("Wait for active tasks to finish first.");return;}
            if(!Ask("Remove "+a.Name+"? Existing conversations will remain."))return;
            state.Agents.Remove(a);foreach(var j in state.Jobs.Where(j=>j.Active==a.Id))j.Active=state.Agents[0].Id;
            foreach(var x in state.Agents.Where(x=>x.ManagerId==a.Id))x.ManagerId="";
            Save();Refresh();Settings("Agents");
        },"warn").M(12));
        if(!add&&state.Agents.Count>1){
            var index=state.Agents.IndexOf(a);
            void Move(int target){
                if(target<0||target>=state.Agents.Count)return;
                state.Agents.RemoveAt(index);state.Agents.Insert(target,a);
                Save();Refresh();Settings("Agents",edit:a);
            }
            if(index>0)actions.Children.Add(B("Move up",()=>Move(index-1),"soft").M(10));
            if(index<state.Agents.Count-1)actions.Children.Add(B("Move down",()=>Move(index+1),"soft").M(6));
        }
        form.Children.Add(actions);
    }
}
