using System.Runtime.InteropServices;
using SC2Switcher.Controller;
using SC2Switcher.Native;
using SC2Switcher.UI;

namespace SC2Switcher.Shell;

/// <summary>
/// Drives the real Brave browser with the controller, like Edge on Xbox:
/// left stick moves a big round cursor (it slows down over links), right stick scrolls,
/// A clicks (hold to drag), X right-clicks, B goes back, LB/RB switch tabs, Y types an address,
/// ≡ opens a new tab, ⧉ closes the tab, D-pad presses the arrow keys.
/// Clicking a text box brings up the controller keyboard.
/// Active whenever Brave is in front (unless that app is set to Keyboard &amp; mouse or Off).
/// </summary>
internal sealed class BraveMode : INavigable, IWantsSticks, IAppNav, IKnowsKeys, IRawKeys // raw keys: a real keyboard types in the browser as usual
{
    readonly Engine _engine;
    readonly System.Windows.Forms.Timer _watch = new() { Interval = 200 };
    readonly System.Windows.Forms.Timer _tick = new() { Interval = 10 };
    readonly BrowserCursor _cursor = new();
    readonly BrowserMenu _menu = new();
    readonly BrowserHints _hints = new();
    bool _holdA; // A or X was used somewhere else (a menu, the keyboard, resizing): don't let that same press click the page
    bool _active, _aDown, _xDown;
    double _px, _py, _wheelY, _wheelX;
    long _last;
    bool _overLink, _overText;
    string? _pendingText; // what the keyboard is typing into: "address" or "field"

    public bool NavOpen => _active;
    volatile IntPtr _browserFront; // the browser window that was in front at the last check
    public bool AppInFront => _browserFront != IntPtr.Zero && Win.GetForegroundWindow() == _browserFront;
    /// <summary>Only picking in the browser's menu makes a sound of ours; a click on a page doesn't.</summary>
    public bool Does(NavKey k) => k == NavKey.A && _menu.IsOpen;

    public BraveMode(Engine engine)
    {
        _engine = engine;
        _watch.Tick += (_, _) => Check();
        _tick.Tick += (_, _) => Tick();
        _watch.Start();
    }

    /// <summary>Our own browser (SwitcherBrowser.exe, next to this app). Used unless Settings picks Brave.</summary>
    public static string? SwitcherBrowserPath()
    {
        var p = Path.Combine(AppContext.BaseDirectory, "SwitcherBrowser.exe");
        return File.Exists(p) ? p : null;
    }

    /// <summary>The browser the Web browser tile opens: Switcher Browser, or Brave when chosen in Settings (or ours is missing).</summary>
    public string? BrowserPath() => _engine.Config.Browser == "Brave" && BravePath() is { } b ? b : SwitcherBrowserPath() ?? BravePath();

    /// <summary>Process names the browser controls (cursor, menu, picture in picture) work in.</summary>
    public static bool IsBrowser(string? name) => name != null && (name.Equals("brave", StringComparison.OrdinalIgnoreCase) || name.Equals("SwitcherBrowser", StringComparison.OrdinalIgnoreCase));
    static bool OwnInFront => string.Equals(Win.ForegroundProcessName(), "SwitcherBrowser", StringComparison.OrdinalIgnoreCase);
    static IEnumerable<System.Diagnostics.Process> BrowserProcs() => System.Diagnostics.Process.GetProcessesByName("SwitcherBrowser").Concat(System.Diagnostics.Process.GetProcessesByName("brave"));

    public static string? BravePath()
    {
        foreach (var p in new[]
        {
            Environment.ExpandEnvironmentVariables(@"%ProgramFiles%\BraveSoftware\Brave-Browser\Application\brave.exe"),
            Environment.ExpandEnvironmentVariables(@"%ProgramFiles(x86)%\BraveSoftware\Brave-Browser\Application\brave.exe"),
            Environment.ExpandEnvironmentVariables(@"%LocalAppData%\BraveSoftware\Brave-Browser\Application\brave.exe"),
        })
            if (File.Exists(p)) return p;
        return null;
    }

    /// <summary>Opens Brave (unelevated, through Explorer) and makes it full screen once it's in front.</summary>
    public void Launch() => Launch(null);

