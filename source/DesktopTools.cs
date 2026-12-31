using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RelayDesk;

public record AppWindow(long Handle, string Title, string Process);
public record InstalledApp(string Name, string Id);

/// <summary>Windows desktop primitives. The caller owns confirmation and model access.</summary>
public static class DesktopTools
{
    private static readonly object InputLock = new();
    private static readonly SemaphoreSlim CaptureSlot = new(1);
    private static readonly object WindowLock = new();
    private static readonly Dictionary<nint, uint> WindowOwners = new();
    private static readonly HashSet<string> ShellClasses = new(StringComparer.OrdinalIgnoreCase)
        { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Shell_TrayNotifyWnd" };

    public static List<AppWindow> Windows()
    {
        var result = new List<AppWindow>();
        var owners = new Dictionary<nint, uint>();
        EnumWindows((h, _) =>
        {
            if (!Eligible(h, out uint pid)) return true;
            var title = new StringBuilder(1024);
            if (GetWindowText(h, title, title.Capacity) == 0) return true;
            var name = title.ToString().Trim();
            if (name.Length == 0) return true;
            string processName;
            try
            {
                using var process = Process.GetProcessById((int)pid);
                processName = process.ProcessName;
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
            {
                // Some apps expose a valid top-level window but restrict process metadata.
                if (GetWindowThreadProcessId(h, out var current) == 0 || current != pid) return true;
                processName = $"PID {pid}";
            }
            owners[h] = pid;
            result.Add(new((long)h, name, processName));
            return true;
        }, 0);
        lock (WindowLock)
        {
            WindowOwners.Clear();
            foreach (var pair in owners) WindowOwners.Add(pair.Key, pair.Value);
        }
        return result;
    }

    private static bool Eligible(nint h, out uint pid)
    {
        GetWindowThreadProcessId(h, out pid);
        if (pid == 0 || pid == Environment.ProcessId || !IsWindowVisible(h) || GetAncestor(h, 2) != h)
            return false;
        if (DwmGetWindowAttribute(h, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
            return false;
        var cls = new StringBuilder(256);
        return GetClassName(h, cls, cls.Capacity) != 0 && !ShellClasses.Contains(cls.ToString());
    }

    private static nint Target(long handle)
    {
        var h = checked((nint)handle);
        if (Eligible(h, out uint pid))
        {
            lock (WindowLock)
                if (WindowOwners.TryGetValue(h, out uint owner) && owner == pid) return h;
        }
        throw new InvalidOperationException("The target window changed or closed. Refresh and select it again.");
    }

    // The Shell's virtual AppsFolder covers registered Win32 and packaged applications.
    // Use a fresh enumeration for launches. No caller-supplied command, path or arguments run.
    public static List<InstalledApp> Apps() => StartMenu(null);
    public static void Launch(InstalledApp app) => StartMenu(app ?? throw new ArgumentNullException(nameof(app)));

    private static List<InstalledApp> StartMenu(InstalledApp? selected)
    {
        var completion = new TaskCompletionSource<List<InstalledApp>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() =>
        {
            try { completion.SetResult(ReadFolder(selected)); }
            catch (Exception e) { completion.SetException(e); }
        }) { IsBackground = true, Name = "RelayDesk Start menu" };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        return completion.Task.GetAwaiter().GetResult();
    }

    private static List<InstalledApp> ReadFolder(InstalledApp? selected)
    {
        var list = new List<InstalledApp>();
        dynamic? shell = null, folder = null, items = null;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true)!);
            folder = shell!.NameSpace("shell:AppsFolder") ?? throw new InvalidOperationException("Windows Start menu unavailable.");
            items = folder.Items();
            int count = items.Count;
            for (int i = 0; i < count; i++)
            {
                dynamic? item = null;
                try
                {
                    item = items.Item(i);
                    if (item is null) continue;
                    string? title = item.Name;
                    string? id = item.Path;
                    if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(id)) continue;
                    var app = new InstalledApp(title, id);
                    if (selected is null) list.Add(app);
                    else if (app == selected)
                    {
                        item.InvokeVerb();
                        return list;
                    }
                }
                catch (COMException) when (selected is null) { /* Unavailable shortcut. */ }
                finally { Release(item); }
            }
            if (selected is not null) throw new InvalidOperationException("App no longer listed in Start. Refresh and choose again.");
            return list.Distinct().OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        finally { Release(items); Release(folder); Release(shell); }
    }

