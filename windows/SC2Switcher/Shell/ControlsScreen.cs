using System.Diagnostics;
using SC2Switcher.UI;

namespace SC2Switcher.Shell;

/// <summary>
/// Shown before a game starts, like SteamOS: the game's art, the controller mode and what every button does.
/// A plays, View opens the controller settings for this game, B cancels.
/// </summary>
internal sealed class ControlsScreen : ScreenForm
{
    readonly Action<Profile, Action> _openSettings;
    Game? _game;
    string? _exe;
    bool _looking; // for the game's program
    Image? _logo;
    Layer? _back, _start; // the game's art, darkened for the controls and as it is while it starts
    int _artFor;

    public ControlsScreen(Engine engine, Action<Profile, Action> openSettings) : base(engine, "Controls")
    {
        _openSettings = openSettings;
        M.Area = () => _loading && !Still ? Rectangle.Round(new RectangleF(Width / 2f - 260 * U, 560 * U, 520 * U, 330 * U)) : null;
    }
    bool Still => M.Still;

    protected override bool OnWallpaper => _back == null;

    public void Open(Game g)
    {
        StopLoading();
        _game = g;
        _exe = null; _looking = true;
        LoadArt(g);
        Task.Run(g.FindExe).ContinueWith(t => Later(() => { if (_game == g) { _exe = t.IsCompletedSuccessfully ? t.Result : null; _looking = false; Invalidate(); } }));
        ShowScreen();
        if (g.Source == "Steam") SteamScreen.EnsureRunning(); // warm Steam up quietly while you look
    }

    static Image? Read(string? path) { try { if (Pictures.Have(path)) using (var i = Image.FromFile(path!)) return new Bitmap(i); } catch { } return null; }

    void DropArt() { _back?.Dispose(); _start?.Dispose(); _logo?.Dispose(); _back = _start = null; _logo = null; }

    (Layer Back, Layer Start)? MakeArt(Game g, Size size, Color ink)
    {
        using var art = Read(g.HeroPath) ?? Read(g.ImagePath);
        if (art == null || size.Width <= 0) return null;
        Layer L(int dark, bool foot) => new(size.Width, size.Height, gg =>
        {
            float k = Math.Max(size.Width / (float)art.Width, size.Height / (float)art.Height), w = art.Width * k, h = art.Height * k;
            gg.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
            gg.DrawImage(art, (size.Width - w) / 2, (size.Height - h) / 2, w, h);
            using (var sh = new SolidBrush(Color.FromArgb(dark, ink))) gg.FillRectangle(sh, 0, 0, size.Width, size.Height);
            if (!foot) return;
            var fr = new RectangleF(0, size.Height * 0.4f, size.Width, size.Height * 0.6f + 2);
            using var lb = new System.Drawing.Drawing2D.LinearGradientBrush(RectangleF.Inflate(fr, 0, 2), Color.FromArgb(0, ink), Color.FromArgb(235, ink), 90f);
            gg.FillRectangle(lb, fr);
        });
        return (L(222, false), L(120, true));
    }

    /// <summary>The game's pictures are read and darkened in the background, so the screen opens at once.</summary>
    void LoadArt(Game g)
    {
        DropArt();
        int id = ++_artFor; var size = Screen.PrimaryScreen!.Bounds.Size; var ink = Theme.L.Ink;
        Task.Run(() => (Art: MakeArt(g, size, ink), Logo: Read(g.LogoPath))).ContinueWith(t =>
        {
            if (!t.IsCompletedSuccessfully) return;
            void Drop() { t.Result.Art?.Back.Dispose(); t.Result.Art?.Start.Dispose(); t.Result.Logo?.Dispose(); }
            if (IsDisposed || !IsHandleCreated) { Drop(); return; }
            try { BeginInvoke(() => { if (id != _artFor) { Drop(); return; } _back = t.Result.Art?.Back; _start = t.Result.Art?.Start; _logo = t.Result.Logo; Invalidate(); }); } catch { Drop(); }
        });
    }

    public void Render(string folder)
    {
        int i = 0;
        foreach (var g in GameLibrary.Load(_engine.Config).Where(g => g.HeroPath != null).Take(2))
        {
            _game = g; DropArt(); _exe = g.FindExe();
            var a = MakeArt(g, new Size(1920, 1080), Theme.L.Ink); _back = a?.Back; _start = a?.Start; _logo = Read(g.LogoPath);
            _shotMode = i == 0 ? Mode.KeyboardMouse : Mode.Xbox;
            Shot(Path.Combine(folder, $"controls-{++i}.png"));
            _shotMode = null;
            _loading = true; _loadStart = Environment.TickCount64 - 3000;
            Shot(Path.Combine(folder, $"loading-{i}.png"));
            _loading = false;
        }
    }

