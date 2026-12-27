using System.Diagnostics;
using System.Runtime.InteropServices;
using SC2Switcher.Native;
using SC2Switcher.UI;

namespace SC2Switcher.Shell;

/// <summary>
/// The console-style Home screen that stands in for the desktop, taskbar and Start menu in shell mode.
/// One shelf shows at a time: Games, Apps, each launcher that has games, and System, named down the left side. The picked thing's own art and
/// title fill the space above it.
/// </summary>
internal sealed class HomeScreen : ScreenForm, IHome
{

    sealed class Tile
    {
        public string Title = "", Sub = "", Glyph = "";
        public Hue Hue = Hue.Blue;
        public Func<Image?>? Image;
        public Func<string>? SubNow;   // a second line that changes (downloads)
        public Action? Run, X;
        public string? XLabel;
        public bool Danger;            // needs a second A press
        public Game? Game;             // game tiles: a cover, and art behind everything
        public string? Exe;            // set when the controller mode can be chosen for this app (Y)
    }

    sealed class Shelf { public Launcher? From; public string Title = ""; public List<Tile> Tiles = new(); public int Sel; }

    readonly Action _openLibrary, _openTasks, _openSettings, _openMenu, _openApps, _desktop, _openWinSettings, _openBrowser, _addGameFromApps, _addGameFromFile;
    readonly List<Shelf> _shelves = new();
    int _row;
    List<Game> _games = new();
    bool _gamesIn;                     // the first load is done (an empty shelf then means there really are none)
    Tile? _armed; long _armedUntil;
    bool _hasNav;
    readonly HomeBanner _banner;

    public override bool NavOpen => Visible && _hasNav;
    protected override bool OnWallpaper => false;

    public HomeScreen(Engine engine, Action openLibrary, Action openTasks, Action openSettings, Action openMenu, Action openApps, Action desktop,
        Action openWinSettings, Action openBrowser, Action addGameFromApps, Action addGameFromFile) : base(engine, "Home")
    {
        _openLibrary = openLibrary; _openTasks = openTasks; _openSettings = openSettings;
        _openMenu = openMenu; _openApps = openApps; _desktop = desktop;
        _openWinSettings = openWinSettings; _openBrowser = openBrowser; _addGameFromApps = addGameFromApps; _addGameFromFile = addGameFromFile;
        IconCache.Changed += () => Later(Invalidate);
        Covers.Ready += () => Later(Invalidate);
        _banner = new HomeBanner();
        Controls.Add(_banner);
        Quiet.Slim += () => Trim(1);
        _settle.Tick += (_, _) => { _settle.Stop(); Settle(); };
        SC2Switcher.Shell.Hub.Hub.Changed += () => { if (Visible && Environment.TickCount64 - _hubPaint > 1500) { _hubPaint = Environment.TickCount64; Invalidate(new Rectangle(0, 0, Width, (int)(170 * U))); } };
    }

    long _hubPaint;

    /// <summary>Puts the bottom banner in place (right of the button guide).</summary>
    void PlaceBanner()
    {
        _banner.Scale = U;
        int w = (int)(760 * U), h = (int)(60 * U);
        _banner.Bounds = new Rectangle((int)(Width - 96 * U - w), (int)(Height - 36 * U - h), w, h);
    }

    /// <summary>The View button on Home: acts on what the banner shows.</summary>
    void BannerAction()
    {
        _engine.Haptic();
        switch (_banner.Showing)
        {
            case HomeBanner.Kind.Download:
                { var from = SC2Switcher.Shell.Hub.Downloads.Active.FirstOrDefault()?.Source; if (from == "Browser") _openBrowser(); else if (from != null) Launchers.Panel(from)?.OpenDownloads(); }
                break;
            case HomeBanner.Kind.Music: SC2Switcher.Shell.Hub.Media.PlayPause(); break;
            case HomeBanner.Kind.Notifications: OverlayMenu.Instance?.ShowSection(1); break;
            default: _banner.NextFeed(true); break;
        }
    }