    /// <summary>Opens the browser; with a link or search words it opens those.</summary>
    public void Launch(string? url)
    {
        if (PipOpen) ClosePip();
        var path = BrowserPath();
        if (path == null) return;
        bool brave = path.EndsWith("brave.exe", StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(url))
        {
            if (brave && !url.Contains("://")) url = "https://search.brave.com/search?q=" + Uri.EscapeDataString(url);
            ShellMode.Launch(path, "\"" + url.Replace("\"", "") + "\"");
            _wantFullscreenUntil = brave ? Environment.TickCount64 + 15000 : 0; // Switcher Browser always fills the screen; F11 there hides its tabs
            ToFrontWhenThere(path);
            return;
        }
        var existing = System.Diagnostics.Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path)).Select(p => p.MainWindowHandle).FirstOrDefault(h => h != IntPtr.Zero);
        if (existing != IntPtr.Zero) Foreground.SwitchTo(existing);
        else { ShellMode.Launch(path); ToFrontWhenThere(path); }
        _wantFullscreenUntil = brave ? Environment.TickCount64 + 15000 : 0; // Switcher Browser always fills the screen; F11 there hides its tabs
    }

    /// <summary>
    /// A browser that was just started isn't the program that got your last press, so Windows may open its window behind Home.
    /// This waits for the window and brings it forward, but only while one of the switcher's own screens is still in front:
    /// if you've gone somewhere else in the meantime, nothing is moved.
    /// </summary>
    static void ToFrontWhenThere(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        Task.Run(async () =>
        {
            for (int i = 0; i < 48; i++)
            {
                await Task.Delay(250);
                try
                {
                    IntPtr h = IntPtr.Zero;
                    foreach (var p in System.Diagnostics.Process.GetProcessesByName(name)) { using (p) if (h == IntPtr.Zero && p.MainWindowHandle != IntPtr.Zero) h = p.MainWindowHandle; }
                    if (h == IntPtr.Zero) continue;
                    var front = Win.GetForegroundWindow();
                    if (front == h) return;
                    Win.GetWindowThreadProcessId(front, out uint pid);
                    if (front != IntPtr.Zero && pid != (uint)Environment.ProcessId) return;   // something else is in front now: leave it
                    Program.Trace("browser: opened behind Home, brought forward");
                    Foreground.SwitchTo(h);
                    await Task.Delay(600);
                    if (Win.GetForegroundWindow() == h) return;                               // else try again on the next round
                }
                catch { }
            }
        });
    }
    long _wantFullscreenUntil;

    // ------------------------------------------------------------------ picture in picture

    IntPtr _pipHwnd, _gameHwnd;
    int _pipCorner = 1; double _pipFrac = 0.36; bool _pipAdjust, _pipPinned = true;
    public bool PipPinned => _pipPinned;
    public bool PipMaxed => PipOpen && IsZoomed(_pipHwnd);
    public bool PipMinned => PipOpen && IsIconic(_pipHwnd);
    IntPtr ZOrder => _pipPinned ? Win.HWND_TOPMOST : new IntPtr(-2);

    public void PipTogglePin()
    {
        _pipPinned = !_pipPinned;
        if (!PipOpen) return;
        // While the menu is open the browser stays visible; it drops behind the game when the menu closes.
        Win.SetWindowPos(_pipHwnd, Win.HWND_TOPMOST, 0, 0, 0, 0, Win.SWP_NOMOVE | Win.SWP_NOSIZE | Win.SWP_NOACTIVATE);
    }

    /// <summary>Un-minimizes / un-maximizes the browser without taking focus from the game.</summary>
    void UnMinMaxQuietly()
    {
        if (!PipOpen) return;
        if (IsIconic(_pipHwnd)) ShowWindow(_pipHwnd, 4 /*SHOWNOACTIVATE*/);
        if (IsZoomed(_pipHwnd)) ShowWindow(_pipHwnd, 4);
        if (IsZoomed(_pipHwnd))
        {
            var fg = Win.GetForegroundWindow();
            ShowWindow(_pipHwnd, 9 /*RESTORE*/);
            if (fg != _pipHwnd && Win.GetForegroundWindow() == _pipHwnd && fg != IntPtr.Zero) Foreground.SwitchTo(fg);
        }
    }

    public void PipToggleMax()
    {
        if (!PipOpen) return;
        if (IsZoomed(_pipHwnd)) { UnMinMaxQuietly(); PlacePip(); }
        else
        {
            var fg = Win.GetForegroundWindow();
            ShowWindow(_pipHwnd, 3 /*MAXIMIZE*/); // Windows also brings it to the front: whoever had the controller gets it back
            if (fg != _pipHwnd && Win.GetForegroundWindow() == _pipHwnd && fg != IntPtr.Zero) Foreground.SwitchTo(fg);
            Win.SetWindowPos(_pipHwnd, ZOrder, 0, 0, 0, 0, Win.SWP_NOMOVE | Win.SWP_NOSIZE | Win.SWP_NOACTIVATE);
        }
    }

    public void PipToggleMin()
    {
        if (!PipOpen) return;
        if (IsIconic(_pipHwnd)) { UnMinMaxQuietly(); PlacePip(); Win.SetWindowPos(_pipHwnd, Win.HWND_TOPMOST, 0, 0, 0, 0, Win.SWP_NOMOVE | Win.SWP_NOSIZE | Win.SWP_NOACTIVATE); }
        else ShowWindow(_pipHwnd, 7 /*SHOWMINNOACTIVE*/);
    }

    /// <summary>Resize/move with the D-pad: takes control and turns on resize mode.</summary>
    public void PipStartAdjust()
    {
        if (!PipOpen) return;
        if (IsIconic(_pipHwnd) || IsZoomed(_pipHwnd)) { ShowWindow(_pipHwnd, 9); PlacePip(); }
        ControlPip();
        SetAdjust(true);
    }

    /// <summary>Controller menu opened: an unpinned browser comes up so you can see it while you manage it.</summary>
    public void OnMenuShown()
    {
        Win.GetWindowThreadProcessId(Win.GetForegroundWindow(), out uint pid);
        if (pid != Environment.ProcessId) _playing = PipOpen && !PipInFront;
        if (PipOpen && !_pipPinned && !IsIconic(_pipHwnd))
            Win.SetWindowPos(_pipHwnd, Win.HWND_TOPMOST, 0, 0, 0, 0, Win.SWP_NOMOVE | Win.SWP_NOSIZE | Win.SWP_NOACTIVATE | Win.SWP_SHOWWINDOW);
    }

    /// <summary>Controller menu closed: an unpinned browser goes back behind the game unless you're using it.</summary>
    bool _playing; // the menu was opened over the game, with the browser in the corner
    public void OnMenuHidden()
    {
        // When the menu goes away Windows picks what comes to the front, and after Maximize that's the browser. Put the game there first.
        if (_playing && PipOpen && System.Windows.Forms.Control.FromHandle(Win.GetForegroundWindow()) is SC2Switcher.UI.OverlayMenu && BackTo() is var to && to != IntPtr.Zero) Foreground.SwitchTo(to);
        _playing = false;
        if (!PipOpen || _pipPinned) return;
        var t = new System.Windows.Forms.Timer { Interval = 300 };
        t.Tick += (_, _) =>
        {
            t.Dispose();
            if (!PipOpen || _pipPinned || PipInFront) return;
            DropBehind();
        };
        t.Start();
    }

    /// <summary>Not on top any more, and behind the game.</summary>
    void DropBehind()
    {
        Win.SetWindowPos(_pipHwnd, new IntPtr(-2), 0, 0, 0, 0, Win.SWP_NOMOVE | Win.SWP_NOSIZE | Win.SWP_NOACTIVATE);
        Win.SetWindowPos(_pipHwnd, new IntPtr(1) /*BOTTOM*/, 0, 0, 0, 0, Win.SWP_NOMOVE | Win.SWP_NOSIZE | Win.SWP_NOACTIVATE);
    }

    public string DebugState => $"active={_active} pipOpen={PipOpen} pinned={_pipPinned} adjust={_pipAdjust} pipHwnd={_pipHwnd} rect={(PipOpen ? PipRect().ToString() : "-")} max={PipMaxed} min={PipMinned} game={_gameHwnd} lastApp={_lastApp}";
    public string PipCornerName => _pipCorner switch { 0 => "top left", 1 => "top right", 2 => "bottom right", _ => "bottom left" };
    public bool PipAdjusting => _pipAdjust; // corner: 0 top-left, 1 top-right, 2 bottom-right, 3 bottom-left; size: small/medium/large
    public bool PipOpen => _pipHwnd != IntPtr.Zero && IsWindow(_pipHwnd) && IsWindowVisible(_pipHwnd);
    IntPtr _lastApp;
    /// <summary>Remembers the last window of another app you were using (the game to hand the controller back to).</summary>
    void TrackLastApp()
    {
        var fg = Win.GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == _pipHwnd) return;
        Win.GetWindowThreadProcessId(fg, out uint pid);
        if (pid == Environment.ProcessId)
        {
            // Our own full-screen pages (Home, Files, Settings) count; the controller menu doesn't.
            if (System.Windows.Forms.Control.FromHandle(fg) is Form f && f is not SC2Switcher.UI.OverlayMenu && f.Visible && f.Width >= Screen.PrimaryScreen!.Bounds.Width * 0.9) _lastApp = fg;
            return;
        }
        if (Win.ForegroundProcessName() is not { } name || IsBrowser(name) || name is "explorer" or "ShellExperienceHost" or "TextInputHost") return;
        _lastApp = fg;
    }
    IntPtr GameFor(IntPtr fg)
    {
        Win.GetWindowThreadProcessId(fg, out uint pid);
        return pid == Environment.ProcessId || fg == _pipHwnd || BraveInFront() ? _lastApp : fg; // a browser is never the game
    }
    /// <summary>What gets the controller back: the last other thing you used, which may not be the game the corner was opened over.</summary>
    IntPtr BackTo() => _lastApp != IntPtr.Zero && _lastApp != _pipHwnd && IsWindow(_lastApp) ? _lastApp : _gameHwnd != _pipHwnd && IsWindow(_gameHwnd) ? _gameHwnd : IntPtr.Zero;

    /// <summary>After a restart of the switcher: the window under the corner browser is what you were playing.</summary>
    static IntPtr AppUnder(IntPtr h)
    {
        while ((h = GetWindow(h, 2 /*NEXT*/)) != IntPtr.Zero)
        {
            if (!IsWindowVisible(h) || IsIconic(h) || GetWindow(h, 4 /*OWNER*/) != IntPtr.Zero || (GetWindowLongPtr(h, -20).ToInt64() & 0x08000080 /*tool window, never active*/) != 0) continue;
            if (DwmGetWindowAttribute(h, 14 /*CLOAKED*/, out int cloaked, 4) == 0 && cloaked != 0) continue; // on another desktop, or a sleeping Store app
            if (!GetWindowRect(h, out var r) || r.R - r.L < 300 || r.B - r.T < 200) continue;
            Win.GetWindowThreadProcessId(h, out uint pid);
            if (pid == Environment.ProcessId) continue;
            try
            {
                using var p = System.Diagnostics.Process.GetProcessById((int)pid);
                if (!IsBrowser(p.ProcessName) && p.ProcessName is not ("explorer" or "ShellExperienceHost" or "TextInputHost" or "SearchHost" or "StartMenuExperienceHost")) return h;
            }
            catch { }
        }
        return IntPtr.Zero;
    }
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, int cmd);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int what, out int value, int size);

    bool PipInFront => PipOpen && Win.GetForegroundWindow() == _pipHwnd;

    static IntPtr BraveWindow() => BrowserProcs().Select(p => p.MainWindowHandle).FirstOrDefault(h => h != IntPtr.Zero);
    static IntPtr WindowOf(string exe) => System.Diagnostics.Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)).Select(p => p.MainWindowHandle).FirstOrDefault(h => h != IntPtr.Zero);

    /// <summary>The browser window for the corner: the one you're looking at, else the browser chosen in Settings, else the other one if it's open.</summary>
    IntPtr WindowForPip(IntPtr fg)
    {
        if (BraveInFront()) return fg;
        var h = BrowserPath() is { } path ? WindowOf(path) : IntPtr.Zero;
        return h != IntPtr.Zero ? h : BraveWindow();
    }

    /// <summary>Opens the browser as a small always-on-top window in a corner, over whatever you're playing, and gives it the controller.</summary>
    public void OpenPip()
    {
        var fg = Win.GetForegroundWindow();
        if (!PipOpen) { _gameHwnd = GameFor(fg); _pipPinned = true; } // a new corner starts on top of the game
        var h = WindowForPip(fg);
        if (h == IntPtr.Zero)
        {
            var path = BrowserPath();
            if (path == null) return;
            ShellMode.Launch(path);
            var ui = SynchronizationContext.Current;
            Task.Run(async () =>
            {
                for (int i = 0; i < 40; i++) { await Task.Delay(250); var w = WindowOf(path); if (w != IntPtr.Zero) { ui?.Post(_ => MakePip(w, true), null); return; } }
            });
            return;
        }
        MakePip(h, true);
    }

    void MakePip(IntPtr h, bool takeControl)
    {
        _pipHwnd = h;
        _pipBefore = Placement(h);
        if (IsZoomed(h) || IsIconic(h)) ShowWindow(h, 9 /*SW_RESTORE*/);
        Foreground.SwitchTo(h);
        if (Win.ForegroundIsFullscreen() && string.Equals(Win.ForegroundProcessName(), "brave", StringComparison.OrdinalIgnoreCase)) { Input.Combo(0x7A); Thread.Sleep(250); } // leave F11 full screen (Switcher Browser just gets smaller; F11 would hide its tabs)
        if (_pipBefore is { } b) { b.Normal = Placement(h)?.Normal ?? b.Normal; _pipBefore = b; } // its size outside full screen
        PlacePip();
        if (!takeControl) GiveBack();
    }

    Rectangle PipRect() { GetWindowRect(_pipHwnd, out var r); return new Rectangle(r.L, r.T, r.R - r.L, r.B - r.T); }
    [StructLayout(LayoutKind.Sequential)] struct WRECT { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out WRECT r);

    [StructLayout(LayoutKind.Sequential)] struct WPLACE { public int Size, Flags, Show; public Point Min, Max; public WRECT Normal; }
    [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr h, ref WPLACE p);
    [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr h, ref WPLACE p);
    static WPLACE? Placement(IntPtr h) { var p = new WPLACE { Size = Marshal.SizeOf<WPLACE>() }; return GetWindowPlacement(h, ref p) ? p : null; }
    WPLACE? _pipBefore; // how the browser window was before it went to the corner

    /// <summary>Minimizes the browser, and gives it back the size it had before the corner for when it's opened again.</summary>
    void PutAway(IntPtr h)
    {
        if (Placement(h) is not { } now) { ShowWindow(h, 6 /*SW_MINIMIZE*/); return; }
        var was = _pipBefore; _pipBefore = null;
        Win.GetWindowThreadProcessId(h, out uint pid);
        bool ours = false; try { using var p = System.Diagnostics.Process.GetProcessById((int)pid); ours = p.ProcessName.Equals("SwitcherBrowser", StringComparison.OrdinalIgnoreCase); } catch { }
        if (ours)
        {
            // Switcher Browser always fills the screen. These places are counted from the corner of the work area.
            var s = Screen.PrimaryScreen!; int dx = s.WorkingArea.Left - s.Bounds.Left, dy = s.WorkingArea.Top - s.Bounds.Top;
            now.Normal = new WRECT { L = s.Bounds.Left - dx, T = s.Bounds.Top - dy, R = s.Bounds.Right - dx, B = s.Bounds.Bottom - dy };
            now.Flags &= ~2;
        }
        else if (was is { } w) { now.Normal = w.Normal; if (w.Show == 3 || (w.Flags & 2) != 0) now.Flags |= 2 /*RESTORETOMAXIMIZED*/; }
        now.Show = 7 /*SHOWMINNOACTIVE*/;
        if (!SetWindowPlacement(h, ref now) || !IsIconic(h)) ShowWindow(h, 6);
    }

    void PlacePip()
    {
        if (!PipOpen) return;
        PlacePipCore();
        if (_active) _cursor.Raise(); // the browser just went on top of everything, the round pointer too
        if (_pipAdjust) PipHint.Move(PipRect());
    }

    Rectangle? _pipFree; // set once you've sized or placed it with the stick

    void PlacePipCore()
    {
        if (_pipFree is { } fr)
        {
            var on = Screen.PrimaryScreen!.Bounds; // it may have changed since
            int fw = Math.Min(fr.Width, on.Width), fh = Math.Min(fr.Height, on.Height);
            Win.SetWindowPos(_pipHwnd, Win.HWND_TOPMOST, Math.Clamp(fr.X, on.Left, on.Right - fw), Math.Clamp(fr.Y, on.Top, on.Bottom - fh), fw, fh, Win.SWP_SHOWWINDOW | Win.SWP_NOACTIVATE);
            return;
        }
        var wa = Screen.PrimaryScreen!.Bounds;
        double frac = _pipFrac;
        int w = (int)(wa.Width * frac), h = (int)(w * 9 / 16.0) + 80; // room for Brave's tab and address bar
        int m = (int)(24 * wa.Height / 1080.0);
        h = Math.Min(h, wa.Height - 2 * m); // on an ultrawide screen it would get taller than the screen
        int x = _pipCorner is 1 or 2 ? wa.Right - w - m : wa.Left + m;
        int y = _pipCorner is 2 or 3 ? wa.Bottom - h - m : wa.Top + m;
        Win.SetWindowPos(_pipHwnd, Win.HWND_TOPMOST, x, y, w, h, Win.SWP_SHOWWINDOW | Win.SWP_NOACTIVATE);
    }

    void SetAdjust(bool on)
    {
        _pipAdjust = on;
        if (on && PipOpen) PipHint.Show(PipRect(), "Size and place", "Up and down change the size, left and right the side", ("Y", "Top or bottom"), ("A", "Done"));
        else PipHint.Hide();
    }

    /// <summary>Changes the corner browser from the controller menu.</summary>
    public void PipBigger0() { _pipFrac = Math.Min(0.8, _pipFrac + 0.08); PlacePip(); }
    public void PipSmaller0() { _pipFrac = Math.Max(0.18, _pipFrac - 0.08); PlacePip(); }
    public void PipBigger() { UnMinMaxQuietly(); PipBigger0(); }
    public void PipSmaller() { UnMinMaxQuietly(); PipSmaller0(); }
    public void PipMove() { _pipFree = null; _pipCorner = (_pipCorner + 1) % 4; PlacePip(); }

    /// <summary>Resize or Position from the menu: the left stick changes it live, A keeps it, B puts it back.</summary>
    public void PipStick(bool resize)
    {
        if (!PipOpen) return;
        _adjusting?.Stop();
        _gameHwnd = _lastApp;
        UnMinMaxQuietly();
        PlacePip();
        (_adjusting = new StickAdjust(this, _engine, resize)).Start();
    }
    StickAdjust? _adjusting;

    sealed class StickAdjust : INavigable, IWantsSticks, IOverlayNav
    {
        readonly BraveMode _b; readonly Engine _engine; readonly bool _resize;
        readonly System.Windows.Forms.Timer _t = new() { Interval = 15 };
        Rectangle _start; double _x, _y, _w, _h; long _last;
        bool _open;
        public bool NavOpen => _open;

        public StickAdjust(BraveMode b, Engine e, bool resize) { _b = b; _engine = e; _resize = resize; }

        public void Start()
        {
            _start = _b.PipRect();
            var scr = Screen.PrimaryScreen!.Bounds;
            (_x, _y, _w, _h) = (_start.X, _start.Y, Math.Min(_start.Width, scr.Width), Math.Min(_start.Height, scr.Height));
            _open = true;
            _engine.PushNav(this);
            Win.SetWindowPos(_b._pipHwnd, Win.HWND_TOPMOST, 0, 0, 0, 0, Win.SWP_NOMOVE | Win.SWP_NOSIZE | Win.SWP_NOACTIVATE | Win.SWP_SHOWWINDOW);
            Hint();
            _last = Environment.TickCount64;
            _t.Tick += (_, _) => Step();
            _t.Start();
        }

        void Hint() => PipHint.Show(new Rectangle((int)_x, (int)_y, (int)_w, (int)_h), _resize ? "Resize" : "Move",
            _resize ? "Left stick changes the size" : "Left stick moves it anywhere", ("A", "Keep it"), ("B", "Cancel"));

        /// <summary>Something else took over: the size it has now stays.</summary>
        public void Stop()
        {
            if (!_open) return;
            if (_b.PipOpen) _b._pipFree = new Rectangle((int)_x, (int)_y, (int)_w, (int)_h);
            _open = false; _t.Stop(); _t.Dispose();
            _engine.PopNav(this);
            PipHint.Hide();
        }

        void Step()
        {
            if (!_b.PipOpen) { Finish(); return; }              // the browser was closed
            if (!_engine.HasButtons(this)) { Stop(); return; }  // the controller menu came up over it: the stick is for that now
            long now = Environment.TickCount64;
            double dt = Math.Clamp((now - _last) / 1000.0, 0.001, 0.05); _last = now;
            var s = _engine.LastState;
            double lx = s.LeftX / 32767.0, ly = -s.LeftY / 32767.0;
            double Curve(double v) { double a = Math.Abs(v); if (a < 0.15) return 0; a = (a - 0.15) / 0.85; return Math.Sign(v) * Math.Pow(a, 2); }
            double dx = Curve(lx), dy = Curve(ly);
            if (dx == 0 && dy == 0) return;
            var scr = Screen.PrimaryScreen!.Bounds;
            double speed = 1400 * scr.Height / 1080.0 * dt;
            if (_resize)
            {
                // Grow/shrink around the window centre so it stays where you put it.
                double cx = _x + _w / 2, cy = _y + _h / 2;
                _w = Math.Clamp(_w + dx * speed, scr.Width * 0.15, scr.Width);
                _h = Math.Clamp(_h - dy * speed, scr.Height * 0.15, scr.Height);   // stick up = taller
                _x = cx - _w / 2; _y = cy - _h / 2;
            }
            else { _x += dx * speed; _y += dy * speed; }
            _x = Math.Clamp(_x, scr.Left, scr.Right - _w);
            _y = Math.Clamp(_y, scr.Top, scr.Bottom - _h);
            Win.SetWindowPos(_b._pipHwnd, Win.HWND_TOPMOST, (int)_x, (int)_y, (int)_w, (int)_h, Win.SWP_NOACTIVATE | Win.SWP_SHOWWINDOW);
            PipHint.Move(new Rectangle((int)_x, (int)_y, (int)_w, (int)_h));
        }

        public void Nav(NavKey k)
        {
            if (k == NavKey.A) { _b._pipFree = new Rectangle((int)_x, (int)_y, (int)_w, (int)_h); Finish(); }
            else if (k == NavKey.B) { Win.SetWindowPos(_b._pipHwnd, Win.HWND_TOPMOST, _start.X, _start.Y, _start.Width, _start.Height, Win.SWP_NOACTIVATE); Finish(); }
        }

        void Finish()
        {
            if (!_open) return;
            _open = false; _t.Stop(); _t.Dispose();
            _engine.PopNav(this);
            PipHint.Hide();
            _b.GiveBack();
            _b.OnMenuHidden();
        }
    }

    /// <summary>Hands the controller back to the game; the browser stays on top in its corner.</summary>
    public void GiveBack()
    {
        if (BackTo() is var to && to != IntPtr.Zero) Foreground.SwitchTo(to);
        if (PipOpen && _pipPinned) Win.SetWindowPos(_pipHwnd, Win.HWND_TOPMOST, 0, 0, 0, 0, Win.SWP_NOMOVE | Win.SWP_NOSIZE | Win.SWP_NOACTIVATE | Win.SWP_SHOWWINDOW);
        else if (PipOpen) DropBehind();
    }

    /// <summary>Gives the corner browser the controller again.</summary>
    public void ControlPip()
    {
        if (!PipOpen) { OpenPip(); return; }
        var fg = Win.GetForegroundWindow();
        if (fg != _pipHwnd) _gameHwnd = GameFor(fg);
        Foreground.SwitchTo(_pipHwnd);
    }

    /// <summary>Back to a normal window (not on top).</summary>
    public void ClosePip()
    {
        if (!PipOpen) { _pipHwnd = IntPtr.Zero; return; }
        Win.SetWindowPos(_pipHwnd, new IntPtr(-2) /*NOTOPMOST*/, 0, 0, 0, 0, Win.SWP_NOMOVE | Win.SWP_NOSIZE | Win.SWP_NOACTIVATE);
        PutAway(_pipHwnd);
        var to = BackTo();
        _pipHwnd = IntPtr.Zero;
        if (to != IntPtr.Zero) Foreground.SwitchTo(to);
    }

    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);

    bool BraveInFront() => IsBrowser(Win.ForegroundProcessName());

    [DllImport("user32.dll")] static extern IntPtr GetWindowLongPtr(IntPtr h, int idx);
    long _adoptAt; readonly long _adoptUntil = Environment.TickCount64 + 30_000; // only right after the switcher started

    void Check()
    {
        TrackLastApp();
        // After a restart of the switcher: a Brave window still pinned on top is the corner browser.
        if (_pipHwnd == IntPtr.Zero && Environment.TickCount64 > _adoptAt && Environment.TickCount64 < _adoptUntil)
        {
            _adoptAt = Environment.TickCount64 + 3000;
            var h = BraveWindow();
            if (h != IntPtr.Zero && (GetWindowLongPtr(h, -20).ToInt64() & 0x8) != 0) { _pipHwnd = h; if (_lastApp == IntPtr.Zero) _lastApp = _gameHwnd = AppUnder(h); }
        }
        var fgw = Win.GetForegroundWindow();
        bool front = BraveInFront();
        _browserFront = front ? fgw : IntPtr.Zero;
        if (front && !PipInFront && Environment.TickCount64 < _wantFullscreenUntil && !Win.ForegroundIsFullscreen())
        {
            _wantFullscreenUntil = 0;
            Thread.Sleep(400);
            Input.Combo(0x7A); // F11
        }
        var mode = _engine.Mode;
        bool want = front && _engine.Config.BraveCursor && mode != Mode.KeyboardMouse && mode != Mode.Off && _engine.Connected;
        if (want == _active) return;
        _active = want;
        if (want)
        {
            var p = Cursor.Position; _px = p.X; _py = p.Y;
            if (PipInFront && !IsZoomed(_pipHwnd))
            {
                var pr = PipRect();
                if (!pr.Contains(p)) { _px = pr.Left + pr.Width / 2; _py = pr.Top + pr.Height / 2; SetCursorPos((int)_px, (int)_py); }
            }
            _last = Environment.TickCount64;
            _holdA = true; // the press that opened the browser or closed a menu isn't a click on the page
            _engine.PushNav(this);
            _cursor.ShowAt((int)_px, (int)_py);
            _tick.Start();
            if (!PipInFront) _hints.Flash(Area(), OwnInFront);
        }
        else
        {
            if (_aDown) { Input.MouseButton(0, false); _aDown = false; }
            if (_xDown) { Input.MouseButton(1, false); _xDown = false; }
            _engine.PopNav(this);
            _tick.Stop();
            _cursor.Hide();
            _menu.Close();
            _hints.HideNow();
            ControllerKeyboard.Instance?.CloseKeyboard();
        }
    }

    void Tick()
    {
        long now = Environment.TickCount64;
        double dt = Math.Clamp((now - _last) / 1000.0, 0.001, 0.05);
        _last = now;
        var s = _engine.LastState;
        if (KbVisible || !_engine.HasButtons(this)) { _holdA = true; return; } // the keyboard, the controller menu or a pop-up has the controller: nothing reaches the page behind it
        if (_menu.IsOpen) { _holdA = true; return; } // the menu has the controller
        if (_holdA) { if (s.Has(TritonButtons.A) || s.Has(TritonButtons.X) || s.RightTrigger > 20000) return; _holdA = false; }
        if (_pipAdjust) { _holdA = true; if (!PipInFront) SetAdjust(false); return; } // resizing: buttons go to Nav, no cursor or clicks

        // Link and text detection from the system cursor shape (Brave sets a hand over links, an I-beam over text).
        var shape = CurrentCursor();
        _overLink = shape == LoadCursor(IntPtr.Zero, 32649);
        _overText = shape == LoadCursor(IntPtr.Zero, 32513);

        // Left stick → cursor, with a curve and Xbox-style slowdown over things you can click.
        double lx = s.LeftX / 32767.0, ly = -s.LeftY / 32767.0;
        double mag = Math.Sqrt(lx * lx + ly * ly);
        if (mag > 0.14)
        {
            double m = Math.Min(1, (mag - 0.14) / 0.86);
            double speed = (180 + 1900 * Math.Pow(m, 2.3)) * (_overLink ? 0.45 : 1) * (Screen.PrimaryScreen!.Bounds.Height / 1080.0);
            _px += lx / mag * speed * m * dt;
            _py += ly / mag * speed * m * dt;
            var b = Screen.PrimaryScreen.Bounds;
            if (PipInFront && !IsZoomed(_pipHwnd)) { var pr = PipRect(); b = Rectangle.Inflate(pr, -6, -6); }
            _px = Math.Clamp(_px, b.Left, b.Right - 1); _py = Math.Clamp(_py, b.Top, b.Bottom - 1);
            SetCursorPos((int)_px, (int)_py);
        }
        else
        {
            var p = Cursor.Position; // the real mouse may have moved it
            if (Math.Abs(p.X - _px) > 2 || Math.Abs(p.Y - _py) > 2) { _px = p.X; _py = p.Y; }
        }
        _cursor.MoveTo((int)_px, (int)_py, _overLink, _overText, _aDown);

        // Right stick → smooth scrolling.
        double rx = s.RightX / 32767.0, ry = s.RightY / 32767.0;
        if (Math.Abs(ry) > 0.15) { _wheelY += Math.Sign(ry) * Math.Pow((Math.Abs(ry) - 0.15) / 0.85, 1.8) * 2600 * dt; }
        if (Math.Abs(rx) > 0.25) { _wheelX += Math.Sign(rx) * Math.Pow((Math.Abs(rx) - 0.25) / 0.75, 1.8) * 1800 * dt; }
        if (Math.Abs(_wheelY) >= 1) { int wy = (int)_wheelY; Input.Wheel(wy); _wheelY -= wy; }
        if (Math.Abs(_wheelX) >= 1) { int wx = (int)_wheelX; Input.Wheel(wx, true); _wheelX -= wx; }

        // A / RT = left button (held = drag), X = right click.
        bool a = s.Has(TritonButtons.A) || s.RightTrigger > 20000;
        if (a != _aDown)
        {
            _aDown = a;
            Input.MouseButton(0, a);
            if (!a) CheckForTextBox(_overText);
        }
        bool x = s.Has(TritonButtons.X);
        if (x != _xDown) { _xDown = x; Input.MouseButton(1, x); }
    }

    /// <summary>
    /// After a click: ask Windows UI Automation what has keyboard focus in Brave now. If it's a text box
    /// (or the address bar), bring up the controller keyboard. The pointer shape only counts when Windows can't say:
    /// a page shows the text pointer over ordinary text too.
    /// </summary>
    void CheckForTextBox(bool overText)
    {
        // Turned off in Settings, or for this app in the controller menu: it doesn't pop up by itself here either (Y and the menus still open it).
        if (!_engine.Config.AutoKeyboard || Config.Has(_engine.Config.AppsNoKeyboard, Win.ForegroundProcessName() ?? "")) return;
        var ui = SynchronizationContext.Current;
        var t = new Thread(() =>
        {
            bool? edit = null;
            foreach (var wait in new[] { 220, 450 })
            {
                Thread.Sleep(wait);
                edit = Uia.FocusIsTextBox();
                if (edit == true) break;
            }
            if (edit ?? overText) ui?.Post(_ => { if (_active && !KbVisible) BeginInvokeKeyboard("field"); }, null);
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.MTA);
        t.Start();
    }

    static bool KbVisible => ControllerKeyboard.Instance is { Visible: true };

    void BeginInvokeKeyboard(string target)
    {
        _pendingText = target;
        ControllerKeyboard.Instance?.Open(target == "address" ? "Search or enter a web address" : "Type");
    }

    public void Nav(NavKey k)
    {
        if (PipInFront)
        {
            switch (k)
            {
                case NavKey.QAM: GiveBack(); return;                                       // ••• back to the game
                case NavKey.View: SetAdjust(!_pipAdjust); return;                          // ⧉ resize / move mode on/off
            }
            if (_pipAdjust)
            {
                if (k is NavKey.Up or NavKey.Down or NavKey.Left or NavKey.Right or NavKey.LB or NavKey.RB or NavKey.Y) _pipFree = null;
                switch (k)
                {
                    case NavKey.Up: case NavKey.RB: _pipFrac = Math.Min(0.8, _pipFrac + 0.04); PlacePip(); break;   // bigger
                    case NavKey.Down: case NavKey.LB: _pipFrac = Math.Max(0.18, _pipFrac - 0.04); PlacePip(); break; // smaller
                    case NavKey.Left: _pipCorner = _pipCorner switch { 1 => 0, 2 => 3, _ => _pipCorner }; PlacePip(); break;
                    case NavKey.Right: _pipCorner = _pipCorner switch { 0 => 1, 3 => 2, _ => _pipCorner }; PlacePip(); break;
                    case NavKey.Y: _pipCorner = _pipCorner switch { 0 => 3, 1 => 2, 2 => 1, _ => 0 }; PlacePip(); break; // top <-> bottom
                    case NavKey.A: case NavKey.B: SetAdjust(false); break;
                }
                return;
            }
        }
        if (_menu.IsOpen)
        {
            if (k is NavKey.LB or NavKey.RB) { _menu.Close(); Input.Combo(k == NavKey.LB ? new ushort[] { 0xA2, 0xA0, 0x09 } : new ushort[] { 0xA2, 0x09 }); Thread.Sleep(250); OpenMenu(); return; }
            _menu.Nav(k);
            return;
        }
        switch (k)
        {
            case NavKey.Menu: OpenMenu(); return;
            case NavKey.View:
                // Switcher Browser: ⧉ opens its full-screen tab switcher. Brave: show the controls.
                if (OwnInFront) Input.Combo(0xA2, 0xA0, 0x41);
                else _hints.Flash(Area(), OwnInFront);
                return;
            case NavKey.B: Input.Combo(0xA4, 0x25); break;                 // Alt+Left: back
            case NavKey.LB: Input.Combo(0xA2, 0xA0, 0x09); break;          // Ctrl+Shift+Tab: previous tab
            case NavKey.RB: Input.Combo(0xA2, 0x09); break;                // Ctrl+Tab: next tab
            case NavKey.Y: Input.Combo(0xA2, 0x4C); BeginInvokeKeyboard("address"); break; // Ctrl+L, then type
            case NavKey.QAM: Input.Combo(0x7A); break;                     // F11: full screen on/off
            case NavKey.Up: Input.Combo(0x26); break;
            case NavKey.Down: Input.Combo(0x28); break;
            case NavKey.Left: Input.Combo(0x25); break;
            case NavKey.Right: Input.Combo(0x27); break;
            // A and X are handled as mouse buttons in Tick (so holding works for dragging).
        }
    }

    /// <summary>Where the browser is on screen: the corner window, or the whole screen.</summary>
    Rectangle Area() => PipInFront && !IsZoomed(_pipHwnd) ? PipRect() : Screen.PrimaryScreen!.Bounds;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, System.Text.StringBuilder sb, int n);

    string PageTitle()
    {
        var sb = new System.Text.StringBuilder(512);
        GetWindowText(Win.GetForegroundWindow(), sb, 512);
        var t = sb.ToString();
        foreach (var suffix in new[] { " - Brave", " – Brave", " - Switcher Browser" }) if (t.EndsWith(suffix)) t = t[..^suffix.Length];
        return t;
    }

    static void Keys(params ushort[] vk) => Input.Combo(vk);

    void OpenMenu() { _hints.HideNow(); _menu.Open(PageTitle(), Area(), MenuItems()); }

    public void RenderMenuPreview(string folder)
    {
        using var back = Wallpaper.Render("builtin:Ocean", 1920, 1080, false);
        _menu.RenderPreview("YouTube", new Rectangle(0, 0, 1920, 1080), MenuItems(), back, Path.Combine(folder, "browser-menu-1.png"), 0);
        _menu.RenderPreview("YouTube", new Rectangle(0, 0, 1920, 1080), MenuItems(), back, Path.Combine(folder, "browser-menu-2.png"), 4);
        BrowserHints.RenderPreview(back, Path.Combine(folder, "browser-hints.png"));
        PipHint.RenderPreview(Path.Combine(folder, "browser-pip.png"));
    }

    BrowserMenu.Btn[] MenuItems() => new BrowserMenu.Btn[]
    {
        new("Search or type a web address", "", Hue.Blue, () => { Keys(0xA2, 0x4C); BeginInvokeKeyboard("address"); }),
        new("Back", "\uE72B", Hue.Grey, () => Keys(0xA4, 0x25)),
        new("Forward", "\uE72A", Hue.Grey, () => Keys(0xA4, 0x27)),
        new("Reload", "\uE72C", Hue.Teal, () => Keys(0x74)),
        new("New tab", "\uE710", Hue.Green, () => { Keys(0xA2, 0x54); Later(150, () => BeginInvokeKeyboard("address")); }),
        new("Close tab", "\uE711", Hue.Red, () => Keys(0xA2, 0x57)),
        new("Find on page", "\uE721", Hue.Blue, () => { Keys(0xA2, 0x46); Later(120, () => BeginInvokeKeyboard("field")); }),
        new("Zoom in", "\uE8A3", Hue.Blue, () => Keys(0xA2, 0xBB)),
        new("Zoom out", "\uE71F", Hue.Blue, () => Keys(0xA2, 0xBD)),
        new("Actual size", "\uE9A6", Hue.Blue, () => Keys(0xA2, 0x30)),
        new("Full screen", "\uE740", Hue.Violet, () => Keys(0x7A)),
        new("Bookmark page", "\uE734", Hue.Amber, () => Keys(0xA2, 0x44)),
        new("Bookmarks", "\uE8A4", Hue.Amber, () => Keys(0xA2, 0xA0, 0x4F)),
        new("History", "\uE81C", Hue.Pink, () => Keys(0xA2, 0x48)),
        new("Downloads", "\uE896", Hue.Green, () => Keys(0xA2, 0x4A)),
        new("Reopen tab", "\uE7A7", Hue.Pink, () => Keys(0xA2, 0xA0, 0x54)),
    };

    static void Later(int ms, Action what)
    {
        var t = new System.Windows.Forms.Timer { Interval = ms };
        t.Tick += (_, _) => { t.Dispose(); what(); };
        t.Start();
    }

    [StructLayout(LayoutKind.Sequential)] struct CURSORINFO { public int cbSize, flags; public IntPtr hCursor; public Point pt; }
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO ci);
    [DllImport("user32.dll")] static extern IntPtr LoadCursor(IntPtr inst, int id);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    static IntPtr CurrentCursor() { var ci = new CURSORINFO { cbSize = Marshal.SizeOf<CURSORINFO>() }; return GetCursorInfo(ref ci) ? ci.hCursor : IntPtr.Zero; }
}

