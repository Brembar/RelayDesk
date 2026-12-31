using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using static RelayDesk.View;
namespace RelayDesk;

internal partial class Desk:Window {
    readonly State state;
    Project project=>state.ActiveProject;
    Job job;
    Agent current=>state.Agents.FirstOrDefault(a=>a.Id==job.Active)??state.Agents[0];
    readonly Voice voice=new();
    readonly Border shell=Box(null,"0C191B",6,0);
    readonly Grid layout=new();
    readonly StackPanel tasks=new();
    readonly Border centre=Box(null,"F20C1A1D",0,13,Line);
    readonly Border right=Box(null,"F2112123",0,13,Line);
    readonly Border settings=Box(null,"F2152929",0,13,"36514F");
    readonly TextBox find=Input("");
    readonly TextBlock footer=Clip("",12,Soft);
    readonly DispatcherTimer debounce=new(){Interval=TimeSpan.FromMilliseconds(650)};
    TextBox prompt=null!;
    StackPanel chat=null!;
    ScrollViewer chatView=null!;
    Signal? signal;
    bool listening;
    bool closing;
    bool InSettings=>settings.Visibility==Visibility.Visible;
    public Desk(State data){
        state=data;job=data.Jobs.FirstOrDefault(j=>j.Id==project.Focus)??data.Jobs[0];
        Title="RelayDesk";Icon=Logo();
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        MinWidth=1050;MinHeight=640;
        Width=Math.Min(1560,SystemParameters.WorkArea.Width*.94);Height=Math.Min(990,SystemParameters.WorkArea.Height*.92);
        WindowChrome.SetWindowChrome(this,new(){ResizeBorderThickness=new(6),CaptionHeight=34,GlassFrameThickness=new(0),CornerRadius=new(0),UseAeroCaptionButtons=false});
        StateChanged+=(_,_)=>shell.Padding=new(WindowState==WindowState.Maximized?12:6);
        var themeButton=B(Row(Glyph("\uE793",14,Soft).M(0,0,7),themeCaption),()=>{state.Theme=state.Theme=="Light"?"Dark":"Light";ApplyLook();Save();},"","Toggle dark or light mode");
        themeButton.Padding=new(10,4,10,4);
        var controls=Row(themeButton,Icon("\uE921","Minimise",()=>WindowState=WindowState.Minimized),Icon("\uE922","Maximise or restore",()=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized),Icon("\uE8BB","Close",Close));
        WindowChrome.SetIsHitTestVisibleInChrome(controls,true);
        var head=Dock(Row(new Image{Source=Logo(),Height=23,Width=23}.M(8,0,8),T("RelayDesk",14,Ink,true),T("  /  ",14,Dim),location),right:controls);
        head.Height=31;
        layout.ColumnDefinitions.Add(new(){Width=new(220),MinWidth=180,MaxWidth=340});
        layout.ColumnDefinitions.Add(new(){Width=new(1.14,GridUnitType.Star),MinWidth=395});
        layout.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star),MinWidth=394});
        void put(UIElement el,int col,int span=1){Grid.SetColumn(el,col);Grid.SetColumnSpan(el,span);layout.Children.Add(el);}
        put(Sidebar().M(0,0,6),0);put(centre.M(0,0,6),1);put(right,2);
        for(int i=0;i<2;i++)put(new GridSplitter{Width=6,HorizontalAlignment=HorizontalAlignment.Right,Background=Brushes.Transparent,ResizeDirection=GridResizeDirection.Columns,ResizeBehavior=GridResizeBehavior.CurrentAndNext},i);
        settings.Visibility=Visibility.Collapsed;put(settings,1,2);
        shell.Child=Dock(layout,top:head.M(0,0,0,5));Content=shell;
        ApplyLook();Refresh();
        debounce.Tick+=(_,_)=>Save();
        PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape&&InSettings){CloseSettings();e.Handled=true;}
            else if(Keyboard.Modifiers==ModifierKeys.Control){
                if(e.Key==Key.N){NewTask();e.Handled=true;}
                if(e.Key==Key.H){OpenHub("Welcome");e.Handled=true;}
                if(e.Key==Key.D){OpenHub("Director");e.Handled=true;}
                if(e.Key==Key.OemComma){Settings();e.Handled=true;}
            }
        };
        Closing+=(_,e)=>{
            if(AllTasks.Any(j=>j.Running!=null)&&!Ask("Stop all running agents and exit?")){e.Cancel=true;return;}
            closing=true;foreach(var j in AllTasks)j.Running?.Cancel();
            StopMissions();EndAccountWork();queueTimer.Stop();StopCompanion();EndSensory();
            voice.Dispose();Save();
        };
        Loaded+=(_,_)=>{prompt.Focus();if(!App.Testing){InitSensory();StartQueue();CheckRelease();if(state.StartHome&&!InSettings)OpenHub("Welcome");}};
    }
    readonly TextBlock themeCaption=Clip("Light mode",12,Soft,true);
    void ApplyLook(){
        SetScheme(state.Theme);
        themeCaption.Text=state.Theme=="Light"?"Dark mode":"Light mode";
        shell.Background=C("09191B");
        settings.Background=C("112123");
        SetWallpaper();
    }
    void Save(){
        debounce.Stop();
        try{state.Save();}catch(Exception ex){Alert("Workspace could not be saved.\n"+ex.Message);}
    }
    void Later(){debounce.Stop();debounce.Start();}
    void Alert(string text){if(!closing&&!App.Testing)MessageBox.Show(this,text,"RelayDesk",MessageBoxButton.OK,MessageBoxImage.Information);}
    bool Ask(string text)=>!App.Testing&&MessageBox.Show(this,text,"RelayDesk",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    void Guard(Action action){try{action();}catch(Exception ex){Alert(ex.Message);}}
    void Copy(string s)=>Guard(()=>Clipboard.SetText(s));
    Border Sidebar(){
        var newTask=B(Row(Glyph("\uE710",14,"103329").M(0,0,9),T("New task",14,"103329",true)),NewTask,"main","Ctrl + N");newTask.Height=39;
        find.Background=Brushes.Transparent;find.BorderThickness=new(0);find.Padding=new(4,6,4,6);
        find.TextChanged+=(_,_)=>RenderTasks();
        var hint=T("Search tasks",13,Dim);hint.IsHitTestVisible=false;
        find.TextChanged+=(_,_)=>hint.Visibility=find.Text==""?Visibility.Visible:Visibility.Hidden;
        var search=Box(Dock(new Grid{Children={hint.M(4),find}},Glyph("\uE721",14,Dim).M(9,0,4)),"80102324",0,8,Line).M(0,12,0,22);
        var hub=B(Dock(T("Mission Control",13,Ink,true),Glyph("\uECA5",15,Mint).M(0,0,9)),()=>OpenHub("Missions"),"soft");
        hub.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        var studio=B(Dock(T("Director",13,Mint,true),Glyph("\uE768",14,Mint).M(0,0,9),T("Ctrl + D",11,Soft)),()=>OpenHub("Director"),"active");
        studio.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        var home=B(Dock(T("Home",13,Ink,true),Glyph("\uE80F",15,Mint).M(0,0,9),T("Ctrl + H",11,Soft)),()=>OpenHub("Welcome"),"soft");
        home.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        var top=Stack(projectSlot,home.M(0,0,0,6),studio.M(0,0,0,6),hub.M(0,0,0,9),newTask,search,Dock(Label("TASKS"),right:T("Ctrl + N",11,Dim).M(0,0,0,7)));
        var config=B(Dock(T("Settings",14,Ink,true),Glyph("\uE713").M(0,0,10),T("Ctrl + ,",11,Dim)),()=>Settings());
        config.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        var usage=B(Dock(T("AI usage",14,Ink,true),Glyph("\uE9D2",15,Mint).M(0,0,11)),()=>OpenHub("Subscriptions"));
        usage.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        var bottom=Stack(Box(null,Line,0,0).M(0,8,0,9),usage,config,footer.M(10,8,0,4));
        ((Border)bottom.Children[0]).Height=1;
        var panel=Box(Dock(Scroll(tasks),top:top,bottom:bottom),"D50D2222",13,13,"34514A");
        panel.Background=C("102223");
        return panel;
    }
    void RenderTasks(){
        RenderProjectSlot();
        tasks.Children.Clear();
        foreach(var j in state.Jobs.Where(j=>j.Name.Contains(find.Text,StringComparison.OrdinalIgnoreCase)||j.Entries.Any(e=>e.Text.Contains(find.Text,StringComparison.OrdinalIgnoreCase)))){
            var last=j.Entries.LastOrDefault();
            var dot=Glyph(j.Running!=null?"\uE895":j==job?"\uEA3B":"\uECCA",11,j==job||j.Running!=null?Mint:Dim).M(0,0,9);
            var details=Stack(Clip(j.Name,13,Ink,true),Clip(j.Interrupted?"Review interrupted run":j.Running!=null?"Working…":last?.Text.ReplaceLineEndings(" ")??"No messages yet",12,j.Interrupted?Gold:j.Running!=null?Mint:Soft).M(0,4));
            var b=B(Dock(details,dot),()=>Select(j),j==job?"active":"",j.Name).M(0,0,0,5);
            b.Padding=new(9,11,9,11);b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            b.ContextMenu=new ContextMenu();
            var remove=new MenuItem{Header="Delete task"};remove.Click+=(_,_)=>Delete(j);b.ContextMenu.Items.Add(remove);
            tasks.Children.Add(b);
        }
        if(tasks.Children.Count==0)tasks.Children.Add(T("No matching tasks",13,Soft));
        var count=state.Jobs.Count(j=>j.Running!=null);
        footer.Text=count>0?$"●  {count} running":$"{state.Agents.Count} agent{(state.Agents.Count==1?"":"s")}   ·   {state.Profiles.Count} connection{(state.Profiles.Count==1?"":"s")}";
    }
    void NewTask(){
        find.Text="";var j=new Job{Active=current.Id};state.Jobs.Insert(0,j);Select(j);
    }
    void Delete(Job j){
        if(j.Running!=null){Alert("Stop the task before deleting it.");return;}
        if(!Ask($"Delete “{j.Name}” and its conversation?"))return;
        state.Jobs.Remove(j);
        if(state.Jobs.Count==0)NewTask();else Select(job==j?state.Jobs[0]:job);
    }
    void Select(Job j){
        EndAccountWork();
        StopSession();StopListening();voice.Stop();job=j;project.Focus=j.Id;settings.Visibility=Visibility.Collapsed;settings.Child=null;
        Refresh();Save();prompt.Focus();
    }
    void Refresh(){RenderTasks();Conversation();Workspace();}
    void SetAgent(Agent agent){
        StopSession();
        job.Active=agent.Id;job.Team=false;Refresh();Save();prompt.Focus();
    }
    void Conversation(){
        var title=Clip(job.Name,16,Ink,true);
        var name=B(title,Rename,"","Rename task");name.Padding=new(0,5,0,5);name.HorizontalContentAlignment=HorizontalAlignment.Left;
        var top=Dock(name,right:Row(Icon("\uE8A5","Export conversation",Export),Icon("\uE74D","Delete task",()=>Delete(job)))).M(20,10,10,10);
        chat=Stack();chatView=Scroll(chat);
        centre.Child=Dock(chatView,top:top,bottom:Composer());
        Messages();
    }
    void Rename(){
        var box=Input(job.Name);box.MaxLength=100;
        Dialog("Rename task",box,()=>{if(box.Text.Trim()=="")return false;job.Name=box.Text.Trim();Refresh();Save();return true;});
    }
    void Dialog(string title,FrameworkElement fields,Func<bool> submit){
        var win=new Window{Title=title,Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=470,MaxHeight=Math.Max(420,SystemParameters.WorkArea.Height-55),SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false};
        var buttons=Row(B("Cancel",win.Close),B("Save",()=>{if(submit())win.Close();},"main").M(8));buttons.HorizontalAlignment=HorizontalAlignment.Right;
        win.Content=Dock(Scroll(fields),top:T(title,20,Ink,true,19),bottom:buttons.M(0,20)).M(22,22,22,22);
        win.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape)win.Close();};
        win.ShowDialog();
    }
    void Messages(){
        streams.Clear();
        signal?.Animate(false);signal=null;
        chat.Children.Clear();
        if(job.Entries.Count==0){
            signal=new Signal();signal.Animate(state.Motion&&listening);
            var welcome=Stack(signal,T("What are we building?",25,Ink,true,8),T("Give one agent a task or bring in the team.",14,Soft,false,22));
            foreach(FrameworkElement el in welcome.Children)if(el is TextBlock t)t.TextAlignment=TextAlignment.Center;
            welcome.VerticalAlignment=VerticalAlignment.Center;
            var p=state.For(current);
            if(p.Kind=="Local"||p.Kind=="Ollama"){
                var button=B(Row(Glyph("\uE839",15,Mint).M(0,0,9),T("Connect "+p.Name,13,Mint,true)),()=>Settings("Hosts",p),"soft");
                button.HorizontalAlignment=HorizontalAlignment.Center;
                welcome.Children.Add(button);
            }
            welcome.Children.Add(B("Accounts & connections",()=>Settings()).M(0,6));
            welcome.Margin=new(10,24,10,18);
            chat.Children.Add(welcome);return;
        }
        foreach(var e in job.Entries){
            if(e.Note){chat.Children.Add(Box(T(e.Text,13,Gold),"342F24",12,9).M(18,2,18,12));continue;}
            bool me=e.AgentId=="";
            var body=Input(e.Text);body.IsReadOnly=true;body.TextWrapping=TextWrapping.Wrap;body.BorderThickness=new(0);body.Background=Brushes.Transparent;body.Padding=new(0);body.FontSize=15;
            body.PreviewMouseWheel+=(_,a)=>{chatView.ScrollToVerticalOffset(chatView.VerticalOffset-a.Delta*.5);a.Handled=true;};
            var header=Dock(Clip(me?"You":e.Author+"   ·   "+e.Source,12,me?Ink:Mint,true),right:T(e.Time,11,Dim)).M(0,0,0,7);
            var stack=Stack(header);
            if(e.Image)stack.Children.Add(T("Window or image attached",12,Soft,false,6));
            if(e.Pending){streams[e]=body;body.Text=e.Text==""?"Working…":e.Text;}
            stack.Children.Add(body);
            if(!me&&!e.Pending){
                AnswerMenu(body,e);
                var tools=Row(Icon("\uE8C8","Copy",()=>Copy(e.Text)),Icon("\uE767","Read aloud",()=>Speak(e.Text)),B("Open",()=>OpenOutput(e)),B("Hand off",()=>Handoff(e)));
                tools.Children.Add(Icon("\uE8F2","Second opinion",()=>Opinion(e)));
                stack.Children.Add(tools.M(0,6));
            }
            chat.Children.Add(me?Box(stack,"1C3935",14,13).M(56,4,18,18):Box(stack,"00000000",0).M(20,2,18,19));
        }
        chatView.ScrollToEnd();
    }
    FrameworkElement Composer(){
        bool busy=job.Running!=null;
        var select=Pick(state.Agents,current);select.Width=110;select.IsEnabled=!busy&&!job.Team;
        select.SelectionChanged+=(_,_)=>{if(select.SelectedItem is Agent a)SetAgent(a);};
        var team=B("Team",()=>{job.Team=!job.Team;Refresh();},job.Team?"active":"","Toggle all agents. Choose the order in Agents.").M(4);team.IsEnabled=!busy;
        var p=state.For(current);
        var profile=B(Clip(job.Team?project.Mode+"  /  "+state.Agents.Count(a=>a.InTeam):p.Name+"  /  "+(p.Model==""?"Auto":p.Model),12,Soft),()=>{if(job.Team)Tab(0);else Settings("Hosts",p);},"","View connection");
        profile.HorizontalContentAlignment=HorizontalAlignment.Right;
        var route=Dock(profile,Row(select,team)).M(0,0,0,9);
        prompt=Input(job.Draft);prompt.MinHeight=60;prompt.MaxHeight=146;prompt.BorderThickness=new(0);prompt.Background=Brushes.Transparent;prompt.Padding=new(5,4,5,4);prompt.TextWrapping=TextWrapping.Wrap;prompt.AcceptsReturn=true;prompt.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;prompt.FontSize=15;
        if(project.Missions.FirstOrDefault(m=>m.Studio?.Jobs.Contains(job.Id)==true) is {} linked){
            prompt.IsReadOnly=true;
            var back=B("Open Director",()=>ShowStudio(project,linked),"main");
            var controls=Row(back);
            if(busy)controls.Children.Add(B("Stop",()=>linked.Run?.Cancel(),"warn").M(7));
            return Box(Stack(T("Production history",14,Mint,true,6),
                T("Use Director to retry or redirect this assignment under the same approval and budget rules.",13,Soft),
                controls.M(0,10)),"14272A",13,12,Line).M(16,8,16,16);
        }
        var hint=T(job.Team?"Write to the team…":"Write to "+current.Name+"…",15,Dim).M(6,4);hint.IsHitTestVisible=false;hint.VerticalAlignment=VerticalAlignment.Top;
        hint.Visibility=prompt.Text==""?Visibility.Visible:Visibility.Hidden;
        var owner=job;
        prompt.TextChanged+=(_,_)=>{owner.Draft=prompt.Text;hint.Visibility=prompt.Text==""?Visibility.Visible:Visibility.Hidden;Later();};
        prompt.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter&&Keyboard.Modifiers==ModifierKeys.None){e.Handled=true;_=Send();}};
        var actions=Row(Icon("\uE723","Attach text, code or an image",Attach),Icon("\uE7F4","Select a desktop window",()=>Tab(2)),Icon("\uE720",listening?"Cancel dictation":"Dictate once",Dictate,listening?Mint:Soft),VoiceSessionButton(),Icon("\uE74F","Stop playback and conversation",StopSession));
        var send=busy?B("Stop",()=>job.Running?.Cancel(),"warn"):B(Row(T("Send",13,"0B2622",true),Glyph("\uE74A",13,"0B2622").M(7)),()=>_=Send(),"main","Enter to send, Shift + Enter for a new line");
        var input=Stack();
        if(busy)input.Children.Add(B("Redirect remaining steps",Redirect,"active"));
        if(job.Interrupted)input.Children.Add(T("Interrupted. Review the draft and send to retry.",12,Gold,false,6));
        if(listening)input.Children.Add(T("●  Listening…",12,Mint,true,6));
        if(job.Image!=null)input.Children.Add(Dock(Clip(job.ImageName??"Image",12,Mint),right:Icon("\uE8BB","Remove attachment",()=>{ClearImage(job);Conversation();})));
        input.Children.Add(new Grid{Children={hint,prompt}});
        input.Children.Add(Dock(actions,right:send).M(0,6));
        var composer=Stack(route,Box(input,"14272A",10,14,"355350")).M(16,10,16,16);
        if((job.Team?state.Agents.Where(a=>a.InTeam):new[]{current}).Any(a=>state.For(a).Kind=="ChatGPT")||
           state.Hardware.Routing&&state.Profiles.Any(h=>h.Kind=="ChatGPT"&&new[]{state.Hardware.SimpleId,state.Hardware.ComplexId,state.Hardware.VisionId}.Contains(h.Id)))
            composer.Children.Insert(0,Dock(T(state.Hardware.Routing?"ChatGPT plan available via routing":"Using ChatGPT plan",12,Mint),right:B("Manage usage",()=>AccountLink(PlanUsage))));
        return composer;
    }
    void StopListening(){listening=false;voice.CancelListening();}
    void Dictate(){
        if(listening){StopListening();Conversation();return;}
        StopSession();
        listening=true;Conversation();
        void finish(string text,string? error=null){
            listening=false;job.Draft=(job.Draft+" "+text).Trim();Conversation();prompt.Focus();prompt.CaretIndex=prompt.Text.Length;
            if(error!=null)Alert(error);
        }
        try{voice.Listen(s=>finish(s),s=>finish("",s));}catch(Exception ex){finish("",ex.Message);}
    }
    void Speak(string text)=>Guard(()=>{if(InterceptSpeech(text))return;voice.Volume=state.Volume;voice.Rate=state.Rate;voice.VoiceName=state.VoiceName;voice.Speak(text);});
}
