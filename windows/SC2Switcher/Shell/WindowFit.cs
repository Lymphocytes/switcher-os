using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SC2Switcher.Shell;

/// <summary>
/// Console-style window handling for programs (never games, windowed or not). The first time a program's window comes
/// to the front it's made full screen with no border (its old size and border are remembered, so turning this off puts
/// every window back). Dialog boxes and other windows that can't be resized are left at their size. Also notices when you close the last
/// app and only the bare desktop is left, so Home can come back.
/// </summary>
internal static class WindowFit
{
    sealed record Saved(long Style, long ExStyle, RECT Rect, bool Maximized);
    static readonly Dictionary<IntPtr, Saved> _fitted = new();
    static readonly HashSet<IntPtr> _seen = new();
    static Engine? _engine;
    static WinEventProc? _proc; // keep the delegate alive
    static IntPtr _hook;
    static readonly System.Windows.Forms.Timer _later = new() { Interval = 450 };
    static IntPtr _pending;

    /// <summary>Raised (on the UI thread) when the plain desktop ends up in front, e.g. after closing the last app.</summary>
    public static event Action? DesktopInFront;

    static readonly string[] Skip =
    {
        "explorer", "ApplicationFrameHost", "TextInputHost", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "LockApp",
        "SC2Switcher", "SwitcherBrowser", "brave", "steam", "steamwebhelper", "LosslessScaling", "osk", "TabTip", "Taskmgr", "mmc",
        "SystemSettings", "WindowsTerminal", "conhost", "powershell", "cmd", "claude", "Claude", "Magnify", "Narrator",
    };

    /// <summary>The last program window you were in (not ours, not Windows' own pop-ups), for the controller menu.</summary>
    public static IntPtr LastApp;
    static IntPtr _prevFg;
    static WinEventProc? _showProc;
    static IntPtr _showHook;
    static readonly Dictionary<IntPtr, long> _opening = new();
    static readonly HashSet<IntPtr> _focused = new();
    static readonly System.Windows.Forms.Timer _openTick = new() { Interval = 120 };

    public static void Start(Engine engine)
    {
        _engine = engine;
        _proc = OnEvent;
        _hook = SetWinEventHook(3 /*EVENT_SYSTEM_FOREGROUND*/, 3, IntPtr.Zero, _proc, 0, 0, 0 /*OUTOFCONTEXT*/);
        _later.Tick += (_, _) => { _later.Stop(); var h = _pending; _pending = IntPtr.Zero; Consider(h); };
        _showProc = OnShow;
        _showHook = SetWinEventHook(0x8002 /*EVENT_OBJECT_SHOW*/, 0x8003 /*EVENT_OBJECT_HIDE*/, IntPtr.Zero, _showProc, 0, 0, 0);
        _openTick.Tick += (_, _) => OpeningTick();
    }

