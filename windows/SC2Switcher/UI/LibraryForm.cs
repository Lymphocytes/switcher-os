namespace SC2Switcher.UI;

/// <summary>Every game in one grid: every launcher's and the ones added by hand.</summary>
internal sealed class LibraryForm : ScreenForm
{
    readonly Action _addGame;
    List<Game> _games = new();
    int _sel;
    const int Cols = 7;
    readonly ListMotion _grid; readonly List<(RectangleF R, int I)> _hits = new();

    public LibraryForm(Engine engine, Action addGame) : base(engine, "All games")
    {
        _addGame = addGame; _grid = new ListMotion(M, "grid");
        Covers.Ready += () => Later(Invalidate);
    }

    public void Open() { OpenScreen(); Reload(); }

    public void Reload()
    {
        Task.Run(() => SC2Switcher.Shell.SteamScreen.WithPlay(GameLibrary.Load(_engine.Config)).OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToList()).ContinueWith(t =>
        {
            if (!t.IsCompletedSuccessfully) return;
            Later(() => { _games = t.Result; _loaded = true; _sel = Math.Clamp(_sel, 0, _games.Count); Invalidate(); });
        });
    }
    bool _loaded;

    public void CloseLibrary() => CloseScreen();

    int Count => _games.Count + 1; // the last one is "Add a game"

    public void Say(string text) => Toast(text);

    Game? Mine => _sel < _games.Count && _games[_sel].Source == "Custom" ? _games[_sel] : null;

    public override void Nav(NavKey k)
    {
        if (AskNav(k)) return;
        int old = _sel;
        switch (k)
        {
            case NavKey.Left: _sel = Math.Max(0, _sel - 1); break;
            case NavKey.Right: _sel = Math.Min(Count - 1, _sel + 1); break;
            case NavKey.Up: if (_sel - Cols >= 0) _sel -= Cols; break;
            case NavKey.Down: _sel = Math.Min(Count - 1, _sel + Cols); break;
            case NavKey.LB: _sel = Math.Max(0, _sel - Cols * 2); break;
            case NavKey.RB: _sel = Math.Min(Count - 1, _sel + Cols * 2); break;
            case NavKey.A: Pick(_sel); return;
            case NavKey.B: CloseScreen(); return;
            case NavKey.Y: _addGame(); return;
            case NavKey.X:
                if (Mine is not { } g) return;
                _engine.Haptic();
                Ask($"Remove {g.Name} from Games?", "The game itself stays on this PC", "Remove", () => { GameLibrary.Remove(_engine.Config, g); Toast($"Removed {g.Name} from Games"); Reload(); });
                return;
        }
        if (old != _sel) { _engine.Haptic(); Invalidate(); }
    }

    void Pick(int i)
    {
        _engine.Haptic();
        if (i >= _games.Count) { _addGame(); return; }
        var g = _games[i];
        CloseScreen();
        GameLaunch.Play(g);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        foreach (var (r, i) in _hits) if (r.Contains(e.Location)) { _sel = i; Pick(i); return; }
    }
    protected override void OnMouseWheel(MouseEventArgs e) => Nav(e.Delta > 0 ? NavKey.Up : NavKey.Down);

    protected override void Draw(Graphics g, float u)
    {
        var s = _sel < _games.Count ? _games[_sel] : null;
        Kit.Header(g, u, Width, "All games", _engine, s != null ? s.Name + ", " + char.ToLower(SC2Switcher.Shell.SteamScreen.PlayLine(s)[0]) + SC2Switcher.Shell.SteamScreen.PlayLine(s)[1..] : _loaded ? $"{_games.Count} games" : null);
        if (!_loaded) { Kit.Loading(g, u, new RectangleF(0, 0, Width, Height), "Looking for games", M); return; }
        const float w = 222, gap = 29;
        float left = (Width / u - (Cols * (w + gap) - gap)) / 2;
        Kit.Grid(g, u, _grid, M, "game", new RectangleF(left * u, 200 * u, (Cols * (w + gap) - gap) * u, 748 * u), Count, _sel, Cols, new SizeF(w, w * 1.5f), new SizeF(gap, gap), (i, r, f) =>
        {
            r = RectangleF.Inflate(r, r.Width * 0.05f * f, r.Height * 0.05f * f);
            if (i < _games.Count) Covers.Draw(g, _games[i], M.Still ? Covers.GetNow(_games[i]) : Covers.Get(_games[i]), r, u, f);
            else
            {
                Kit.Tile(g, r, u, f, Hue.Green, Theme.GlyphAdd, null, 0.36f);
                Theme.Line(g, "Add a game", Theme.T(28 * u, true), Theme.L.Text, new RectangleF(r.X, r.Bottom - 76 * u, r.Width, 40 * u), 0);
            }
        }, _hits);
        Kit.Prompts(g, u, 96 * u, Height - 66 * u, ("A", s != null ? "Play" : "Add a game"), ("X", Mine != null ? "Remove" : null), ("Y", s != null ? "Add a game" : null), ("LB RB", "Page"), ("B", "Back"));
    }

    public void Render(string file) { _games = SC2Switcher.Shell.SteamScreen.WithPlay(GameLibrary.Load(_engine.Config)); _loaded = true; _sel = 2; Shot(file); }
}