    // Keep it out of Alt+Tab's way as a normal window, but never minimized.
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x80; /* TOOLWINDOW: not in Alt+Tab */ return cp; }
    }

    // ------------------------------------------------------------------ show / hide

    public void ShowHome()
    {
        if (_shelves.Count == 0) Build();
        _hasNav = true;
        OpenScreen();
        WindowState = FormWindowState.Normal;
        PlaceBanner();
        GamesAgain();
        Follow();
        Backdrop.Prepare(Size, _engine.Config.HomeWallpaper); // for the screens opened from here
    }

    public bool IsInFront => Visible && Win.GetForegroundWindow() == Handle;

    protected override void OnActivated(EventArgs e) { _hasNav = true; base.OnActivated(e); _banner.Awake = true; GamesAgain(); Invalidate(); }
    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); _hasNav = false; _banner.Awake = false; _engine.PopNav(this); Invalidate(); }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing) e.Cancel = true; // Alt+F4 on Home does nothing, like a desktop
    }

    public override void CloseScreen() { } // Home stays where it is when everything on top of it closes

    public void CloseHome() { _hasNav = false; base.CloseScreen(); }

    protected override void Resized()
    {
        ForgetArt();
        if (Visible) { PlaceBanner(); Follow(); }
    }

    protected override void ThemeChanged()
    {
        ForgetArt();
        if (Visible) { PlaceBanner(); Follow(); }
        _banner.Restyle();
    }

    // ------------------------------------------------------------------ content

    Shelf Get(string title) => _shelves.First(x => x.Title == title);

    void Build()
    {
        _shelves.Clear();
        _shelves.Add(new Shelf { Title = "Games" });
        _shelves.Add(new Shelf { Title = "Apps" });
        _shelves.Add(new Shelf { Title = "System" });
        FillGames(); FillApps(); FillSystem(); FillLaunchers();
        _row = 0;
    }

    void FillGames()
    {
        var r = Get("Games");
        static string? Of(Game? g) => g == null ? null : g.Source + "|" + g.Key;
        var keep = r.Sel < r.Tiles.Count ? Of(r.Tiles[r.Sel].Game) : null;
        bool first = r.Tiles.All(t => t.Game == null);
        r.Tiles.Clear();
        foreach (var g in _games.Take(24))
        {
            var gg = g;
            var t = new Tile { Title = g.Name, Sub = SteamScreen.PlayLine(g), Glyph = Theme.GlyphGame, Run = () => GameLaunch.Play(gg), Game = gg };
            if (g.Source == "Custom") { t.X = () => Ask($"Remove {gg.Name} from Games?", "The game itself stays on this PC", "Remove", () => RemoveGame(gg)); t.XLabel = "Remove"; }
            else { t.X = () => Launchers.Panel(gg.Source)?.OpenGame(gg); t.XLabel = "Game page"; }
            if (g.ExePath != null && g.ExePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) t.Exe = Path.GetFileNameWithoutExtension(g.ExePath);
            else if (g.Target != null) t.Exe = Path.GetFileNameWithoutExtension(g.Target); // added as a shortcut
            r.Tiles.Add(t);
        }
        r.Tiles.Add(new Tile { Title = "All games", Sub = $"{_games.Count} games", Glyph = Theme.GlyphLibrary, Hue = Hue.Blue, Run = _openLibrary });
        r.Tiles.Add(new Tile { Title = "Add from apps", Sub = "Pick something from All apps", Glyph = Theme.GlyphAdd, Hue = Hue.Green, Run = _addGameFromApps });
        r.Tiles.Add(new Tile { Title = "Add a file", Sub = "Any program or shortcut", Glyph = "\uE8E5", Hue = Hue.Amber, Run = _addGameFromFile });
        // Stay on the same game when the list is read again; after the very first load, start on the newest one.
        int at = keep == null ? -1 : r.Tiles.FindIndex(t => Of(t.Game) == keep);
        r.Sel = at >= 0 ? at : first ? 0 : Math.Clamp(r.Sel, 0, r.Tiles.Count - 1);
    }

    void RemoveGame(Game g)
    {
        GameLibrary.Remove(_engine.Config, g);
        Toast($"Removed {g.Name} from Games");
        ReloadGames();
    }

    public void GamesChanged() { if (Visible) ReloadGames(); }

    void FillApps()
    {
        var r = Get("Apps");
        r.Tiles.Clear();
        r.Tiles.Add(new Tile { Title = "Web browser", Sub = "Opens full screen, or in a corner over your game", Glyph = "\uE774", Hue = Hue.Amber, Run = _openBrowser });
        r.Tiles.Add(new Tile { Title = "Search", Sub = "Games, apps, settings, files and the web", Glyph = "\uE721", Hue = Hue.Blue, Run = () => ShellMode.OpenSearch?.Invoke() });
        foreach (var p in _engine.Config.PinnedApps)
        {
            var pp = p;
            r.Tiles.Add(new Tile
            {
                Title = p.Name, Sub = "Pinned from All apps", Image = () => CustomIcon(pp.Name) ?? IconCache.Get(pp.Id), Glyph = "\uE71D", Hue = Hue.Violet, Run = () => ShellMode.LaunchApp(pp.Id),
                X = () => Ask($"Unpin {pp.Name} from Home?", "It stays in All apps, where you can pin it again", "Unpin", () => Unpin(pp)), XLabel = "Unpin",
                Exe = pp.Id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? Path.GetFileNameWithoutExtension(pp.Id) : null,
            });
        }
        r.Tiles.Add(new Tile { Title = "All apps", Sub = "Everything in the Start menu", Glyph = "\uE71D", Hue = Hue.Teal, Run = _openApps });
        r.Sel = Math.Clamp(r.Sel, 0, r.Tiles.Count - 1);
    }

    List<(Launcher L, int Games, int Coming)> _from = new();

    List<(Launcher, int, int)> FromLaunchers() => Launchers.All.Where(l => Launchers.On(l, _engine.Config)).Select(l => (l, Launchers.Games(l))).Where(x => x.Item2.Count > 0)
        .Select(x => (x.l, x.Item2.Count(SteamScreen.Here), x.Item2.Count(g => !SteamScreen.Ready(g)))).ToList();

    /// <summary>A shelf for each launcher that has a game on this PC, between Apps and System. You stay on the shelf you were on.</summary>
    void FillLaunchers()
    {
        var on = Cur.Title;
        int System() => _shelves.FindIndex(x => x.Title == "System");
        var old = _shelves.Where(x => x.From != null).ToDictionary(x => x.Title);
        bool same = old.Keys.SequenceEqual(_from.Select(f => f.L.Id));
        _shelves.RemoveAll(x => x.From != null);
        foreach (var (l, games, coming) in _from)
        {
            var r = old.TryGetValue(l.Id, out var was) ? was : new Shelf { Title = l.Id, From = l };
            _shelves.Insert(System(), r);
            r.Tiles.Clear();
            void To(string tab) => Launchers.Panel(l.Id)?.OpenTab(tab);
            r.Tiles.Add(new Tile { Title = "Library", Sub = $"{games} game{(games == 1 ? "" : "s")} installed", Glyph = Theme.GlyphLibrary, Hue = Hue.Blue, Run = () => To("Library") });
            r.Tiles.Add(new Tile { Title = "Downloads", Sub = coming > 0 ? $"{coming} downloading or updating" : l.Downloads ? "Everything is up to date" : $"{l.Name} shows these in its own window", Glyph = "\uE896", Hue = Hue.Green, Run = () => { if (l.Downloads || coming > 0) To("Downloads"); else l.Open(); } });
            r.Tiles.Add(new Tile { Title = "Store", Sub = "Browse and buy games", Glyph = "\uE719", Hue = Hue.Teal, Run = () => Launchers.Panel(l.Id)?.RunLink("Store") });
            if (l.Id == "Steam") r.Tiles.Add(new Tile { Title = "Friends", Sub = "See who's playing, and chat", Glyph = "\uE716", Hue = Hue.Violet, Run = () => Launchers.Panel(l.Id)?.RunLink("Friends") });
            r.Tiles.Add(new Tile { Title = "Open " + l.Name, Sub = "Its own window, for everything else", Glyph = l.Glyph, Hue = Hue.Grey, Run = l.Open });
            r.Sel = Math.Clamp(r.Sel, 0, r.Tiles.Count - 1);
        }
        int at = _shelves.FindIndex(x => x.Title == on);
        _row = Math.Max(0, at);
        if (!same) { M.Forget("shelf"); M.Forget("names"); }
    }

    void FillSystem()
    {
        var r = Get("System");
        r.Tiles.Clear();
        r.Tiles.Add(new Tile { Title = "Recent apps", Sub = "Switch to what's open, or close it", Glyph = "\uE7C4", Hue = Hue.Blue, Run = _openTasks });
        r.Tiles.Add(new Tile { Title = "Files", Sub = "Browse, copy, move and rename", Glyph = "\uE8B7", Hue = Hue.Amber, Run = () => ShellMode.Launch("explorer.exe") });
        r.Tiles.Add(new Tile { Title = "Settings", Sub = "Sound, display, network and power", Glyph = Theme.GlyphSettings, Hue = Hue.Violet, Run = _openWinSettings });
        r.Tiles.Add(new Tile { Title = "Themes", SubNow = () => ThemePicker.NameOf(_engine.Config.Theme), Glyph = Theme.GlyphPalette, Hue = Hue.Pink, Run = () => ThemePicker.Instance?.Open() });
        r.Tiles.Add(new Tile { Title = "Wallpaper", Sub = "Pick what Home looks like", Glyph = "\uE91B", Hue = Hue.Teal, Run = () => ShellMode.OpenWallpaper?.Invoke() });
        r.Tiles.Add(new Tile { Title = "Captures", Sub = "Clips and recordings", Glyph = "\uE714", Hue = Hue.Red, Run = () => ShellMode.Launch(SC2Switcher.Shell.Capture.RecordingsFolder) });
        r.Tiles.Add(new Tile { Title = "Controller settings", Sub = "Buttons, sticks, gyro and profiles", Glyph = "\uE7FC", Hue = Hue.Green, Run = _openSettings });
        r.Tiles.Add(new Tile { Title = "Windows desktop", Sub = "The taskbar is back until you press Home", Glyph = "\uE7F4", Hue = Hue.Blue, Run = _desktop });
        r.Tiles.Add(new Tile { Title = "Power", Sub = "Sleep, restart, shut down", Glyph = Theme.GlyphPower, Hue = Hue.Red, Run = () => OverlayMenu.Instance?.ShowPower() });
    }

    public void PinsChanged() { if (_shelves.Count > 0) { FillApps(); Invalidate(); } }

    void Unpin(PinnedApp p)
    {
        _engine.Config.PinnedApps.Remove(p);
        _engine.Config.Save();
        FillApps();
        Toast($"Unpinned {p.Name}");
    }

    long _gamesAt = -10_000;

    /// <summary>Home is back in front: you may have just played something, so the order and the time played are read again.
    /// Launchers write those down when the game ends, sometimes a few seconds later.</summary>
    void GamesAgain()
    {
        if (_shelves.Count == 0 || Environment.TickCount64 - _gamesAt < 1000) return;
        ReloadGames();
        Task.Delay(8000).ContinueWith(_ => Later(() => { if (NavOpen && Environment.TickCount64 - _gamesAt > 7000) ReloadGames(); }));
    }

    void ReloadGames()
    {
        _gamesAt = Environment.TickCount64;
        Task.Run(() => (SteamScreen.WithPlay(GameLibrary.Load(_engine.Config)), FromLaunchers())).ContinueWith(t =>
        {
            if (!t.IsCompletedSuccessfully || IsDisposed) return;
            Later(() => { (_games, _from) = t.Result; _gamesIn = true; if (_shelves.Count > 0) { FillGames(); FillLaunchers(); Follow(); Invalidate(); } });
        });
    }

    // ------------------------------------------------------------------ navigation

    Shelf Cur => _shelves[_row];
    Tile? CurTile => Cur.Tiles.Count > 0 ? Cur.Tiles[Math.Clamp(Cur.Sel, 0, Cur.Tiles.Count - 1)] : null;

    public override void Nav(NavKey k)
    {
        if (AskNav(k)) return;
        if (_shelves.Count == 0) return;
        switch (k)
        {
            case NavKey.Up: MoveRow(-1); break;
            case NavKey.Down: MoveRow(1); break;
            case NavKey.Left: MoveTile(-1); break;
            case NavKey.Right: MoveTile(1); break;
            case NavKey.LB: MoveTile(-5); break;
            case NavKey.RB: MoveTile(5); break;
            case NavKey.A: Activate(CurTile); break;
            case NavKey.X: if (CurTile?.X is { } x) { _engine.Haptic(); x(); } break;
            case NavKey.Y: if (CurTile is { Exe: not null } yt) CycleAppMode(yt); else { _engine.Haptic(); ShellMode.OpenSearch?.Invoke(); } break;
            case NavKey.Menu: _openMenu(); break;
            case NavKey.QAM: ModePopup.Instance?.ShowPopup(); break;
            case NavKey.View: BannerAction(); break;
            case NavKey.B: if (_row != 0 || Cur.Sel != 0) { _row = 0; Cur.Sel = 0; _engine.Haptic(); } break;
        }
        Follow();
        Invalidate();
    }

    void MoveRow(int d)
    {
        int n = Kit.Step(_row, d, _shelves.Count);
        if (n != _row) { _row = n; _engine.Haptic(); }
    }

    void MoveTile(int d)
    {
        int n = Math.Clamp(Cur.Sel + d, 0, Math.Max(0, Cur.Tiles.Count - 1));
        if (n != Cur.Sel) { Cur.Sel = n; _engine.Haptic(); }
    }

    void Activate(Tile? t)
    {
        if (t?.Run == null) return;
        _engine.Haptic();
        if (t.Danger)
        {
            long now = Environment.TickCount64;
            if (_armed != t || now > _armedUntil) { _armed = t; _armedUntil = now + 3000; Toast($"Press {Kit.Say("A")} again to {t.Title.ToLowerInvariant()}"); return; }
            _armed = null;
        }
        t.Run();
    }

    static readonly Mode?[] AppModes = { null, Mode.Xbox, Mode.PlayStation, Mode.KeyboardMouse, Mode.Off };
    static string ModeLabel(Mode? m) => m switch
    {
        Mode.Xbox => "Xbox", Mode.PlayStation => "PlayStation", Mode.KeyboardMouse => "Keyboard & mouse", Mode.Off => "Steam Controller", _ => "Default",
    };

    static readonly Dictionary<string, Image?> _customIcons = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A picture you chose for a pinned app: icons\&lt;app name&gt;.png next to the app folder, or in the settings folder.</summary>
    static Image? CustomIcon(string name)
    {
        if (_customIcons.TryGetValue(name, out var img)) return img;
        img = null;
        foreach (var dir in new[] { Path.Combine(AppContext.BaseDirectory, "..", "icons"), Path.Combine(Config.Dir, "icons") })
        {
            var p = Path.Combine(dir, name + ".png");
            try { if (File.Exists(p)) { using var tmp = Image.FromFile(p); img = new Bitmap(tmp); break; } } catch { }
        }
        _customIcons[name] = img;
        return img;
    }

    /// <summary>Y on an app: step through the controller modes this app uses (remembered per app).</summary>
    void CycleAppMode(Tile t)
    {
        var cfg = _engine.Config;
        var cur = cfg.AppMode(t.Exe!);
        int i = Array.IndexOf(AppModes, cur);
        var next = AppModes[(i + 1) % AppModes.Length];
        cfg.SetAppMode(t.Exe!, t.Title, next);
        _engine.ProfilesEdited();
        _engine.Haptic();
        Toast(next == null ? $"{t.Title} uses the default mode ({ModeLabel(cfg.Default.Mode)})" : $"{t.Title} uses {ModeLabel(next)} mode");
    }

    public void ShowToast(string t) => Toast(t);

    protected override void OnMouseClick(MouseEventArgs e)
    {
        for (int i = 0; i < _names.Length; i++) if (_names[i].Contains(e.Location)) { _row = i; Follow(); Invalidate(); return; }
        foreach (var (r, i) in _hits) if (r.Contains(e.Location)) { Cur.Sel = i; Activate(Cur.Tiles[i]); Follow(); Invalidate(); return; }
    }

    protected override void OnMouseWheel(MouseEventArgs e) { MoveTile(e.Delta > 0 ? -1 : 1); Follow(); Invalidate(); }

    // ------------------------------------------------------------------ the picture behind everything

    // The picked game's art fills the screen and fades across as you move; anything else shows your wallpaper.
    sealed class Art : IDisposable { public Layer Bg = null!; public Image? Logo; public long Used; public void Dispose() { Bg.Dispose(); Logo?.Dispose(); } }
    readonly Dictionary<string, Art> _arts = new(StringComparer.OrdinalIgnoreCase);
    Art? _cur, _prev; string _curKey = ""; string? _loading;
    int _fade;                          // counts the changes, so each fade is its own movement
    readonly System.Windows.Forms.Timer _settle = new() { Interval = 90 };

    string WantKey => CurTile?.Game is { } g && (g.HeroPath != null || g.ImagePath != null) ? "game " + g.Source + g.Key : "wall " + Wallpaper.Resolve(_engine.Config.HomeWallpaper);

    /// <summary>After the selection moved: bring in its picture once it stays put for a moment.</summary>
    void Follow()
    {
        if (_shelves.Count == 0) return;
        if (WantKey == _curKey) { _settle.Stop(); return; }
        _settle.Stop(); _settle.Interval = _arts.ContainsKey(WantKey) ? 40 : 90; _settle.Start();
    }

    void Settle()
    {
        var key = WantKey;
        if (key == _curKey || !Visible) return;
        if (_arts.TryGetValue(key, out var a)) { SwapTo(key, a); return; }
        if (_loading == key) return;
        _loading = key;
        var game = CurTile?.Game; var wall = _engine.Config.HomeWallpaper; var size = Size; var ink = Theme.L.Ink; var look = Theme.L;
        Task.Run(() => key.StartsWith("game ") && game != null ? Compose(game, size, ink) : Wall(wall, size, ink)).ContinueWith(t =>
        {
            var made = t.IsCompletedSuccessfully ? t.Result : null;
            if (IsDisposed || !IsHandleCreated) { made?.Dispose(); return; }
            try
            {
                BeginInvoke(() =>
                {
                    if (_loading == key) _loading = null;
                    if (made == null || !ReferenceEquals(look, Theme.L) || size != Size) { made?.Dispose(); if (made != null) Follow(); return; }
                    if (_arts.Remove(key, out var old) && old != _cur && old != _prev) old.Dispose();
                    _arts[key] = made; made.Used = Environment.TickCount64;
                    if (WantKey == key) SwapTo(key, made);
                    Trim();
                });
            }
            catch { made?.Dispose(); }
        });
    }

    void SwapTo(string key, Art a)
    {
        _prev = _cur; _cur = a; _curKey = key; a.Used = Environment.TickCount64;
        M.Forget("fade"); M.From("fade" + ++_fade, 0);
        Invalidate();
    }

    /// <summary>Keep only a few full-screen pictures in memory.</summary>
    void Trim(int keep = 5)
    {
        if (keep == 1) _prev = null; // no fade is running any more
        while (_arts.Count > keep)
        {
            var oldest = _arts.Where(kv => kv.Value != _cur && kv.Value != _prev).OrderBy(kv => kv.Value.Used).FirstOrDefault();
            if (oldest.Value == null) break;
            _arts.Remove(oldest.Key); oldest.Value.Dispose();
        }
    }

    void ForgetArt()
    {
        foreach (var a in _arts.Values) a.Dispose();
        _arts.Clear(); _cur = _prev = null; _curKey = ""; _loading = null;
    }

    static Art Wall(string wall, Size s, Color ink) => new()
    {
        Bg = new Layer(s.Width, s.Height, g => { using (var b = Wallpaper.Render(wall, s.Width, s.Height, false)) g.DrawImage(b, 0, 0, s.Width, s.Height); Shade(g, s, ink, 0.75f); }),
    };

    /// <summary>Darkens the left side, the bottom and the corner with the time, so words and tiles stay readable over any picture.</summary>
    static void Shade(Graphics g, Size s, Color ink, float k)
    {
        var all = new Rectangle(0, 0, s.Width, s.Height);
        int A(int a) => (int)(a * k);
        using (var left = new System.Drawing.Drawing2D.LinearGradientBrush(all, Color.FromArgb(A(225), ink), Color.FromArgb(A(30), ink), 0f)) g.FillRectangle(left, all);
        using (var bottom = new System.Drawing.Drawing2D.LinearGradientBrush(all, Color.FromArgb(0, ink), Color.FromArgb(A(250), ink), 90f))
        {
            bottom.Blend = new System.Drawing.Drawing2D.Blend { Positions = new[] { 0f, 0.4f, 0.8f, 1f }, Factors = new[] { 0f, 0.12f, 0.75f, 1f } };
            g.FillRectangle(bottom, all);
        }
        var top = new Rectangle(0, 0, s.Width, s.Height / 5);
        using (var tb = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, s.Width, s.Height / 5 + 1), Color.FromArgb(A(190), ink), Color.FromArgb(0, ink), 90f)) g.FillRectangle(tb, top);
    }

    /// <summary>Builds a game's full-screen picture once.</summary>
    static Art? Compose(Game game, Size s, Color ink)
    {
        try
        {
            string? path = Pictures.Have(game.HeroPath) ? game.HeroPath : Pictures.Have(game.ImagePath) ? game.ImagePath : null;
            if (path == null) return null;
            bool soft = path != game.HeroPath; // portrait cover art: blur it so it doesn't look stretched
            using var src = LoadImage(path);
            if (src == null) return null;
            var bg = new Layer(s.Width, s.Height, g =>
            {
                g.Clear(ink);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                Image art = src; Bitmap? small = null;
                if (soft)
                {
                    small = new Bitmap(40, Math.Max(1, 40 * src.Height / src.Width));
                    using (var sg = Graphics.FromImage(small)) { sg.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear; sg.DrawImage(src, 0, 0, small.Width, small.Height); }
                    art = small;
                }
                float sc = Math.Max((float)s.Width / art.Width, (float)s.Height / art.Height), aw = art.Width * sc, ah = art.Height * sc;
                g.DrawImage(art, (s.Width - aw) / 2, soft ? (s.Height - ah) / 2 : 0, aw, ah); // hero art: keep the top (that's where the action is)
                small?.Dispose();
                Shade(g, s, ink, 1);
            });
            return new Art { Bg = bg, Logo = Pictures.Have(game.LogoPath) ? FitLogo(game.LogoPath!, s) : null };
        }
        catch { return null; }
    }

    /// <summary>The game's title picture at the size it's shown at, so it isn't scaled again on every frame.</summary>
    static Bitmap? FitLogo(string path, Size s)
    {
        using var src = LoadImage(path);
        if (src == null) return null;
        float u = Kit.Unit(s), k = Math.Min(760 * u / src.Width, 170 * u / src.Height);
        var b = new Bitmap(Math.Max(1, (int)(src.Width * k)), Math.Max(1, (int)(src.Height * k)), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(b);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
        g.DrawImage(src, 0, 0, b.Width, b.Height);
        return b;
    }

    /// <summary>Loads an image without keeping the file locked.</summary>
    static Bitmap? LoadImage(string path)
    {
        try { using var fs = File.OpenRead(path); using var img = Image.FromStream(fs, false, false); return new Bitmap(img); }
        catch { return null; }
    }

    static void DrawFaded(Graphics g, Image img, RectangleF r, float alpha)
    {
        if (alpha <= 0.01f) return;
        if (alpha >= 0.99f) { g.DrawImage(img, r); return; }
        using var ia = new System.Drawing.Imaging.ImageAttributes();
        ia.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = alpha });
        g.DrawImage(img, Rectangle.Round(r), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
    }

    // ------------------------------------------------------------------ paint

    RectangleF[] _names = Array.Empty<RectangleF>();
    readonly List<(RectangleF R, int I)> _hits = new();
    const float X0 = 400, Base = 930;

    protected override void Draw(Graphics g, float u)
    {
        float fade = M.To("fade" + _fade, 1, 320);
        if (_cur == null) g.Clear(Theme.L.Ink);
        else if (fade >= 1 || _prev == null) _cur.Bg.Put(g);
        else { _prev.Bg.Put(g); _cur.Bg.Put(g, 0, 0, fade); }
        if (_shelves.Count == 0) return;

        PaintTop(g, u);
        PaintHero(g, u);

        // the shelf names
        if (_names.Length != _shelves.Count) _names = new RectangleF[_shelves.Count];
        int rows = Math.Min(5, _shelves.Count);
        float top = 918 - rows * 78, first = M.To("names", Math.Clamp(_row - rows / 2, 0, _shelves.Count - rows), 260);
        for (int i = 0; i < _shelves.Count; i++)
        {
            float f = M.To("name" + _shelves[i].Title, i == _row ? 1 : 0, 200), y = (top + (i - first) * 78) * u;
            float edge = Math.Clamp(Math.Min(i - first + 1, first + rows - i), 0, 1); // more of them than fit: they roll past, fading at the ends
            if (edge <= 0.02f) { _names[i] = default; continue; }
            Theme.Line(g, _shelves[i].Title, Theme.H(MathF.Round(52 * (1 + 0.22f * f)) * u), Theme.Fade(Theme.Mix(Theme.Mix(Theme.L.Mist, Theme.L.Ink, 0.22f), Color.White, f), edge), new RectangleF(96 * u, y, 300 * u, 66 * u));
            _names[i] = new RectangleF(96 * u, y, 290 * u, 70 * u);
        }

        // the picked shelf, and for a moment the one it replaces
        float at = M.To("shelf", _row, 260);
        _hits.Clear();
        g.SetClip(new RectangleF((X0 - 34) * u, 180 * u, Width, (Base + 20 - 180) * u));
        for (int i = 0; i < _shelves.Count; i++)
        {
            float on = 1 - Math.Abs(at - i);
            if (on > 0.05f) PaintShelf(g, u, i, on, (i - at) * 170 * u);
        }
        g.ResetClip();

        var t = CurTile;
        Kit.Prompts(g, u, 96 * u, Height - 66 * u,
            ("A", t?.Game != null ? "Play" : "Open"), ("X", t?.X != null ? t.XLabel : null),
            ("Y", t?.Exe is { } ex ? "Mode: " + ModeLabel(_engine.Config.AppMode(ex)) : "Search"), ("Menu", "Menu"));
    }

    void PaintShelf(Graphics g, float u, int index, float on, float dy)
    {
        var sh = _shelves[index];
        bool games = sh.Title == "Games";
        float rw = games ? 204 : 186, rh = games ? 306 : 186, fw = games ? 300 : 262, fh = games ? 450 : 262, gap = games ? 22 : 24;
        // Keep the picked one on screen with a bit of what follows.
        float want = Math.Max(0, sh.Sel * (rw + gap) + fw + (sh.Sel < sh.Tiles.Count - 1 ? rw * 0.7f : 0) - (1920 - X0 - 96));
        float extra = Math.Max(0, Width / u - 1920);
        want = Math.Max(0, want - extra);
        float x = X0 - M.To("scroll" + sh.Title, want, 240);
        for (int i = 0; i < sh.Tiles.Count; i++)
        {
            float f = M.To($"tile {sh.Title} {i}", i == sh.Sel ? 1 : 0, 180);
            float w = rw + (fw - rw) * f, h = rh + (fh - rh) * f;
            var r = new RectangleF(x * u, (Base - (games ? 0 : 50) - h) * u + dy, w * u, h * u);
            x += w + gap;
            if (r.Right < (X0 - 40) * u || r.X > Width) continue;
            if (index == _row) _hits.Add((r, i));
            var t = sh.Tiles[i];
            if (t.Game != null) { Covers.Draw(g, t.Game, _still ? Covers.GetNow(t.Game) : Covers.Get(t.Game), r, u, f * on, 0.22f + (1 - on) * 0.7f); continue; }

            // a coloured tile
            float rad = 16 * u * Theme.L.Corner;
            Theme.Fill(g, r, rad, Theme.Fade(Theme.Tile, on));
            if (f > 0) Kit.Plate(g, r, u, t.Hue, f * on);
            var img = t.Image?.Invoke();
            float ph = Math.Min(r.Width, r.Height);
            var pic = games ? new RectangleF(r.X, r.Y + r.Height * 0.16f, r.Width, r.Height * 0.4f) : r;
            if (img != null) { float d = ph * 0.52f; DrawFaded(g, img, new RectangleF(pic.X + (pic.Width - d) / 2, pic.Y + (pic.Height - d) / 2, d, d), on); }
            else
            {
                // A dark knob colour (the brand looks) would vanish on the tile, so those use the text colour.
                var c = Theme.Knob(t.Hue).GetBrightness() < 0.4f ? Theme.L.Mist : Theme.Knob(t.Hue);
                Theme.Pic(g, t.Glyph, MathF.Round((games ? 76 : 84) + 40 * f) * u, Theme.Fade(Theme.Mix(c, Theme.L.Lit, f), on), pic);
            }
            if (games) Theme.Para(g, t.Title, Theme.T(26 * u, true), Theme.Fade(Theme.Text, on), new RectangleF(r.X + 18 * u, r.Y + r.Height * 0.64f, r.Width - 30 * u, r.Height * 0.32f));
            else Theme.Line(g, t.Title, Theme.T(25 * u, true), Theme.Fade(Theme.Mix(Theme.L.Mist, Color.White, f), on), new RectangleF(r.X - 10 * u, (Base - 36) * u + dy, r.Width + 20 * u, 40 * u), 0);
        }
    }

    string _heroKey = "";
    bool _still;

    /// <summary>The picked thing's name (a game's own title picture when it has one) and a line about it.</summary>
    void PaintHero(Graphics g, float u)
    {
        var t = CurTile;
        if (t == null) return;
        bool game = t.Game != null;
        var logo = game && _curKey == "game " + t.Title ? _cur?.Logo : null;
        // Its picture is still on its way: wait for it instead of flashing the name first.
        bool waiting = game && logo == null && t.Game!.LogoPath != null && _curKey != "game " + t.Title;
        var key = _row + " " + t.Title + (logo != null ? " logo" : waiting ? " wait" : "");
        if (key != _heroKey) { _heroKey = key; M.Forget("hero"); M.From("hero", 0); }
        float f = M.To("hero", 1, 280), dx = (1 - f) * -40 * u;
        if (waiting && !_still) return;
        float y;
        if (logo != null) { y = 196 * u; DrawFaded(g, logo, new RectangleF(96 * u + dx, y + 170 * u - logo.Height, logo.Width, logo.Height), f); y += 196 * u; }
        else
        {
            float size = game ? 92 : 112, max = Width - 192 * u;
            var hf = Theme.H(size * u);
            while (size > 48 && Theme.Width(g, t.Title, hf) > max) hf = Theme.H((size -= 8) * u);
            Theme.Line(g, t.Title, hf, Theme.Fade(Theme.Text, f), new RectangleF(96 * u + dx, 230 * u, max, 130 * u));
            y = 374 * u;
        }
        string sub = t.SubNow?.Invoke() ?? t.Sub;
        if (game && t.Exe is { } ex && _engine.Config.AppMode(ex) is { } md) sub += (sub.Length > 0 ? ", " : "") + ModeLabel(md) + " controls";
        Theme.Line(g, sub, Theme.T((game ? 29 : 33) * u, game), Theme.Fade(game ? Theme.Text : Theme.L.Mist, f), new RectangleF(96 * u + dx, y, Width - 192 * u, 46 * u));
    }

    void PaintTop(Graphics g, float u)
    {
        // Steam profile
        if (StatusIcons.Account.Name is { } name)
        {
            bool up = SteamScreen.SignedIn;
            var r = new RectangleF(96 * u, 60 * u, 68 * u, 68 * u);
            if (StatusIcons.Avatar() is { } av) g.DrawImage(av, r); else Kit.Knob(g, r, "\uE77B", Hue.Green);
            using (var ring = new Pen(up ? Theme.L.Go : Theme.L.Mist, 3 * u)) g.DrawEllipse(ring, RectangleF.Inflate(r, 3 * u, 3 * u));
            Theme.Line(g, name, Theme.T(30 * u, true), Theme.Text, r.Right + 20 * u, r.Y + 20 * u);
            Theme.Line(g, up ? "Online on Steam" : "Steam is closed", Theme.T(24 * u), Theme.L.Mist, r.Right + 20 * u, r.Y + 52 * u);
        }
        // time, battery, date, weather
        float my = 95 * u, x = Kit.Clock(g, u, Width, _engine) - 22 * u;
        var f = Theme.T(30 * u, true);
        string d = DateTime.Now.ToString("dddd, MMMM d");
        x -= Theme.Width(g, d, f);
        Theme.Line(g, d, f, Theme.L.Mist, x, my);
        if (_engine.Config.HomeWeather && SC2Switcher.Shell.Hub.Weather.Temp is int temp)
        {
            string ts = temp + "°";
            x -= 40 * u + Theme.Width(g, ts, f);
            Theme.Line(g, ts, f, Theme.Text, x, my);
            x -= 52 * u;
            Theme.Pic(g, SC2Switcher.Shell.Hub.Weather.Glyph, 38 * u, Theme.Warn, new RectangleF(x, my - 20 * u, 40 * u, 40 * u));
        }
    }

    /// <summary>For checking the look: Home on each shelf, drawn to pictures.</summary>
    public void RenderPreview(string folder)
    {
        Bounds = new Rectangle(0, 0, 1920, 1080);
        U = 1; _still = true; _hasNav = true;
        _games = SteamScreen.WithPlay(GameLibrary.Load(_engine.Config)); _from = FromLaunchers();
        Build();
        PlaceBanner();
        for (int i = 0; i < _shelves.Count; i++)
        {
            _row = i; Cur.Sel = Math.Min(i == 0 ? 1 : Cur.From != null ? 0 : i, Cur.Tiles.Count - 1);
            var key = WantKey; var gm = CurTile?.Game;
            _cur = (gm != null ? Compose(gm, Size, Theme.L.Ink) : null) ?? Wall(_engine.Config.HomeWallpaper, Size, Theme.L.Ink); _curKey = key; _prev = null;
            var file = Path.Combine(folder, $"home-{_shelves[i].Title.ToLowerInvariant()}.png");
            Shot(file);
            using var ms = new MemoryStream(File.ReadAllBytes(file));
            using var bmp = new Bitmap(ms);
            using (var g = Graphics.FromImage(bmp)) { Theme.Setup(g); _banner.DrawTo(g, _banner.Bounds); }
            bmp.Save(file);
        }
        Ask("Unpin Brave from Home?", "It stays in All apps, where you can pin it again", "Unpin", () => { });
        Shot(Path.Combine(folder, "home-ask.png")); AskNav(NavKey.B);
        _still = false;
    }
}