    static void OnEvent(IntPtr hook, uint ev, IntPtr h, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != 0 || h == IntPtr.Zero) return;
        Track(h);
        // let the window finish appearing (and the app size itself) first
        _pending = h; _later.Stop(); _later.Start();
    }

    static string ProcName(IntPtr h, out uint pid)
    {
        GetWindowThreadProcessId(h, out pid);
        try { using var p = Process.GetProcessById((int)pid); return p.ProcessName; } catch { return ""; }
    }

    /// <summary>No window at all has the keyboard.</summary>
    public static bool NobodyInFront => GetForegroundWindow() == IntPtr.Zero;

    /// <summary>The hidden desktop has the keyboard.</summary>
    public static bool DesktopHasKeys => HiddenDesktopRule.IsDesktop(ClassName(GetForegroundWindow()));

    /// <summary>The window you were in gets the keyboard again. False when it's gone.</summary>
    public static bool GiveBack()
    {
        var h = _prevFg;
        if (h == IntPtr.Zero || !IsWindow(h) || !IsWindowVisible(h) || ClassName(h) is "Progman" or "WorkerW" or "Shell_TrayWnd") return false;
        Program.Trace("nothing in front after the lock screen: back to where you were");
        Foreground.Bring(h);
        return true;
    }

    /// <summary>Remembers the program you're in. A Windows notification pop-up that grabs the keyboard gives it back
    /// to where you were, so the mouse, keyboard and controller keep working there.</summary>
    static void Track(IntPtr h)
    {
        var name = ProcName(h, out uint pid);
        if (name == "ShellExperienceHost")
        {
            var back = _prevFg;
            if (back == IntPtr.Zero || !IsWindow(back)) return;
            var t = new System.Windows.Forms.Timer { Interval = 400 };
            t.Tick += (_, _) =>
            {
                t.Stop(); t.Dispose();
                if (GetForegroundWindow() == h && IsWindow(back) && IsWindowVisible(back)) { Program.Trace("notification took the focus: giving it back"); Foreground.Bring(back); }
            };
            t.Start();
            return;
        }
        if (name is "" or "TextInputHost" or "StartMenuExperienceHost" or "SearchHost" or "LockApp") return;
        _prevFg = h;
        if (!BareDesktop(ClassName(h))) _ours = pid == Environment.ProcessId ? h : IntPtr.Zero;
        if (pid != Environment.ProcessId && ClassName(h) is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")) LastApp = h;
    }

    // ------------------------------------------------------------------ bring new windows to the front

    static void OnShow(IntPtr hook, uint ev, IntPtr h, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != 0 || h == IntPtr.Zero) return;
        if (ev == 0x8003) { if (_focused.Remove(h)) { if (_back.Count > 400) _back.Clear(); _back.Add(h); } return; } // an app going to the tray: it may come back
        if (_focused.Contains(h)) return;
        if (GetAncestor(h, 2 /*GA_ROOT*/) != h) return;
        lock (_opening) _opening[h] = Environment.TickCount64 + 350;
        if (!_openTick.Enabled) _openTick.Start();
    }

    /// <summary>A program or dialog box that just opened comes to the front, so you can use it straight away.
    /// Not games, not Windows' own pop-ups, and never over a game you're playing (unless it's that game's own box).</summary>
    static void OpeningTick()
    {
        List<IntPtr> due;
        long now = Environment.TickCount64;
        lock (_opening)
        {
            due = _opening.Where(kv => kv.Value <= now).Select(kv => kv.Key).ToList();
            foreach (var d in due) _opening.Remove(d);
            if (_opening.Count == 0) _openTick.Stop();
        }
        if (_engine?.InGameMode != true) return; // on the normal desktop, Windows decides what comes to the front
        foreach (var h in due)
        {
            if (!IsWindow(h) || !IsWindowVisible(h) || GetForegroundWindow() == h) { _looks.Remove(h); continue; }
            var cls = ClassName(h);
            var kind = Kind(h, cls);
            if (kind == WinKind.None)
            {
                // No title bar: only an app you just opened that fills the screen, while Home is still in front of it.
                if (!CouldFillScreen(h, cls)) { _looks.Remove(h); continue; }
                if (CoversScreen(h)) { _looks.Remove(h); BringOpened(h, cls); continue; }
                // it may only become full screen a moment after it appears
                int n = _looks.GetValueOrDefault(h) + 1;
                if (n > 6) { _looks.Remove(h); continue; }
                _looks[h] = n;
                lock (_opening) _opening[h] = now + 500;
                _openTick.Start();
                continue;
            }
            _looks.Remove(h);
            var name = ProcName(h, out uint pid);
            if (pid == Environment.ProcessId || name.Length == 0 || Skip.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
            string path = ""; try { using var p = Process.GetProcessById((int)pid); path = p.MainModule?.FileName ?? ""; } catch { }
            if (IsGame(path)) continue;
            // An app coming back with a window you had before: only when you just opened it from one of our screens.
            if (_back.Remove(h) && !OpenedFromHere()) { _focused.Add(h); continue; }
            var fg = GetForegroundWindow();
            if (fg != IntPtr.Zero && IsGameWindow(fg)) { ProcName(fg, out uint fpid); if (fpid != pid) continue; }
            _focused.Add(h); if (_focused.Count > 400) _focused.Clear();
            Program.Trace($"opened: {name} [{cls}] {kind}, brought to the front");
            Foreground.Bring(h);
        }
    }

    /// <summary>Windows that went to the front once and were hidden since (an app that closes to the tray).</summary>
    static readonly HashSet<IntPtr> _back = new();

    /// <summary>You opened something in the last minute, and one of our own screens is still in front.</summary>
    public static bool OpenedFromHere()
    {
        if (Environment.TickCount64 - ShellMode.LastLaunch > 60_000) return false;
        GetWindowThreadProcessId(GetForegroundWindow(), out uint front);
        return front == Environment.ProcessId;
    }

    /// <summary>How many times a window with no title bar has been looked at while it might still turn full screen.</summary>
    static readonly Dictionary<IntPtr, int> _looks = new();

    /// <summary>A window with no title bar that may be the app you just opened: not a pop-up, tool window or click-through overlay,
    /// and one of our own screens is still in front, so nothing you're using is covered.</summary>
    static bool CouldFillScreen(IntPtr h, string cls)
    {
        if (!OpenedFromHere()) return false;
        if (IsIconic(h) || GetWindow(h, 4 /*GW_OWNER*/) != IntPtr.Zero) return false;
        if (cls is "Shell_TrayWnd" or "Progman" or "WorkerW" or "ConsoleWindowClass" or "Windows.UI.Core.CoreWindow" or "#32768" /*menus*/) return false;
        long st = GetWindowLongPtr(h, -16).ToInt64(), ex = GetWindowLongPtr(h, -20).ToInt64();
        return (st & 0x08000000 /*DISABLED*/) == 0 && (ex & (0x80 /*TOOLWINDOW*/ | 0x8000000 /*NOACTIVATE*/ | 0x20 /*TRANSPARENT*/)) == 0;
    }

    static void BringOpened(IntPtr h, string cls)
    {
        var name = ProcName(h, out uint pid);
        if (pid == Environment.ProcessId || name.Length == 0 || Skip.Contains(name, StringComparer.OrdinalIgnoreCase)) return;
        _focused.Add(h); if (_focused.Count > 400) _focused.Clear();
        Program.Trace($"opened: {name} [{cls}] full screen, brought to the front");
        Foreground.Bring(h);
    }

    /// <summary>The screen of ours that was in front last, not counting the desktop. Zero when it was another program.</summary>
    static IntPtr _ours;

    /// <summary>The desktop itself, or in game mode the hidden taskbar, which Explorer puts in front when it starts.</summary>
    static bool BareDesktop(string cls) => cls is "Progman" or "WorkerW" || cls == "Shell_TrayWnd" && _engine?.InGameMode == true;

    static void Consider(IntPtr h)
    {
        if (_engine == null || h == IntPtr.Zero || !IsWindow(h) || GetForegroundWindow() != h) return;
        var cls = ClassName(h);
        if (BareDesktop(cls))
        {
            // only when the bare desktop really stays in front: not for a moment while an app you just opened is starting
            // (then it's looked at again once that time is over: the app may have been closed already)
            bool ours = _engine.InGameMode && _ours != IntPtr.Zero && IsWindow(_ours) && IsWindowVisible(_ours) && !IsIconic(_ours);
            int wait = DesktopFrontRule.WaitMs(ours, Environment.TickCount64 - ShellMode.LastLaunch);
            if (wait == 0) { Program.Trace("desktop pushed itself in front: back to our screen"); Foreground.Bring(_ours); return; }
            var t = new System.Windows.Forms.Timer { Interval = wait };
            t.Tick += (_, _) =>
            {
                t.Stop(); t.Dispose();
                var f = GetForegroundWindow();
                if (BareDesktop(ClassName(f)) && Environment.TickCount64 - ShellMode.LastLaunch >= 10_000) { Program.Trace("desktop in front: back to Home"); DesktopInFront?.Invoke(); }
            };
            t.Start();
            return;
        }
        var cfg = _engine.Config;
        if (!cfg.AppsFullScreen || !_engine.InGameMode) return;
        if (_seen.Contains(h)) return; // only the first time: if you resize it yourself afterwards, it stays as you left it
        GetWindowThreadProcessId(h, out uint pid);
        if (pid == Environment.ProcessId) return;
        string name = "", path = "";
        try { using var p = Process.GetProcessById((int)pid); name = p.ProcessName; try { path = p.MainModule?.FileName ?? ""; } catch { } } catch { return; }
        if (Skip.Contains(name, StringComparer.OrdinalIgnoreCase)) return;
        // Installers, permission and sign-in prompts are left exactly as they are.
        if (name.Contains("setup", StringComparison.OrdinalIgnoreCase) || name.Contains("install", StringComparison.OrdinalIgnoreCase)
            || name is "msiexec" or "consent" or "CredentialUIBroker" or "UserAccountControlSettings" or "gh" or "git" || IsElevated(pid)) { _seen.Add(h); return; }
        if (IsGame(path)) { _seen.Add(h); return; } // games are left exactly as they are
        var kind = Kind(h, cls);
        if (kind == WinKind.None) return;
        _seen.Add(h);
        if (_seen.Count > 400) _seen.Clear();
        if (CoversScreen(h)) return;
        Program.Trace($"window: {name} [{cls}] {kind}");
        if (kind == WinKind.Resizable && !Config.Has(cfg.AppsNoFullScreen, name)) Fit(h);
    }

    enum WinKind { None, Resizable, Dialog }

    /// <summary>Whether a process runs as administrator (installers, tools you approved): those windows are left alone.</summary>
    static bool IsElevated(uint pid)
    {
        IntPtr p = OpenProcess(0x1000 /* QUERY_LIMITED_INFORMATION */, false, pid);
        if (p == IntPtr.Zero) return true;   // can't even look: treat as elevated
        try
        {
            if (!OpenProcessToken(p, 0x0008 /* TOKEN_QUERY */, out var t)) return true;
            try { return GetTokenInformation(t, 20 /* TokenElevation */, out int elevated, 4, out _) && elevated != 0; }
            finally { CloseHandle(t); }
        }
        finally { CloseHandle(p); }
    }
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [System.Runtime.InteropServices.DllImport("advapi32.dll")] static extern bool OpenProcessToken(IntPtr p, uint access, out IntPtr token);
    [System.Runtime.InteropServices.DllImport("advapi32.dll")] static extern bool GetTokenInformation(IntPtr t, int cls, out int value, int len, out int ret);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    /// <summary>
    /// Resizable: a normal program window with a title bar that can be resized (made full screen).
    /// Dialog: a dialog box or other titled window that can't be resized (scaled up instead).
    /// </summary>
    static WinKind Kind(IntPtr h, string cls)
    {
        if (!IsWindowVisible(h) || IsIconic(h)) return WinKind.None;
        if (cls is "Shell_TrayWnd" or "ConsoleWindowClass" or "Windows.UI.Core.CoreWindow" or "#32768" /*menus*/) return WinKind.None;
        long st = GetWindowLongPtr(h, -16).ToInt64(), ex = GetWindowLongPtr(h, -20).ToInt64();
        if ((ex & 0x80 /*TOOLWINDOW*/) != 0 || (ex & 0x8000000 /*NOACTIVATE*/) != 0) return WinKind.None;
        if ((st & 0x00C00000 /*CAPTION*/) != 0x00C00000) return WinKind.None; // pop-ups, splash screens, borderless (often games)
        GetWindowRect(h, out var r);
        int w = r.Right - r.Left, hh = r.Bottom - r.Top;
        bool owned = GetWindow(h, 4 /*GW_OWNER*/) != IntPtr.Zero;
        bool sizable = (st & 0x00040000 /*THICKFRAME*/) != 0;
        // dialog boxes: the standard dialog class, or a fixed-size window that belongs to another window
        if (cls == "#32770" || (owned && !sizable)) return w >= 200 && hh >= 100 ? WinKind.Dialog : WinKind.None;
        if (owned || !sizable) return WinKind.None; // other owned or fixed-size windows (launchers, players, tool panels) are left alone
        return w >= 300 && hh >= 200 ? WinKind.Resizable : WinKind.None;
    }

    static bool IsGame(string path)
    {
        if (path.Length == 0) return false;
        if (path.Contains(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase)) return true;
        if (_games == null) ReadGames();
        else if (Environment.TickCount64 - _gamesAt > 60_000) RefreshGames();
        return _games!.Any(g => path.StartsWith(g, StringComparison.OrdinalIgnoreCase));
    }
    static volatile List<string>? _games;
    static long _gamesAt;

    /// <summary>Reads the list of games again in the background: something is being opened, and it may be a game that was just added or installed.</summary>
    public static void RefreshGames() { if (_engine == null) return; _gamesAt = Environment.TickCount64; Task.Run(ReadGames); }

    static void ReadGames()
    {
        _gamesAt = Environment.TickCount64;
        try
        {
            _games = SC2Switcher.UI.GameLibrary.Load(_engine!.Config)
                .SelectMany(g => new[] { g.ExePath, g.Target, g.InstallDir }).Where(p => !string.IsNullOrEmpty(p)).Select(p => p!).ToList();
        }
        catch { _games ??= new(); }
    }

    static Rectangle ScreenOf(IntPtr h) => Screen.FromHandle(h).Bounds;

    static bool CoversScreen(IntPtr h)
    {
        GetWindowRect(h, out var r);
        var b = ScreenOf(h);
        return r.Left <= b.Left && r.Top <= b.Top && r.Right >= b.Right && r.Bottom >= b.Bottom;
    }

    /// <summary>Makes a window full screen with no border, remembering how it was.</summary>
    public static void Fit(IntPtr h)
    {
        if (_fitted.ContainsKey(h)) return;
        long st = GetWindowLongPtr(h, -16).ToInt64(), ex = GetWindowLongPtr(h, -20).ToInt64();
        GetWindowRect(h, out var r);
        bool max = IsZoomed(h);
        _fitted[h] = new Saved(st, ex, r, max);
        if (max) ShowWindow(h, 9 /*SW_RESTORE*/);
        SetWindowLongPtr(h, -16, new IntPtr(st & ~(0x00C00000L | 0x00040000L | 0x00020000L | 0x00010000L))); // caption, sizing frame, min/max boxes
        SetWindowLongPtr(h, -20, new IntPtr(ex & ~(0x1L | 0x200L | 0x20000L))); // dialog/client/static edges
        var b = ScreenOf(h);
        SetWindowPos(h, IntPtr.Zero, b.Left, b.Top, b.Width, b.Height, 0x0020 /*FRAMECHANGED*/ | 0x0004 /*NOZORDER*/ | 0x0040 /*SHOWWINDOW*/);
        Program.Trace($"window fit: {ClassName(h)}");
    }

    public static bool IsFitted(IntPtr h) => _fitted.ContainsKey(h) && (IsIconic(h) || CoversScreen(h)); // the corner browser is made small again by something else

    /// <summary>Whether a window belongs to a game (Steam game folder or a game in your library).</summary>
    public static bool IsGameWindow(IntPtr h)
    {
        GetWindowThreadProcessId(h, out uint pid);
        try { using var p = Process.GetProcessById((int)pid); return IsGame(p.MainModule?.FileName ?? ""); } catch { return false; }
    }

    /// <summary>Puts a window back the way it was before it was made full screen.</summary>
    public static void Unfit(IntPtr h)
    {
        if (!_fitted.Remove(h, out var s) || !IsWindow(h)) return;
        SetWindowLongPtr(h, -16, new IntPtr(s.Style));
        SetWindowLongPtr(h, -20, new IntPtr(s.ExStyle));
        SetWindowPos(h, IntPtr.Zero, s.Rect.Left, s.Rect.Top, s.Rect.Right - s.Rect.Left, s.Rect.Bottom - s.Rect.Top, 0x0020 | 0x0004);
        if (s.Maximized) ShowWindow(h, 3 /*SW_MAXIMIZE*/);
    }

    /// <summary>Turning the option off: every window goes back.</summary>
    public static void UnfitAll() { foreach (var h in _fitted.Keys.ToList()) Unfit(h); _seen.Clear(); }

    /// <summary>The window in front, full screen or back again (for the controller menu).</summary>
    public static void ToggleFit(IntPtr h)
    {
        if (IsFitted(h)) Unfit(h);
        else if (_fitted.ContainsKey(h)) { _fitted.Remove(h); Fit(h); }
        else if (IsWindow(h)) { _seen.Add(h); Fit(h); }
    }

    // ------------------------------------------------------------------ the old scaler

    /// <summary>
    /// Up to 1.2 small windows were scaled up with a Magpie copy bundled in the app's "magpie" folder. That's gone:
    /// a Magpie still running from that folder is closed. A Magpie you installed yourself, anywhere else, is left alone.
    /// </summary>
    public static void StopBundledMagpie()
    {
        var ours = Path.Combine(AppContext.BaseDirectory, "magpie") + Path.DirectorySeparatorChar;
        foreach (var p in Process.GetProcessesByName("Magpie"))
            try { var path = p.MainModule?.FileName ?? ""; if (path.StartsWith(ours, StringComparison.OrdinalIgnoreCase)) { p.Kill(); Program.Trace("closed the old bundled Magpie"); } }
            catch { }
            finally { p.Dispose(); }
    }

    static string ClassName(IntPtr h) { var sb = new System.Text.StringBuilder(128); GetClassName(h, sb, 128); return sb.ToString(); }

    // ------------------------------------------------------------------ interop
    delegate void WinEventProc(IntPtr hook, uint ev, IntPtr h, int idObject, int idChild, uint thread, uint time);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern IntPtr GetWindowLongPtr(IntPtr h, int idx);
    [DllImport("user32.dll")] static extern IntPtr SetWindowLongPtr(IntPtr h, int idx, IntPtr v);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int max);
}
