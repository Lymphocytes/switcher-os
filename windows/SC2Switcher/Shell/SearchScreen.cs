using SC2Switcher.UI;

namespace SC2Switcher.Shell;

/// <summary>One search for everything: games, apps, settings, files in your folders and the web.
/// Results update as you type on the controller keyboard; close the keyboard to move through them.</summary>
internal sealed class SearchScreen : ScreenForm
{
    sealed class Hit
    {
        public string Title = "", Sub = "", Kind = "", Glyph = "";
        public string? AppId;
        public string Key => Kind + "|" + Title + "|" + Sub + "|" + AppId;
        public Action Run = () => { };
    }

    readonly Action<string> _openSettings;
    readonly Action<string?> _openBrowser;
    readonly OnScreenKeyboard _kb;
    readonly System.Windows.Forms.Timer _tick = new() { Interval = 60 };
    List<Hit> _hits = new();
    int _sel;
    readonly ListMotion _list; readonly List<(RectangleF R, int I)> _rowHits = new();
    string _query = "", _shown = "\0";
    long _typedAt;
    CancellationTokenSource? _fileScan;
    List<Hit> _files = new();
    List<Game> _games = new();
    bool _noApps;          // the results were made while the app list was still being read

    public SearchScreen(Engine engine, Action<string> openSettings, Action<string?> openBrowser) : base(engine, "Search")
    {
        _openSettings = openSettings; _openBrowser = openBrowser; _list = new ListMotion(M, "hits");
        _kb = new OnScreenKeyboard(Invalidate) { Strip = false };
        IconCache.Changed += () => Later(() => { if (_noApps && IconCache.Apps() != null) Requery(scan: false); Invalidate(); }); // the app list is there now
        _tick.Tick += (_, _) =>
        {
            if (_kb.IsOpen) _query = _kb.Text;
            if (_query != _shown && Environment.TickCount64 - _typedAt > 120) Requery();
        };
    }

    /// <summary>Straight to the results for something already typed.</summary>
    public void OpenWith(string query) { Open(); _query = query; _kb.Close(); Requery(); Invalidate(); }

    public void Open()
    {
        IconCache.RefreshApps();
        Task.Run(() => GameLibrary.Load(_engine.Config)).ContinueWith(t => { if (t.IsCompletedSuccessfully) Later(() => { _games = t.Result; Requery(scan: false); }); });
        _query = ""; _shown = "\0"; _sel = 0;
        _kb.Open("Search games, apps, settings, files and the web", "");
        Requery();
        OpenScreen(); M.From("kb", 0);
        _tick.Start();
    }

    public override void CloseScreen()
    {
        _fileScan?.Cancel();
        _kb.Close();
        _tick.Stop();
        base.CloseScreen();
    }

    // ------------------------------------------------------------------ results

    internal static readonly (string Title, string Section, string Words)[] SettingsIndex =
    {
        ("Display", "Display", "screen resolution brightness night light hdr refresh rate scale size text bigger"),
        ("Sound", "Sound", "volume speakers headphones microphone mic audio output input"),
        ("Wi-Fi and network", "Network", "wifi internet ethernet vpn proxy airplane hotspot network"),
        ("Bluetooth and devices", "Bluetooth", "bluetooth pair headphones mouse keyboard printer scanner devices controller"),
        ("Notifications", "Notifications", "notifications do not disturb focus pop-ups alerts"),
        ("Power and sleep", "Power", "sleep power battery shut down restart screen off"),
        ("Storage", "Storage", "disk space storage drive cleanup recycle bin temporary files"),
        ("Personalisation", "Personalisation", "wallpaper background theme dark light colour color accent full screen scale up"),
        ("Apps", "Apps", "installed apps uninstall remove startup default apps programs"),
        ("Accounts", "Accounts", "account user sign-in password pin picture email"),
        ("Time and language", "Time", "date time clock timezone time zone language keyboard layout region"),
        ("Gaming and captures", "Gaming", "game bar capture screenshot record replay gaming"),
        ("Accessibility", "Accessibility", "accessibility text size narrator magnifier contrast captions mouse pointer"),
        ("Privacy and security", "Privacy", "privacy security virus defender firewall location camera permissions"),
        ("Windows Update", "Windows Update", "update windows updates upgrade drivers restart"),
        ("System and about", "System", "about pc name rename activation specs system recovery reset"),
        ("Controller", "Controller", "controller steam profiles buttons gyro deadzone remap"),
    };

