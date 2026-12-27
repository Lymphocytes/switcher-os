using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using SC2Switcher.UI;

namespace SC2Switcher.Shell;

/// <summary>
/// A controller-friendly stand-in for a game launcher (Steam, Epic Games, GOG and so on), laid out like SteamOS: your library, recent games and downloads,
/// a page for every game (play, files, screenshots, check files, uninstall, store page), and one-press links into
/// the Store, Friends and full Steam. Steam itself stays quietly in the background (started with -silent, no window)
/// and only comes up when something here needs it.
/// </summary>
internal sealed class SteamScreen : ScreenForm
{
    enum TabKind { Grid, Downloads, Link }
    sealed class Tab { public string Title = ""; public string Glyph = ""; public TabKind Kind; public string Text = ""; public Action? A; public string? ALabel; public Action? Y; public string? YLabel; }
    sealed class Act { public string Title = ""; public string Glyph = ""; public string Sub = ""; public Action Run = () => { }; public bool Danger; public Hue Hue; }

    readonly Launcher _l; bool IsSteam => _l.Id == "Steam";
    readonly List<Tab> _tabs;
    int _tab, _sel;
    List<Game> _games = new();
    Dictionary<string, (long Minutes, long Last)> _play = new();
    long _lastRefresh;
    readonly ListMotion _dlList, _actList;
    readonly List<(RectangleF R, int I)> _hits = new();

    // game page
    Game? _page; List<Act> _acts = new(); int _act; Layer? _hero; Image? _logo; Act? _armed; long _armedUntil;

    public static string? SteamDir
    {
        get
        {
            var d = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
            return string.IsNullOrEmpty(d) ? null : d.Replace('/', '\\');
        }
    }
    public static string? SteamExe
    {
        get
        {
            var p = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamExe", null) as string;
            if (!string.IsNullOrEmpty(p)) { p = p.Replace('/', '\\'); if (File.Exists(p)) return p; }
            if (SteamDir is { } d) { var e = Path.Combine(d, "steam.exe"); if (File.Exists(e)) return e; }
            return null;
        }
    }
    public static bool Installed => SteamExe != null;
    static bool _running; static long _runningAt = -10000;
    public static bool Running
    {
        get
        {
            if (Environment.TickCount64 - _runningAt > 2000) { _running = Process.GetProcessesByName("steam").Length > 0; _runningAt = Environment.TickCount64; }
            return _running;
        }
    }
    static int ActiveUser => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam\ActiveProcess", "ActiveUser", 0) is int u ? u : 0;
    public static bool SignedIn => ActiveUser != 0;

    /// <summary>Starts Steam in the background with no window, if it isn't running.</summary>
    public static void EnsureRunning()
    {
        _runningAt = -10000;
        if (Running) return;
        var exe = SteamExe;
        if (exe != null) ShellMode.Launch(exe, "-silent");
    }

    static void Steam(string uri) { EnsureRunning(); ShellMode.Launch(uri); }

    public SteamScreen(Engine engine, Launcher? launcher = null) : base(engine, launcher?.Name ?? "Steam")
    {
        _l = launcher ?? Launchers.Find("Steam")!;
        _dlList = new ListMotion(M, "downloads"); _actList = new ListMotion(M, "acts");
        Covers.Ready += () => Later(Invalidate);
        if (!IsSteam)
        {
            _tabs = new() { new() { Title = "Library", Glyph = "\uE8F1", Kind = TabKind.Grid } };
            if (_l.Plays) _tabs.Add(new() { Title = "Recent", Glyph = "\uE823", Kind = TabKind.Grid });
            _tabs.Add(new() { Title = "Downloads", Glyph = "\uE896", Kind = TabKind.Downloads });
            _tabs.Add(new() { Title = "Store", Glyph = "\uE719", Kind = TabKind.Link, Text = "Browse and buy games in the web browser, with the controller cursor.",
                A = () => { CloseScreen(); ShellMode.Web(_l.Store); }, ALabel = "Open in the web browser" });
            _tabs.Add(new() { Title = _l.Name, Glyph = _l.Glyph, Kind = TabKind.Link, Text = $"{_l.Name}'s own window, for everything else: friends, account and settings. Keyboard & mouse mode works best there.",
                A = () => { CloseScreen(); _l.Open(); }, ALabel = "Open " + _l.Name });
            return;
        }
        _tabs = new()
        {
            new() { Title = "Library", Glyph = "\uE8F1", Kind = TabKind.Grid },
            new() { Title = "Recent", Glyph = "\uE823", Kind = TabKind.Grid },
            new() { Title = "Downloads", Glyph = "\uE896", Kind = TabKind.Downloads },
            new() { Title = "Store", Glyph = "\uE719", Kind = TabKind.Link, Text = "Browse and buy games. The web browser version works with the controller cursor; Steam's own opens the Steam window.",
                A = () => { CloseScreen(); ShellMode.Web("https://store.steampowered.com/"); }, ALabel = "Open in the web browser",
                Y = () => { CloseScreen(); Steam("steam://store"); }, YLabel = "Open in Steam" },
            new() { Title = "Friends", Glyph = "\uE716", Kind = TabKind.Link, Text = "Your friends list and chat, in Steam's friends window.",
                A = () => { CloseScreen(); Steam("steam://open/friends"); }, ALabel = "Open friends" },
            new() { Title = "Steam", Glyph = Theme.GlyphSteam, Kind = TabKind.Link, Text = "The full Steam window, for everything else: settings, workshop, inventory, account. Keyboard & mouse mode works best there.",
                A = () => { CloseScreen(); Steam("steam://open/main"); }, ALabel = "Open Steam",
                Y = () => { CloseScreen(); Steam("steam://open/bigpicture"); }, YLabel = "Big Picture mode" },
        };
    }