    private static void Release(object? value)
    {
        if (value != null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
    }

    public static void Focus(long handle)
    {
        lock (InputLock)
        {
            var h = Target(handle);
            if (IsIconic(h)) ShowWindowAsync(h, 9); // SW_RESTORE
            if (GetForegroundWindow() != h) SetForegroundWindow(h);
            for (int i = 0; i < 30 && (GetForegroundWindow() != h || IsIconic(h)); i++) Thread.Sleep(15);
            CheckForeground(h);
        }
    }

    private static void CheckForeground(nint h)
    {
        if (Target((long)h) != GetForegroundWindow() || IsIconic(h))
            throw new InvalidOperationException("Windows did not keep the selected app in front. Bring it to the foreground and try again.");
    }

    // PrintWindow asks only the selected window to draw. Never fall back to copying
    // the screen, which could accidentally include other apps or notifications.
    public static byte[] Capture(long handle)
    {
        Target(handle);
        if (!CaptureSlot.Wait(0)) throw new InvalidOperationException("A capture is still in progress. Please retry.");
        return Task.Run(() =>
        {
            try { return CapturePng(handle); }
            finally { CaptureSlot.Release(); }
        }).WaitAsync(TimeSpan.FromSeconds(8)).GetAwaiter().GetResult();
    }

    private static byte[] CapturePng(long handle)
    {
        using var dpi = new PhysicalPixels();
        var h = Target(handle);
        var rect = Bounds(h);
        int w = rect.Right - rect.Left, ht = rect.Bottom - rect.Top;
        if (w > 16384 || ht > 16384 || (long)w * ht > 34_000_000)
            throw new InvalidOperationException("Resize the window before capturing it.");
        var info = new BitmapHeader { Size = 40, Width = w, Height = -ht, Planes = 1, BitCount = 32 };
        nint dc = CreateCompatibleDC(0), bitmap = 0, old = 0;
        try
        {
            if (dc == 0) throw new InvalidOperationException("No graphics device available.");
            bitmap = CreateDIBSection(dc, ref info, 0, out nint buffer, 0, 0);
            if (bitmap == 0 || buffer == 0 || (old = SelectObject(dc, bitmap)) == 0)
                throw new InvalidOperationException("Windows could not allocate a capture buffer.");
            bool TryRender(uint flags)
            {
                Target(handle);
                bool ok = PrintWindow(h, dc, flags);
                GdiFlush();
                Target(handle);
                return ok && !IsBlackFrame(buffer, w * ht);
            }
            // Prefer full compositor content. Classic Win32 apps sometimes only
            // draw when PrintWindow uses its ordinary, unflagged path.
            if (!TryRender(2) && !TryRender(0))
                throw new InvalidOperationException("The app returned a black frame. Make the window visible and retry. Some protected or GPU-rendered windows cannot be captured.");
            BitmapSource image = BitmapSource.Create(w, ht, 96, 96, PixelFormats.Bgr32, null, buffer, w * ht * 4, w * 4);
            double scale = 1920d / Math.Max(w, ht);
            if (scale < 1) image = new TransformedBitmap(image, new ScaleTransform(scale, scale));
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            using var stream = new MemoryStream();
            png.Save(stream);
            return stream.ToArray();
        }
        finally
        {
            if (old != 0) SelectObject(dc, old);
            if (bitmap != 0) DeleteObject(bitmap);
            if (dc != 0) DeleteDC(dc);
        }
    }

    // PrintWindow can report success even when the application drew nothing.
    private static bool IsBlackFrame(nint buffer, int pixels)
    {
        var block = new int[4096];
        for (int start = 0; start < pixels; start += block.Length)
        {
            int count = Math.Min(block.Length, pixels - start);
            Marshal.Copy(buffer + start * 4, block, 0, count);
            for (int i = 0; i < count; i++)
                if ((block[i] & 0x00ffffff) != 0) return false;
        }
        return true;
    }

    private static Rect Bounds(nint h)
    {
        if (IsIconic(h) || IsHungAppWindow(h) || !GetWindowRect(h, out var r) || r.Right <= r.Left || r.Bottom <= r.Top)
            throw new InvalidOperationException("Restore the app and wait for it to respond.");
        return r;
    }

    public static void Click(long handle, double x, double y)
    {
        if (!(x >= 0 && x <= 1 && y >= 0 && y <= 1))
            throw new ArgumentException("Click coordinates must be between 0 and 1.");
        lock (InputLock)
        {
            using var dpi = new PhysicalPixels();
            Focus(handle);
            var h = Target(handle);
            var r = Bounds(h);
            var point = new Point { X = r.Left + (int)Math.Round((r.Right - r.Left - 1) * x),
                Y = r.Top + (int)Math.Round((r.Bottom - r.Top - 1) * y) };
            CheckReady(h);
            if (GetAncestor(WindowFromPoint(point), 2) != h || !SetCursorPos(point.X, point.Y))
                throw new InvalidOperationException("That point is hidden or outside the selected app.");
            CheckReady(h);
            if (!GetCursorPos(out var actual) || actual.X != point.X || actual.Y != point.Y ||
                GetAncestor(WindowFromPoint(actual), 2) != h || !Bounds(h).Equals(r))
                throw new InvalidOperationException("The cursor or window moved. Capture it again.");
            Send(h, [Mouse(2), Mouse(4)]); // left down/up
        }
    }

    public static void TypeText(long handle, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length is 0 or > 4096 || text.Any(char.IsControl))
            throw new ArgumentException("Use 1–4096 printable characters on one line. Send Enter or Tab separately.");
        var inputs = new Input[text.Length * 2];
        for (int i = 0; i < text.Length; i++)
        {
            inputs[i * 2] = Key(0, text[i], 4);     // KEYEVENTF_UNICODE
            inputs[i * 2 + 1] = Key(0, text[i], 6);
        }
        lock (InputLock)
        {
            Focus(handle);
            Send(Target(handle), inputs);
        }
    }