    void Requery(bool scan = true)
    {
        if (scan) _shown = _query;
        else if (_query != _shown) return; // still typing: the next search has it all
        var picked = _sel < _hits.Count ? _hits[_sel].Key : null;
        var q = _query.Trim();
        var list = new List<Hit>();
        if (q.Length == 0)
        {
            _hits = list; _sel = 0; Invalidate(); return;
        }
        var words = q.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool Match(string text) { var t = text.ToLowerInvariant(); return words.All(w => t.Contains(w)); }
        int Score(string name) { var n = name.ToLowerInvariant(); return n.StartsWith(words[0]) ? 0 : n.Contains(" " + words[0]) ? 1 : 2; }

        foreach (var gm in _games.Where(g => Match(g.Name)).OrderBy(g => Score(g.Name)).ThenBy(g => g.Name.Length).Take(8))
        {
            var g = gm;
            list.Add(new Hit { Title = g.Name, Sub = g.Source == "Custom" ? "" : Launchers.Find(g.Source)?.Name ?? g.Source, Kind = "Game", Glyph = Theme.GlyphGame, Run = () => { CloseScreen(); GameLaunch.Play(g); } });
        }
        var known = IconCache.Apps();
        _noApps = known == null;
        var apps = (known ?? new List<AppEntry>()).Where(a => Match(a.Name)).OrderBy(a => Score(a.Name)).ThenBy(a => a.Name.Length).Take(8);
        foreach (var a in apps)
        {
            var id = a.Id;
            list.Add(new Hit { Title = a.Name, Kind = "App", AppId = id, Glyph = "\uE71D", Run = () => { CloseScreen(); ShellMode.LaunchApp(id); } });
        }
        foreach (var st in SettingsIndex.Where(x => Match(x.Title + " " + x.Words)).Take(4))
        {
            var sec = st.Section;
            list.Add(new Hit { Title = st.Title, Kind = "Settings", Glyph = Theme.GlyphSettings, Run = () => { CloseScreen(); _openSettings(sec); } });
        }
        lock (_files) list.AddRange(_files.Where(f => Match(f.Title)).Take(8));
        list.Add(new Hit { Title = $"Search the web for \u201c{q}\u201d", Kind = "Web browser", Glyph = "\uE774", Run = () => { CloseScreen(); _openBrowser(q); } });
        _hits = list;
        // More results came in: stay on the one you're on, wherever it went.
        _sel = scan || picked == null ? 0 : Math.Max(0, list.FindIndex(h => h.Key == picked));
        if (scan) StartFileScan(q);
        Invalidate();
    }

    /// <summary>Looks through your own folders by file name, a few levels deep, in the background.</summary>
    void StartFileScan(string q)
    {
        _fileScan?.Cancel();
        if (q.Length < 2) { lock (_files) _files.Clear(); return; }
        var cts = _fileScan = new CancellationTokenSource();
        var words = q.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Task.Run(() =>
        {
            var found = new List<Hit>();
            var roots = new[]
            {
                Environment.SpecialFolder.Desktop, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures,
                Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.MyMusic,
            }.Select(Environment.GetFolderPath).Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"))
             .Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var opts = new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = true, MaxRecursionDepth = 4, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
            long end = Environment.TickCount64 + 2500;
            foreach (var root in roots)
            {
                try
                {
                    foreach (var path in Directory.EnumerateFileSystemEntries(root, "*", opts))
                    {
                        if (cts.IsCancellationRequested || Environment.TickCount64 > end || found.Count >= 30) break;
                        var name = Path.GetFileName(path);
                        var low = name.ToLowerInvariant();
                        if (!words.All(w => low.Contains(w))) continue;
                        bool dir = Directory.Exists(path);
                        var p = path;
                        found.Add(new Hit
                        {
                            Title = name, Sub = Path.GetDirectoryName(path) ?? "", Kind = dir ? "Folder" : "File", Glyph = dir ? "\uE8B7" : "\uE8A5",
                            Run = () => { CloseScreen(); if (dir) ShellMode.OpenFiles?.Invoke(p); else ShellMode.Launch(p); },
                        });
                    }
                }
                catch { }
            }
            if (cts.IsCancellationRequested) return;
            lock (_files) { _files.Clear(); _files.AddRange(found); }
            try { BeginInvoke(() => { if (!cts.IsCancellationRequested && Visible) Requery(scan: false); }); } catch { }
        });
    }

    // ------------------------------------------------------------------ input