    /// <summary>Opens straight onto the Downloads tab.</summary>
    public void OpenDownloads() => OpenTab("Downloads");
    public void OpenTab(string title) { _page = null; _tab = Math.Max(0, _tabs.FindIndex(t => t.Title == title)); _sel = 0; Open(); }
    /// <summary>Straight to one game's page; going back from there leaves this screen.</summary>
    public void OpenGame(Game g) { _tab = 0; Open(); OpenPage(g); _direct = true; }
    bool _direct;
    /// <summary>What a link tab's first button does (Store, Friends, Steam's own window), without opening this screen.</summary>
    public void RunLink(string title) => _tabs.First(t => t.Title == title).A?.Invoke();

    public void Open()
    {
        _direct = false;
        if (IsSteam) EnsureRunning();
        Refresh(true);
        OpenScreen();
    }

    void Refresh(bool art)
    {
        _lastRefresh = Environment.TickCount64;
        Task.Run(() => (Launchers.Games(_l), IsSteam ? Playtime() : new())).ContinueWith(t =>
        {
            if (!t.IsCompletedSuccessfully || IsDisposed) return;
            try
            {
                BeginInvoke(() =>
                {
                    (_games, _play) = t.Result;
                    _games = WithPlay(_games, _play);
                    if (_page != null) { var np = _games.FirstOrDefault(g => g.Key == _page.Key); if (np != null) { bool same = Ready(np) == Ready(_page) && Here(np) == Here(_page); _page = np; if (!same) ActsAgain(); } }
                    _sel = Math.Clamp(_sel, 0, Math.Max(0, Count - 1));
                    Invalidate();
                });
            }
            catch { }
        });
    }

    /// <summary>Adds how long and how recently each game was played, newest first.</summary>
    public static List<Game> WithPlay(IEnumerable<Game> games, Dictionary<string, (long Minutes, long Last)>? play = null)
    {
        play ??= Playtime();
        var list = games.ToList();
        foreach (var g in list) if (play.TryGetValue(g.SteamAppId ?? "", out var p)) { g.Minutes = p.Minutes; if (p.Last > g.LastPlayed) g.LastPlayed = p.Last; }
        return ByRecent(list);
    }

    /// <summary>One line about a game for Home: "875.6 hours played", or that it isn't ready.</summary>
    public static string PlayLine(Game g) => g.Source is "Custom" ? "Added by you" : !Ready(g) ? State(g) : g.Source != "Steam" && g.Minutes == 0 ? "From " + (Launchers.Find(g.Source)?.Name ?? g.Source) : g.Minutes > 0 ? (g.Minutes < 60 ? $"{g.Minutes} minutes played" : $"{g.Minutes / 60.0:0.#} hours played") : "Not played yet";

