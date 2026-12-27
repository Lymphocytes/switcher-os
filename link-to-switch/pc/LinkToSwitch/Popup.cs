using LinkToSwitch.UI;

namespace LinkToSwitch;

/// <summary>A small card in the corner over whatever is on screen. It never takes the keyboard or controller away from a game.</summary>
internal sealed class Popup : Form
{
    static readonly List<Popup> _all = new();
    readonly Action<Graphics, float, RectangleF> _draw; readonly Action? _click; readonly System.Windows.Forms.Timer _t = new(); float _u; Phone? _rings; RectangleF _yes, _no;
    Popup(int h, int ms, Action<Graphics, float, RectangleF> draw, Action? click)
    {
        _draw = draw; _click = click; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true; BackColor = Theme.L.Panel; Text = "Link to Switch";
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Opaque, true);
        var s = Screen.PrimaryScreen!.Bounds; _u = Kit.Unit(s.Size); Size = new Size((int)(680 * _u), (int)(h * _u));
        while (_all.Count >= 3 && _all.FirstOrDefault(p => p._rings == null) is { } old) old.Done(); // a ringing call stays
        int y = s.Y + (int)(40 * _u) + _all.Sum(p => p.Height + (int)(16 * _u)); Location = new Point(s.Right - Width - (int)(40 * _u), y); _all.Add(this);
        using var path = Theme.Round(new RectangleF(0, 0, Width, Height), 24 * _u); Region = new Region(path);
        if (ms > 0) { _t.Interval = ms; _t.Tick += (_, _) => Done(); _t.Start(); }
    }
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x08000000 | 0x80 | 0x8; return c; } } // never active, not in Alt Tab, on top
    void Done() { if (!_all.Remove(this)) return; _t.Dispose(); Hide(); Dispose(); int y = Screen.PrimaryScreen!.Bounds.Y + (int)(40 * _u); foreach (var p in _all) { p.Top = y; y += p.Height + (int)(16 * _u); } }
    protected override void OnPaint(PaintEventArgs e) { var g = e.Graphics; Theme.Setup(g); g.Clear(Theme.L.Panel); var r = new RectangleF(0, 0, Width, Height); Theme.Ring(g, RectangleF.Inflate(r, -1.5f * _u, -1.5f * _u), 23 * _u, Theme.Fade(Theme.L.Edge, 0.35f), 2 * _u); _draw(g, _u, r); }
    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (_rings is { } p) { if (_yes.Contains(e.Location)) _ = Quiet(p, "answer"); else if (_no.Contains(e.Location)) _ = Quiet(p, "hangup"); return; }
        if (e.Button == MouseButtons.Left) _click?.Invoke(); Done();
    }
    static async Task Quiet(Phone p, string what) { try { await p.Ask(what); } catch (Exception e) { Note(e.Message); } }

    static void Up(Popup p) { try { p.Show(); if (Settings.Now.Sounds) UiSound.Open(); } catch (Exception e) { Program.Log("popup: " + e.Message); } }

    public static void Show(Phone p, Notice n)
    {
        var app = n.App; var title = n.Title; var text = n.Text.Replace('\n', ' '); Popup? me = null;
        void Draw(Graphics g, float u, RectangleF r)
        {
            var ir = new RectangleF(24 * u, 28 * u, 84 * u, 84 * u); var face = n.Face ? Pics.Get(p, "notice", n.Key, 160, true) : null; var b = Pics.Get(p, "icon", n.Pkg, 128);
            if (face != null) { g.DrawImage(face, ir); if (b != null) g.DrawImage(b, ir.Right - 32 * u, ir.Bottom - 32 * u, 38 * u, 38 * u); } else if (b != null) g.DrawImage(b, ir); else { Theme.Fill(g, ir, 20 * u, Theme.L.Well); Theme.Pic(g, "\uEA8F", 44 * u, Theme.L.Mist, ir); }
            float x = ir.Right + 24 * u, w = r.Right - x - 24 * u; Theme.Line(g, app, Theme.T(23 * u), Theme.L.Mist, new RectangleF(x, 16 * u, w, 32 * u)); Theme.Line(g, title.Length > 0 ? title : app, Theme.T(29 * u, true), Theme.L.Text, new RectangleF(x, 46 * u, w, 40 * u)); Theme.Line(g, text, Theme.T(26 * u), Theme.L.Mist, new RectangleF(x, 88 * u, w, 36 * u));
        }
        me = new Popup(142, 6000, Draw, () => { Tray.Main?.Bring(); Tray.Main?.Open<NoticePage>().Pick(p, n.Key); }); void Again() { if (me.IsDisposed) Hub.Changed -= Again; else me.Invalidate(); } Hub.Changed += Again; me.Disposed += (_, _) => Hub.Changed -= Again; Up(me);
    }
    /// <summary>One line from the app itself.</summary>
    public static void Note(string s) => Up(new Popup(100, 4500, (g, u, r) => { Kit.Knob(g, new RectangleF(24 * u, 22 * u, 56 * u, 56 * u), "\uE8EA", Hue.Blue); Theme.Line(g, s, Theme.T(27 * u, true), Theme.L.Text, new RectangleF(100 * u, 0, r.Width - 124 * u, r.Height)); }, () => Tray.Main?.Bring()));

    /// <summary>The card for a phone that rings. Its buttons are for that phone, whichever one the screens are about.</summary>
    public static void Ring(Phone p)
    {
        CallOver(p); var c = p.Call!; Popup? me = null;
        me = new Popup(190, 60000, (g, u, r) =>
        {
            MainForm.Face(g, u, p, c.Name, c.Number, c.Face, new RectangleF(24 * u, 22 * u, 72 * u, 72 * u)); Theme.Line(g, c.Name.Length > 0 ? c.Name : c.Number.Length > 0 ? c.Number : "Someone", Theme.H(38 * u), Theme.L.Text, new RectangleF(118 * u, 16 * u, r.Width - 140 * u, 50 * u)); Theme.Line(g, "is calling " + (Hub.Phones.Count > 1 ? p.Name : "your phone"), Theme.T(25 * u), Theme.L.Mist, new RectangleF(118 * u, 62 * u, r.Width - 140 * u, 34 * u));
            float w = (r.Width - 64 * u) / 2; var y = new RectangleF(24 * u, 114 * u, w, 58 * u); var n = new RectangleF(40 * u + w, 114 * u, w, 58 * u); me!._yes = y; me._no = n;
            Theme.Fill(g, y, 18 * u, Theme.Plate(Hue.Green)); Theme.Line(g, "Answer", Theme.T(27 * u, true), Color.White, y, 0); Theme.Fill(g, n, 18 * u, Theme.Plate(Hue.Red)); Theme.Line(g, "Decline", Theme.T(27 * u, true), Color.White, n, 0);
        }, null) { _rings = p }; Up(me);
    }
    public static void CallOver(Phone p) { foreach (var x in _all.Where(x => x._rings == p).ToList()) x.Done(); }
    public static bool Rings(Phone p) => _all.Any(x => x._rings == p);
}

/// <summary>"Ring the PC" from the phone: a clear sound for a few seconds.</summary>
internal static class HeyPc { public static void Ring() => Task.Run(() => { for (int i = 0; i < 6; i++) { UiSound.Open(); Thread.Sleep(420); } }); }