/// <summary>Bringing windows to the front reliably from a process the user isn't typing into.</summary>
internal static class Foreground
{
    public static void Bring(IntPtr h)
    {
        if (GetForegroundWindow() == h) return;
        // Windows only lets the app that got the last input take the foreground. A tap of Alt counts as input.
        Input.Key(0x12, true); Input.Key(0x12, false);
        SetForegroundWindow(h);
        if (GetForegroundWindow() != h) SwitchToThisWindow(h, true);
    }

    public static void SwitchTo(IntPtr h)
    {
        if (IsIconic(h)) ShowWindow(h, 9 /*SW_RESTORE*/);
        Bring(h);
    }

    public static void Close(IntPtr h) => PostMessage(h, 0x0010 /*WM_CLOSE*/, IntPtr.Zero, IntPtr.Zero);

    // ------------------------------------------------------------------ closing apps for real

    static IntPtr _forceArmed; static long _forceUntil;

    /// <summary>
    /// Closes an app the way you'd expect on a console: asks it to close; if its window is still there a few seconds later,
    /// closing it again force quits it; if the window went away but the program stayed running in the background, it's ended
    /// (unless it's meant to keep running, or you set it to: AppReaper.StaysRunning). Android apps: when the last one closes,
    /// the Android subsystem shuts down too, so it stops using memory.
    /// </summary>
    /// <param name="again">How to close it again from where you are, for the message. Without it: press X again.</param>
    public static void CloseApp(IntPtr h, string appName, Action<string> toast, Config cfg, string? again = null)
    {
        GetWindowThreadProcessId(h, out uint pid);
        string name = ""; string? path = null;
        try { using var p = Process.GetProcessById((int)pid); name = p.ProcessName; path = p.MainModule?.FileName; } catch { }

        // Closed again while its window is still there: force quit.
        if (h == _forceArmed && Environment.TickCount64 < _forceUntil && IsWindow(h))
        {
            _forceArmed = IntPtr.Zero;
            // A Store app's window belongs to a Windows program that shows all of them: only the app behind it is ended.
            int target = AppReaper.IsHost(name) ? AppBehind(h, (int)pid) : (int)pid;
            // A launcher is ended by itself, so a game it started stays open.
            bool alone = AppReaper.StaysRunning(name, path, cfg);
            if (target != 0 && !name.Equals("explorer", StringComparison.OrdinalIgnoreCase))
                try { using var p = Process.GetProcessById(target); p.Kill(!alone); toast($"Force quit {appName}"); return; } catch { }
            toast($"Couldn't force quit {appName}");
            return;
        }

        Close(h);
        toast($"Closing {appName}");
        var ui = SynchronizationContext.Current;
        bool android = name.Equals("WsaClient", StringComparison.OrdinalIgnoreCase);
        Task.Run(async () =>
        {
            await Task.Delay(3000);
            if (IsWindow(h) && IsWindowVisible(h))
            {
                _forceArmed = h; _forceUntil = Environment.TickCount64 + 15000;
                ui?.Post(_ => toast($"{appName} is still open, {again ?? $"press {Kit.Say("X")} again"} to force quit"), null);
                return;
            }
            if (android)
            {
                // Last Android window gone: shut the subsystem down, unless it's to keep running or another Android app may be opening.
                await Task.Delay(1500);
                if (!HasVisibleWindow("WsaClient") && path != null && !Config.Has(cfg.AppsKeepRunning, "WsaClient") && Environment.TickCount64 - ShellMode.LastLaunch > AppReaper.AndroidStart)
                    try { Process.Start(new ProcessStartInfo(path, "/shutdown") { UseShellExecute = false, CreateNoWindow = true }); } catch { }
                return;
            }
            if (name.Length == 0 || AppReaper.StaysRunning(name, path, cfg)) return;
            // Window closed: give it time to save, then end it if it's still running with nothing on screen.
            for (int i = 0; i < 8; i++)
            {
                await Task.Delay(1000);
                try { using var p = Process.GetProcessById((int)pid); if (p.HasExited) return; } catch { return; }
            }
            try
            {
                using var p = Process.GetProcessById((int)pid);
                if (p.HasExited || HasVisibleWindow(pid)) return;
                // Something it started may still be in use, such as a game from a launcher: then it's all left alone.
                var started = AppReaper.StartedBy(pid);
                if (started.Any(c => HasVisibleWindow(c.Pid))) return;
                bool keepsOne = started.Any(c => AppReaper.StaysRunning(c.Name, null, cfg)); // that one stays
                p.Kill(!keepsOne);
                Program.Trace($"closed leftover {name} ({pid})");
            }
            catch { }
        });
    }

    /// <summary>The app whose content a Store app's window shows, or 0 when that can't be told.</summary>
    internal static int AppBehind(IntPtr window, int host)
    {
        int found = 0;
        EnumChildWindows(window, (h, _) =>
        {
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == 0 || pid == host) return true;
            found = (int)pid; return false;
        }, IntPtr.Zero);
        return found;
    }
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr l);

    static bool HasVisibleWindow(string processName)
    {
        foreach (var p in Process.GetProcessesByName(processName)) using (p) if (HasVisibleWindow((uint)p.Id)) return true;
        return false;
    }

    static bool HasVisibleWindow(uint pid) => AppReaper.HasVisibleWindow(pid);

    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern void SwitchToThisWindow(IntPtr h, bool altTab);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
}