    public static void Press(long handle, string key)
    {
        ushort vk = key?.ToLowerInvariant() switch
        {
            "enter" => 13, "tab" => 9, "escape" => 27, "backspace" => 8, "space" => 32,
            "left" or "arrowleft" => 37, "up" or "arrowup" => 38,
            "right" or "arrowright" => 39, "down" or "arrowdown" => 40,
            _ => throw new ArgumentException("Use Enter, Tab, Escape, Backspace, Space, Left, Up, Right or Down.")
        };
        uint flags = vk is >= 37 and <= 40 ? 1u : 0;
        lock (InputLock)
        {
            Focus(handle);
            Send(Target(handle), [Key(vk, 0, flags), Key(vk, 0, flags | 2)]);
        }
    }

    private static void CheckReady(nint h)
    {
        foreach (int key in new[] { 1, 2, 4, 16, 17, 18, 91, 92 })
            if ((GetAsyncKeyState(key) & 0x8000) != 0)
                throw new InvalidOperationException("Release modifier keys and mouse buttons before sending input.");
        CheckForeground(h);
    }

    private static void Send(nint h, Input[] inputs)
    {
        CheckReady(h);
        if (SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>()) != inputs.Length)
            throw new InvalidOperationException("Windows blocked some or all input. Check the target before retrying.");
    }

    private static Input Mouse(uint flags) => new() { Data = new() { Mouse = new() { Flags = flags } } };
    private static Input Key(ushort vk, ushort scan, uint flags) => new()
        { Type = 1, Data = new() { Keyboard = new() { Vk = vk, Scan = scan, Flags = flags } } };

    private readonly struct PhysicalPixels : IDisposable
    {
        private readonly nint previous;
        public PhysicalPixels() => previous = SetThreadDpiAwarenessContext(-4);
        public void Dispose() { if (previous != 0) SetThreadDpiAwarenessContext(previous); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct BitmapHeader
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitCount;
        public uint Compression, SizeImage;
        public int Xppm, Yppm;
        public uint ClrUsed, ClrImportant;
    }
    [StructLayout(LayoutKind.Sequential)] private struct Input { public uint Type; public InputData Data; }
    [StructLayout(LayoutKind.Explicit)] private struct InputData
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeyInput Keyboard;
    }
    [StructLayout(LayoutKind.Sequential)] private struct MouseInput
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public nuint Extra;
    }
    [StructLayout(LayoutKind.Sequential)] private struct KeyInput
    {
        public ushort Vk, Scan;
        public uint Flags, Time;
        public nuint Extra;
    }
    private delegate bool WindowCallback(nint h, nint state);
    private const string User = "user32.dll", Gdi = "gdi32.dll";
    [DllImport(User)] private static extern bool EnumWindows(WindowCallback callback, nint state);
    [DllImport(User)] private static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport(User)] private static extern bool IsWindowVisible(nint h);
    [DllImport(User)] private static extern bool IsIconic(nint h);
    [DllImport(User)] private static extern bool IsHungAppWindow(nint h);
    [DllImport(User, CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint h, StringBuilder text, int count);
    [DllImport(User, CharSet = CharSet.Unicode)] private static extern int GetClassName(nint h, StringBuilder text, int count);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint h, int attr, out int result, int size);
    [DllImport(User)] private static extern nint GetAncestor(nint h, uint flags);
    [DllImport(User)] private static extern bool ShowWindowAsync(nint h, int cmd);
    [DllImport(User)] private static extern bool SetForegroundWindow(nint h);
    [DllImport(User)] private static extern nint GetForegroundWindow();
    [DllImport(User)] private static extern bool GetWindowRect(nint h, out Rect rect);
    [DllImport(User)] private static extern bool PrintWindow(nint h, nint dc, uint flags);
    [DllImport(User)] private static extern nint SetThreadDpiAwarenessContext(nint context);
    [DllImport(User)] private static extern nint WindowFromPoint(Point point);
    [DllImport(User)] private static extern bool SetCursorPos(int x, int y);
    [DllImport(User)] private static extern bool GetCursorPos(out Point p);
    [DllImport(User)] private static extern short GetAsyncKeyState(int key);
    [DllImport(User)] private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport(Gdi)] private static extern nint CreateCompatibleDC(nint source);
    [DllImport(Gdi)] private static extern nint CreateDIBSection(nint dc, ref BitmapHeader info, uint mode, out nint bits, nint section, uint offset);
    [DllImport(Gdi)] private static extern nint SelectObject(nint dc, nint obj);
    [DllImport(Gdi)] private static extern bool DeleteObject(nint obj);
    [DllImport(Gdi)] private static extern bool DeleteDC(nint dc);
    [DllImport(Gdi)] private static extern bool GdiFlush();
}