/// <summary>Minimal UI Automation client: is the focused element something you type into?</summary>
internal static class Uia
{
    [ComImport, Guid("FF48DBA4-60EF-4201-AA87-54103EEF594E")] class CUIAutomation { }

    [ComImport, Guid("30CBE57D-D9D0-452A-AB13-7AC5AC4825EE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomation
    {
        void CompareElements(); void CompareRuntimeIds(); void GetRootElement(); void ElementFromHandle(); void ElementFromPoint();
        [PreserveSig] int GetFocusedElement(out IUIAutomationElement element);
    }

    [ComImport, Guid("D22108AA-8AC5-49A5-837B-37BBB3D7591E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomationElement
    {
        void SetFocus(); void GetRuntimeId(); void FindFirst(); void FindAll(); void FindFirstBuildCache(); void FindAllBuildCache(); void BuildUpdatedCache();
        [PreserveSig] int GetCurrentPropertyValue(int propertyId, [MarshalAs(UnmanagedType.Struct)] out object value);
    }

    [ThreadStatic] static IUIAutomation? _uia;
    /// <summary>Where the last focused element sat on screen (empty if unknown), so the keyboard can avoid covering it.</summary>
    public static Rectangle LastFocusRect;
    /// <summary>The element <see cref="FocusInfo"/> found last on this thread is a password box.</summary>
    [ThreadStatic] public static bool FocusIsPassword;

    /// <summary>
    /// What has keyboard focus anywhere on the PC: whether it's a box you can type in, which process owns it, and a key
    /// that's different for every field (so closing the keyboard on one field doesn't keep it closed on the next).
    /// </summary>
    public static (bool Text, int Pid, string Key) FocusInfo()
    {
        try
        {
            _uia ??= (IUIAutomation)new CUIAutomation();
            if (_uia.GetFocusedElement(out var el) != 0 || el == null) return (false, 0, "");
            try
            {
                el.GetCurrentPropertyValue(30003, out var ct);                 // ControlType
                int type = ct is int i ? i : 0;
                el.GetCurrentPropertyValue(30002, out var pidv);               // ProcessId
                int pid = pidv is int p ? p : 0;
                el.GetCurrentPropertyValue(30019, out var secret);             // IsPassword
                FocusIsPassword = secret is true;
                el.GetCurrentPropertyValue(30000, out var rid);                // RuntimeId
                el.GetCurrentPropertyValue(30001, out var rect);               // BoundingRectangle
                if (rect is double[] fr && fr.Length == 4) LastFocusRect = new Rectangle((int)fr[0], (int)fr[1], (int)fr[2], (int)fr[3]);
                else LastFocusRect = Rectangle.Empty;
                // Windows' own id for the box. Where the box sits only counts when there's no id: a chat box that grows while you type is still the same box.
                string key = pid + ":" + (rid is int[] { Length: > 0 } ri ? string.Join(".", ri) : rect is double[] rr ? "at " + string.Join(",", rr.Select(d => (int)d)) : "");
                bool text;
                if (type is 50004 /*Edit*/ or 50003 /*ComboBox*/ or 50030 /*Document*/)
                {
                    // a Document only counts when you can type in it (rich editors, chat boxes), not a web page itself
                    if (type == 50030)
                    {
                        el.GetCurrentPropertyValue(30043, out var hv); el.GetCurrentPropertyValue(30046, out var ro);
                        text = hv is true && ro is false;
                    }
                    else
                    {
                        el.GetCurrentPropertyValue(30046, out var ro);
                        text = ro is not true;
                    }
                }
                else
                {
                    el.GetCurrentPropertyValue(30043, out var hasValue);           // IsValuePatternAvailable
                    el.GetCurrentPropertyValue(30046, out var readOnly);           // ValueIsReadOnly
                    el.GetCurrentPropertyValue(30009, out var focusable);          // IsKeyboardFocusable
                    text = hasValue is true && readOnly is false && focusable is true && type != 50000 /*Button*/ && type != 50005 /*Hyperlink*/ && type != 50015 /*Slider*/ && type != 50013 /*RadioButton*/ && type != 50002 /*CheckBox*/;
                }
                return (text, pid, key);
            }
            finally { Marshal.ReleaseComObject(el); }
        }
        catch { return (false, 0, ""); }
    }

    /// <summary>Whether you can type in what has the focus. Null when Windows only knows the window, not what's in it.</summary>
    public static bool? FocusIsTextBox()
    {
        try
        {
            _uia ??= (IUIAutomation)new CUIAutomation();
            if (_uia.GetFocusedElement(out var el) != 0 || el == null) return null;
            try
            {
                el.GetCurrentPropertyValue(30003, out var ct);                 // ControlType
                int type = ct is int i ? i : 0;
                if (type is 50004 /*Edit*/ or 50003 /*ComboBox*/) return true;
                if (type is 0 or 50032 /*Window*/ or 50033 /*Pane*/) return null;
                el.GetCurrentPropertyValue(30043, out var hasValue);           // IsValuePatternAvailable
                el.GetCurrentPropertyValue(30046, out var readOnly);           // ValueIsReadOnly
                el.GetCurrentPropertyValue(30009, out var focusable);          // IsKeyboardFocusable
                return hasValue is true && readOnly is false && focusable is true && type != 50000 /*Button*/ && type != 50005 /*Hyperlink*/;
            }
            finally { Marshal.ReleaseComObject(el); }
        }
        catch { return null; }
    }
}