    /// <summary>Most recently used first; games never played go last, by name.</summary>
    public static List<Game> ByRecent(IEnumerable<Game> games) => games.OrderByDescending(g => g.LastPlayed).ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The signed-in Steam account: display name and its cached profile picture.</summary>
    public static (string? Name, string? Avatar) Account()
    {
        try
        {
            var f = Path.Combine(SteamDir ?? "", "config", "loginusers.vdf");
            if (!File.Exists(f)) return (null, null);
            var text = File.ReadAllText(f);
            string? best = null, name = null; long bestTs = -1;
            foreach (Match m in Regex.Matches(text, "\"(\\d{17})\"\\s*\\{([^}]*)\\}"))
            {
                var body = m.Groups[2].Value;
                bool recent = Regex.IsMatch(body, "\"MostRecent\"\\s+\"1\"");
                long.TryParse(Regex.Match(body, "\"[Tt]imestamp\"\\s+\"(\\d+)\"").Groups[1].Value, out long ts);
                if (recent) ts = long.MaxValue;
                if (ts <= bestTs) continue;
                bestTs = ts; best = m.Groups[1].Value; name = Regex.Match(body, "\"PersonaName\"\\s+\"([^\"]*)\"").Groups[1].Value;
            }
            if (best == null) return (null, null);
            var av = Path.Combine(SteamDir ?? "", "config", "avatarcache", best + ".png");
            return (string.IsNullOrEmpty(name) ? null : name, File.Exists(av) ? av : null);
        }
        catch { return (null, null); }
    }

    /// <summary>The folder of the signed-in account's settings, or of the one used last.</summary>
    internal static string? UserDir()
    {
        var root = Path.Combine(SteamDir ?? "", "userdata");
        if (!Directory.Exists(root)) return null;
        static string F(string d) => Path.Combine(d, "config", "localconfig.vdf");
        var active = Path.Combine(root, ActiveUser.ToString());
        if (ActiveUser != 0 && File.Exists(F(active))) return active;
        return Directory.GetDirectories(root).Where(d => File.Exists(F(d))).OrderByDescending(d => File.GetLastWriteTime(F(d))).FirstOrDefault();
    }

    /// <summary>Minutes played and last played, per app id, from the signed-in account's local settings.</summary>
    internal static Dictionary<string, (long, long)> Playtime()
    {
        var map = new Dictionary<string, (long, long)>();
        try
        {
            if (UserDir() is not { } dir) return map;
            var text = File.ReadAllText(Path.Combine(dir, "config", "localconfig.vdf"));
            foreach (Match m in Regex.Matches(text, "\"(\\d+)\"\\s*\\{"))
            {
                // the app's whole block, nested blocks included
                int depth = 1, i = m.Index + m.Length;
                while (i < text.Length && depth > 0) { if (text[i] == '{') depth++; else if (text[i] == '}') depth--; i++; }
                var body = text.Substring(m.Index + m.Length, Math.Max(0, i - m.Index - m.Length));
                if (body.Length > 20000) continue;
                var pt = Regex.Match(body, "\"Playtime\"\\s+\"(\\d+)\"");
                if (!pt.Success) continue;
                long.TryParse(pt.Groups[1].Value, out long mins);
                long.TryParse(Regex.Match(body, "\"LastPlayed\"\\s+\"(\\d+)\"").Groups[1].Value, out long last);
                map[m.Groups[1].Value] = (mins, last);
            }
        }
        catch { }
        return map;
    }

    static string? ScreenshotsDir(Game g)
    {
        try
        {
            // only the signed-in account's own
            if (UserDir() is { } u && Path.Combine(u, "760", "remote", g.SteamAppId ?? "", "screenshots") is var d && Directory.Exists(d)) return d;
        }
        catch { }
        return null;
    }

    public override void CloseScreen() { _page = null; DropPage(); base.CloseScreen(); }

    protected override bool Second()
    {
        // downloads (and a game page) update live
        bool live = Cur.Kind == TabKind.Downloads || _page != null;
        if (live && Environment.TickCount64 - _lastRefresh > 1900) Refresh(false);
        return false;
    }

    Tab Cur => _tabs[_tab];
    List<Game> List => Cur.Title == "Recent" ? _games.Where(g => g.LastPlayed > 0).OrderByDescending(g => g.LastPlayed).Take(18).ToList()
                     : Cur.Kind == TabKind.Downloads ? _games.Where(g => !Ready(g)).ToList()
                     : _games;
    int Count => Cur.Kind == TabKind.Link ? 0 : List.Count;

    // ------------------------------------------------------------------ game page

    void DropPage() { _hero?.Dispose(); _logo?.Dispose(); _hero = null; _logo = null; }

    void OpenPage(Game g)
    {
        _page = g; _act = 0; _armed = null;
        DropPage(); _actList.Reset();
        BuildActs();
        // The big pictures are read in the background; the page is usable straight away.
        var size = Size; var ink = Theme.L.Ink;
        Task.Run(() => PageArt(g, size, ink)).ContinueWith(t =>
        {
            if (!t.IsCompletedSuccessfully) return;
            var (h, l) = t.Result;
            try { BeginInvoke(() => { if (_page?.Key != g.Key) { h?.Dispose(); l?.Dispose(); return; } DropPage(); _hero = h; _logo = l; M.Forget("page art"); M.From("page art", 0); Invalidate(); }); }
            catch { h?.Dispose(); l?.Dispose(); }
        });
        Invalidate();
    }

