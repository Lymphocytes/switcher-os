using SC2Switcher.UI;

namespace SC2Switcher.Shell;

/// <summary>Full-screen "All apps" grid: the Start menu's app list, driven by the controller.</summary>
internal sealed class AppsScreen : ScreenForm
{
    readonly Action _pinsChanged;
    List<AppEntry> _apps = new();
    int _sel;
    const int _cols = 7;
    readonly ListMotion _grid; readonly List<(RectangleF R, int I)> _hits = new();
    Action<AppEntry>? _pick; // set when choosing an app to add to Games

    public AppsScreen(Engine engine, Action pinsChanged) : base(engine, "All apps")
    {
        _pinsChanged = pinsChanged; _grid = new ListMotion(M, "grid");
        IconCache.Changed += () => { try { if (Visible && !IsDisposed) BeginInvoke(Reload); } catch { } };
    }

    /// <summary>Opens the grid to choose an app to add to Games.</summary>
    public void OpenPicker(Action<AppEntry> picked) { _pick = picked; OpenGrid(); }

    public void Open() { _pick = null; OpenGrid(); }
    public string DebugState => Visible && _apps.Count > 0 ? $"{_sel}/{_apps.Count} {_apps[Math.Clamp(_sel, 0, _apps.Count - 1)].Name}" : "closed";

    void OpenGrid()
    {
        IconCache.RefreshApps();
        OpenScreen();
        Reload();
    }

    void Reload()
    {
        var list = IconCache.Apps();
        if (list != null && !ReferenceEquals(list, _apps)) { _apps = list; _sel = Math.Clamp(_sel, 0, Math.Max(0, _apps.Count - 1)); }
        Invalidate();
    }

    public override void Nav(NavKey k)
    {
        if (AskNav(k)) return;
        int old = _sel, n = _apps.Count;
        switch (k)
        {
            case NavKey.Left: _sel = Math.Max(0, _sel - 1); break;
            case NavKey.Right: _sel = Math.Min(n - 1, _sel + 1); break;
            case NavKey.Up: if (_sel - _cols >= 0) _sel -= _cols; break;
            case NavKey.Down: _sel = Math.Min(n - 1, _sel + _cols); break;
            case NavKey.LB: _sel = JumpLetter(-1); break;
            case NavKey.RB: _sel = JumpLetter(1); break;
            case NavKey.A:
                if (n > 0)
                {
                    _engine.Haptic(); var a = _apps[_sel]; var pick = _pick; CloseScreen();
                    if (pick != null) pick(a); else ShellMode.LaunchApp(a.Id);
                }
                return;
            case NavKey.X: case NavKey.Y: if (n > 0 && _pick == null) TogglePin(_apps[_sel]); return;
            case NavKey.B: CloseScreen(); return;
        }
        if (old != _sel) { _engine.Haptic(); Invalidate(); }
    }

    /// <summary>LB/RB jump to the previous/next starting letter.</summary>
    int JumpLetter(int dir)
    {
        if (_apps.Count == 0) return 0;
        char L(int i) => char.ToUpperInvariant(_apps[i].Name.FirstOrDefault(char.IsLetterOrDigit));
        char cur = L(_sel);
        int i = _sel;
        if (dir > 0) { while (i < _apps.Count - 1 && L(i) == cur) i++; return i; }
        while (i > 0 && L(i) == cur) i--;
        char prev = L(i);
        while (i > 0 && L(i - 1) == prev) i--;
        return i;
    }

    protected override bool RightClickBack => false;   // right click pins here

    void TogglePin(AppEntry a)
    {
        _engine.Haptic();
        var pins = _engine.Config.PinnedApps;
        var existing = pins.FirstOrDefault(p => string.Equals(p.Id, a.Id, StringComparison.OrdinalIgnoreCase));
        // Pinning is harmless and happens at once; taking a tile off Home asks first.
        if (existing != null) { Ask($"Unpin {a.Name} from Home?", "It stays here in All apps", "Unpin", () => { pins.Remove(existing); _engine.Config.Save(); _pinsChanged(); Toast($"Unpinned {a.Name}"); }); return; }
        pins.Add(new PinnedApp { Name = a.Name, Id = a.Id }); Toast($"Pinned {a.Name} to Home");
        _engine.Config.Save();
        _pinsChanged();
    }

    bool IsPinned(AppEntry a) => _engine.Config.PinnedApps.Any(p => string.Equals(p.Id, a.Id, StringComparison.OrdinalIgnoreCase));

    protected override void OnMouseClick(MouseEventArgs e)
    {
        foreach (var (r, i) in _hits) if (r.Contains(e.Location)) { _sel = i; if (e.Button == MouseButtons.Right) TogglePin(_apps[i]); else Nav(NavKey.A); return; }
    }
    protected override void OnMouseWheel(MouseEventArgs e) => Nav(e.Delta > 0 ? NavKey.Up : NavKey.Down);

    static readonly Hue[] Hues = { Hue.Blue, Hue.Teal, Hue.Violet, Hue.Amber, Hue.Pink, Hue.Green };

    protected override void Draw(Graphics g, float u)
    {
        Kit.Header(g, u, Width, _pick != null ? "Add an app to Games" : "All apps", _engine, _apps.Count == 0 ? null : $"{_apps.Count} apps");
        if (_apps.Count == 0) Kit.Loading(g, u, new RectangleF(0, 0, Width, Height), "Getting your apps", M);
        float left = (Width / u - (_cols * 250 - 22)) / 2;
        Kit.Grid(g, u, _grid, M, "app", new RectangleF(left * u, 196 * u, (_cols * 250 - 22) * u, 756 * u), _apps.Count, _sel, _cols, new SizeF(228, 232), new SizeF(22, 24), (i, r, f) =>
        {
            var a = _apps[i];
            var tr = new RectangleF(r.X, r.Y, r.Width, 176 * u);
            Kit.Tile(g, tr, u, f, Hues[(a.Name.Length + a.Name[0]) % Hues.Length], "\uE71D", IconCache.Get(a.Id), 0.5f);
            if (IsPinned(a)) Theme.Pic(g, "\uE718", 28 * u, Theme.Mix(Theme.L.Mist, Theme.L.Lit, f), new RectangleF(tr.Right - 46 * u, tr.Y + 14 * u, 30 * u, 30 * u));
            Theme.Line(g, a.Name, Theme.T(26 * u, true), Theme.Mix(Theme.L.Mist, Theme.L.Text, f), new RectangleF(r.X + 2 * u, tr.Bottom + (10 + 6 * f) * u, r.Width - 4 * u, 36 * u), 0);
        }, _hits);
        Kit.Prompts(g, u, 96 * u, Height - 66 * u, ("A", _apps.Count == 0 ? null : _pick != null ? "Add to Games" : "Open"),
            ("X", _apps.Count == 0 || _pick != null ? null : IsPinned(_apps[_sel]) ? "Unpin from Home" : "Pin to Home"), ("LB RB", "Jump by letter"), ("B", "Back"));
    }

    public void Render(string file)
    {
        if (IconCache.Apps() is { } l) _apps = l;
        if (_apps.Count < 5) _apps = new[] { "Calculator", "Calendar", "Camera", "Clock", "Files", "Mail", "Maps", "Notepad", "Paint", "Photos", "Store", "Terminal", "Voice recorder", "Weather", "Web browser", "Word games", "Xylophone", "YouTube", "Zip tool", "Another app", "A very long application name", "Last" }.Select(n => new AppEntry { Name = n, Id = n }).ToList();
        _sel = 9; Shot(file);
    }
}