    void ShowScreen() { _shownAt = Environment.TickCount64; OpenScreen(); }
    long _shownAt;

    public override void CloseScreen() { StopLoading(); base.CloseScreen(); }

    string? ExeName => _exe == null ? null : Path.GetFileNameWithoutExtension(_exe);
    Profile Prof => _engine.Config.ProfileFor(ExeName);
    Mode? _shotMode;
    /// <summary>The mode the game gets when it starts: games fill the screen.</summary>
    Mode UsedMode => _shotMode ?? _engine.Config.ModeFor(ExeName, fullScreen: true);
    bool OwnProfile => !ReferenceEquals(Prof, _engine.Config.Default);

    public override void Nav(NavKey k)
    {
        if (_game == null) { CloseScreen(); return; }
        if (_loading) { if (k == NavKey.B) { _engine.Haptic(); StopLoading(); CloseScreen(); } return; }
        switch (k)
        {
            case NavKey.A:
            case NavKey.Menu:
                _engine.Haptic();
                StartLoading(_game);
                break;
            case NavKey.View:
            case NavKey.X:
            case NavKey.QAM:
                OpenSettings();
                break;
            case NavKey.B:
                CloseScreen();
                break;
        }
    }

    void OpenSettings()
    {
        // Controls are kept by the game's program. Without it these would be the default controls, so every game would change.
        if (ExeName == null)
        {
            Toast(_looking ? "Still finding this game's program. Try again in a moment" : "Start the game first, then change its controls from the Home button menu", 4000);
            return;
        }
        var cfg = _engine.Config;
        var p = Prof;
        // Give the game its own profile (a copy of the default) so changes only affect this game.
        if (!OwnProfile)
        {
            p = cfg.OwnProfile(ExeName, _game!.Name);
            cfg.Save();
        }
        var game = _game!;
        CloseScreen();
        _openSettings(p, () => { if (_game == game) ShowScreen(); });
    }

    // ------------------------------------------------------------------ what each control does

    static string PadName(PadButton b, Mode m) => m == Mode.PlayStation ? b switch
    {
        PadButton.A => "Cross", PadButton.B => "Circle", PadButton.X => "Square", PadButton.Y => "Triangle",
        PadButton.LB => "L1", PadButton.RB => "R1", PadButton.LT => "L2", PadButton.RT => "R2", PadButton.Back => "Share", PadButton.Start => "Options",
        PadButton.Guide => "PS", PadButton.None => "—", _ => Pretty(b.ToString()),
    } : b switch { PadButton.Back => "View", PadButton.Start => "Menu", PadButton.Guide => "Xbox", PadButton.None => "—", _ => Pretty(b.ToString()) };

    static string Pretty(string s) => s switch
    {
        "DpadUp" => "D-pad up", "DpadDown" => "D-pad down", "DpadLeft" => "D-pad left", "DpadRight" => "D-pad right",
        "RightStick" => "Right stick", "LeftStick" => "Left stick", "Dpad" => "D-pad", "LeftPadClick" => "Left pad click", "RightPadClick" => "Right pad click", "MouseLeft" => "Left click", "MouseRight" => "Right click", "MouseMiddle" => "Middle click",
        "LShiftKey" => "Shift", "LControlKey" => "Ctrl", "Escape" => "Esc", "None" => "—", "Space" => "Space", _ => s,
    };