    static (Layer?, Image?) PageArt(Game g, Size size, Color ink)
    {
        Layer? hero = null; Image? logo = null; float u = Kit.Unit(size);
        try
        {
            if (Pictures.Have(g.HeroPath)) using (var fs = File.OpenRead(g.HeroPath!)) using (var i = Image.FromStream(fs))
                hero = new Layer(size.Width, size.Height, d =>
                {
                    float k = Math.Max(size.Width / (float)i.Width, size.Height / (float)i.Height);
                    d.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    d.DrawImage(i, (size.Width - i.Width * k) / 2, 0, i.Width * k, i.Height * k);
                    var all = new Rectangle(Point.Empty, size);
                    using (var left = new System.Drawing.Drawing2D.LinearGradientBrush(all, Color.FromArgb(240, ink), Color.FromArgb(40, ink), 0f)) d.FillRectangle(left, all);
                    using (var low = new System.Drawing.Drawing2D.LinearGradientBrush(all, Color.FromArgb(30, ink), Color.FromArgb(235, ink), 90f)) d.FillRectangle(low, all);
                });
        }
        catch { }
        try
        {
            if (Pictures.Have(g.LogoPath)) using (var fs = File.OpenRead(g.LogoPath!)) using (var i = Image.FromStream(fs))
            {
                float k = Math.Min(760 * u / i.Width, 180 * u / i.Height);
                logo = new Bitmap(i, Math.Max(1, (int)(i.Width * k)), Math.Max(1, (int)(i.Height * k)));
            }
        }
        catch { }
        return (hero, logo);
    }

    /// <summary>The download or update finished (or began) while the page is open: the list changes, what was picked stays picked.</summary>
    void ActsAgain()
    {
        var was = _act < _acts.Count ? _acts[_act].Glyph : "";
        bool armed = _armed != null;
        BuildActs();
        _act = Math.Max(0, _acts.FindIndex(a => a.Glyph == was));
        _armed = armed && _acts[_act].Danger ? _acts[_act] : null;
    }

    void BuildActs()
    {
        var g = _page!; var id = g.SteamAppId ?? "";
        _acts = new();
        bool ready = Ready(g);
        if (!IsSteam) { BuildOtherActs(g, ready); return; }
        _acts.Add(new Act { Title = ready ? "Play" : "Play (Steam updates it first)", Glyph = Theme.GlyphPlay, Hue = Hue.Green, Sub = "Shows the controls first", Run = () => { CloseScreen(); GameLaunch.Play(g); } });
        if (!ready) _acts.Add(new Act { Title = "See the download", Glyph = "\uE896", Hue = Hue.Green, Sub = "Steam's downloads page", Run = () => { CloseScreen(); Steam("steam://open/downloads"); } });
        if (g.InstallDir != null && Directory.Exists(g.InstallDir))
            _acts.Add(new Act { Title = "Game files", Glyph = "\uE8B7", Hue = Hue.Blue, Sub = "Open the install folder in Files", Run = () => { CloseScreen(); ShellMode.OpenFiles?.Invoke(g.InstallDir); } });
        if (ScreenshotsDir(g) is { } shots)
            _acts.Add(new Act { Title = "Screenshots", Glyph = "\uE91B", Hue = Hue.Pink, Sub = "Your Steam screenshots of this game", Run = () => { CloseScreen(); ShellMode.OpenFiles?.Invoke(shots); } });
        _acts.Add(new Act { Title = "Store page", Glyph = "\uE719", Hue = Hue.Teal, Sub = "News, DLC and reviews in the web browser", Run = () => { CloseScreen(); ShellMode.Web("https://store.steampowered.com/app/" + id); } });
        _acts.Add(new Act { Title = "Achievements", Glyph = "\uE734", Hue = Hue.Amber, Sub = "In Steam", Run = () => { CloseScreen(); Steam("steam://url/SteamIDAchievementsPage/" + id); } });
        _acts.Add(new Act { Title = "Check game files", Glyph = "\uE9D5", Hue = Hue.Violet, Sub = "Steam repairs anything missing or broken", Run = () => { Steam("steam://validate/" + id); Toast("Steam is checking " + g.Name); } });
        _acts.Add(new Act { Title = "Game properties in Steam", Glyph = "\uE713", Hue = Hue.Grey, Sub = "Launch options, betas, cloud saves", Run = () => { CloseScreen(); Steam("steam://gameproperties/" + id); } });
        _acts.Add(new Act { Title = "Uninstall", Glyph = "\uE74D", Hue = Hue.Red, Sub = "Steam asks once more", Danger = true, Run = () => { CloseScreen(); Steam("steam://uninstall/" + id); } });
    }

