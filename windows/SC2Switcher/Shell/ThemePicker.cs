using SC2Switcher.UI;

namespace SC2Switcher.Shell;

/// <summary>
/// The themes: each one on its own card, drawn in its own colours, letters and buttons. Moving onto a card shows it on the
/// whole screen straight away; A keeps it, B goes back to the one you had.
/// </summary>
internal sealed class ThemePicker : ScreenForm
{
    public static ThemePicker? Instance;
    static readonly string[] Ids = Theme.Looks.Select(l => l.Id).Append(Theme.Match).ToArray();
    static readonly int Cols = Ids.Length > 6 ? 4 : 3;
    int _sel; string _had = "Switcher";
    readonly RectangleF[] _hit = new RectangleF[Ids.Length];

    public ThemePicker(Engine engine) : base(engine, "Themes") { Instance = this; }

    public static string NameOf(string id) => id.Equals(Theme.Match, StringComparison.OrdinalIgnoreCase) ? "Matches your controller" : Theme.Find(id).Name;

    public void Open()
    {
        _had = _engine.Config.Theme;
        _sel = Math.Max(0, Array.FindIndex(Ids, i => i.Equals(_had, StringComparison.OrdinalIgnoreCase)));
        OpenScreen();
    }

    void Try() => Theme.Apply(Ids[_sel], _engine.ControllerKind);

    public override void CloseScreen()
    {
        Theme.Apply(_engine.Config.Theme, _engine.ControllerKind); // whatever was only being looked at goes away
        base.CloseScreen();
    }

    public override void Nav(NavKey k)
    {
        int old = _sel;
        switch (k)
        {
            case NavKey.Left: if (_sel % Cols > 0) _sel--; break;
            case NavKey.Right: if (_sel % Cols < Cols - 1 && _sel + 1 < Ids.Length) _sel++; break;
            case NavKey.Up: if (_sel >= Cols) _sel -= Cols; break;
            case NavKey.Down: if (_sel + Cols < Ids.Length) _sel += Cols; break;
            case NavKey.A: _engine.Haptic(); Keep(); return;
            case NavKey.B: CloseScreen(); return;
        }
        if (old != _sel) { _engine.Haptic(); Try(); Invalidate(); }
    }

    void Keep()
    {
        _engine.Config.Theme = _had = Ids[_sel];
        _engine.Config.Save();
        Try();
        CloseScreen();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        int i = Array.FindIndex(_hit, r => r.Contains(e.Location));
        if (i < 0) return;
        if (i == _sel) Keep(); else { _sel = i; Try(); Invalidate(); }
    }

    protected override void Draw(Graphics g, float u)
    {
        Kit.Header(g, u, Width, "Themes", _engine);
        float w = Cols == 3 ? 556 : 416, h = 366, gap = Cols == 3 ? 30 : 24, x0 = (Width / u - (w * Cols + gap * (Cols - 1))) / 2;
        for (int pass = 0; pass < 2; pass++) // the picked one last, over its neighbours
            for (int i = 0; i < Ids.Length; i++)
            {
                if ((i == _sel) != (pass == 1)) continue;
                float f = M.To("card" + i, i == _sel ? 1 : 0, 180);
                var r = new RectangleF((x0 + i % Cols * (w + gap)) * u, (172 + i / Cols * (h + gap)) * u, w * u, h * u);
                _hit[i] = r;
                Card(g, r, u, Ids[i], f);
            }
        var id = Ids[_sel];
        Kit.Prompts(g, u, 96 * u, Height - 66 * u, ("A", id.Equals(_had, StringComparison.OrdinalIgnoreCase) ? "Keep it" : "Use this one"), ("B", "Back"));
    }

    void Card(Graphics g, RectangleF r, float u, string id, float f)
    {
        bool match = id == Theme.Match;
        var l = match ? Theme.ForPad(_engine.ControllerKind) ?? Theme.Looks[0] : Theme.Find(id);
        Kit.CoverEdge(g, r, u, f, 20);
        float rad = 20 * u * Theme.L.Corner;
        Theme.Fill(g, r, rad, l.Panel);
        // a small piece of the theme: a lit row with two quiet ones under it
        if (match)
        {
            float cw = r.Width / 4;
            for (int i = 0; i < 4; i++)
            {
                var o = Theme.Looks[i + 1];
                var c = new RectangleF(r.X + cw * i + 16 * u, r.Y + 26 * u, cw - 32 * u, 190 * u);
                Theme.Fill(g, c, 14 * u * o.Corner, o.Hues[(int)Hue.Green].Plate);
                Theme.Pic(g, "\uE7FC", 62 * u, Color.White, c);
            }
        }
        else Theme.With(l, () =>
        {
            for (int i = 0; i < 3; i++)
            {
                var row = new RectangleF(r.X + 26 * u, r.Y + (24 + i * 66) * u, r.Width - 52 * u, 58 * u);
                if (i == 0) Kit.Plate(g, row, u, Hue.Green, 1, 0, 12);
                string[] gl = { "\uE7FC", "\uE8B7", "\uE713" }; string[] tx = { "Games", "Files", "Settings" }; Hue[] hu = { Hue.Green, Hue.Amber, Hue.Violet };
                Kit.Knob(g, new RectangleF(row.X + 12 * u, row.Y + 8 * u, 42 * u, 42 * u), gl[i], hu[i], i == 0 ? 1 : 0);
                Theme.Line(g, tx[i], Theme.T(27 * u, true), i == 0 ? l.Lit : l.Text, new RectangleF(row.X + 72 * u, row.Y, 220 * u, row.Height));
            }
            float bx = r.Right - 196 * u, by = r.Y + 170 * u;
            foreach (var b in new[] { "A", "B", "X", "Y" }) bx += Kit.Button(g, b, bx, by, 34 * u) + 8 * u;
        });
        bool on = id.Equals(_had, StringComparison.OrdinalIgnoreCase);
        string name = match ? "Match my controller" : l.Name;
        Theme.With(l, () => Theme.Line(g, name, Theme.H(42 * u), l.Text, new RectangleF(r.X + 28 * u, r.Y + 232 * u, r.Width - (on ? 110 : 56) * u, 56 * u)));
        string about = !match ? l.About : _engine.ControllerKind.Length > 0 ? $"Now: {l.Name}" : "Changes when you pick up another controller";
        if (Cols == 4) Theme.Para(g, about, Theme.T(23 * u), l.Mist, new RectangleF(r.X + 28 * u, r.Y + 286 * u, r.Width - 44 * u, 66 * u));
        else Theme.Line(g, about, Theme.T(24 * u), l.Mist, new RectangleF(r.X + 28 * u, r.Y + 290 * u, r.Width - 56 * u, 40 * u));
        if (on) Kit.Knob(g, new RectangleF(r.Right - 76 * u, r.Y + 236 * u, 48 * u, 48 * u), Theme.GlyphCheck, Hue.Green);
    }

    public void Render(string file) { _had = _engine.Config.Theme; _sel = Math.Max(0, Array.FindIndex(Ids, i => i.Equals(_had, StringComparison.OrdinalIgnoreCase))); Shot(file); }
}
