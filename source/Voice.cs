using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace RelayDesk;

/// <summary>Windows desktop SAPI only. Create, call and dispose on the UI thread.</summary>
public sealed class Voice : IDisposable
{
    private readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
    private object? speaker;
    private Dictation? active;
    private bool disposed;
    private int volume = 100;
    private int rate;
    private string appliedName = "";

    public int Volume { get => volume; set => volume = Math.Clamp(value, 0, 100); }
    public int Rate { get => rate; set => rate = Math.Clamp(value, -5, 5); }
    public string VoiceName { get; set; } = "";

    private static object Create(string name) =>
        Activator.CreateInstance(Type.GetTypeFromProgID("SAPI." + name, true)!)!;

    private static void Release(object? obj)
    {
        if (obj is null || !Marshal.IsComObject(obj)) return;
        try { Marshal.FinalReleaseComObject(obj); } catch (COMException) { }
    }

    // Read the token category directly so opening preferences does not need an
    // active playback device or make any sound.
    private static void VisitVoices(Func<string, object, bool> visit)
    {
        object? category = null, tokens = null;
        try
        {
            category = Create("SpObjectTokenCategory");
            ((dynamic)category).SetId(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Speech\Voices");
            tokens = ((dynamic)category).EnumerateTokens("", "");
            int count = ((dynamic)tokens).Count;
            for (int i = 0; i < count; i++)
            {
                object token = ((dynamic)tokens).Item(i);
                try
                {
                    string name = ((dynamic)token).GetDescription();
                    if (visit(name, token)) break;
                }
                finally { Release(token); }
            }
        }
        finally { Release(tokens); Release(category); }
    }

    public List<string> Voices()
    {
        ui.VerifyAccess();
        var names = new List<string>();
        try { VisitVoices((name, _) => { names.Add(name); return false; }); }
        catch { names.Clear(); }
        return names;
    }

    public void Speak(string text)
    {
        ui.VerifyAccess();
        ObjectDisposedException.ThrowIf(disposed, this);
        if (active != null || string.IsNullOrWhiteSpace(text)) return;
        try
        {
            if (speaker == null || appliedName != VoiceName)
            {
                Stop();
                Release(speaker);
                speaker = null;
                speaker = Create("SpVoice");
                if (!string.IsNullOrWhiteSpace(VoiceName))
                {
                    VisitVoices((name, token) =>
                    {
                        if (!string.Equals(VoiceName, name, StringComparison.OrdinalIgnoreCase)) return false;
                        ((dynamic)speaker).Voice = token;
                        return true;
                    });
                }
                appliedName = VoiceName;
            }
            ((dynamic)speaker).Volume = Volume;
            ((dynamic)speaker).Rate = Rate;
            // Async, purge previous speech, never parse model output as SAPI markup.
            ((dynamic)speaker).Speak(text, 1 | 2 | 16);
        }
        catch (Exception ex)
        {
            Release(speaker);
            speaker = null;
            throw new InvalidOperationException(
                "Check your audio output and install a desktop voice in Windows Settings → Time & language → Speech.", ex);
        }
    }

    public void Stop()
    {
        ui.VerifyAccess();
        if (speaker == null) return;
        try { ((dynamic)speaker).Speak("", 1 | 2 | 16); }
        catch { Release(speaker); speaker = null; }
    }

    // Query the asynchronous SAPI queue on its owning thread.
    public bool Speaking {
        get {
            ui.VerifyAccess();
            try { return speaker!=null && !((dynamic)speaker).WaitUntilDone(0); }
            catch { return false; }
        }
    }
    public bool Listening => active != null;

    public void Listen(Action<string> recognized, Action<string> error)
    {
        ui.VerifyAccess();
        ObjectDisposedException.ThrowIf(disposed, this);
        CancelListening();
        Stop();
        var session = new Dictation();
        active = session;
        session.Start((phrase, problem) => ui.InvokeAsync(() =>
        {
            if (active != session) return; // cancelled or superseded
            active = null;
            if (problem != null) error(problem);
            else recognized(phrase!);
        }));
    }

    public void CancelListening()
    {
        ui.VerifyAccess();
        var session = active;
        active = null;
        session?.Cancel();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        CancelListening();
        Stop();
        Release(speaker);
        speaker = null;
    }

    // Use a private recognizer, never changing or stopping a shared Windows session.
    // COM events and teardown stay on the worker STA, even during UI cancellation.
    private sealed class Dictation
    {
        private static readonly Guid Events = new("7B8FCB42-0E9D-4F00-A048-7B04D6179D3D");
        private const int Recognition = 7; // DISPID_SRCERecognition
        private const string Setup = "Check desktop microphone access in Windows Settings → Privacy & security → Microphone, and install Speech for your language. You can also type your prompt.";
        private volatile Dispatcher? worker;
        private volatile bool cancelled;

        internal void Start(Action<string?, string?> complete)
        {
            var thread = new Thread(() => Run(complete)) { IsBackground = true, Name = "RelayDesk dictation" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        internal void Cancel()
        {
            cancelled = true;
            worker?.BeginInvokeShutdown(DispatcherPriority.Send);
        }

        private void Run(Action<string?, string?> complete)
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            worker = dispatcher;
            object? context = null, engine = null, category = null, input = null, grammar = null;
            string? phrase = null, problem = null;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(25) };
            timer.Tick += (_, _) => dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);

            void OnRecognition(int stream, object position, int type, object result)
            {
                if (cancelled || phrase != null) return;
                try
                {
                    string text = ((dynamic)result).PhraseInfo.GetText();
                    if (string.IsNullOrWhiteSpace(text)) return;
                    phrase = text.Trim();
                }
                catch { problem = Setup; }
                dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
            }
            Action<int, object, int, object> handler = OnRecognition;
            bool subscribed = false;
            try
            {
                if (cancelled) return;
                category = Create("SpObjectTokenCategory");
                ((dynamic)category).SetId(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Speech\AudioInput");
                string device = ((dynamic)category).Default;
                input = Create("SpObjectToken");
                ((dynamic)input).SetId(device);
                context = Create("SpInProcRecoContext");
                engine = ((dynamic)context).Recognizer;
                ((dynamic)engine).AudioInput = input;
                ((dynamic)context).EventInterests = 1 << 4; // SRERecognition
                grammar = ((dynamic)context).CreateGrammar(1);
                ((dynamic)grammar).DictationLoad("", 0);
                ComEventsHelper.Combine(context, Events, Recognition, handler);
                subscribed = true;
                if (cancelled) return;
                ((dynamic)grammar).DictationSetState(1);
                timer.Start();
                Dispatcher.Run();
            }
            catch (COMException ex) when (ex.HResult == unchecked((int)0x8004503A))
            {
                problem = "Windows could not find a default speech device. Select a microphone under Settings → System → Sound and check your installed speech language.";
            }
            catch (Exception ex) { problem = $"{Setup} (0x{ex.HResult:X8})"; }
            finally
            {
                timer.Stop();
                worker = null;
                if (engine != null) try { ((dynamic)engine).State = 3; } catch { } // inactive, purge audio
                if (grammar != null) try { ((dynamic)grammar).DictationSetState(0); } catch { }
                if (subscribed) try { ComEventsHelper.Remove(context!, Events, Recognition, handler); } catch { }
                Release(grammar);
                Release(context);
                Release(engine);
                Release(input);
                Release(category);
            }
            if (cancelled) return;
            if (phrase == null) problem ??= "No speech detected in 25 seconds. Check your microphone or type a prompt.";
            complete(phrase, problem);
        }
    }
}