    void BuildOtherActs(Game g, bool ready)
    {
        if (Here(g)) _acts.Add(new Act { Title = ready ? "Play" : $"Play ({_l.Name} updates it first)", Glyph = Theme.GlyphPlay, Hue = Hue.Green, Sub = "Shows the controls first", Run = () => { CloseScreen(); GameLaunch.Play(g); } });
        if (!ready) _acts.Add(new Act { Title = "See the download", Glyph = "\uE896", Hue = Hue.Green, Sub = "In " + _l.Name, Run = () => { CloseScreen(); _l.Open(); } });
        if (g.InstallDir != null && Directory.Exists(g.InstallDir))
            _acts.Add(new Act { Title = "Game files", Glyph = "\uE8B7", Hue = Hue.Blue, Sub = "Open the install folder in Files", Run = () => { CloseScreen(); ShellMode.OpenFiles?.Invoke(g.InstallDir); } });
        _acts.Add(new Act { Title = "Find it in the store", Glyph = "\uE719", Hue = Hue.Teal, Sub = "News, add-ons and reviews in the web browser", Run = () => { CloseScreen(); ShellMode.Web(string.Format(_l.Search, Uri.EscapeDataString(g.Name))); } });
        if (_l.Repair is { } fix) _acts.Add(new Act { Title = "Check game files", Glyph = "\uE9D5", Hue = Hue.Violet, Sub = _l.Name + " repairs anything missing or broken", Run = () => { ShellMode.Launch(fix(g)); Toast($"{_l.Name} is checking {g.Name}"); } });
        _acts.Add(new Act { Title = "Open " + _l.Name, Glyph = _l.Glyph, Hue = Hue.Grey, Sub = "Its own window, for everything else", Run = () => { CloseScreen(); _l.Open(); } });
        if (_l.Uninstall is { } un) _acts.Add(new Act { Title = "Uninstall", Glyph = "\uE74D", Hue = Hue.Red, Sub = _l.Name + " asks once more", Danger = true, Run = () => { CloseScreen(); ShellMode.Launch(un(g)); } });
        else if (g.Remover is { } rm) _acts.Add(new Act { Title = "Uninstall", Glyph = "\uE74D", Hue = Hue.Red, Sub = "Its uninstaller asks once more", Danger = true, Run = () => { CloseScreen(); ShellMode.Launch(rm); } });
    }

    void PageNav(NavKey k)
    {
        switch (k)
        {
            case NavKey.Up: _act = Kit.Step(_act, -1, _acts.Count); UiSound.Move(); break;
            case NavKey.Down: _act = Kit.Step(_act, 1, _acts.Count); UiSound.Move(); break;
            case NavKey.B: if (_direct) { CloseScreen(); return; } _page = null; DropPage(); break;
            case NavKey.Y: { var g = _page!; CloseScreen(); if (IsSteam) Steam("steam://nav/games/details/" + g.SteamAppId); else _l.Open(); } break;
            case NavKey.A:
                var a = _acts[_act];
                if (a.Danger)
                {
                    long now = Environment.TickCount64;
                    if (_armed != a || now > _armedUntil) { _armed = a; _armedUntil = now + 3000; Toast($"Press {Kit.Say("A")} again to " + a.Title.ToLowerInvariant()); return; }
                    _armed = null;
                }
                _engine.Haptic();
                a.Run();
                break;
        }
        Invalidate();
    }

    // ------------------------------------------------------------------ input