    /// <summary>What each part of the controller does in this game. Parts that do nothing are left out.</summary>
    List<(string Part, string Name, string Does)> Rows()
    {
        var p = Prof; var m = UsedMode;
        var list = new List<(string, string, string)>();
        if (m == Mode.Off) return list;
        bool kb = m == Mode.KeyboardMouse;
        if (p.LayoutFor(m) is { } layout)
        {
            foreach (var (part, slot) in new[] { ("LT", "LT"), ("LB", "LB"), ("Up", "Dpad"), ("L3", "LStick"), ("View", "View"), ("LP", "LPad"), ("L4", "L4"), ("L5", "L5"), ("RT", "RT"), ("RB", "RB"), ("Y", "Y"), ("X", "X"), ("B", "B"), ("A", "A"), ("R3", "RStick"), ("Menu", "Menu"), ("RP", "RPad"), ("R4", "R4"), ("R5", "R5") })
                if (!(part is "L4" or "L5" or "R4" or "R5" && !layout.BackButtons) && LayoutScreen.Does(slot, layout) is var does && does != "\u2014") list.Add((part, part == "Up" ? "D-pad" : PadArt.NameOf(part), does));
            return list;
        }
        string Does(Control c)
        {
            if (kb) return Key(p, c);
            if (c is Control.LT or Control.RT) return PadName(c == Control.LT ? PadButton.LT : PadButton.RT, m);
            var b = p.ButtonMap.TryGetValue(c, out var v) ? v : PadButton.None;
            if (p.SwapABXY) b = b switch { PadButton.A => PadButton.B, PadButton.B => PadButton.A, PadButton.X => PadButton.Y, PadButton.Y => PadButton.X, _ => b };
            return PadName(b, m);
        }
        void One(string part, Control c) { var d = Does(c); if (d != "\u2014") list.Add((part, PadArt.NameOf(part), d)); }
        // a stick or pad moves something and can also be pressed
        void Two(string part, string moves, Control press) { var d = Does(press); bool no = d == "\u2014"; if (moves.Length == 0 && no) return; list.Add((part, PadArt.NameOf(part), moves.Length == 0 ? d : no ? moves : moves + "|" + d)); }
        string Pad(TrackpadRole r) => r == TrackpadRole.None ? "" : Pretty(r.ToString());
        One("LT", Control.LT); One("LB", Control.LB);
        var dirs = new[] { Control.DpadUp, Control.DpadLeft, Control.DpadDown, Control.DpadRight }.Select(Does).ToArray();
        list.Add(("Up", "D-pad", dirs.SequenceEqual(new[] { "Up", "Left", "Down", "Right" }) ? "Arrow keys" : dirs.SequenceEqual(new[] { "D-pad up", "D-pad left", "D-pad down", "D-pad right" }) ? "D-pad" : string.Join(" ", dirs)));
        Two("L3", kb ? string.Join(" ", new[] { Control.LeftStickUp, Control.LeftStickLeft, Control.LeftStickDown, Control.LeftStickRight }.Select(c => Key(p, c))) : "Left stick", Control.L3);
        One("View", Control.View); Two("LP", Pad(p.LeftTrackpad), Control.LeftPadClick); One("L4", Control.L4); One("L5", Control.L5);
        One("RT", Control.RT); One("RB", Control.RB); One("Y", Control.Y); One("X", Control.X); One("B", Control.B); One("A", Control.A);
        Two("R3", kb ? "Mouse" : "Right stick", Control.R3); One("Menu", Control.Menu); Two("RP", m == Mode.Xbox && p.RightTrackpad == TrackpadRole.Mouse && !p.TrackpadMouseInXbox ? "" : Pad(p.RightTrackpad), Control.RightPadClick); One("R4", Control.R4); One("R5", Control.R5);
        return list;
    }

    static readonly HashSet<string> LeftSide = new() { "LT", "LB", "Up", "L3", "View", "LP", "L4", "L5" };

    static string Key(Profile p, Control c) => p.KeyMap.TryGetValue(c, out var v) ? Pretty(v) : "—";
    // ------------------------------------------------------------------ loading screen

    bool _loading;
    long _loadStart;
    System.Windows.Forms.Timer? _loadTimer;
    HashSet<int> _pidsBefore = new();
    HashSet<IntPtr> _hostedBefore = new();

    /// <summary>Starts the game and shows its art with a spinner until the game's own window opens (B goes back).</summary>
    void StartLoading(Game game)
    {
        _loading = true;
        _loadStart = Environment.TickCount64;
        _pidsBefore = new HashSet<int>(Process.GetProcesses().Select(p => { try { return p.Id; } finally { p.Dispose(); } }));
        _hostedBefore = HostedWindows();
        _steamBefore = game.Source == "Steam" ? SteamWindows() : new(); _asking = IntPtr.Zero;
        AllowSetForegroundWindow(-1); // let the game take the front from us
        Invalidate();
        try { game.Launch(); } catch (Exception ex) { Program.Trace("loading: launch failed " + ex.Message); }
        Program.Trace("loading: " + game.Name);
        GameLibrary.Played(_engine.Config, game);
        _loadTimer ??= new System.Windows.Forms.Timer { Interval = 480 }; // looks for the game about twice a second
        _loadTimer.Tick -= LoadTick; _loadTimer.Tick += LoadTick;
        _loadTimer.Start();
    }

