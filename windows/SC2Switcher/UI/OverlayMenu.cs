using SC2Switcher.Native;
using SC2Switcher.Shell.Hub;
using SC2Switcher.Shell.Perf;
using SC2Switcher.Shell.Settings;

namespace SC2Switcher.UI;

/// <summary>
/// The Home-button menu: a panel down the left side of the screen, over whatever you're in, with sections along the top
/// (Menu, Notifications, Media, Devices, Phone) that LB and RB move between, each a list.
/// </summary>
internal sealed class OverlayMenu : Form, INavigable, IOverlayNav, IGuide
{
    sealed class Row
    {
        public string Glyph = "", Title = "", Sub = "";
        public Func<string>? SubF;
        public Action? Run, X, Y;
        public string? ALabel, XLabel, YLabel;
        public Action<int>? Adjust;           // left/right
        public Func<float>? Level;            // 0..1 slider shown under the text
        public Mode? Mode;
        public bool TextGlyph, Header, Info, Card, Danger, Long, Picked;
        public Image? Icon;
        public string? Chip;
        public string? Again, AgainSub;       // what a row that has to be pressed twice says after the first press
        public Hue? Tint; public float Big; public string? Id;   // from Link to Switch: its colour, a picture this high, its own name
        public string Key => Id ?? Title + "|" + Glyph;
    }

    readonly Engine _engine;
    readonly Action _openLibrary, _openSettings, _exit, _openTasks;
    /// <summary>Set by the tray app: is game mode (the Home shell) on, and switch it on/off.</summary>
    public Func<bool> IsGameMode = () => false;
    public Action<bool> SetGameMode = _ => { };
    public Action OpenKeyboard = () => { };
    /// <summary>Set by the tray app: the picture-in-picture browser.</summary>
    public Func<bool> PipOpen = () => false;
    public Action OpenPip = () => { }, ClosePip = () => { }, PipBigger = () => { }, PipSmaller = () => { }, PipMove = () => { };
    public Action PipTogglePin = () => { }, PipToggleMax = () => { }, PipToggleMin = () => { }, PipAdjust = () => { }, MenuShown = () => { }, MenuHidden = () => { };
    public Func<bool> PipPinned = () => true, PipMaxed = () => false, PipMinned = () => false;
    public Func<string> PipCorner = () => "";
    public Action<bool> PipStick = _ => { };
    /// <summary>Set by the tray app: open a section of the controller-friendly Windows settings.</summary>
    public Action<string> OpenWinSettings = _ => { };
    /// <summary>Set by the tray app: the controller settings screen opened on one profile.</summary>
    public Action<Profile> OpenProfile = _ => { };

    static readonly string[] TabNames = { "Menu", "Notifications", "Media", "Devices", "Phone" };
    static readonly string[] TabGlyphs = { "\uE80F", "\uEA8F", "\uE8D6", "\uE702", "\uE8EA" };
    int _tab;
    string _page = "main";               // Menu section: main, browser, power, modes
    List<Row> _rows = new();
    readonly List<(RectangleF R, int I)> _hit = new();
    RectangleF[] _tabHit = Array.Empty<RectangleF>();
    List<RowLook>? _looks;               // what the rows show; worked out once per change, not once per frame
    int _sel;
    readonly Motion M; readonly ListMotion _list;
    Row? _armed; long _armedUntil;
    float U = 1;
    readonly System.Windows.Forms.Timer _anim = new() { Interval = 15 };
    readonly System.Windows.Forms.Timer _clock = new() { Interval = 1000 };
    long _animStart;
    int _targetX, _minute = -1;
    long _lastBuild;

    public bool NavOpen => Visible;
    public static OverlayMenu? Instance;
    public string DebugState => Visible ? $"{TabNames[_tab]}/{_page}: " + string.Join(" | ", _rows.Select((it, i) => i == _sel ? "[" + it.Title + "]" : it.Title)) : "(menu hidden)";