    public override void Nav(NavKey k)
    {
        if (_page != null) { PageNav(k); return; }
        int n = Count;
        bool grid = Cur.Kind == TabKind.Grid;
        switch (k)
        {
            case NavKey.LB: _tab = (_tab - 1 + _tabs.Count) % _tabs.Count; _sel = 0; UiSound.Move(); break;
            case NavKey.RB: _tab = (_tab + 1) % _tabs.Count; _sel = 0; UiSound.Move(); break;
            case NavKey.B: CloseScreen(); return;
            case NavKey.Left: if (grid) _sel = Math.Max(0, _sel - 1); break;
            case NavKey.Right: if (grid) _sel = Math.Min(Math.Max(0, n - 1), _sel + 1); break;
            case NavKey.Up: _sel = grid ? (_sel >= 5 ? _sel - 5 : _sel) : Kit.Step(_sel, -1, n); break;
            case NavKey.Down: _sel = grid ? Math.Min(Math.Max(0, n - 1), _sel + 5) : Kit.Step(_sel, 1, n); break;
            case NavKey.A:
                _engine.Haptic();
                if (Cur.Kind == TabKind.Link) { Cur.A?.Invoke(); return; }
                if (_sel < n) OpenPage(List[_sel]);
                else if (Cur.Kind == TabKind.Downloads) DownloadsThere();
                return;
            case NavKey.X:
                if (Cur.Kind == TabKind.Grid && _sel < n && Here(List[_sel])) { var g = List[_sel]; CloseScreen(); GameLaunch.Play(g); }
                return;
            case NavKey.Y:
                if (Cur.Kind == TabKind.Link) { Cur.Y?.Invoke(); return; }
                if (Cur.Kind == TabKind.Downloads) DownloadsThere();
                return;
        }
        Invalidate();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (_page == null) { int t = Array.FindIndex(_tabHit, r => r.Contains(e.Location)); if (t >= 0) { _tab = t; _sel = 0; Invalidate(); return; } }
        foreach (var (r, i) in _hits.ToList()) if (r.Contains(e.Location)) { if (_page != null) _act = i; else _sel = i; Nav(NavKey.A); return; }
    }
    protected override void OnMouseWheel(MouseEventArgs e) { if (_page != null) Nav(e.Delta > 0 ? NavKey.Up : NavKey.Down); else Nav(e.Delta > 0 ? NavKey.Left : NavKey.Right); }
    RectangleF[] _tabHit = Array.Empty<RectangleF>();

    // ------------------------------------------------------------------ drawing

    static string Human(long b)
    {
        string[] u = { "B", "KB", "MB", "GB", "TB" };
        double v = b; int i = 0;
        while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
        return $"{v:0.#} {u[i]}";
    }

    static string Ago(long unix)
    {
        if (unix <= 0) return "Never played";
        var d = DateTimeOffset.FromUnixTimeSeconds(unix).LocalDateTime;
        var days = (DateTime.Now.Date - d.Date).Days;
        return days == 0 ? "Played today" : days == 1 ? "Played yesterday" : days < 14 ? $"Played {days} days ago" : "Last played " + d.ToString("MMM d, yyyy");
    }

    static string Hours(Game g) => g.Minutes > 0 ? (g.Minutes < 60 ? $"{g.Minutes} minutes played" : $"{g.Minutes / 60.0:0.#} hours played") : "Not played yet";

    // Steam's app state bits: 2 update required, 4 installed, 64 running, 256 updating, 512 paused, 1024 update started,
    // 131072 validating, 262144 adding files, 524288 preallocating, 1048576 downloading, 2097152 staging, 4194304 committing.
    const int Busy = 2 | 256 | 512 | 1024 | 131072 | 262144 | 524288 | 1048576 | 2097152 | 4194304;
    /// <summary>On this PC, even if an update is on its way (not a first download).</summary>
    internal static bool Here(Game g) => (g.StateFlags & 4) != 0;
    void DownloadsThere() { CloseScreen(); if (IsSteam) Steam("steam://open/downloads"); else _l.Open(); }
    internal static bool Coming(Game g) => (g.StateFlags & (1048576 | 1024 | 256)) != 0 && (g.StateFlags & 512) == 0;
    internal static bool Ready(Game g) => (g.StateFlags & 4) != 0 && (g.StateFlags & Busy) == 0;

    internal static string State(Game g) => g.StateFlags switch
    {
        var f when (f & 512) != 0 => (f & 4) != 0 ? "Update paused" : "Download paused",
        var f when (f & (1048576 | 1024 | 256)) != 0 => "Downloading",
        var f when (f & (2097152 | 4194304 | 262144 | 524288)) != 0 => "Installing",
        var f when (f & 131072) != 0 => "Checking files",
        var f when (f & 2) != 0 => "Update needed",
        var f when (f & 64) != 0 => "Running now",
        var f when (f & 4) != 0 => "Ready to play",
        _ => "Needs attention in " + (Launchers.Find(g.Source)?.Name ?? g.Source),
    };

    protected override bool OnWallpaper => _page == null || _hero == null;