    void StopLoading() { _loading = false; _loadTimer?.Stop(); }

    void LoadTick(object? sender, EventArgs e)
    {
        if (!_loading || !Visible) { StopLoading(); return; }
        long age = Environment.TickCount64 - _loadStart;
        var game = FindGameWindow();
        if (game != IntPtr.Zero)
        {
            Program.Trace($"loading: game window up after {age / 1000.0:0.0}s");
            StopLoading();
            CloseScreen();
            Foreground.Bring(game);
            return;
        }
        if (_game?.Source == "Steam") ShowSteamsQuestion();
        if (age > 150_000) { Program.Trace("loading: gave up waiting"); StopLoading(); CloseScreen(); }
    }

    HashSet<IntPtr> _steamBefore = new();
    IntPtr _asking; long _askingSince;

    /// <summary>Steam sometimes asks something before a game starts (which version, a cloud save conflict), in a window that would stay
    /// hidden behind this screen. A new Steam window that's still there after a few seconds comes to the front; its "Launching" box is gone by then.</summary>
    void ShowSteamsQuestion()
    {
        var h = SteamWindows().Except(_steamBefore).FirstOrDefault();
        if (h == IntPtr.Zero) { _asking = h; return; }
        if (h != _asking) { _asking = h; _askingSince = Environment.TickCount64; return; }
        if (Environment.TickCount64 - _askingSince < 5000) return;
        _steamBefore.Add(h); _asking = IntPtr.Zero; // once
        Program.Trace("loading: Steam has a window open, brought to the front");
        Foreground.Bring(h);
    }

