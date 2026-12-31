using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using static RelayDesk.View;
namespace RelayDesk;

public sealed class SensoryConfig {
    public bool OverlayShortcut {get;set;}=true;
    public bool ClipboardTools {get;set;}
    public Dictionary<string,string> PreferredDisplays {get;set;}=[];
    public string Wake {get;set;}="Astra";
    public bool HandsFree {get;set;}
    public bool Background {get;set;}
    public bool Progress {get;set;}
    public int Interval {get;set;}=2;
    public int Steps {get;set;}=3;
    public Dictionary<string,string> Voices {get;set;}=[];
    public Dictionary<string,string> AllowedProcesses {get;set;}=[];
    public List<DesktopRoutine> Routines {get;set;}=[];
    public string VoiceHost {get;set;}="";
    public string CloudVoice {get;set;}="marin";
    public List<string> ApprovedVoices {get;set;}=[];
}

internal partial class Desk {
    [DllImport("user32.dll")] static extern bool RegisterHotKey(nint h,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(nint h,int id);
    const int PanicId=0x5231;
    readonly DispatcherTimer sensoryTimer=new(){Interval=TimeSpan.FromMilliseconds(450)};
    HwndSource? panicSource;
    Job? sessionOwner;
    Button? callButton;
    DateTime sessionUntil,nextStatus;
    bool panicRegistered,sessionContinuation;
    int sensoryGeneration;
    CancellationTokenSource? speechSource;
    bool speechPlaying;
    partial void HaltSchedules();

    void InitSensory(){
        if(App.Testing)return;
        void Register(){
            var handle=new WindowInteropHelper(this).Handle;
            if(handle==0||panicRegistered)return;
            panicSource=HwndSource.FromHwnd(handle);
            if(panicSource==null)return;
            panicSource.AddHook(HotkeyMessage);
            panicRegistered=RegisterHotKey(handle,PanicId,0x4003,0x7B); // No repeat · Ctrl Alt F12
            InitOverlay();
        }
        if(IsLoaded)Register();else Loaded+=(_,_)=>Register();
        PreviewKeyDown+=(_,e)=>{
            if((e.Key==Key.F12||e.SystemKey==Key.F12)&&Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Alt)){
                e.Handled=true;Panic();
            }
        };
        Deactivated+=(_,_)=>{
            if(sessionOwner!=null&&!state.Sensory.Background)StopSession();
        };
        nextStatus=DateTime.UtcNow.AddMinutes(1);
        sensoryTimer.Tick+=(_,_)=>SensoryTick();
        sensoryTimer.Start();
    }
    nint HotkeyMessage(nint hwnd,int msg,nint wParam,nint lParam,ref bool handled){
        if(msg==0x312&&wParam==OverlayId&&overlayRegistered){
            handled=true;
            Dispatcher.InvokeAsync(()=>Guard(ToggleOverlay));
            return 0;
        }
        if(msg==0x312&&wParam==PanicId){handled=true;Dispatcher.InvokeAsync(Panic,DispatcherPriority.Send);}
        return 0;
    }
    void Panic(){
        if(closing)return;
        clearReview?.Invoke();EndOverlay();StopMissions();
        StopSession();
        foreach(var t in AllTasks){
            t.Running?.Cancel();
            t.Proposal=null;
            if(t.Target!=null||t.Image!=null&&reviewSources.TryGetValue(t.Image,out _))ClearImage(t);
        }
        HaltSchedules();
        surveyGeneration++;
        Refresh();
        footer.Text="Emergency stop";
    }
    void EndSensory(){
        EndOverlay();
        RemoveOverlayKeys();
        sensoryTimer.Stop();
        if(panicSource!=null&&!panicSource.IsDisposed){
            if(panicRegistered)UnregisterHotKey(panicSource.Handle,PanicId);
            panicSource.RemoveHook(HotkeyMessage);
        }
        StopSession();
    }
    void StopSession(){
        bool showPaused=listening;
        registration?.Cancel();
        sensoryGeneration++;
        StopSurvey();
        sessionOwner=null;sessionContinuation=false;
        StopListening();
        StopPlayback();
        UpdateCallIcon();
        if(showPaused&&!closing&&!InSettings&&prompt!=null)Conversation();
    }
    void StopPlayback(){
        speechSource?.Cancel();speechSource=null;
        voice.Stop();speechPlaying=false;
    }
    Button VoiceSessionButton(){
        callButton=Icon("\uE717","Start conversation",CallToggle);
        UpdateCallIcon();return callButton;
    }
    void UpdateCallIcon(){
        if(callButton==null)return;
        bool active=sessionOwner!=null;
        bool reading=active&&speechPlaying;
        callButton.Content=Glyph(reading?"\uE769":active?"\uE8C5":"\uE717",16,active?Mint:Soft);
        callButton.Background=C(active?"244C45":"00000000");
        callButton.ToolTip=reading?"Interrupt and listen":active?"End voice conversation":"Start voice conversation";
    }
    void CallToggle(){
        if(speechPlaying&&sessionOwner!=null){
            StopPlayback();UpdateCallIcon();ListenNext();return;
        }
        if(sessionOwner!=null){StopSession();Conversation();return;}
        if(job.Running!=null||job.Team||job.Image!=null||!string.IsNullOrWhiteSpace(job.Draft)){
            Alert("Finish the current turn, select a single agent and clear the draft and attachments before starting a call.");return;
        }
        var prefs=state.Sensory;
        if(prefs.Wake.Trim()==""&&prefs.Background){Alert("Add a wake phrase before using background listening.");return;}
        if(!Ask("Start a 30-minute voice session with "+current.Name+"?\n\nWindows listens locally"+(prefs.Background?" even when you switch apps":" until you switch apps")+". "+
                (prefs.Wake.Trim()==""?"Every phrase is accepted.":"Begin each request with “"+prefs.Wake.Trim()+"”.")+
                (prefs.HandsFree?" Recognised requests are sent as text automatically. Cloud sends still require approval.":" Recognised text is placed in your draft for review.")+
                "\n\nReplies use an AI-generated voice. Click the phone to end or speaker-off to stop. Ctrl + Alt + F12 stops all work."))return;
        StopSession();
        sessionOwner=job;sessionUntil=DateTime.UtcNow.AddMinutes(30);
        UpdateCallIcon(); ListenNext();
    }
    internal static string? RecognizeWake(string phrase,string wake){
        wake=wake.Trim();phrase=phrase.Trim();
        if(wake=="")return phrase;
        if(!phrase.StartsWith(wake,StringComparison.OrdinalIgnoreCase))return null;
        if(phrase.Length>wake.Length&&char.IsLetterOrDigit(phrase[wake.Length]))return null;
        return phrase[wake.Length..].TrimStart(' ',',','.','!',':','-','?').Trim();
    }
    void ListenNext(){
        var owner=sessionOwner;
        if(owner==null||owner!=job||closing||InSettings||App.Testing||voice.Listening||speakingOrBusy()||owner.Team||owner.Draft.Length>0||owner.Image!=null||owner.Proposal!=null)return;
        if(!state.Sensory.Background&&!IsActive){StopSession();return;}
        listening=true;Conversation();
        int stamp=sensoryGeneration;
        void Fail(string error){
            if(stamp!=sensoryGeneration)return;
            listening=false;
            if(error.StartsWith("No speech detected",StringComparison.Ordinal)){sessionContinuation=false;return;}
            StopSession();Conversation();Alert(error);
        }
        try{
            voice.Listen(async spoken=>{
                if(stamp!=sensoryGeneration||sessionOwner!=owner||owner!=job||closing)return;
                listening=false;
                if(owner.Team||owner.Draft.Length!=0||owner.Image!=null||owner.Proposal!=null||owner.Running!=null){Conversation();return;}
                var text=RecognizeWake(spoken,sessionContinuation?"":state.Sensory.Wake);
                sessionContinuation=false;
                if(text==null)return;
                if(text==""){sessionContinuation=true;return;}
                if(text.TrimEnd('.','!').Equals("end call",StringComparison.OrdinalIgnoreCase)){StopSession();Conversation();return;}
                owner.Draft=text;Conversation();Later();
                if(state.Sensory.HandsFree&&stamp==sensoryGeneration&&!InSettings&&
                   (IsActive||state.Sensory.Background)&&!job.Team&&job.Image==null){
                    try{await Send();}catch(Exception ex){Fail(ex.Message);}
                }
            },Fail);
        }catch(Exception ex){Fail(ex.Message);}
        bool speakingOrBusy()=>speechPlaying||owner.Running!=null||voice.Speaking;
    }
    void SensoryTick(){
        if(closing||App.Testing)return;
        var now=DateTime.UtcNow;
        if(surveyTarget!=null&&(job!=surveyOwner||job.Tab!=2||InSettings||!CanUseWindow||!state.DesktopEnabled||now>=surveyUntil)){
            StopSurvey();if(job.Tab==2&&!InSettings)Workspace();
        }
        if(sessionOwner!=null){
            if(sessionOwner!=job||now>=sessionUntil||InSettings||job.Team){
                StopSession();if(!InSettings)Conversation();return;
            }
            if(voice.Listening&&(job.Image!=null||job.Draft.Length>0||job.Running!=null||job.Proposal!=null)){
                StopListening();Conversation();
            }
            if(!voice.Listening&&!speechPlaying&&IsActiveOrBackground())ListenNext();
        }
        if(now>=nextStatus){
            nextStatus=now.AddMinutes(1);
            if(state.Sensory.Progress&&job.Running!=null&&!InSettings&&!speechPlaying&&!voice.Listening&&!voice.Speaking){
                var pending=job.Entries.Count(x=>x.Pending);
                if(pending>0)Guard(()=>LocalRead(pending==1?"One agent is still working.":pending+" agents are still working.",state.VoiceName));
            }
        }
        bool IsActiveOrBackground()=>IsActive||state.Sensory.Background;
    }
    void AfterAgentTurn(Job owner,Entry answer){
        if(App.Testing||closing||owner!=job||InSettings)return;
        if(owner.Proposal!=null)proposalAgents.AddOrUpdate(owner.Proposal,answer.AgentId);
        if(state.SpeakReplies||owner==sessionOwner)ReadFor(answer.AgentId,answer.Text);
    }
    bool InterceptSpeech(string text){
        if(App.Testing)return true;
        var agent=job.Entries.LastOrDefault(e=>e.AgentId!=""&&e.Text==text)?.AgentId;
        if(agent==null)return false;
        ReadFor(agent,text);return true;
    }
    void LocalRead(string text,string name){
        voice.Volume=state.Volume;voice.Rate=state.Rate;voice.VoiceName=name;voice.Speak(text);
    }
    async void ReadFor(string id,string text){
        if(App.Testing||closing)return;
        StopListening();StopPlayback();
        var selection=state.Sensory.Voices.GetValueOrDefault(id,"");
        var clean=text.Split("\nDESKTOP ",StringSplitOptions.None)[0].Trim();
        if(clean=="")return;
        using var cts=new CancellationTokenSource();
        speechSource=cts;
        try{
            speechPlaying=true;UpdateCallIcon();
            if(selection=="OpenAI Realtime"&&!state.Hardware.Private&&state.Agents.Any(a=>a.Id==id&&a.CloudAllowed)){
                var host=VoiceProfile();
                if(host==null)throw new Exception("Choose an OpenAI API connection in voice settings.");
                var script=clean[..Math.Min(1200,clean.Length)];
                if(!Ask($"Send the first {script.Length} characters of this reply to OpenAI for AI-generated speech?\n\nThis uses your API key for {host.Name}. Audio billing is separate from chat estimates."))return;
                if(state.Hardware.Private||cts.IsCancellationRequested)return;
                await ReadCloud(script,host,cts.Token);
            }else{
                LocalRead(clean,selection is "" or "OpenAI Realtime"?state.VoiceName:selection);
                await Task.Delay(180,cts.Token);
                while(voice.Speaking)await Task.Delay(160,cts.Token);
            }
        }catch(OperationCanceledException){}
        catch(Exception ex){if(!closing&&!cts.IsCancellationRequested)Alert(ex.Message);}
        finally{
            if(speechSource==cts){speechSource=null;speechPlaying=false;UpdateCallIcon();}
        }
    }
    FrameworkElement SensoryPage(){
        var prefs=state.Sensory;
        var body=Stack();
        void Draw(){
            body.Children.Clear();
            var c=body.Children;
            void Toggle(string name,bool on,Action<bool> set,string help){
                c.Add(Option(name,["Off","On"],on?"On":"Off",v=>{set(v=="On");Save();Draw();},help));
            }
            c.Add(T("Voice sessions",18,Ink,true,8));
            c.Add(T("Use the phone beside the microphone. Each call ends after 30 minutes or when you stop it. Click the phone during speech to interrupt and resume listening.",13,Soft,false,14));
            var wake=Input(prefs.Wake);wake.MaxLength=32;
            wake.TextChanged+=(_,_)=>{prefs.Wake=wake.Text;Later();};
            c.Add(Label("Wake phrase   ·   Start requests with this name, or leave blank to skip"));
            c.Add(wake.M(0,0,0,16));
            Toggle("Hands-free sending",prefs.HandsFree,v=>prefs.HandsFree=v,"Send accepted speech as text during a call. With this off, review the draft and press Send.");
            Toggle("Keep listening in the background",prefs.Background,v=>prefs.Background=v,"Requires a wake phrase. Audio recognition stays on this PC.");
            Toggle("Spoken progress",prefs.Progress,v=>prefs.Progress=v,"Report the number of agents still working on the open task once a minute.");
            c.Add(T("Agent voices",17,Ink,true,7));
            c.Add(T("Replies are AI-generated. Private mode and agents without cloud access always use a local voice.",13,Soft,false,12));
            var names=new[]{"Default","OpenAI Realtime"}.Concat(voice.Voices()).ToList();
            foreach(var a in state.Agents){
                var select=Pick(names,prefs.Voices.GetValueOrDefault(a.Id,"Default"));
                select.SelectionChanged+=(_,_)=>{
                    string name=select.SelectedItem as string??"Default";
                    if(name=="Default")prefs.Voices.Remove(a.Id);else prefs.Voices[a.Id]=name;
                    Save();
                };
                var label=Clip(a.Name,13,Ink,true);label.Width=110;
                c.Add(Dock(select,label,B("Test",()=>ReadFor(a.Id,"Hello, this is "+a.Name+" speaking.")).M(8)).M(0,0,0,8));
            }
            c.Add(CloudSettings(Draw));
            c.Add(T("Desktop sessions",17,Ink,true,14));
            c.Add(T("Allowed windows per agent",14,Ink,true,6));
            c.Add(T("Enter exact process names shown in Desktop, separated by commas. Leave blank to allow every process. Start menu launch buttons are for you.",13,Soft,false,12));
            foreach(var agent in state.Agents.Where(a=>a.DesktopAllowed)){
                var namesBox=Input(prefs.AllowedProcesses.GetValueOrDefault(agent.Id,""));namesBox.MaxLength=640;
                namesBox.TextChanged+=(_,_)=>{
                    if(namesBox.Text.Trim()=="")prefs.AllowedProcesses.Remove(agent.Id);
                    else prefs.AllowedProcesses[agent.Id]=namesBox.Text.Trim();
                    Later();
                };
                var caption=Clip(agent.Name,13,Ink,true);caption.Width=110;
                c.Add(Dock(namesBox,caption).M(0,0,0,9));
            }
            c.Add(Option("Live preview interval",["1 s","2 s","5 s","10 s"],prefs.Interval+" s",v=>{prefs.Interval=int.Parse(v.Split(' ')[0]);Save();Draw();},"Preview frames stay in memory. Choose one frame to attach to a request."));
            c.Add(Option("Guided action limit",["1","3","5","10"],prefs.Steps.ToString(),v=>{prefs.Steps=int.Parse(v);Save();Draw();},"Review each action and each new capture. The limit applies to one guided run."));
            c.Add(T("Ctrl + Alt + F12",15,Gold,true,5));
            c.Add(T(panicRegistered?"Global stop is active. It cancels running tasks, pauses scheduled work and ends voice and desktop sessions.":"Global shortcut unavailable. With RelayDesk focused, press Ctrl + Alt + F12 or use the stop button below.",13,Soft,false,12));
            c.Add(B("Stop all work",Panic,"warn"));
        }
        Draw();return body;
    }
}