    protected override void Draw(Graphics g, float u)
    {
        if (_page != null) { DrawPage(g, u); return; }
        int dls = _games.Count(x => !Ready(x));
        string status = !IsSteam ? _l.Running ? "Running in the background" : "Not open right now" : !Installed ? "Steam isn't installed" : !Running ? "Starting in the background" : SignedIn ? "Running in the background" : "Not signed in. Open Steam to sign in";
        if (_games.Count > 0) status += $", {_games.Count(Here)} game{(_games.Count(Here) == 1 ? "" : "s")} installed";
        Kit.Header(g, u, Width, _l.Name, _engine, status);
        _tabHit = Kit.Tabs(g, u, 96 * u, 164 * u, _tabs.Select(t => (t.Glyph, t.Kind == TabKind.Downloads && dls > 0 ? $"{t.Title} ({dls})" : t.Title == _l.Name ? "Open " + _l.Name : t.Title)).ToArray(), _tab, M);
        _hits.Clear();
        if (Cur.Kind == TabKind.Grid) DrawCovers(g, u);
        else if (Cur.Kind == TabKind.Downloads) DrawDownloads(g, u);
        else
        {
            Kit.Knob(g, new RectangleF(96 * u, 330 * u, 150 * u, 150 * u), Cur.Glyph, Cur.Title == "Store" ? Hue.Teal : Cur.Title == "Friends" ? Hue.Violet : Hue.Grey);
            Theme.Line(g, Cur.Title == _l.Name ? "Open " + _l.Name : Cur.Title, Theme.H(72 * u), Theme.Text, 286 * u, 370 * u);
            Theme.Para(g, Cur.Text, Theme.T(33 * u), Theme.L.Mist, new RectangleF(286 * u, 424 * u, 1100 * u, 200 * u));
        }
        bool grid = Cur.Kind == TabKind.Grid, dl = Cur.Kind == TabKind.Downloads; int n = Count;
        Kit.Prompts(g, u, 96 * u, Height - 66 * u,
            ("A", grid ? n > 0 ? "Game page" : null : dl ? n > 0 ? "Game page" : null : Cur.ALabel ?? "Open"),
            ("X", grid && _sel < n && Here(List[_sel]) ? "Play" : null), ("Y", dl ? "Downloads in " + _l.Name : Cur.YLabel), ("LB RB", "Switch tab"), ("B", "Back"));
    }

    void DrawCovers(Graphics g, float u)
    {
        var list = List;
        if (list.Count == 0) { Kit.Empty(g, u, new RectangleF(0, 300 * u, Width, 500 * u), IsSteam && !Installed ? "Steam isn't installed" : Cur.Title == "Recent" ? "Nothing played yet" : _lastRefresh == 0 || _games.Count == 0 ? "No games found yet" : ""); return; }
        const float rw = 240, fw = 312, gap = 26, bottom = 800;
        float room = Width / u - 192;
        float want = Math.Max(0, _sel * (rw + gap) + fw + (_sel < list.Count - 1 ? rw * 0.8f : 0) - room);
        float x = 96 - M.To("covers " + _tab, want, 260);
        for (int i = 0; i < list.Count; i++)
        {
            float f = M.To($"cover {_tab} {i}", i == _sel ? 1 : 0, 180), w = rw + (fw - rw) * f, h = w * 1.5f;
            var r = new RectangleF(x * u, (bottom - h) * u, w * u, h * u); x += w + gap;
            if (r.Right < -20 || r.X > Width + 20) continue;
            _hits.Add((r, i));
            Covers.Draw(g, list[i], M.Still ? Covers.GetNow(list[i]) : Covers.Get(list[i]), r, u, f);
            if (Ready(list[i])) continue;
            var b = new RectangleF(r.X + 10 * u, r.Bottom - 54 * u, r.Width - 20 * u, 44 * u);
            Theme.Fill(g, b, 22 * u * Math.Min(1, Theme.L.Corner), Color.FromArgb(225, Theme.L.Ink));
            Theme.Line(g, State(list[i]), Theme.T(23 * u, true), Theme.Text, b, 0);
        }
        var s = list[Math.Clamp(_sel, 0, list.Count - 1)];
        Theme.Line(g, s.Name, Theme.H(54 * u), Theme.Text, new RectangleF(96 * u, 836 * u, Width - 192 * u, 66 * u));
        Theme.Line(g, Cur.Title == "Recent" ? Ago(s.LastPlayed) + ", " + Hours(s) : _l.Plays || !Ready(s) ? Ready(s) ? Hours(s) : State(s) : s.SizeOnDisk > 0 ? Human(s.SizeOnDisk) + " on this PC" : "Ready to play", Theme.T(30 * u), Theme.L.Mist, 96 * u, 924 * u);
    }