    public override bool HoldX => _kb.IsOpen;

    public override void Nav(NavKey k)
    {
        if (_kb.IsOpen)
        {
            if (k == NavKey.B && _kb.Text.Length == 0) { CloseScreen(); return; }
            var done = _kb.Nav(k);
            _query = _kb.Text; _typedAt = Environment.TickCount64;
            if (done != null) { _query = done; Requery(); }
            Invalidate();
            return;
        }
        int old = _sel, n = _hits.Count;
        switch (k)
        {
            case NavKey.Up: _sel = Kit.Step(_sel, -1, n); break;
            case NavKey.Down: _sel = Kit.Step(_sel, 1, n); break;
            case NavKey.A: if (n > 0) { _engine.Haptic(); _hits[_sel].Run(); } return;
            case NavKey.Y: _kb.Open("Search games, apps, settings, files and the web", _query); Invalidate(); return;
            case NavKey.B: CloseScreen(); return;
        }
        if (old != _sel) { _engine.Haptic(); Invalidate(); }
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        // a real keyboard types straight into the box
        if (char.IsControl(e.KeyChar)) return;
        _query += e.KeyChar; if (_kb.IsOpen) _kb.Open("", _query);
        _typedAt = Environment.TickCount64; Invalidate(); e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space) return;
        if (e.KeyCode == Keys.Back) { if (_query.Length > 0) { _query = _query[..^1]; if (_kb.IsOpen) _kb.Open("", _query); _typedAt = Environment.TickCount64; Invalidate(); } return; }
        if (_kb.IsOpen && e.KeyCode is Keys.Up or Keys.Down or Keys.Enter) { _kb.Close(); Invalidate(); if (e.KeyCode != Keys.Enter) return; }
        base.OnKeyDown(e);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e) { if (_kb.IsOpen) OnMouseClick(e); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (_kb.IsOpen) { if (_kb.Click(e.Location)) { _query = _kb.Text; _typedAt = Environment.TickCount64; Invalidate(); return; } }
        foreach (var (r, i) in _rowHits) if (r.Contains(e.Location)) { _kb.Close(); _sel = i; Nav(NavKey.A); return; }
    }

    /// <summary>For checking the look: the screen with a typed search, keyboard open and closed.</summary>
    public void RenderPreview(string folder, string query)
    {
        IconCache.RefreshApps(); Thread.Sleep(300);
        _query = _shown = query; _kb.Open("", query);
        Requery(scan: false);
        Shot(Path.Combine(folder, "search-typing.png"));
        _kb.Close(); _sel = 1;
        Shot(Path.Combine(folder, "search-results.png"));
    }

    // ------------------------------------------------------------------ paint

    protected override void Draw(Graphics g, float u)
    {
        Kit.Header(g, u, Width, "Search", _engine);
        float kb = M.To("kb", _kb.IsOpen ? 1 : 0, 240);
        Kit.Field(g, new RectangleF(96 * u, 168 * u, Width - 192 * u, 92 * u), u, _query, "Games, apps, settings, files and the web", kb, _kb.IsOpen);
        var rows = _hits.Select(h => new RowLook
        {
            Title = h.Title, Sub = h.Sub, Value = h.Kind, Glyph = h.Glyph, Key = h.Title + h.Sub, Image = h.AppId != null ? IconCache.Get(h.AppId) : null,
            Hue = h.Kind switch { "App" => Hue.Teal, "Game" => Hue.Green, "Settings" => Hue.Violet, "Folder" => Hue.Amber, "File" => Hue.Pink, _ => Hue.Blue },
        }).ToList();
        float bottom = _kb.IsOpen ? Height - 490 * u : Height - 128 * u;
        if (rows.Count > 0) Kit.List(g, u, _list, M, new RectangleF(74 * u, 286 * u, Width - 170 * u, bottom - 286 * u), rows, _sel, _rowHits, 92);
        else if (_query.Trim().Length > 0) Kit.Empty(g, u, new RectangleF(0, 300 * u, Width, 200 * u), "Nothing found");
        if (kb > 0.01f)
        {
            var st = g.Save(); g.TranslateTransform(0, (1 - kb) * 500 * u);
            _kb.Paint(g, ClientRectangle, u); g.Restore(st);
        }
        if (!_kb.IsOpen) Kit.Prompts(g, u, 96 * u, Height - 66 * u, ("A", _hits.Count > 0 ? "Open" : null), ("Y", "Change search"), ("B", "Back"));
    }
}
