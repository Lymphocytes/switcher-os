using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SC2Switcher.UI;

public enum KeyboardKind { TouchKeyboard, ClassicOnScreenKeyboard, Controller }

/// <summary>
/// Pops up the keyboard whenever a text box gets focus, in any app and any controller mode, and hides it again when
/// focus leaves. Two checks: the classic text cursor (caret) that older apps use, and Windows UI Automation, which also
/// sees text boxes in browsers, Store apps, Steam and full-screen windows. Closing the keyboard with B keeps it closed
/// for that one field only. While it's open it follows you to the next field (Tab, or a page that moves on by itself). It only opens for a field you picked yourself: a mouse click, a tap or A on the controller
/// within 1.5 s before the field got focus. A program moving the focus into a text box (a sign-in window opening, say)
/// doesn't open it.
/// </summary>
internal sealed class AutoKeyboard : IDisposable
{
    readonly Engine _engine;
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 200 };
    string _lastKey = "";
    bool _lastText; volatile bool _weShowed;
    string? _dismissed;
    string? _picked;    // the field you clicked or selected: the keyboard may open for this one
    string _seenKey = "";
    long _handledPick = Environment.TickCount64; // closed with B: stay closed until focus moves to another field
    int _noTextPolls;
    Process? _osk;
    IntPtr _lastWindow;           // the window the last field was in
    KeyboardKind _shown;          // which keyboard was opened last: that's the one to close, whatever is chosen now
    long _shownAt; bool _seen;    // Windows' own keyboards: when it was asked for, and whether it has been on screen since
    bool _hiding;                 // we're closing it, not you
    int _menuPid, _elsewhere;     // opened from the controller menu: the program it's for, and how long another one has been in front
    readonly Thread _watch;
    volatile bool _stop;
    // written by the watcher thread
    volatile bool _uiaText;
    volatile int _uiaPid;
    volatile string _uiaKey = "";
    System.Drawing.Rectangle _uiaRect; // read and written under _rectLock
    readonly object _rectLock = new();

    static readonly string[] KeyboardHosts = { "TextInputHost", "TabTip", "osk", "ShellExperienceHost" };
    // with Steam in charge of the controller, Steam's own keyboard handles its windows
    static readonly string[] SteamProcs = { "steam", "steamwebhelper" };

    public AutoKeyboard(Engine engine)
    {
        _engine = engine;
        _timer.Tick += (_, _) => Poll();
        SC2Switcher.Shell.ControllerKeyboard.Instance!.Closed += () =>
        {
            // The browser controls open it too, so what counts is the field you're in, not who opened it.
            if (!_hiding && (_weShowed || _lastText)) _dismissed = _lastKey;
            _weShowed = false; _menuPid = 0;
        };
        // UI Automation off the UI thread, on one long-lived thread
        _watch = new Thread(() =>
        {
            long asked = 0;
            while (!_stop)
            {
                // Our own screens open the keyboard themselves, so nothing is asked while one of them is in front.
                GetWindowThreadProcessId(GetForegroundWindow(), out uint front);
                if (front == Environment.ProcessId) { _uiaText = false; _uiaPid = 0; }
                // Asking the app in front costs it a little time too. It's only asked often just after a click or A, or while the keyboard is up.
                else if (_engine.Config.AutoKeyboard && (_weShowed || SinceLastPick < 2500 || Environment.TickCount64 - asked >= 900))
                {
                    asked = Environment.TickCount64;
                    var (text, pid, key) = SC2Switcher.Shell.Uia.FocusInfo();
                    var r = SC2Switcher.Shell.Uia.LastFocusRect;
                    lock (_rectLock) _uiaRect = r;
                    _uiaPid = pid; _uiaKey = key; _uiaText = text;
                }
                Thread.Sleep(180);
            }
        }) { IsBackground = true, Name = "keyboard watcher" };
        _watch.SetApartmentState(ApartmentState.MTA);
        _watch.Start();
        _timer.Start();
    }

    /// <summary>
    /// Was this text box picked by you, after <paramref name="since"/> and in the last 1.5 s?
    /// A click (real mouse, or the controller's trackpad) counts only if it landed on the box itself, in the window
    /// the box is in: so a program you opened from Home, a desktop icon or Start doesn't count when it starts in a
    /// text box, nor does a web page that puts you in its search box after you clicked a link.
    /// A controller select without a click (A, in Xbox or PlayStation mode) counts only if that window was already in front.
    /// </summary>
    bool PickedFor(IntPtr fg, System.Drawing.Rectangle box, long since)
    {
        long now = Environment.TickCount64;
        long click = SC2Switcher.Native.KeyboardNav.LastClickAt, sel = _engine.LastSelectAt;
        bool clickNew = click > since && now - click < 1500, selNew = sel > since && now - sel < 1500;
        if (clickNew && (!selNew || click >= sel - 300))
        {
            if (SC2Switcher.Native.KeyboardNav.LastClickRoot != fg) return false;
            if (box.Width <= 0 || box.Height <= 0) return true;
            box.Inflate(6, 6);
            return box.Contains(SC2Switcher.Native.KeyboardNav.LastClickPoint);
        }
        // In keyboard & mouse modes A is a key (Space), not a pick: there, only a click on the box picks it.
        bool gamepad = _engine.Mode is Mode.Xbox or Mode.PlayStation;
        return gamepad && selNew && _engine.LastSelectWindow == fg;
    }

    long SinceLastPick => Environment.TickCount64 - Math.Max(SC2Switcher.Native.KeyboardNav.LastClickAt, _engine.LastSelectAt);
    bool Active => _engine.Config.AutoKeyboard;

    /// <summary>Controller menu > Keyboard: opens it for the app in front, whether or not it pops up by itself. It stays until B.</summary>
    public void OpenNow()
    {
        Program.Trace("keyboard: opened from the menu");
        if (IsVisible()) return;
        Show();
        GetWindowThreadProcessId(GetForegroundWindow(), out uint pid);
        _menuPid = (int)pid; _elsewhere = 0;
    }

    /// <summary>
    /// Closes what would otherwise be left on screen: a keyboard of another kind than the one in use now (another one was picked,
    /// or the controller went to Steam, which can't steer ours), and one opened from the menu once another program is in front.
    /// </summary>
    void CloseLeftovers()
    {
        var ours = SC2Switcher.Shell.ControllerKeyboard.Instance;
        if (!Controller && ours is { Visible: true }) { Program.Trace("keyboard: close (ours isn't in use now)"); Close(KeyboardKind.Controller); _weShowed = false; }
        if ((_weShowed || _menuPid != 0) && _shown != Kind) { Program.Trace("keyboard: close (another keyboard is in use now)"); Close(_shown); _weShowed = false; _menuPid = 0; }
        if (_menuPid == 0) return;
        if (!IsVisible()) { if (Environment.TickCount64 - _shownAt > 3000) _menuPid = 0; return; }
        GetWindowThreadProcessId(GetForegroundWindow(), out uint pid);
        bool same = pid == 0 || pid == _menuPid || pid != Environment.ProcessId && KeyboardHosts.Contains(SC2Switcher.Native.Win.ForegroundProcessName() ?? "", StringComparer.OrdinalIgnoreCase);
        _elsewhere = same ? 0 : _elsewhere + 1;
        if (_elsewhere >= 4) { Program.Trace("keyboard: close (another program is in front)"); _menuPid = 0; Hide(); }
    }

    /// <summary>
    /// Windows' own keyboards don't say when you close them. True while the one we asked for is still on its way;
    /// once it has been closed (or never came), this field is left alone like after B on ours.
    /// </summary>
    bool WindowsKeyboardGone(string key)
    {
        if (!_weShowed || Controller || key != _lastKey) return false;
        if (IsVisible()) { _seen = true; return false; }
        if (_seen || Environment.TickCount64 - _shownAt > 3000) { _dismissed = key; _weShowed = false; }
        return true;
    }
    /// <summary>Which keyboard to use. With the controller handed to Steam ("Off"), ours can't be steered, so it's Windows' touch keyboard.</summary>
    KeyboardKind Kind => _engine.Mode == Mode.Off && _engine.Config.KeyboardKind == KeyboardKind.Controller ? KeyboardKind.TouchKeyboard : _engine.Config.KeyboardKind;
    bool Controller => Kind == KeyboardKind.Controller;

    void Poll()
    {
        CloseLeftovers();
        if (!Active) { if (_weShowed) { Hide(); _weShowed = false; } _lastText = false; return; }
        var (text, key, box, fg) = FocusedText();
        // A new field got focus: was it picked by you just now?
        if (text && key != _seenKey) { _picked = PickedFor(fg, box, 0) ? key : null; _seenKey = key; Program.Trace("keyboard: text box " + key + (_picked != null ? " (picked by you)" : " (focus moved by itself: not opening)")); }
        if (!text) _seenKey = "";
        // A click or select since the last check, in the field you're in: it opens again, even after you closed it there
        // (a command window or a single text box keeps the same field forever, so closing it once used to keep it closed).
        long lastPick = Math.Max(SC2Switcher.Native.KeyboardNav.LastClickAt, _engine.LastSelectAt);
        if (lastPick > _handledPick)
        {
            // a click elsewhere (outside the box, or in another window) isn't a pick of this box
            if (text && PickedFor(fg, box, _handledPick)) { _picked = key; if (_dismissed == key) _dismissed = null; }
            _handledPick = lastPick;
        }
        if (_dismissed != null) { if (_dismissed != key) _dismissed = null; else text = false; }
        if (text && _picked != key && !(IsVisible() && (_lastKey == key || _weShowed && _lastWindow == fg))) text = false;
        if (text && WindowsKeyboardGone(key)) return;
        if (text)
        {
            _noTextPolls = 0;
            if (!IsVisible()) { Program.Trace("keyboard: open for " + key); Show(); _weShowed = true; }
            _lastKey = key; _lastWindow = fg;
        }
        else if (_lastText || _weShowed)
        {
            // Wait ~0.8 s before hiding, so moving between fields doesn't flicker the keyboard.
            if (++_noTextPolls >= 4 && _weShowed) { Program.Trace("keyboard: close (left the text box)"); Hide(); _weShowed = false; }
        }
        _lastText = text;
    }

    (bool, string, System.Drawing.Rectangle, IntPtr) FocusedText()
    {
        var fg = GetForegroundWindow();
        var (t, k, r) = FocusedText(fg);
        return (t, k, r, fg);
    }

    (bool, string, System.Drawing.Rectangle) FocusedText(IntPtr fg)
    {
        var none = System.Drawing.Rectangle.Empty;
        if (fg == IntPtr.Zero) return (false, "", none);
        uint tid = GetWindowThreadProcessId(fg, out uint pid);
        if (pid == Environment.ProcessId) return (false, "", none); // our own screens bring up the keyboard themselves
        string name = SC2Switcher.Native.Win.ForegroundProcessName() ?? "";
        if (KeyboardHosts.Contains(name, StringComparer.OrdinalIgnoreCase)) return (IsVisible(), _lastKey, none); // typing on the keyboard itself
        if (_engine.Mode == Mode.Off && SteamProcs.Contains(name, StringComparer.OrdinalIgnoreCase)) return (false, "", none);
        if (Config.Has(_engine.Config.AppsNoKeyboard, name)) return (false, "", none); // turned off for this app in the controller menu
        // 1) UI Automation: the focused element belongs to the app in front and is a text box
        if (_uiaText && _uiaPid != Environment.ProcessId && _uiaKey.Length > 0) { System.Drawing.Rectangle r; lock (_rectLock) r = _uiaRect; return (true, _uiaKey, r); }
        // 2) the classic caret
        var gti = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
        if (GetGUIThreadInfo(tid, ref gti) && gti.hwndCaret != IntPtr.Zero)
        {
            var r = GetWindowRect(gti.hwndFocus, out RECT wr) ? System.Drawing.Rectangle.FromLTRB(wr.Left, wr.Top, wr.Right, wr.Bottom) : none;
            return (true, "caret:" + fg + ":" + gti.hwndFocus, r);
        }
        return (false, "", none);
    }

    // ------------------------------------------------------------------ show / hide

    void Show()
    {
        _shown = Kind; _shownAt = Environment.TickCount64; _seen = false;
        if (Controller) { SC2Switcher.Shell.ControllerKeyboard.Instance?.Open("Type"); return; }
        if (Kind == KeyboardKind.ClassicOnScreenKeyboard)
        {
            try
            {
                if (Process.GetProcessesByName("osk").Length == 0)
                    _osk = Process.Start(new ProcessStartInfo("osk.exe") { UseShellExecute = true });
            }
            catch { }
            return;
        }
        ToggleTouch();
    }

    void Hide() => Close(Kind);

    void Close(KeyboardKind kind)
    {
        if (kind == KeyboardKind.Controller)
        {
            _weShowed = false; _hiding = true;
            try { SC2Switcher.Shell.ControllerKeyboard.Instance?.CloseKeyboard(); } finally { _hiding = false; }
            return;
        }
        if (kind == KeyboardKind.ClassicOnScreenKeyboard)
        {
            foreach (var p in Process.GetProcessesByName("osk")) try { p.Kill(); } catch { } finally { p.Dispose(); }
            _osk = null;
            return;
        }
        if (TouchKeyboardVisible()) ToggleTouch();
    }

    bool IsVisible()
    {
        if (Controller) return SC2Switcher.Shell.ControllerKeyboard.Instance is { Visible: true };
        if (Kind == KeyboardKind.ClassicOnScreenKeyboard)
            return Process.GetProcessesByName("osk").Length > 0;
        return TouchKeyboardVisible();
    }

    static void ToggleTouch()
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                var type = Type.GetTypeFromCLSID(new Guid("4ce576fa-83dc-4F88-951c-9d0782b4e376"));
                var tip = (ITipInvocation)Activator.CreateInstance(type!)!;
                tip.Toggle(GetDesktopWindow());
                Marshal.ReleaseComObject(tip);
                return;
            }
            catch
            {
                // The keyboard's broker isn't running yet: start it and try again.
                var tabtip = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles), @"microsoft shared\ink\TabTip.exe");
                try { if (File.Exists(tabtip)) Process.Start(new ProcessStartInfo(tabtip) { UseShellExecute = true }); } catch { }
                Thread.Sleep(400);
            }
        }
    }

    static bool TouchKeyboardVisible()
    {
        // Windows 10
        var h = FindWindow("IPTip_Main_Window", null);
        if (h != IntPtr.Zero)
        {
            long style = GetWindowLongPtr(h, -16).ToInt64();
            if (IsWindowVisible(h) && (style & 0x08000000) == 0) return true;
        }
        // Windows 11: the keyboard lives in TextInputHost.exe as a CoreWindow
        bool visible = false;
        EnumWindows((w, _) =>
        {
            var sb = new System.Text.StringBuilder(64);
            GetClassName(w, sb, 64);
            if (sb.ToString() != "Windows.UI.Core.CoreWindow" || !IsWindowVisible(w)) return true;
            GetWindowThreadProcessId(w, out uint pid);
            try { using var p = Process.GetProcessById((int)pid); if (p.ProcessName != "TextInputHost") return true; } catch { return true; }
            if (DwmGetWindowAttribute(w, 14, out int cloaked, 4) == 0 && cloaked != 0) return true;
            if (GetWindowRect(w, out var r) && r.Bottom - r.Top > 100) { visible = true; return false; }
            return true;
        }, IntPtr.Zero);
        return visible;
    }

    public void Dispose() { _stop = true; _timer.Dispose(); }

    // ------------------------------------------------------------------ interop
    [ComImport, Guid("37c994e7-432b-4834-a2f7-dce1f13b834b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ITipInvocation { void Toggle(IntPtr hwnd); }

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    struct GUITHREADINFO { public int cbSize, flags; public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret; public RECT rcCaret; }
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint tid, ref GUITHREADINFO info);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string? title);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetWindowLongPtr(IntPtr h, int idx);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int max);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
}