    void DrawDownloads(Graphics g, float u)
    {
        var list = List;
        if (list.Count == 0) { Kit.Empty(g, u, new RectangleF(0, 300 * u, Width, 500 * u), _l.Downloads ? "Everything is up to date" : $"{_l.Name} only shows its downloads in its own window"); return; }
        var rows = list.Select(d =>
        {
            float frac = d.BytesToDownload > 0 ? Math.Clamp((float)d.BytesDownloaded / d.BytesToDownload, 0, 1) : 0;
            return new RowLook
            {
                Glyph = "\uE896", Hue = Hue.Green, Title = d.Name, Key = d.Name,
                Sub = State(d) + (d.BytesToDownload > 0 ? $", {Human(d.BytesDownloaded)} of {Human(d.BytesToDownload)}" : ""),
                Level = d.BytesToDownload > 0 ? frac : null, Value = d.BytesToDownload > 0 ? $"{frac:P0}" : null,
            };
        }).ToList();
        Kit.List(g, u, _dlList, M, new RectangleF(74 * u, 280 * u, Width - 192 * u, 660 * u), rows, _sel, _hits, 104);
    }

    void DrawPage(Graphics g, float u)
    {
        var gm = _page!;
        if (_hero != null)
        {
            float a = M.To("page art", 1, 260);
            if (a < 1) g.Clear(Theme.L.Ink);
            _hero.Put(g, 0, 0, a);
        }
        if (_logo != null) g.DrawImage(_logo, 96 * u, 110 * u + (180 * u - _logo.Height) / 2, _logo.Width, _logo.Height);
        else if (gm.LogoPath == null || M.Still) Theme.Line(g, gm.Name, Theme.H(92 * u), Theme.Text, new RectangleF(96 * u, 130 * u, Width - 700 * u, 130 * u));
        Kit.Clock(g, u, Width, _engine);

        var rows = _acts.Select(a => new RowLook { Glyph = a.Glyph, Hue = a.Hue, Title = a == _armed && Environment.TickCount64 < _armedUntil ? $"Press {Kit.Say("A")} again to {a.Title.ToLowerInvariant()}" : a.Title, Sub = a.Sub }).ToList();
        Kit.List(g, u, _actList, M, new RectangleF(74 * u, 340 * u, 700 * u, 610 * u), rows, _act, _hits);

        // about the game, bottom right
        string last = gm.LastPlayed <= 0 ? "Never" : Ago(gm.LastPlayed).Replace("Last played ", "").Replace("Played ", "");
        last = char.ToUpper(last[0]) + last[1..];
        var facts = !_l.Plays ? gm.SizeOnDisk > 0 ? new[] { (Human(gm.SizeOnDisk), Ready(gm) ? "On this PC" : State(gm)) } : Array.Empty<(string, string)>() : new[] { (gm.Minutes > 0 ? gm.Minutes < 60 ? $"{gm.Minutes} minutes" : $"{gm.Minutes / 60.0:0.#} hours" : "None", "Time played"), (last, "Last played"), (Human(gm.SizeOnDisk), Ready(gm) ? "On this PC" : State(gm)) };
        float x = Width - 96 * u;
        for (int i = facts.Length - 1; i >= 0; i--)
        {
            if (gm.SizeOnDisk <= 0 && facts[i].Item2 == "On this PC") continue; // not every launcher says
            var bf = Theme.H(54 * u); var sf = Theme.T(27 * u);
            float w = Math.Max(Theme.Width(g, facts[i].Item1, bf), Theme.Width(g, facts[i].Item2, sf));
            x -= w;
            Theme.Line(g, facts[i].Item1, bf, Theme.Text, x, Height - 190 * u);
            Theme.Line(g, facts[i].Item2, sf, Theme.L.Mist, x, Height - 142 * u);
            x -= 72 * u;
        }
        Kit.Prompts(g, u, 96 * u, Height - 66 * u, ("A", "Select"), ("Y", "Open in " + _l.Name), ("B", "Back"));
    }

    public void Render(string folder)
    {
        _games = WithPlay(Launchers.Games(_l), IsSteam ? null : new());
        var pre = IsSteam ? "steam" : "launcher-" + _l.Id.ToLowerInvariant();
        foreach (var t in IsSteam ? new[] { 0, 1, 2, 3 } : Enumerable.Range(0, _tabs.Count).Where(i => _tabs[i].Title is not "Store")) { _tab = t; _sel = Math.Min(1, Math.Max(0, Count - 1)); Shot(Path.Combine(folder, $"{pre}-{(_tabs[t].Title == _l.Name ? "open" : _tabs[t].Title.ToLower())}.png")); }
        _tab = 0;
        if ((_games.FirstOrDefault(g => g.HeroPath != null && g.LogoPath != null) ?? _games.FirstOrDefault()) is { } pg)
        {
            _page = pg; _act = 0; BuildActs(); (_hero, _logo) = PageArt(pg, new Size(1920, 1080), Theme.L.Ink);
            Shot(Path.Combine(folder, pre + "-page.png")); _page = null; DropPage();
        }
    }
}