    public OverlayMenu(Engine engine, Action openLibrary, Action openSettings, Action exit, Action openTasks)
    {
        _engine = engine; _openLibrary = openLibrary; _openSettings = openSettings; _exit = exit; _openTasks = openTasks;
        Instance = this;
        M = new Motion(this); _list = new ListMotion(M, "rows");
        Theme.Changed += () => { BackColor = Theme.L.Panel; if (Visible) { M.Clear(); Dirty(); } };
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        BackColor = Theme.L.Panel;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Opaque, true);
        KeyPreview = true;
        Text = "Steam Controller menu";
        _ = new StayInFront(this);
        _anim.Tick += (_, _) => Animate();
        _clock.Tick += (_, _) =>
        {
            if (_tab == 2 && Environment.TickCount64 - _lastBuild > 900) Rebuild();
            else if (DateTime.Now.Minute != _minute || _armed != null) Dirty();
        };
        _engine.StatusChanged += () => { if (Visible) Dirty(); };
        Hub.Changed += () => { if (Visible && Environment.TickCount64 - _lastBuild > 400) Rebuild(); };
        LinkMenu.Changed += LinkChanged;
        LinkMenu.Said += t => { if (!Visible) return; _said = t; _saidAt = Environment.TickCount64; Dirty(); Task.Delay(3600).ContinueWith(_ => { try { BeginInvoke(Dirty); } catch { } }); };
        LinkMenu.Window += front => { if (!Visible) return; HideMenu(); front(); }; // another menu may be the one that asked
        LinkMenu.Ask += (prompt, start, done) => { if (Visible) AskKeyboard.Open(_engine, prompt, start, done); };
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x80 | 0x08000000 | 0x8; return cp; } }

    // ------------------------------------------------------------------ rows for each section

    static Row H(string t) => new() { Title = t, Header = true };
    static Row I(string glyph, string t, string sub) => new() { Glyph = glyph, Title = t, Sub = sub, Info = true };

    List<Row> Build()
    {
        return _tab switch
        {
            1 => NotificationRows(),
            2 => MediaRows(),
            3 => DeviceRows(),
            4 => PhoneRows(),
            _ => _page switch { "browser" => BrowserRows(), "power" => PowerRows(), "quick" => QuickRows(), "app" => AppRows(), "modes" => ModeRows(), "side" => SideRows(), "perf" => PerfRows(), _ => MainRows() },
        };
    }

    // ------------------------------------------------------------------ the window that was in front when the menu opened
    (IntPtr Hwnd, string Name, string Title)? _target;

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);

    /// <summary>When Home, this menu or a notification is in front, the program you were last in (if it's still open).</summary>
    internal static (IntPtr, string, string)? LastAppTarget()
    {
        var h = SC2Switcher.Shell.WindowFit.LastApp;
        if (h == IntPtr.Zero || !IsWindow(h) || !IsWindowVisible(h) || IsIconic(h)) return null;
        return Describe(h);
    }

    internal static (IntPtr, string, string)? FrontApp() => Describe(SC2Switcher.Native.Win.GetForegroundWindow());

    /// <summary>What a controller mode pick is for, by name. Null when it's for everything without its own mode.</summary>
    internal static string? ModeFor(Engine engine) => engine.ModeTarget is not { } exe ? null : exe.ToLowerInvariant() switch
    {
        "explorer" => "the Windows desktop and File Explorer",
        var e when Shared(e) is { } all => all,
        _ => FrontApp()?.Item2 ?? exe,
    };
    /// <summary>Windows runs all Store apps in one program, and all Android apps in another. Settings are kept by program, so those apps share them.</summary>
    static string? Shared(string exe) => exe.ToLowerInvariant() switch { "applicationframehost" => "Store apps", "wsaclient" => "Android apps", _ => null };

    internal static string ModeForText(string? name) => name != null ? "For " + name : "For apps that don't have their own mode";

    static (IntPtr, string, string)? Describe(IntPtr h)
    {
        if (h == IntPtr.Zero) return null;
        SC2Switcher.Native.Win.GetWindowThreadProcessId(h, out uint pid);
        if (pid == Environment.ProcessId) return null;
        var cls = new System.Text.StringBuilder(64); GetClassName(h, cls, 64);
        if (cls.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd") return null;
        int len = GetWindowTextLength(h);
        var title = new System.Text.StringBuilder(len + 1); GetWindowText(h, title, title.Capacity);
        string name = "";
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById((int)pid);
            name = p.ProcessName;
            if (name is "TextInputHost" or "ShellExperienceHost" or "SearchHost" or "StartMenuExperienceHost") return null;
            // Store and Android apps are shown by a program of Windows': their window says which app it is.
            if (Shared(name) != null && title.Length > 0) name = title.ToString();
            else try { var d = p.MainModule?.FileVersionInfo.FileDescription; if (!string.IsNullOrWhiteSpace(d)) name = d!; } catch { }
        }
        catch { return null; }
        return (h, name, title.ToString());
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int max);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetWindowText(IntPtr h, System.Text.StringBuilder sb, int max);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);

    List<Row> MainRows()
    {
        var l = new List<Row>();
        // What's open first, then the app you were in: close it, or open its page (its window and its settings).
        l.Add(new Row { Glyph = "\uE7C4", Title = "Recent Apps", Sub = "Switch to what's open, or close it", Run = () => { HideMenu(); _openTasks(); } });
        if (_target is { } t && IsWindow(t.Hwnd))
        {
            bool game = SC2Switcher.Shell.WindowFit.IsGameWindow(t.Hwnd);
            l.Add(new Row
            {
                Glyph = "\uE8BB", Title = "Close " + t.Name, Sub = t.Title.Length > 0 && t.Title != t.Name ? t.Title : "The window you were in",
                Run = () => { HideMenu(); SC2Switcher.Shell.Foreground.CloseApp(t.Hwnd, t.Name, Osd.Show, _engine.Config, "choose Close again"); }, ALabel = "Close",
            });
            if (ExeOf(t.Hwnd) is { } atExe)
                l.Add(new Row
                {
                    Glyph = game ? Theme.GlyphGame : "\uE737", Title = t.Name + " ›",
                    SubF = () => (game ? "" : "Full screen, side by side, minimize. ") + AppSummary(atExe, game),
                    Run = () => Page("app"),
                });
            l.Add(new Row { Glyph = Theme.GlyphKeyboard, Title = "Keyboard", Sub = "Type into " + t.Name, Run = () => { HideMenu(); if (SC2Switcher.Native.Win.GetForegroundWindow() != t.Hwnd) SC2Switcher.Shell.Foreground.SwitchTo(t.Hwnd); OpenKeyboard(); } }); // opened from Home: back to the app first
        }
        if (SteamDisplay.Installed && (SteamDisplay.Waiting || _target is { } st && SC2Switcher.Shell.WindowFit.IsGameWindow(st.Hwnd)))
            l.Add(new Row { Glyph = "\uE9D9", Title = "Performance overlay ›", SubF = () => "Steam: " + SteamDisplay.Summary, Run = () => Page("perf") });
        foreach (var p in _engine.Problems) l.Add(new Row { Glyph = "\uE7BA", Title = "Needs attention", Sub = p, Info = true, Danger = true });
        // A real Xbox or PlayStation controller: the controller switcher (•••) gets its own row.
        if (_engine.ActiveIsXboxOrPlayStation || _renderSwitcherRow)
            l.Add(new Row { Glyph = "\uE8AB", Title = "Controller switcher", Sub = "Switch controller modes",
                Run = () => { HideMenu(); SC2Switcher.Shell.ModePopup.Instance?.ShowPopup(); } });
        if (!IsGameMode()) l.Add(new Row { Glyph = "\uE7FC", Title = "Return to game mode", Sub = "Back to Home, without the taskbar", Run = () => { HideMenu(); SetGameMode(true); } });
        l.Add(new Row { Glyph = "\uE9E9", Title = "Quick settings ›", SubF = QuickSummary, Run = () => { QuickSettings.Refresh(); Page("quick"); } });
        l.Add(new Row { Glyph = "\uE721", Title = "Search", Sub = "Games, apps, settings, files and the web", Run = () => { HideMenu(); SC2Switcher.Shell.ShellMode.OpenSearch?.Invoke(); } });
        l.Add(new Row { Glyph = "\uE80F", Title = "Home", Sub = "Your games, apps and what's open", Run = () => { HideMenu(); _openLibrary(); } });
        if (!PipOpen()) l.Add(new Row { Glyph = "\uE774", Title = "Web browser", Sub = "In a corner, on top of your game", Run = () => { HideMenu(); OpenPip(); } });
        else l.Add(new Row { Glyph = "\uE774", Title = "Web browser ›", Sub = "Window: pin, size, position, minimize, maximize", Run = () => Page("browser") });
        l.Add(new Row { Glyph = ModeGlyph(_engine.PickedMode), TextGlyph = IsTextGlyph(_engine.PickedMode), Title = "Controller mode ›", Sub = "Now: " + ModeName(_engine.PickedMode), Run = () => Page("modes") });
        l.Add(new Row { Glyph = Theme.GlyphSettings, Title = "Controller settings", Sub = "Profiles, remapping, deadzones, gyro", Run = () => { HideMenu(); _openSettings(); } });
        l.Add(new Row { Glyph = "\uF026", Title = "Controller layout", SubF = LayoutText, Run = () => { HideMenu(); OpenLayout(); } });
        l.Add(new Row { Glyph = Theme.GlyphPower, Title = "Power ›", Sub = "Sleep, restart, shut down, desktop mode", Run = () => Page("power") });
        return l;
    }

    /// <summary>The program whose layout this menu opens: the game or app you were in. On the desktop there's none.</summary>
    (string Exe, string Name)? LayoutApp() => _target is { } t && IsWindow(t.Hwnd) && ExeOf(t.Hwnd) is { } exe ? (exe, t.Name) : null;
    string LayoutText()
    {
        var p = LayoutApp() is { } a ? _engine.Config.ProfileFor(a.Exe) : _engine.ActiveProfile;
        return p.LayoutFor(_engine.PickedMode) is { } l ? "Now: " + l.Name : "What every button, stick and pad does" + (LayoutApp() is { } b ? " in " + b.Name : "");
    }
    /// <summary>A game gets a profile of its own first, so that only its controls change.</summary>
    void OpenLayout()
    {
        var c = _engine.Config; var p = _engine.ActiveProfile;
        if (LayoutApp() is { } a) { bool had = !ReferenceEquals(c.ProfileFor(a.Exe), c.Default); p = c.OwnProfile(a.Exe, a.Name); if (!had) c.Save(); }
        LayoutScreen.Instance?.Open(p, _engine.PickedMode == SC2Switcher.Mode.KeyboardMouse);
    }

    List<Row> ModeRows()
    {
        string? name = ModeFor(_engine);
        var l = new List<Row> { new() { Glyph = "\uE72B", Title = "Back", Run = () => Page("main") } };
        l.Add(H(ModeForText(name)));
        foreach (var (m, sub) in new[]
        {
            (SC2Switcher.Mode.Xbox, "Works with almost every PC game"),
            (SC2Switcher.Mode.PlayStation, "PlayStation button pictures in games"),
            (SC2Switcher.Mode.KeyboardMouse, "Each game gets its own keys"),
            (SC2Switcher.Mode.Off, "Windows and Steam see it as normal"),
        })
            l.Add(new Row { Glyph = ModeGlyph(m), TextGlyph = IsTextGlyph(m), Title = ModeName(m), Sub = sub, Mode = m, Run = () => { _engine.SetMode(m, name); Rebuild(); } });
        return l;
    }

    /// <summary>How much Steam's performance monitor shows, and where. Steam takes it over when it restarts.</summary>
    List<Row> PerfRows()
    {
        var l = new List<Row> { new() { Glyph = "\uE72B", Title = "Back", Run = () => Page("main") } };
        l.Add(H("Steam's performance overlay"));
        for (int i = 0; i < SteamDisplay.Levels.Length; i++)
        {
            int n = i; var (name, sub) = SteamDisplay.Levels[i];
            l.Add(new Row { Glyph = i == 0 ? "\uE711" : "\uE9D9", Title = name, Sub = sub, Picked = SteamDisplay.Level == i, Run = () => { SteamDisplay.SetLevel(n); Rebuild(); } });
        }
        if (SteamDisplay.Level > 0)
        {
            void Move(int d) { SteamDisplay.SetPlace((SteamDisplay.Place + d + SteamDisplay.Places.Length) % SteamDisplay.Places.Length); Rebuild(); }
            l.Add(new Row { Glyph = "\uE7C2", Title = "Place", SubF = () => SteamDisplay.Places[SteamDisplay.Place], Run = () => Move(1), ALabel = "Next", Adjust = Move });
        }
        if (SteamDisplay.Waiting)
        {
            if (SteamDisplay.GameRunning) l.Add(I("\uE946", "Shows after Steam restarts", "Close your game, then come back here to restart Steam. It also happens by itself the next time Steam closes."));
            else
            {
                var r = Confirmed("\uE777", "Restart Steam", () => SteamDisplay.RestartSteam(t => { try { BeginInvoke(() => Osd.Show(t)); } catch { } }));
                r.Sub = "To show your choice. Downloads carry on"; l.Add(r);
            }
        }
        return l;
    }

    List<Row> BrowserRows()
    {
        if (!PipOpen()) return MainRows();
        var l = new List<Row> { new() { Glyph = "\uE72B", Title = "Back", Run = () => Page("main") } };
        l.Add(new Row { Glyph = "\uE774", Title = "Use the browser", Sub = "••• gives the controller back to the game", Run = () => { HideMenu(); OpenPip(); } });
        if (!PipPinned()) l.Add(new Row { Glyph = "\uE718", Title = "Pin over the game", Sub = "Stays on screen when this menu is closed", Run = Stay(PipTogglePin) });
        else l.Add(new Row { Glyph = "\uE77A", Title = "Unpin", Sub = "Only shows while this menu is open", Run = Stay(PipTogglePin) });
        if (!PipMinned())
        {
            l.Add(new Row { Glyph = "\uE740", Title = "Resize", Sub = "Move the left stick, then press " + Kit.Say("A"), Run = () => { HideMenu(); PipStick(true); } });
            l.Add(new Row { Glyph = "\uE7C2", Title = "Position", Sub = "Move the left stick, then press " + Kit.Say("A"), Run = () => { HideMenu(); PipStick(false); } });
            if (!PipMaxed()) l.Add(new Row { Glyph = "\uE922", Title = "Maximize", Sub = "Fill the screen", Run = Stay(PipToggleMax) });
            else l.Add(new Row { Glyph = "\uE923", Title = "Restore size", Sub = "Back to the corner", Run = Stay(PipToggleMax) });
            l.Add(new Row { Glyph = "\uE921", Title = "Minimize", Sub = "Hide it; your tabs stay open", Run = Stay(PipToggleMin) });
        }
        else l.Add(new Row { Glyph = "\uE8A7", Title = "Show again", Sub = "Bring it back to its corner", Run = Stay(PipToggleMin) });
        l.Add(new Row { Glyph = "\uE8BB", Title = "Close the corner browser", Sub = "Back to a normal window", Run = () => { ClosePip(); Page("main"); } });
        return l;
    }

    Action Stay(Action a) => () =>
    {
        string? title = _sel < _rows.Count ? _rows[_sel].Title : null;
        a();
        Page("browser", keep: false);
        string? pair = title switch
        {
            "Minimize" => "Show again", "Show again" => "Minimize", "Maximize" => "Restore size", "Restore size" => "Maximize",
            "Pin over the game" => "Unpin", "Unpin" => "Pin over the game", _ => title,
        };
        int i = _rows.FindIndex(it => it.Title == pair || it.Title == title);
        if (i >= 0) _sel = i;
        Dirty();
    };

    static string QuickSummary()
    {
        var p = new List<string>();
        if (QuickSettings.Airplane) p.Add("Airplane mode");
        else
        {
            if (QuickSettings.Wifi is bool w) p.Add("Wi-Fi " + (w ? "on" : "off"));
            if (QuickSettings.Bluetooth is bool b) p.Add("Bluetooth " + (b ? "on" : "off"));
        }
        p.Add("Volume " + (AudioApi.GetMute(true) ? "muted" : $"{AudioApi.GetVolume(true) * 100:0}%"));
        if (QuickSettings.DoNotDisturb) p.Add("Do not disturb");
        return string.Join(", ", p);
    }

    static string? ExeOf(IntPtr h)
    {
        SC2Switcher.Native.Win.GetWindowThreadProcessId(h, out uint pid);
        try { using var p = System.Diagnostics.Process.GetProcessById((int)pid); return p.ProcessName; } catch { return null; }
    }

    /// <summary>Whether an app is one that's never ended with its window, so the choice to keep it running means nothing.</summary>
    static bool AlwaysRuns(IntPtr h, string exe)
    {
        SC2Switcher.Native.Win.GetWindowThreadProcessId(h, out uint pid);
        string? path = null;
        try { using var p = System.Diagnostics.Process.GetProcessById((int)pid); path = p.MainModule?.FileName; } catch { }
        return SC2Switcher.Shell.AppReaper.AlwaysRuns(exe, path);
    }

    static readonly Mode?[] AppModeCycle = { null, Mode.Xbox, Mode.PlayStation, Mode.KeyboardMouse, Mode.Off };

    string AppModeText(string exe, bool game) => (_engine.Config.AppMode(exe) is { } m ? ModeName(m) : "Default (" + ModeName(_engine.Config.ModeFor(exe, game)) + ")")
        + (_engine.Config.AutoSwitchProfiles ? "" : ", not used: Switch profiles automatically is off");

    string AppSummary(string exe, bool game)
    {
        var c = _engine.Config;
        var p = new List<string> { "Controller: " + AppModeText(exe, game) };
        if (Config.Has(c.AppsNoFullScreen, exe)) p.Add("stays windowed");
        if (Config.Has(c.AppsNoKeyboard, exe)) p.Add("no pop-up keyboard");
        if (Config.Has(c.AppsKeepRunning, exe)) p.Add("keeps running");
        return string.Join(", ", p);
    }

    List<Row> SideRows()
    {
        var l = new List<Row> { new() { Glyph = "\uE72B", Title = "Back", Run = () => Page("app") } };
        if (_target is not { } t || !IsWindow(t.Hwnd)) { l.Add(I("\uE946", "That window has closed", "")); return l; }
        l.Add(H("Put " + t.Name + " next to:"));
        var others = new List<SC2Switcher.Shell.OpenWindow>();
        try { others = SC2Switcher.Shell.AppCatalog.OpenWindows().Where(w => w.Handle != t.Hwnd && !SC2Switcher.Shell.WindowFit.IsGameWindow(w.Handle)).ToList(); } catch { }
        foreach (var w in others)
        {
            var h = w.Handle;
            l.Add(new Row { Glyph = "\uE737", Title = w.AppName ?? w.Exe ?? "Window", Sub = t.Name + " on the left, this on the right", ALabel = "Side by side",
                Run = () => { HideMenu(); SC2Switcher.Shell.WinTools.SideBySide(t.Hwnd, h); },
                X = () => { HideMenu(); SC2Switcher.Shell.WinTools.SideBySide(h, t.Hwnd); }, XLabel = "Swap sides" });
        }
        if (others.Count == 0) l.Add(I("\uE946", "Nothing else is open", "Open the other app first, then come back here"));
        l.Add(H("Or just " + t.Name + " on half the screen"));
        l.Add(new Row { Glyph = "\uE745", Title = "Left half", Run = () => { HideMenu(); SC2Switcher.Shell.WinTools.Half(t.Hwnd, true); } });
        l.Add(new Row { Glyph = "\uE745", Title = "Right half", Run = () => { HideMenu(); SC2Switcher.Shell.WinTools.Half(t.Hwnd, false); } });
        return l;
    }

    List<Row> AppRows()
    {
        var l = new List<Row> { new() { Glyph = "\uE72B", Title = "Back", Run = () => Page("main") } };
        if (_target is not { } t || !IsWindow(t.Hwnd) || ExeOf(t.Hwnd) is not { } exe) { l.Add(I("\uE946", "That app has closed", "Open it again to change its settings")); return l; }
        var c = _engine.Config;
        bool game = SC2Switcher.Shell.WindowFit.IsGameWindow(t.Hwnd);
        string whose = Shared(exe) is { } all ? "all " + all : t.Name;
        void Save() { c.Save(); _engine.ProfilesEdited(); Rebuild(); }
        void CycleMode(int d)
        {
            int i = Array.IndexOf(AppModeCycle, c.AppMode(exe));
            var next = AppModeCycle[(i + d + AppModeCycle.Length) % AppModeCycle.Length];
            c.SetAppMode(exe, Shared(exe) ?? t.Name, next); Save();
        }
        if (!game)
        {
            bool fitted = SC2Switcher.Shell.WindowFit.IsFitted(t.Hwnd);
            l.Add(H("Window"));
            l.Add(new Row { Glyph = fitted ? "\uE73F" : "\uE740", Title = fitted ? "Make it a window" : "Make it full screen", Sub = fitted ? "With a border, so you can move and size it" : "Fills the screen, no border",
                Run = () => { HideMenu(); SC2Switcher.Shell.WindowFit.ToggleFit(t.Hwnd); SC2Switcher.Shell.Foreground.Bring(t.Hwnd); } });
            l.Add(new Row { Glyph = "\uE745", Title = "Side by side ›", Sub = "Next to another open window, or on half the screen", Run = () => Page("side") });
            l.Add(new Row { Glyph = "\uE921", Title = "Minimize", Sub = "It stays open in Recent Apps", Run = () => { HideMenu(); SC2Switcher.Shell.WinTools.Minimize(t.Hwnd); } });
        }
        l.Add(H(game ? t.Name : "Settings for " + whose));
        l.Add(new Row { Glyph = ModeGlyph(c.ModeFor(exe, game)), TextGlyph = IsTextGlyph(c.ModeFor(exe, game)), Title = "Controller mode", SubF = () => AppModeText(exe, game),
            Run = () => CycleMode(1), ALabel = "Next", Adjust = CycleMode });
        l.Add(new Row { Glyph = "\uE7FC", Title = "Sticks, triggers, gyro and buttons", Sub = "Its own copy of your controller settings",
            Run = () =>
            {
                var prof = c.OwnProfile(exe, Shared(exe) ?? t.Name); c.Save(); _engine.ProfilesEdited();
                HideMenu(); OpenProfile(prof);
            } });
        if (game)
        {
            var mp = c.ProfileFor(exe);
            bool mpOn = !ReferenceEquals(mp, c.Default) && mp.MultiplePlayers;
            var mode = c.ModeFor(exe, game);
            l.Add(new Row
            {
                Glyph = "\uE716", Title = "Multiple players", Chip = mpOn ? "ON" : "OFF", ALabel = mpOn ? "Turn off" : "Turn on",
                SubF = () => "Each extra controller is its own player" + (mode != Mode.Xbox ? ". Needs Xbox mode" : "") + (!c.AutoSwitchProfiles ? ". Needs Switch profiles automatically" : ""),
                Run = () =>
                {
                    if (c.AppMode(exe) == null) c.SetAppMode(exe, t.Name, Mode.Xbox);
                    var prof = c.ProfileFor(exe);
                    prof.MultiplePlayers = !mpOn;
                    Save();
                },
            });
        }
        Row Flip(string glyph, string title, string sub, List<string> list, bool inverted)
        {
            bool on = Config.Has(list, exe) != inverted;
            return new Row { Glyph = glyph, Title = title, Sub = sub, Chip = on ? "ON" : "OFF", ALabel = on ? "Turn off" : "Turn on",
                Run = () => { Config.SetIn(list, exe, inverted ? on : !on); Save(); } };
        }
        if (!game)
        {
            l.Add(Flip("\uE740", "Opens full screen", c.AppsFullScreen ? "Every time it opens, with no border" : "Off for every app in Settings, Personalisation", c.AppsNoFullScreen, true));
        }
        l.Add(Flip("\uE765", "Pop-up keyboard", "Opens when you pick one of its text boxes", c.AppsNoKeyboard, true));
        if (AlwaysRuns(t.Hwnd, exe)) l.Add(I("\uE7E8", "Keeps running when you leave it", "This app is never closed with its window"));
        else l.Add(Flip("\uE7E8", "Keep running when you leave it", "Off: it's closed fully a few seconds after its window goes", c.AppsKeepRunning, false));
        return l;
    }

    static string Chip(bool? on) => on == null ? "…" : on.Value ? "ON" : "OFF";

    const string LosesController = "Your controller may stop working";

    /// <summary>Turning Bluetooth off can switch off the controller you're holding, the only thing here that could turn it on again: that takes a second press.</summary>
    bool SureWithoutBluetooth(string title)
    {
        long now = Environment.TickCount64;
        if (!_engine.ActiveNeedsBluetooth || (_armed?.Title == title && now < _armedUntil)) { _armed = null; return true; }
        _armed = _rows.FirstOrDefault(r => r.Title == title && !r.Header); _armedUntil = now + 6000;
        Dirty();
        return false;
    }

    /// <summary>Turns the sound up or down, and on again if it was muted.</summary>
    void Louder(int d)
    {
        AudioApi.SetVolume(true, AudioApi.GetVolume(true) + d * 0.05f);
        if (AudioApi.GetMute(true)) { AudioApi.SetMute(true, false); Rebuild(); }
    }

    static void ForDesktop() { if (!SC2Switcher.Shell.WindowsParts.Explorer.TrayThere) Osd.Show("Getting Windows ready. This takes a few seconds"); }

    List<Row> QuickRows()
    {
        var l = new List<Row> { new() { Glyph = "\uE72B", Title = "Back", Run = () => Page("main") } };
        bool noWifi = QuickSettings.Loaded && QuickSettings.Wifi == null, noBluetooth = QuickSettings.Loaded && QuickSettings.Bluetooth == null;
        if (noWifi) l.Add(I("\uE701", "Wi-Fi", "Not available on this PC"));
        else l.Add(new Row { Glyph = "\uE701", Title = "Wi-Fi", SubF = () => Devices.List.FirstOrDefault(d => d.Kind == "Wi-Fi" && d.Connected)?.Name ?? (QuickSettings.Wifi == true ? "Not connected" : "Off"),
            Chip = Chip(QuickSettings.Wifi), ALabel = QuickSettings.Wifi == true ? "Turn off" : "Turn on",
            Run = () => { if (QuickSettings.Wifi is bool w) { QuickSettings.Wifi = !w; QuickSettings.SetRadio(Windows.Devices.Radios.RadioKind.WiFi, !w); Rebuild(); } },
            X = () => { HideMenu(); OpenWinSettings("Network"); }, XLabel = "Networks" });
        if (noBluetooth) l.Add(I("\uE702", "Bluetooth", "Not available on this PC"));
        else l.Add(new Row { Glyph = "\uE702", Title = "Bluetooth", Sub = Devices.ConnectedCount > 0 ? $"{Devices.ConnectedCount} connected" : "No devices connected",
            Chip = Chip(QuickSettings.Bluetooth), ALabel = QuickSettings.Bluetooth == true ? "Turn off" : "Turn on",
            Again = "turn it off", AgainSub = LosesController,
            Run = () => { if (QuickSettings.Bluetooth is bool b && (!b || SureWithoutBluetooth("Bluetooth"))) { QuickSettings.Bluetooth = !b; QuickSettings.SetRadio(Windows.Devices.Radios.RadioKind.Bluetooth, !b); Rebuild(); } },
            X = () => { HideMenu(); OpenWinSettings("Bluetooth"); }, XLabel = "Devices" });
        if (!noWifi) l.Add(new Row { Glyph = "\uE709", Title = "Airplane mode", Sub = "Turns off Wi-Fi and Bluetooth", Chip = QuickSettings.Wifi == null ? "…" : QuickSettings.Airplane ? "ON" : "OFF",
            ALabel = QuickSettings.Airplane ? "Turn off" : "Turn on",
            Again = "turn it on", AgainSub = LosesController,
            Run = () => { bool on = !QuickSettings.Airplane; if (on && !SureWithoutBluetooth("Airplane mode")) return; QuickSettings.SetAirplane(on); Rebuild(); } });
        l.Add(new Row { Glyph = "\uE767", Title = "Volume", SubF = () => AudioApi.GetMute(true) ? "Muted" : $"{AudioApi.GetVolume(true) * 100:0}%",
            Level = () => AudioApi.GetVolume(true), Adjust = Louder,
            Run = () => { AudioApi.SetMute(true, !AudioApi.GetMute(true)); Rebuild(); }, ALabel = AudioApi.GetMute(true) ? "Unmute" : "Mute" });
        if (QuickSettings.Brightness != null)
            l.Add(new Row { Glyph = "\uE706", Title = "Brightness", SubF = () => $"{(QuickSettings.Brightness ?? 0) * 100:0}%", Level = () => QuickSettings.Brightness ?? 0, Adjust = QuickSettings.AdjustBrightness });
        l.Add(new Row { Glyph = "\uE708", Title = "Night light", Sub = QuickSettings.NightLight == null ? "Opens Windows' night light settings the first time" : "Warmer colours, easier on the eyes at night",
            Chip = QuickSettings.NightLight == null ? null : Chip(QuickSettings.NightLight), ALabel = QuickSettings.NightLight == true ? "Turn off" : "Turn on",
            Run = () => { if (QuickSettings.NightLight == null) { HideMenu(); SC2Switcher.Shell.ShellMode.Launch("ms-settings:nightlight"); return; } QuickSettings.NightLight = !QuickSettings.NightLight; QuickSettings.SetNightLight(QuickSettings.NightLight.Value); Rebuild(); } });
        l.Add(new Row { Glyph = "\uE7ED", Title = "Do not disturb", Sub = "No notifications from Windows until you turn this off", Chip = Chip(QuickSettings.DoNotDisturb),
            ALabel = QuickSettings.DoNotDisturb ? "Turn off" : "Turn on", Run = () => { QuickSettings.SetDoNotDisturb(!QuickSettings.DoNotDisturb); Rebuild(); } });
        l.Add(new Row { Glyph = "\uEC15", Title = "Cast to a screen", Sub = "A TV or wireless display nearby", Run = () => { HideMenu(); ForDesktop(); SC2Switcher.Shell.WinTools.Cast(); } });
        l.Add(new Row { Glyph = "\uE7F4", Title = "Second screen", Sub = "Duplicate, extend or use only one screen", Run = () => { HideMenu(); ForDesktop(); SC2Switcher.Shell.WinTools.Project(); } });
        return l;
    }

    List<Row> PowerRows()
    {
        var l = new List<Row> { new() { Glyph = "\uE72B", Title = "Back", Run = () => Page("main") } };
        if (IsGameMode()) l.Add(new Row { Glyph = "\uE7F4", Title = "Switch to Windows desktop", Sub = "Stays there until you return to game mode", Run = () => { HideMenu(); SetGameMode(false); } });
        else l.Add(new Row { Glyph = "\uE7FC", Title = "Return to game mode", Sub = "Back to Home, without the taskbar", Run = () => { HideMenu(); SetGameMode(true); } });
        l.Add(new Row { Glyph = Theme.GlyphGame, Title = "Turn off controller", SubF = () => $"Or hold Home and press {Kit.Say("Y")}", Run = () => { HideMenu(); ThreadPool.QueueUserWorkItem(_ =>
        {
            bool there = _engine.Connected;
            if (!_engine.PowerOffController()) _engine.Ui.Post(_ => Osd.Show(there ? "This controller can't be turned off from here" : "No controller is connected"), null);
        }); } });
        l.Add(new Row { Glyph = "\uE72E", Title = "Lock", Sub = "Your apps stay open", Run = () => { HideMenu(); SC2Switcher.Shell.WinTools.Lock(); } });
        l.Add(Confirmed("\uE748", "Switch user", SC2Switcher.Shell.WinTools.SwitchUser));
        l.Add(Confirmed("\uE708", "Sleep", SC2Switcher.Shell.ShellMode.Sleep));
        l.Add(Confirmed("\uE777", "Restart", SC2Switcher.Shell.ShellMode.Restart));
        l.Add(Confirmed(Theme.GlyphPower, "Shut down", SC2Switcher.Shell.ShellMode.ShutDown));
        l.Add(Confirmed("\uE748", "Sign out", SC2Switcher.Shell.ShellMode.SignOut));
        return l;
    }

    Row Confirmed(string glyph, string title, Action act)
    {
        var r = new Row { Glyph = glyph, Title = title, Sub = "" };
        r.Run = () =>
        {
            long now = Environment.TickCount64;
            var next = SC2Switcher.Shell.ConfirmRule.Press(_armed?.Title == title, _armedUntil, now);
            if (next == SC2Switcher.Shell.ConfirmRule.Next.Ignore) return;
            if (next == SC2Switcher.Shell.ConfirmRule.Next.Ask) { _armed = r; _armedUntil = now + SC2Switcher.Shell.ConfirmRule.StandsMs; Dirty(); return; }
            _armed = null; HideMenu(); act();
        };
        return r;
    }

    List<Row> NotificationRows()
    {
        var l = new List<Row>();
        var list = Notifs.Visible.ToList();
        if (list.Count == 0) { l.Add(I("\uE73E", "You're all caught up", "New Windows notifications show up here and on Home's banner")); return l; }
        l.Add(new Row { Glyph = "\uE74D", Title = "Clear all", Sub = $"{list.Count} notification{(list.Count == 1 ? "" : "s")}", Run = () => { Notifs.ClearAll(); Rebuild(); } });
        foreach (var n in list.Take(40))
        {
            var nn = n;
            var act = n.Actions.FirstOrDefault();
            l.Add(new Row
            {
                Id = "notification " + n.Id, Glyph = AppGlyph(n.AppId), Title = n.Title, Sub = n.App + ": " + n.Body, Chip = Hub.Ago(n.At), Long = true,
                Run = () => { HideMenu(); Notifs.Dismiss(nn); Notifs.Open(nn); }, ALabel = "Open",
                X = () => { Notifs.Dismiss(nn); Rebuild(); }, XLabel = "Dismiss",
                Y = act.Uri == null ? null : () => { HideMenu(); Notifs.Dismiss(nn); Notifs.Press(nn, act.Uri); }, YLabel = act.Label,
            });
        }
        return l;
    }

    static string AppGlyph(string id) =>
        id.Contains("YourPhone", StringComparison.OrdinalIgnoreCase) ? "\uE8EA" :
        id.StartsWith("launcher:") ? Launchers.Find(id[9..])?.Glyph ?? "\uE7FC" :
        id.Contains("Steam", StringComparison.OrdinalIgnoreCase) ? "\uE7FC" :
        id.Contains("Update", StringComparison.OrdinalIgnoreCase) ? "\uE895" :
        id.Contains("Defender", StringComparison.OrdinalIgnoreCase) || id.Contains("SecHealth", StringComparison.OrdinalIgnoreCase) ? "\uE83D" :
        id.Contains("VPN", StringComparison.OrdinalIgnoreCase) ? "\uE705" : "\uEA8F";

    Image? _art; byte[]? _artBytes;

    List<Row> MediaRows()
    {
        var l = new List<Row>();
        var now = Media.Current;
        if (Media.Art != _artBytes)
        {
            _artBytes = Media.Art; _art?.Dispose(); _art = null;
            try { if (_artBytes != null) using (var ms = new MemoryStream(_artBytes)) _art = new Bitmap(Image.FromStream(ms)); } catch { }
        }
        if (now != null)
            l.Add(new Row
            {
                Card = true, Glyph = "\uE8D6", Title = now.Title, Sub = now.Artist.Length > 0 ? now.Artist + ", " + now.App : now.App, Icon = _art,
                Run = Media.PlayPause, ALabel = now.Playing ? "Pause" : "Play",
                Adjust = d => { if (d < 0) Media.Prev(); else Media.Next(); }, Level = () => Media.Current is { Len.TotalSeconds: > 0 } c ? (float)(c.Pos.TotalSeconds / c.Len.TotalSeconds) : 0,
            });
        else l.Add(I("\uE8D6", "Nothing playing", "Music, videos and the built-in player show up here"));

        int n = Music.TrackCount;
        string folder = Path.GetFileName(Music.Folder.TrimEnd('\\')) is { Length: > 0 } fn ? fn : Music.Folder;
        l.Add(new Row
        {
            Glyph = "\uE93C", Title = "Music player",
            Sub = Music.Active ? (Music.Playing ? "Playing" : "Paused") + $", {n} songs in {folder}, shuffle {(Music.Shuffle ? "on" : "off")}"
                : n > 0 ? $"{n} songs in {folder}, shuffle {(Music.Shuffle ? "on" : "off")}" : Music.Looking ? $"Looking for songs in {folder}" : $"No songs in {folder} yet. Pick a folder in Settings, Personalisation",
            Run = () => { if (Music.Active) Music.PlayPause(); else Music.Start(); Later(); }, ALabel = Music.Active ? (Music.Playing ? "Pause" : "Play") : "Play my music",
            X = () => { _engine.Config.MusicShuffle = !_engine.Config.MusicShuffle; _engine.Config.Save(); Rebuild(); }, XLabel = "Shuffle",
            Y = Music.Active ? () => { Music.Stop(); Rebuild(); } : null, YLabel = "Stop",
            Adjust = Music.Active ? d => { if (d < 0) Music.Prev(); else Music.Next(); Later(); } : null,
        });

        if (SC2Switcher.Shell.Hdr.Supported()) l.Add(H("Picture"));
        if (SC2Switcher.Shell.Hdr.Supported())
        {
            bool on = SC2Switcher.Shell.Hdr.On();
            l.Add(new Row
            {
                Glyph = "\uE706", Title = "HDR", Chip = on ? "ON" : "OFF", ALabel = on ? "Turn off" : "Turn on",
                SubF = () => SC2Switcher.Shell.Hdr.On() ? "Brightness of normal content: " + SC2Switcher.Shell.Hdr.SdrPercent() + "%" : "Turn it on for HDR games and videos",
                Run = () => { SC2Switcher.Shell.Hdr.Set(!SC2Switcher.Shell.Hdr.On()); Rebuild(); },
                Adjust = d => { if (SC2Switcher.Shell.Hdr.On()) { SC2Switcher.Shell.Hdr.StepSdr(d); Rebuild(); } },
            });
        }
        l.Add(H("Sound"));
        if (AudioApi.HasDevice(true))
        {
            l.Add(new Row
            {
                Glyph = AudioApi.GetMute(true) ? "\uE74F" : "\uE767", Title = "Volume", SubF = () => AudioApi.GetMute(true) ? "Muted" : $"{Math.Round(AudioApi.GetVolume(true) * 100)}%",
                Level = () => AudioApi.GetVolume(true), Adjust = Louder,
                Run = () => { AudioApi.SetMute(true, !AudioApi.GetMute(true)); Rebuild(); }, ALabel = AudioApi.GetMute(true) ? "Unmute" : "Mute",
            });
            l.Add(Picker("\uE7F5", "Output", true));
        }
        if (AudioApi.HasDevice(false))
        {
            l.Add(H("Microphone"));
            l.Add(Picker("\uE720", "Microphone", false));
            l.Add(new Row
            {
                Glyph = AudioApi.GetMute(false) ? "\uF781" : "\uE720", Title = "Mic level", SubF = () => AudioApi.GetMute(false) ? "Muted" : $"{Math.Round(AudioApi.GetVolume(false) * 100)}%",
                Level = () => AudioApi.GetVolume(false), Adjust = d => AudioApi.SetVolume(false, AudioApi.GetVolume(false) + d * 0.05f),
                Run = () => { AudioApi.SetMute(false, !AudioApi.GetMute(false)); Rebuild(); }, ALabel = AudioApi.GetMute(false) ? "Unmute mic" : "Mute mic",
            });
        }
        var apps = AudioApi.Apps();
        if (apps.Count > 0)
        {
            l.Add(H("Apps"));
            foreach (var a in apps)
            {
                var pid = a.Pid;
                l.Add(new Row
                {
                    Id = "app volume " + pid, Glyph = a.Muted ? "\uE74F" : "\uE767", Title = a.Name, SubF = () => $"{Math.Round(AudioApi.AppGet(pid) * 100)}%",
                    Level = () => AudioApi.AppGet(pid), Adjust = d => AudioApi.AppSet(pid, AudioApi.AppGet(pid) + d * 0.05f),
                    Run = () => { AudioApi.AppMute(pid, !a.Muted); Rebuild(); }, ALabel = a.Muted ? "Unmute" : "Mute",
                });
            }
        }
        return l;
    }

    Row Picker(string glyph, string title, bool render)
    {
        var devs = AudioApi.Devices(render);
        var cur = devs.FirstOrDefault(d => d.IsDefault);
        return new Row
        {
            Glyph = glyph, Title = title, Sub = (cur?.Name ?? "None") + (devs.Count > 1 ? $" ({devs.Count} to pick from)" : ""),
            Adjust = devs.Count > 1 ? d =>
            {
                int i = devs.FindIndex(x => x.IsDefault);
                var next = devs[((i + d) % devs.Count + devs.Count) % devs.Count];
                AudioApi.SetDefault(next.Id);
                Rebuild();
            } : null,
            Run = () => OpenWinSettings("Sound"), ALabel = "Sound settings",
        };
    }

    void Later() => Task.Delay(500).ContinueWith(_ => { try { BeginInvoke(Rebuild); } catch { } });

    List<Row> DeviceRows()
    {
        var l = new List<Row>();
        var devs = Devices.List;
        l.Add(H("Bluetooth"));
        if (Devices.BluetoothOn is { } on)
            l.Add(new Row { Glyph = "\uE702", Title = "Bluetooth", Sub = on ? "On" : "Off", Chip = on ? "ON" : "OFF", Again = "turn it off", AgainSub = LosesController, Run = () => { if (on && !SureWithoutBluetooth("Bluetooth")) return; Devices.SetBluetooth(!on); }, ALabel = on ? "Turn off" : "Turn on" });
        else l.Add(I("\uE702", "Bluetooth", "Not available on this PC"));
        foreach (var d in devs.Where(d => d.Kind == "Bluetooth"))
            l.Add(new Row { Glyph = d.Glyph, Title = d.Name, Sub = d.Detail, Chip = d.Connected ? "CONNECTED" : null, Run = () => { HideMenu(); OpenWinSettings("Bluetooth"); }, ALabel = "Manage" });
        l.Add(new Row { Glyph = "\uE710", Title = "Add a device", Sub = "Pair headphones, controllers, keyboards and more", Run = () => { HideMenu(); OpenWinSettings("Bluetooth"); } });
        var ctl = devs.FirstOrDefault(d => d.Kind == "Controller");
        if (ctl != null) { l.Add(H("Controller")); l.Add(new Row { Glyph = ctl.Glyph, Title = ctl.Name, Sub = ctl.Detail, Chip = ctl.Connected ? "CONNECTED" : null, Run = () => { HideMenu(); _openSettings(); }, ALabel = "Controller settings" }); }
        foreach (var w in devs.Where(d => d.Kind == "Wi-Fi"))
        {
            l.Add(H("Wi-Fi"));
            l.Add(new Row { Glyph = w.Glyph, Title = w.Name, Sub = w.Detail, Chip = w.Connected ? "CONNECTED" : null, Run = () => { HideMenu(); OpenWinSettings("Network"); }, ALabel = "Networks" });
        }
        var rx = devs.Where(d => d.Kind == "Receiver").ToList();
        if (rx.Count > 0) { l.Add(H("Wireless receivers")); foreach (var d in rx) l.Add(I(d.Glyph, d.Name, d.Detail)); }
        return l;
    }

    string _linkPage = ""; bool _back; readonly Dictionary<string, string> _linkSel = new();   // where you were on each page, for coming back
    string _said = ""; long _saidAt;   // what Link to Switch says, for a few seconds at the bottom
    void LinkChanged()
    {
        if (!Visible) return; if (_tab != 4) { Dirty(); return; }
        if (LinkMenu.Waiting || LinkMenu.Page == _linkPage) { Rebuild(); if (_sel < 0 || _sel >= _rows.Count || !Selectable(_rows[_sel])) { _sel = FirstSel(0); Dirty(); } return; }
        // another page: start at its top, or where you left it when you came back
        bool back = _back; _back = false; _linkPage = LinkMenu.Page; _armed = null; _list.Reset(); _rows = Build(); _lastBuild = Environment.TickCount64;
        int i = back && _linkSel.TryGetValue(_linkPage, out var id) ? _rows.FindIndex(r => r.Id == id) : -1; _sel = i >= 0 ? i : FirstSel(0); Dirty();
    }

    /// <summary>Link to Switch's own menu, in place of Phone Link when it's on this PC.</summary>
    List<Row> LinkRows()
    {
        var l = new List<Row>();
        if (LinkMenu.Deep) l.Add(H(LinkMenu.Title));
        if (LinkMenu.Waiting) { l.Add(I("\uE895", "One moment", "")); return l; }
        foreach (var x in LinkMenu.Rows)
        {
            var it = x; Hue? hue = Enum.TryParse<Hue>(x.Hue, out var c) ? c : null;
            if (x.Head) { l.Add(H(x.Title)); continue; }
            var r = new Row
            {
                Id = "link " + x.Id, Glyph = x.Glyph, Title = x.Title, Sub = x.Sub, Info = x.Info, Long = x.Long, Icon = x.Pic, Big = x.PicHeight, Tint = hue, Chip = x.On is { } on ? on ? "ON" : "OFF" : x.End.Length > 0 ? x.End : null,
                ALabel = x.ALabel.Length > 0 ? x.ALabel : x.On is { } o ? o ? "Turn off" : "Turn on" : null, XLabel = x.XLabel, YLabel = x.YLabel,
                Run = x.A ? () => { _linkSel[LinkMenu.Page] = "link " + it.Id; LinkMenu.Press(it); } : null, X = x.X ? () => LinkMenu.PressX(it) : null, Y = x.Y ? () => LinkMenu.PressY(it) : null, Adjust = x.Adjust ? d => LinkMenu.Step(it, d) : null,
            };
            if (x.Level is { } lv) r.Level = () => lv;
            if (x.Sure) r.Run = () =>
            {
                long now = Environment.TickCount64;
                if (_armed?.Id != r.Id || now > _armedUntil) { _armed = r; _armedUntil = now + 3000; Dirty(); return; }
                _armed = null; LinkMenu.Press(it);
            };
            l.Add(r);
        }
        return l;
    }

    bool _tryLink;
    /// <summary>Link to Switch has the Phone section, unless Phone Link is already set up and no phone was added to Link to Switch.</summary>
    bool UsesLink => LinkMenu.Installed && (_tryLink || LinkMenu.Paired || !Phone.Linked);

    List<Row> PhoneRows()
    {
        if (UsesLink) { if (Visible) LinkMenu.Open(); return LinkRows(); }
        var l = new List<Row>();
        if (!Phone.Installed)
        {
            l.Add(new Row { Glyph = "\uE8EA", Title = "Set up Phone Link", Sub = "It opens in the Microsoft Store", Run = () => { HideMenu(); Phone.Open(); }, ALabel = "Open the Store" });
            l.Add(I("\uE946", "How it works", "Install Phone Link here and Link to Windows on your phone, then sign in to both. Texts, calls and phone notifications show up in this section."));
            return l;
        }
        l.Add(new Row { Glyph = "\uE8EA", Title = "Open Phone Link", Sub = SC2Switcher.Shell.WindowsParts.IsOff("phone") ? "Off in game mode to save memory. Opening it starts it again" : Phone.Linked ? "Texts, calls, photos and apps from your phone" : "Finish linking your phone", Run = () => { HideMenu(); Phone.Open(); } });
        if (Phone.Alerts.Count > 0)
        {
            l.Add(H("From your phone"));
            foreach (var n in Phone.Alerts.Take(15)) { var nn = n; l.Add(new Row { Id = "alert " + n.Id, Glyph = "\uE8EA", Title = n.Title, Sub = n.Body, Chip = Hub.Ago(n.At), Run = () => { Notifs.Dismiss(nn); Rebuild(); }, ALabel = "Dismiss" }); }
        }
        if (Phone.Messages.Count > 0)
        {
            l.Add(H("Recent messages"));
            foreach (var m in Phone.Messages.Take(15)) l.Add(new Row { Id = $"message {m.From} {m.At.Ticks} {m.Text}", Glyph = "\uE8BD", Title = m.From, Sub = m.Text, Chip = Hub.Ago(m.At), Run = () => { HideMenu(); Phone.Open(); }, ALabel = "Reply in Phone Link" });
        }
        if (Phone.Alerts.Count == 0 && Phone.Messages.Count == 0) l.Add(I("\uE73E", "Nothing new from your phone", "Texts and phone notifications show up here"));
        if (LinkMenu.Installed) l.Add(new Row { Glyph = "\uE8EA", Title = "Use Link to Switch instead", Sub = "Everything here in this menu, straight over your own network, with no account. Needs its Android app", Long = true, Run = () => { _tryLink = true; SetTab(4); }, ALabel = "Open" });
        return l;
    }

    public static bool IsTextGlyph(Mode m) => m is SC2Switcher.Mode.PlayStation or SC2Switcher.Mode.Off or SC2Switcher.Mode.Desktop;
    public static string ModeName(Mode m) => TrayApp.ModeName(m).Replace("&&", "&");
    public static string ModeGlyph(Mode m) => m switch
    {
        SC2Switcher.Mode.Xbox => Theme.GlyphGame, SC2Switcher.Mode.PlayStation => "△○✕□", SC2Switcher.Mode.KeyboardMouse => Theme.GlyphKeyboard, _ => "◉ ◉",
    };

    // ------------------------------------------------------------------ state

    /// <summary>Straight to the power choices (Home's Power tile).</summary>
    public void ShowPower() { ShowMenu(); if (_tab != 0) SetTab(0); Page("power"); }

    /// <summary>What the rows show may have changed: work it out again at the next drawing.</summary>
    void Dirty() { _looks = null; Invalidate(); }

    void Page(string p, bool keep = false)
    {
        _page = p; _armed = null; _list.Reset();
        _rows = Build(); _lastBuild = Environment.TickCount64;
        _sel = keep ? Math.Clamp(_sel, 0, Math.Max(0, _rows.Count - 1)) : FirstSel(p == "perf" ? _rows.FindIndex(r => r.Picked) : p == "modes" ? _rows.FindIndex(r => r.Mode == _engine.PickedMode) : p == "main" ? 0 : 1);
        Dirty();
    }

    void Rebuild()
    {
        if (!Visible) return;
        string? key = _sel < _rows.Count ? _rows[_sel].Key : null;
        int old = _sel;
        _rows = Build(); _lastBuild = Environment.TickCount64;
        int i = key == null ? -1 : _rows.FindIndex(r => r.Key == key);
        _sel = i >= 0 ? i : FirstSel(Math.Min(old, _rows.Count - 1));
        Dirty();
    }

    int FirstSel(int from)
    {
        from = Math.Max(0, from);
        for (int i = from; i < _rows.Count; i++) if (Selectable(_rows[i])) return i;
        for (int i = from - 1; i >= 0; i--) if (Selectable(_rows[i])) return i;
        return 0;
    }

    static bool Selectable(Row r) => !r.Header && (!r.Info || r.Run != null);

    public void Toggle() { if (Visible) HideMenu(); else ShowMenu(); }

    /// <summary>Opens the menu on a section: 0 Menu, 1 Notifications, 2 Media, 3 Devices, 4 Phone.</summary>
    public void ShowSection(int tab) { ShowMenu(); SetTab(tab); }

    /// <summary>The screen the app in front is on: the menu opens there, next to what you're looking at.</summary>
    Screen? _on;
    public void ShowMenu()
    {
        MenuShown();
        bool was = Visible;
        if (!was) { _tab = 0; _page = "main"; var front = FrontApp(); _target = front ?? LastAppTarget(); _on = front is { } f ? Screen.FromHandle(f.Item1) : Screen.PrimaryScreen!; M.Clear(); _list.Reset(); }
        _rows = Build(); _lastBuild = Environment.TickCount64;
        _sel = FirstSel(0);
        var sb = (_on ?? Screen.PrimaryScreen!).Bounds;
        U = Kit.Unit(sb.Size);
        _targetX = sb.Left;
        Bounds = new Rectangle(was ? _targetX : _targetX - Slide, sb.Top, (int)(704 * U), sb.Height);
        if (!was) { Opacity = 0; _animStart = Environment.TickCount64; }
        Dirty();
        if (!Visible) Show();
        Win.SetWindowPos(Handle, Win.HWND_TOPMOST, 0, 0, 0, 0, Win.SWP_NOMOVE | Win.SWP_NOSIZE | Win.SWP_NOACTIVATE | Win.SWP_SHOWWINDOW);
        _engine.PushNav(this);
        _anim.Start();
        _clock.Start();
        SC2Switcher.Shell.Quiet.Wake();
        QuickSettings.Refresh();
        Task.Run(() => { Notifs.Poll(); Devices.Poll(true); Phone.Poll(); });
        if (LinkMenu.Installed && LinkMenu.Paired) LinkMenu.Open();
    }

    public void HideMenu()
    {
        MenuHidden();
        AskKeyboard.Shut(); LinkMenu.Close(); _linkPage = "";
        _engine.PopNav(this);
        _anim.Stop();
        _clock.Stop();
        Hide();
    }

    int Slide => (int)(120 * U);

    void Animate()
    {
        double t = Math.Min(1, (Environment.TickCount64 - _animStart) / 180.0);
        double e = 1 - Math.Pow(1 - t, 3);
        Opacity = 0.99 * e;
        Left = (int)(_targetX - Slide * (1 - e));
        if (t >= 1) _anim.Stop();
    }

    // ------------------------------------------------------------------ input

    void SetTab(int t)
    {
        _tab = ((t % TabNames.Length) + TabNames.Length) % TabNames.Length;
        if (_tab == 4 && UsesLink) LinkMenu.Open();
        _page = "main"; _armed = null; _list.Reset();
        _rows = Build(); _lastBuild = Environment.TickCount64;
        _sel = FirstSel(0);
        Dirty();
    }

    public void Nav(NavKey k)
    {
        if (_rows.Count == 0) _rows = Build();
        var row = _sel < _rows.Count ? _rows[_sel] : null;
        switch (k)
        {
            case NavKey.Up: MoveSel(-1); break;
            case NavKey.Down: MoveSel(1); break;
            case NavKey.Left: if (row?.Adjust != null) { row.Adjust(-1); _engine.Haptic(); Dirty(); } break;
            case NavKey.Right: if (row?.Adjust != null) { row.Adjust(1); _engine.Haptic(); Dirty(); } break;
            case NavKey.LB: SetTab(_tab - 1); _engine.Haptic(); break;
            case NavKey.RB: SetTab(_tab + 1); _engine.Haptic(); break;
            case NavKey.A: if (row?.Run != null) { _engine.Haptic(); row.Run(); if (Visible) Dirty(); } break;
            case NavKey.X: if (row?.X != null) { _engine.Haptic(); row.X(); } break;
            case NavKey.Y: if (row?.Y != null) { _engine.Haptic(); row.Y(); } break;
            case NavKey.B:
                if (_tab == 0 && _page != "main") Page("main");
                else if (_tab == 4 && LinkMenu.Deep) { _back = true; LinkMenu.Back(); }
                else if (_tab != 0) SetTab(0);
                else HideMenu();
                break;
            case NavKey.QAM: SC2Switcher.Shell.ModePopup.Instance?.ShowPopup(); break;
        }
    }

    void MoveSel(int d)
    {
        int n = Kit.Step(_sel, d, _rows.Count, i => Selectable(_rows[i]));
        if (n != _sel) { _sel = n; _armed = null; _engine.Haptic(); Dirty(); }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Up: Nav(NavKey.Up); break;
            case Keys.Down: Nav(NavKey.Down); break;
            case Keys.Left: Nav(NavKey.Left); break;
            case Keys.Right: Nav(NavKey.Right); break;
            case Keys.PageUp: Nav(NavKey.LB); break;
            case Keys.PageDown: Nav(NavKey.RB); break;
            case Keys.Enter: case Keys.Space: Nav(NavKey.A); break;
            case Keys.Escape: Nav(NavKey.B); break;
        }
    }

    protected override void OnMouseDown(MouseEventArgs e) { _engine.KeysUsed(true); base.OnMouseDown(e); if (e.Button == MouseButtons.Right) Nav(NavKey.B); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        int t = Array.FindIndex(_tabHit, r => r.Contains(e.Location));
        if (t >= 0) { SetTab(t); return; }
        foreach (var (r, i) in _hit) if (r.Contains(e.Location) && i < _rows.Count && Selectable(_rows[i])) { _sel = i; Nav(NavKey.A); return; }
    }

    // ------------------------------------------------------------------ drawing

    // Mini icons of what's running, drawn on the Recent Apps row.
    List<Image> _running = new(); bool _loadingRunning; long _runningAt;
    void LoadRunning()
    {
        if (_loadingRunning || Environment.TickCount64 - _runningAt < 3000) return; _loadingRunning = true; _runningAt = Environment.TickCount64;
        Task.Run(SC2Switcher.Shell.AppCatalog.OpenWindows).ContinueWith(t =>
        {
            _loadingRunning = false;
            if (!t.IsCompletedSuccessfully || IsDisposed) return;
            var icons = t.Result.Where(w => w.Icon != null).Select(w => w.Icon!).ToList();
            BeginInvoke(() => { foreach (var old in _running) old.Dispose(); _running = icons; Dirty(); });
        });
    }

    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (Visible) LoadRunning(); }

    bool _renderSwitcherRow;   // pictures only: show the row as with an Xbox controller

    /// <summary>The colour of a row, by what it does.</summary>
    Hue HueOf(Row it)
    {
        if (it.Tint is { } own) return own;
        if (it.Danger) return Hue.Amber;
        if (it.Mode != null) return it.Mode switch { SC2Switcher.Mode.Xbox => Hue.Green, SC2Switcher.Mode.PlayStation => Hue.Blue, SC2Switcher.Mode.KeyboardMouse => Hue.Amber, _ => Hue.Violet };
        switch (it.Glyph)
        {
            case "\uE7C4": case "\uE721": case "\uE702": case "\uE8AB": return Hue.Blue;   // recent apps, search, bluetooth
            case "\uE8BB": case "\uE7E8": case "\uE74F": case "\uF781": return Hue.Red;    // close, power, muted
            case "\uE737": case "\uE73F": case "\uE740": case "\uE745": case "\uE921": case "\uE922": case "\uE923": return Hue.Violet; // windows
            case "\uE7FC": case "\uE80F": case "\uE73E": return Hue.Green;                 // games, home, all good
            case "\uE765": case "\uE706": case "\uE708": case "\uE774": return Hue.Amber;  // keyboard, brightness, HDR, night light, browser
            case "\uE9E9": case "\uE9D9": case "\uE767": case "\uE701": case "\uEC15": return Hue.Teal;   // quick settings, volume, wi-fi, cast
            case "\uE713": case "\uE716": return Hue.Violet;                               // settings, players
            case "\uE93C": case "\uE768": case "\uE769": case "\uE8D6": case "\uE720": return Hue.Pink; // music, microphone
            case "\uE72B": case "\uE711": case "\uE946": return Hue.Grey;                                 // back, information
        }
        int h = 0; foreach (char ch in it.Title) h = h * 31 + ch;
        return new[] { Hue.Blue, Hue.Teal, Hue.Violet, Hue.Amber, Hue.Pink, Hue.Green }[(h & 0x7fffffff) % 6];
    }

    /// <summary>What a mode's knob shows.</summary>
    public static string ModePic(Mode m) => m switch
    {
        SC2Switcher.Mode.Xbox => Theme.GlyphGame, SC2Switcher.Mode.PlayStation => Theme.GlyphPlayStation, SC2Switcher.Mode.KeyboardMouse => Theme.GlyphKeyboard, _ => Theme.GlyphSteam,
    };

    List<RowLook> Looks(Graphics g)
    {
        var l = new List<RowLook>(_rows.Count);
        foreach (var it in _rows)
        {
            if (it.Header) { l.Add(new RowLook { Header = it.Title, Title = "" }); continue; }
            bool armed = it.Key == _armed?.Key && Environment.TickCount64 < _armedUntil;
            bool more = it.Title.EndsWith(" ›");
            var r = new RowLook
            {
                Glyph = it.TextGlyph ? it.Glyph.StartsWith('△') ? Theme.GlyphPlayStation : Theme.GlyphSteam : it.Glyph, Hue = HueOf(it), Key = it.Key,
                Title = armed ? $"Press {Kit.Say("A")} again to {it.Again ?? it.Title.ToLowerInvariant()}" : more ? it.Title[..^2] : it.Title,
                Sub = armed && it.AgainSub != null ? it.AgainSub : it.SubF?.Invoke() ?? it.Sub, End = more ? "\uE76C" : null,
            };
            if (it.Picked || it.Mode != null && it.Mode == _engine.PickedMode) r.End = "\uE73E";
            if (it.Chip is "ON" or "OFF") r.On = it.Chip == "ON";
            else if (it.Chip != null) r.Value = it.Chip == "CONNECTED" ? "Connected" : it.Chip;
            if (it.Level != null) { r.Level = it.Level(); if (!it.Card) { r.Value = r.Sub; r.Sub = ""; } }
            if (!it.Card && it.Big == 0 && it.Icon != null) r.Image = it.Icon;
            if (it.Card) { r.Height = 236; var row = it; r.Paint = (gg, rr, f) => DrawPlaying(gg, rr, f, row); }
            else if (it.Big > 0) { r.Height = it.Big; var pic = it.Icon; r.Paint = (gg, rr, f) => DrawPicture(gg, rr, pic); }
            else if ((it.Long || it.Info) && r.Sub.Length > 0)
            {
                float w = Width - (28 + 28 + 98 + 48) * U - (r.Value != null ? 130 * U : 0);
                int most = it.Info ? 8 : 3;
                float each = Theme.T(24 * U).GetHeight(g) / U, tall = Theme.Tall(g, r.Sub, Theme.T(24 * U), w) / U;
                if (tall > each * 1.5f) { r.Long = true; r.Height = 60 + MathF.Ceiling(Math.Min(tall, each * most) + 2); }
            }
            l.Add(r);
        }
        return l;
    }

    /// <summary>A photo or a code to scan, as large as its row allows.</summary>
    void DrawPicture(Graphics g, RectangleF r, Image? pic)
    {
        if (pic == null) { Theme.Line(g, "One moment", Theme.T(26 * U), Theme.L.Mist, r, 0); return; }
        float k = Math.Min((r.Width - 40 * U) / pic.Width, (r.Height - 20 * U) / pic.Height), w = pic.Width * k, h = pic.Height * k; var at = new RectangleF(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h);
        var st = g.Save(); using (var p = Theme.Round(at, 14 * U)) g.SetClip(p, System.Drawing.Drawing2D.CombineMode.Intersect); g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(pic, at); g.Restore(st);
    }

    /// <summary>What's playing: its picture, name, how far along it is, and the skip and pause signs.</summary>
    void DrawPlaying(Graphics g, RectangleF r, float f, Row it)
    {
        float u = U, d = 150 * u;
        var ir = new RectangleF(r.X + 22 * u, r.Y + 20 * u, d, d);
        if (it.Icon != null)
        {
            var st = g.Save();
            using (var p = Theme.Round(ir, 12 * u * Theme.L.Corner)) g.SetClip(p, System.Drawing.Drawing2D.CombineMode.Intersect);
            // the whole picture's middle, not a squashed one
            float k = Math.Min(it.Icon.Width, it.Icon.Height);
            g.DrawImage(it.Icon, ir, new RectangleF((it.Icon.Width - k) / 2, (it.Icon.Height - k) / 2, k, k), GraphicsUnit.Pixel);
            g.Restore(st);
        }
        else Kit.Knob(g, ir, it.Glyph, Hue.Pink, f);
        float x = ir.Right + 24 * u, w = r.Right - x - 24 * u;
        var chalk = Theme.Mix(Theme.L.Text, Theme.L.Lit, f); var mist = Theme.Mix(Theme.L.Mist, Theme.L.Lit, f);
        Theme.Line(g, it.Title, Theme.T(33 * u, true), chalk, new RectangleF(x, r.Y + 20 * u, w, 42 * u));
        Theme.Line(g, it.Sub, Theme.T(25 * u), mist, new RectangleF(x, r.Y + 62 * u, w, 34 * u));
        bool on = Media.Current?.Playing == true;
        float cx = x + w / 2, cy = r.Y + 134 * u;
        Theme.Pic(g, "\uE892", 38 * u, chalk, new RectangleF(cx - 110 * u, cy - 24 * u, 48 * u, 48 * u));
        Theme.Pic(g, on ? "\uE769" : "\uE768", 48 * u, chalk, new RectangleF(cx - 28 * u, cy - 28 * u, 56 * u, 56 * u));
        Theme.Pic(g, "\uE893", 38 * u, chalk, new RectangleF(cx + 62 * u, cy - 24 * u, 48 * u, 48 * u));
        var bar = new RectangleF(ir.X, r.Bottom - 48 * u, r.Right - ir.X - 24 * u, 10 * u);
        Kit.Slider(g, bar, it.Level?.Invoke() ?? 0, f, false);
        if (Media.Current is { } c)
        {
            var tf = Theme.T(23 * u); string len = Clock(c.Len);
            Theme.Line(g, Clock(c.Pos), tf, mist, bar.X, bar.Bottom + 18 * u);
            Theme.Line(g, len, tf, mist, bar.Right - Theme.Width(g, len, tf), bar.Bottom + 18 * u);
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; float u = U;
        Theme.Setup(g);
        g.Clear(Theme.L.Panel);
        _minute = DateTime.Now.Minute;
        M.Begin();

        // who you are, the time and the controller's battery
        float cx = Width - 36 * u, my = 72 * u;
        var t = DateTime.Now.ToString("t"); var cf = Theme.H(48 * u);
        cx -= Theme.Width(g, t, cf); Theme.Line(g, t, cf, Theme.L.Text, cx, my);
        cx -= 58 * u; Kit.Battery(g, new RectangleF(cx, my - 20 * u, 40 * u, 40 * u), _engine);
        var ar = new RectangleF(36 * u, 36 * u, 72 * u, 72 * u);
        if (StatusIcons.Avatar() is { } av) g.DrawImage(av, ar); else Kit.Knob(g, ar, "\uE77B", Hue.Blue);
        float nw = cx - 20 * u - ar.Right - 18 * u;
        Theme.Line(g, StatusIcons.Account.Name ?? "Switcher OS", Theme.T(33 * u, true), Theme.L.Text, new RectangleF(ar.Right + 18 * u, 36 * u, nw, 40 * u));
        Theme.Line(g, SC2Switcher.Shell.SteamScreen.SignedIn ? "Online on Steam" : DateTime.Now.ToString("ddd, MMM d"), Theme.T(25 * u), Theme.L.Mist, new RectangleF(ar.Right + 18 * u, 74 * u, nw, 34 * u));

        _tabHit = Kit.Tabs(g, u, 36 * u, 132 * u, TabNames.Select((n, i) => (TabGlyphs[i], n)).ToArray(), _tab, M, "tab", true);
        for (int i = 0; i < _tabHit.Length; i++)
        {
            var (badge, dot) = Indicator(i); var r = _tabHit[i];
            if (badge != null)
            {
                var bf = Theme.T(20 * u, true); float bw = Math.Max(28 * u, Theme.Width(g, badge, bf) + 14 * u);
                var br = new RectangleF(r.Right - bw * 0.72f, r.Y - 4 * u, bw, 28 * u);
                Theme.Fill(g, br, 14 * u, Theme.Bad); Theme.Line(g, badge, bf, Theme.L.Ink, br, 0);
            }
            else if (dot is { } dc && i != _tab) Theme.Dot_(g, r.Right - 10 * u, r.Y + 12 * u, 6 * u, dc);
        }

        _looks ??= Looks(g);
        bool any = _sel < _rows.Count && Selectable(_rows[_sel]);
        var view = new RectangleF(28 * u, 222 * u, Width - 56 * u, Height - (222 + 112) * u);
        Kit.List(g, u, _list, M, view, _looks, _sel, _hit, 84, 18, any);
        if (_running.Count > 0 && _tab == 0 && _page == "main")
            foreach (var (r, i) in _hit.Where(h => h.I < _rows.Count && _rows[h.I].Title == "Recent Apps"))
            {
                float d = 34 * u, x = r.Right - 20 * u, y = r.Y + (r.Height - d) / 2;
                int n = Math.Min(_running.Count, 4);
                for (int k = n - 1; k >= 0; k--) { x -= d; try { g.DrawImage(_running[k], x, y, d, d); } catch { } x -= 10 * u; }
            }

        if (_said.Length > 0 && Environment.TickCount64 - _saidAt < 3500)
        {
            var nr = new RectangleF(36 * u, Height - 178 * u, Width - 72 * u, 64 * u); Theme.Fill(g, nr, 20 * u, Theme.L.Key); Theme.Line(g, _said, Theme.T(26 * u, true), Theme.L.Text, RectangleF.Inflate(nr, -22 * u, 0), 0);
        }
        // what the buttons do on this row
        var row = any ? _rows[_sel] : null;
        var ps = new (string, string?)[]
        {
            ("A", row?.Run != null ? row.ALabel ?? "Select" : null), ("X", row?.X != null ? row.XLabel ?? "" : null), ("Y", row?.Y != null ? row.YLabel ?? "" : null),
            ("◀ ▶", row?.Adjust != null ? "Change" : null), ("B", _tab == 0 && _page == "main" ? "Close" : "Back"),
        };
        float room = Width - 72 * u, k2 = 1;
        while (k2 > 0.6f && Kit.PromptsWidth(g, u * k2, 42, 27, 28, ps) > room) k2 -= 0.05f;
        Kit.PromptsAt(g, u * k2, 36 * u, Height - 56 * u, 42, 27, 28, ps);
        M.End();
    }

    /// <summary>A badge number or a coloured dot for each section tab.</summary>
    (string? Badge, Color? Dot) Indicator(int i)
    {
        switch (i)
        {
            case 0: return (_engine.Problems.Any() ? "!" : null, null);
            case 1: { int n = Notifs.Recent.Count; return (n > 0 ? (n > 9 ? "9+" : n.ToString()) : null, null); }
            case 2: return (null, Media.Current is { Playing: true } ? Theme.L.Go : null);
            case 3: return (null, Devices.ConnectedCount > 0 ? Theme.Knob(Hue.Blue) : null);
            case 4 when UsesLink: return (LinkMenu.Count > 0 ? LinkMenu.Count > 99 ? "99+" : LinkMenu.Count.ToString() : null, null);
            case 4: return (Phone.Alerts.Count > 0 ? Phone.Alerts.Count.ToString() : null, null);
        }
        return (null, null);
    }

    static string Clock(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");

    /// <summary>For checking the look: each section drawn to a picture.</summary>
    public void RenderAll(string folder)
    {
        U = 1; Size = new Size(704, 1080); M.Still = true;
        void Snap(string name)
        {
            _rows = Build(); _sel = FirstSel(Math.Min(_sel, _rows.Count - 1)); _looks = null; _list.Reset();
            using var bmp = new Bitmap(Width, Height);
            using (var g = Graphics.FromImage(bmp)) OnPaint(new PaintEventArgs(g, new Rectangle(0, 0, Width, Height)));
            bmp.Save(Path.Combine(folder, name + ".png"));
        }
        for (int t = 0; t < TabNames.Length; t++) { _tab = t; _page = "main"; _sel = 0; Snap($"menu-{t}-{TabNames[t].ToLowerInvariant()}"); }
        _tab = 0; _renderSwitcherRow = true; _sel = 1; Snap("menu-xbox-switcher-row"); _renderSwitcherRow = false;
        _page = "modes"; _sel = 2; Snap("menu-0-modes");
        SteamDisplay.Start(_engine.Config); _page = "perf"; _sel = 4; Snap("menu-0-performance"); PerfOverlay.Render(folder);
        QuickSettings.Refresh(); Thread.Sleep(1500);
        _page = "quick"; _sel = 1; Snap("menu-0-quick");
        _page = "power"; _sel = 1; Snap("menu-0-power");
        _page = "main"; _sel = 0; M.Still = false;
    }
}
