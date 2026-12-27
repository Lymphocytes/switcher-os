namespace SC2Switcher.UI;

/// <summary>
/// A text to read, full screen, over whatever opened it: the whole controller report before it's sent. Up and Down (or the wheel)
/// move through it, LB and RB a page at a time, B goes back. It replaces Notepad, which opened behind the help screen and couldn't
/// be read with a controller.
/// </summary>
internal sealed class TextScreen : ScreenForm, IOverlayNav
{
    string _text = "";
    List<string> _lines = new(); float _for = -1;
    int _top, _fit = 1;

    static TextScreen? _one;

    TextScreen(Engine engine) : base(engine, "") { TopMost = true; }

    public static void Read(Engine engine, Form over, string title, string text)
    {
        if (_one is not { IsDisposed: false }) _one = new TextScreen(engine);
        _one.Owner = over;   // Windows keeps it in front of the screen that opened it
        _one.Set(title, text);
        _one.OpenScreen();
    }

    void Set(string title, string text) { Text = title; _text = text.Replace("\r\n", "\n").Replace('\t', ' '); _top = 0; _for = -1; }

    /// <summary>For pictures: the text as it would look, drawn to a file.</summary>
    public static void RenderTo(Engine engine, string title, string text, string file) { using var s = new TextScreen(engine); s.Set(title, text); s.Shot(file); }

    int Last => Math.Max(0, _lines.Count - _fit);
    void To(int line) { line = Math.Clamp(line, 0, Last); if (line == _top) return; _top = line; Invalidate(); }

    public override void Nav(NavKey k)
    {
        switch (k)
        {
            case NavKey.Up: To(_top - 2); break;
            case NavKey.Down: To(_top + 2); break;
            case NavKey.LB: To(_top - _fit + 1); break;
            case NavKey.RB: To(_top + _fit - 1); break;
            case NavKey.B: CloseScreen(); break;
        }
    }
    protected override void OnMouseWheel(MouseEventArgs e) => To(_top - Math.Sign(e.Delta) * 3);

    /// <summary>The text in lines that fit the screen. Broken at spaces where it can be.</summary>
    static List<string> Wrap(Graphics g, string text, Font f, float width)
    {
        var l = new List<string>();
        foreach (var raw in text.Split('\n'))
        {
            var rest = raw.TrimEnd();
            while (rest.Length > 0 && Theme.Width(g, rest, f) > width)
            {
                int lo = 1, hi = rest.Length;
                while (lo < hi) { int mid = (lo + hi + 1) / 2; if (Theme.Width(g, rest[..mid], f) <= width) lo = mid; else hi = mid - 1; }
                int cut = rest.LastIndexOf(' ', lo - 1);
                if (cut < lo / 2) cut = lo;
                l.Add(rest[..cut]); rest = "    " + rest[cut..].TrimStart();
            }
            l.Add(rest);
        }
        return l;
    }

    protected override void Draw(Graphics g, float u)
    {
        Kit.Header(g, u, Width, Text, _engine);
        var f = Theme.T(26 * u);
        var box = new RectangleF(96 * u, 160 * u, Width - 192 * u, Height - 270 * u);
        float high = 36 * u;
        _fit = Math.Max(1, (int)(box.Height / high));
        if (_for != box.Width) { _for = box.Width; _lines = Wrap(g, _text, f, box.Width - 40 * u); }
        _top = Math.Clamp(_top, 0, Last);
        for (int i = 0; i < _fit && _top + i < _lines.Count; i++)
            Theme.Line(g, _lines[_top + i], f, Theme.L.Text, new RectangleF(box.X, box.Y + i * high, box.Width, high));
        if (Last > 0)
        {
            float bar = Math.Max(40 * u, box.Height * _fit / _lines.Count), y = box.Y + (box.Height - bar) * _top / Last;
            Theme.Fill(g, new RectangleF(box.Right - 8 * u, y, 8 * u, bar), 4 * u, Theme.L.Mist);
        }
        if (Last > 0) Kit.Prompts(g, u, 96 * u, Height - 66 * u, ("B", "Back"), ("LB", "Page up"), ("RB", "Page down"));
        else Kit.Prompts(g, u, 96 * u, Height - 66 * u, ("B", "Back"));
    }
}