    static HashSet<IntPtr> SteamWindows()
    {
        var steam = new HashSet<uint>();
        foreach (var n in new[] { "steam", "steamwebhelper" })
            foreach (var p in Process.GetProcessesByName(n)) using (p) steam.Add((uint)p.Id);
        var list = new HashSet<IntPtr>();
        if (steam.Count == 0) return list;
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out uint pid);
            if (!steam.Contains(pid) || !IsWindowVisible(h) || IsIconic(h) || Cloaked(h) || (GetWindowLongPtr(h, -20).ToInt64() & 0x80) != 0) return true;
            // not menus and pop-ups with no title, and not Steam's main window
            var title = new System.Text.StringBuilder(64); GetWindowText(h, title, 64);
            if (title.Length > 0 && title.ToString() != "Steam" && GetWindowRect(h, out var r) && r.Right - r.Left >= 300 && r.Bottom - r.Top >= 120) list.Add(h);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    static readonly HashSet<string> NotTheGame = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "steam", "steamwebhelper", "steamservice", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost",
        "TextInputHost", "LockApp", "SystemSettings", "magpie", "LosslessScaling", "dwm",
        "EpicGamesLauncher", "EpicWebHelper", "CrashReportClient", "UnityCrashHandler64", "werfault",
        // the other launchers: their own window comes up first when they weren't open yet
        "EADesktop", "EALauncher", "EABackgroundService", "Origin", "upc", "UbisoftConnect", "UplayWebCore", "UbisoftGameLauncher", "UbisoftGameLauncher64",
        "Battle.net", "Battle.net Launcher", "Agent", "GalaxyClient", "GalaxyClient Helper", "RiotClientServices", "RiotClientUx", "RiotClientUxRender", "Riot Client",
        "Launcher", "LauncherPatcher", "RockstarService", "SocialClubHelper", "Amazon Games", "Amazon Games UI", "itch", "XboxPcApp", "Playnite.DesktopApp", "Playnite.FullscreenApp",
    };

    /// <summary>Windows' programs that show other apps' windows (Store apps, Android apps). They're often running already, so what's new is the window.</summary>
    static bool IsHost(string name) => name.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase) || name.Equals("WsaClient", StringComparison.OrdinalIgnoreCase);

    static bool Cloaked(IntPtr h) => DwmGetWindowAttribute(h, 14 /*DWMWA_CLOAKED*/, out int c, 4) == 0 && c != 0;

    /// <summary>The Store and Android app windows on screen now. Windows keeps hidden (cloaked) ones too, which it may use for the game: those aren't listed.</summary>
    static HashSet<IntPtr> HostedWindows()
    {
        var hosts = new HashSet<uint>();
        foreach (var n in new[] { "ApplicationFrameHost", "WsaClient" })
            foreach (var p in Process.GetProcessesByName(n)) using (p) hosts.Add((uint)p.Id);
        var list = new HashSet<IntPtr>();
        if (hosts.Count == 0) return list;
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out uint pid);
            if (hosts.Contains(pid) && IsWindowVisible(h) && !IsIconic(h) && !Cloaked(h)) list.Add(h);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    /// <summary>A window from a program that started after Play (or the game's exe) that's big enough to be the game.</summary>
    IntPtr FindGameWindow()
    {
        var scr = Screen.PrimaryScreen!.Bounds;
        long screenArea = (long)scr.Width * scr.Height;
        string? exe = ExeName;
        IntPtr found = IntPtr.Zero;
        int me = Environment.ProcessId;
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h) || IsIconic(h)) return true;
            if ((GetWindowLongPtr(h, -20).ToInt64() & 0x80) != 0) return true; // tool windows
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == me) return true;
            if (!GetWindowRect(h, out var r)) return true;
            long area = (long)Math.Max(0, r.Right - r.Left) * Math.Max(0, r.Bottom - r.Top);
            string name;
            try { using var p = Process.GetProcessById((int)pid); name = p.ProcessName; } catch { return true; }
            bool isExe = exe != null && name.Equals(exe, StringComparison.OrdinalIgnoreCase);
            if (!isExe && NotTheGame.Contains(name)) return true;
            if (IsHost(name))
            {
                if (_hostedBefore.Contains(h) || Cloaked(h) || area < screenArea / 10) return true;
                found = h; return false;
            }
            bool isNew = !_pidsBefore.Contains((int)pid);
            if ((isExe && area >= screenArea / 10) || (isNew && area >= screenArea / 3)) { found = h; return false; }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    string Waiting()
    {
        long secs = (Environment.TickCount64 - _loadStart) / 1000;
        return secs < 20 ? "Starting " + _game!.Name : secs < 60 ? "Still starting. Some games take a while" : "Still waiting for the game to open";
    }
    string _said = "";
    protected override bool Second() { if (!_loading || _game == null) return false; var w = Waiting(); bool changed = w != _said; _said = w; return changed; }

    void PaintLoading(Graphics g, float u)
    {
        _start?.Put(g);
        if (_logo != null)
        {
            float k = Math.Min(800 * u / _logo.Width, 200 * u / _logo.Height), w = _logo.Width * k, h = _logo.Height * k;
            g.DrawImage(_logo, (Width - w) / 2, 390 * u - h / 2, w, h);
        }
        else Theme.Line(g, _game!.Name, Theme.H(96 * u), Color.White, new RectangleF(120 * u, 330 * u, Width - 240 * u, 130 * u), 0);
        // the lever swings until the game is up
        double t = (Environment.TickCount64 - _loadStart) / 1100.0; int s = (int)t % 2; float p = (float)(t - Math.Floor(t));
        float e = p < .55f ? 0 : 1 - MathF.Pow(1 - (p - .55f) / .45f, 3), v = s == 0 ? e : 1 - e;
        Kit.Lever(g, Width / 2f - 132 * u, 590 * u, 3 * u, M.Still ? 1 : v);
        M.Keep();
        Theme.Line(g, Waiting(), Theme.T(36 * u, true), Color.White, new RectangleF(0, 826 * u, Width, 54 * u), 0);
        Kit.Prompts(g, u, 96 * u, Height - 66 * u, ("B", "Back to Home"));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetWindowText(IntPtr h, System.Text.StringBuilder s, int max);
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int size);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out WRect r);
    struct WRect { public int Left, Top, Right, Bottom; }

    protected override void Draw(Graphics g, float u)
    {
        if (_game == null) return;
        if (_loading) { PaintLoading(g, u); return; }
        _back?.Put(g);
        var p = Prof;
        Kit.Header(g, u, Width, "Your controls", _engine);
        string mode = UsedMode switch { Mode.KeyboardMouse => "keyboard & mouse", Mode.PlayStation => "a PlayStation controller", Mode.Off => "Steam Input", _ => "an Xbox controller" };
        Theme.Line(g, $"{_game.Name} with {mode}{(OwnProfile ? ", in its own profile" : "")}", Theme.T(29 * u), Theme.L.Mist, new RectangleF(96 * u, 142 * u, Width - 192 * u, 44 * u));

        var rows = Rows();
        var pad = PadArt.Box(Width / 2f - 440 * u, 300 * u, 880 * u);
        // each part lights up once as the screen opens, in the order you'd read them
        long t = Environment.TickCount64 - _shownAt;
        float Lit(string k)
        {
            if (M.Still) return k is "RT" ? 1 : 0;
            int i = rows.FindIndex(r => r.Part == k); if (i < 0) return 0;
            return Math.Clamp(1 - Math.Abs(t - 350 - i * 110) / 170f, 0, 1);
        }
        if (!M.Still && t < 700 + rows.Count * 110) M.Keep();
        PadArt.Draw(g, pad, Lit);
        foreach (bool left in new[] { true, false })
        {
            var side = rows.Where(r => LeftSide.Contains(r.Part) == left).ToList();
            if (side.Count == 0) continue;
            float step = Math.Min(72, 620f / side.Count), y0 = 560 - step * (side.Count - 1) / 2;
            var nf = Theme.T(25 * u); var df = Theme.H(31 * u);
            for (int i = 0; i < side.Count; i++)
            {
                var (part, name, both) = side[i]; var bits = both.Split('|'); string does = bits[0]; string? press = bits.Length > 1 ? "Press it for " + bits[1] : null; float f = Lit(part), y = (y0 + i * step) * u, ty = press == null ? y : y - 9 * u; var pf = Theme.T(23 * u);
                var at = PadArt.At(pad, part); float x = left ? 440 * u : Width - 440 * u;
                using (var pen = new Pen(Theme.Mix(Theme.Mix(Theme.L.Key, Color.White, 0.3f), Theme.L.Go, f), (2.5f + 2 * f) * u) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round })
                    g.DrawLines(pen, new[] { new PointF(x, y), new PointF(left ? x + 50 * u : x - 50 * u, y), at });
                if (part is "LB" or "RB" or "Up" or "View" or "Menu" or "LP" or "RP") Theme.Dot_(g, at.X, at.Y, 6 * u, Theme.Mix(Theme.L.Mist, Theme.L.Go, f));
                float nw = Theme.Width(g, name, nf) + 4 * u, tx = 60 * u, tw = 360 * u, dw = Math.Min(Theme.Width(g, does, df) + 4 * u, tw - nw - 16 * u);
                if (left)
                {
                    Theme.Line(g, name, nf, Theme.L.Mist, new RectangleF(tx + tw - nw, ty - 22 * u, nw, 44 * u), 1);
                    Theme.Line(g, does, df, Theme.Mix(Theme.L.Text, Theme.L.Go, f), new RectangleF(tx + tw - nw - 16 * u - dw, ty - 22 * u, dw, 44 * u), 1);
                    if (press != null) Theme.Line(g, press, pf, Theme.L.Mist, new RectangleF(tx, ty + 17 * u, tw, 30 * u), 1);
                }
                else
                {
                    float rx = Width - tx - tw;
                    Theme.Line(g, name, nf, Theme.L.Mist, new RectangleF(rx, ty - 22 * u, nw, 44 * u));
                    Theme.Line(g, does, df, Theme.Mix(Theme.L.Text, Theme.L.Go, f), new RectangleF(rx + nw + 16 * u, ty - 22 * u, dw, 44 * u));
                    if (press != null) Theme.Line(g, press, pf, Theme.L.Mist, new RectangleF(rx, ty + 17 * u, tw, 30 * u));
                }
            }
        }
        string foot = UsedMode == Mode.Off ? "Steam handles the controller in this mode. Its buttons are set in the game's own controller settings in Steam."
            : p.LayoutFor(UsedMode) is { } on ? "With your layout " + on.Name + "."
            : p.Gyro.Target != GyroTarget.Off ? $"Tilting the controller moves the {Pretty(p.Gyro.Target.ToString()).ToLowerInvariant()}{(p.Gyro.Activation == GyroActivation.Always ? "" : p.Gyro.Activation == GyroActivation.WhileHeld ? " while you hold the gyro button" : " once you've pressed the gyro button")}." : "";
        if (foot.Length > 0) Theme.Line(g, foot, Theme.T(27 * u), Theme.L.Mist, new RectangleF(200 * u, 892 * u, Width - 400 * u, 44 * u), 0);
        Kit.Prompts(g, u, 96 * u, Height - 66 * u, ("A", "Play"), ("Dots", OwnProfile ? "Change controls" : "Change controls for this game"), ("B", "Cancel"));
    }
}
