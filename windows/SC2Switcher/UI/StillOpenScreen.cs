using SC2Switcher.Shell;

namespace SC2Switcher.UI;

/// <summary>
/// Asks before Restart, Shut down or Sign out closes programs that are still open: go back, do it anyway, or pick a program to
/// go and save in it. Going back is picked at first, so one press too many loses nothing.
/// </summary>
internal sealed class StillOpenScreen : ScreenForm, IOverlayNav
{
    sealed record Choice(RowLook Look, Action? Run);

    readonly ListMotion _list; readonly List<(RectangleF R, int I)> _hits = new();
    List<Choice> _choices = new();
    List<OpenWindow> _open = new();
    string _status = "";
    int _sel; long _askedAt;

    public StillOpenScreen(Engine engine) : base(engine, "Programs are still open")
    {
        _list = new ListMotion(M, "still open");
        TopMost = true;
    }

    /// <summary>True when something is open and the question is on screen; go then runs only if that's the answer.</summary>
    public bool Ask(string what, Action go)
    {
        var open = AppCatalog.OpenWindows().Where(w => StillOpenRule.Counts(w.Exe)).ToList();
        if (!StillOpenRule.Asks(open.Count)) return false;
        Forget();
        _open = open;
        Text = what;
        _status = StillOpenRule.Text(open.Select(Name).ToList());
        _choices = new()
        {
            new(new RowLook { Title = "Go back", Sub = "Nothing is closed", Glyph = "\uE72B", Hue = Hue.Blue, Key = "back" }, CloseScreen),
            new(new RowLook { Title = what + " anyway", Sub = "Closes everything, saved or not", Glyph = Theme.GlyphPower, Hue = Hue.Red, Key = "go" }, () => { CloseScreen(); go(); }),
            new(new RowLook { Header = "Still open" }, null),
        };
        foreach (var w in open)
            _choices.Add(new(new RowLook { Title = Name(w), Sub = w.Title, Image = w.Icon, Glyph = "\uE737", Hue = Hue.Violet, Key = w.Handle.ToString() }, () => { CloseScreen(); Foreground.SwitchTo(w.Handle); }));
        _sel = 0; _list.Reset(); _askedAt = Environment.TickCount64;
        OpenScreen();
        return true;
    }

    static string Name(OpenWindow w) => w.AppName.Length > 0 ? w.AppName : w.Title;

    public override void CloseScreen() { base.CloseScreen(); Forget(); }

    void Forget() { _choices = new(); foreach (var w in _open) w.Icon?.Dispose(); _open = new(); }

    public override void Nav(NavKey key)
    {
        switch (key)
        {
            case NavKey.Up: Move(-1); break;
            case NavKey.Down: Move(1); break;
            case NavKey.A: Pick(); break;
            case NavKey.B: CloseScreen(); break;
        }
    }

    void Move(int d)
    {
        int n = Kit.Step(_sel, d, _choices.Count, i => _choices[i].Run != null);
        if (n == _sel) return;
        _sel = n; _engine.Haptic(); Invalidate();
    }

    void Pick()
    {
        if (_sel >= _choices.Count || !StillOpenRule.Answers(_askedAt, Environment.TickCount64)) return;
        _engine.Haptic(); _choices[_sel].Run?.Invoke();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        foreach (var (r, i) in _hits) if (r.Contains(e.Location)) { _sel = i; Invalidate(); Pick(); return; }
    }
    protected override void OnMouseWheel(MouseEventArgs e) => Move(e.Delta > 0 ? -1 : 1);

    protected override void Draw(Graphics g, float u)
    {
        Kit.Header(g, u, Width, Text, _engine);
        Theme.Para(g, _status, Theme.T(30 * u), Theme.L.Mist, new RectangleF(96 * u, 146 * u, 1500 * u, 82 * u));
        Kit.List(g, u, _list, M, new RectangleF(70 * u, 244 * u, 1200 * u, Height - 370 * u), _choices.Select(c => c.Look).ToList(), _sel, _hits, 90, 16);
        Kit.Prompts(g, u, 96 * u, Height - 66 * u, ("A", "Select"), ("B", "Go back"));
    }

    /// <summary>For pictures: the question as it looks, drawn to a file.</summary>
    public void RenderTo(string file) => Shot(file);
}
