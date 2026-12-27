using SC2Switcher.Native;
using SC2Switcher.UI;

namespace SC2Switcher.Shell;

/// <summary>
/// The ••• pop-up: four levers, one for each controller mode, with the one that's on pulled down.
/// ◀ ▶ (or ••• again) moves along them, A switches, B closes. It closes on its own after a few seconds.
/// </summary>
internal sealed class ModePopup : Form, INavigable, IOverlayNav
{
    public static ModePopup? Instance;
    readonly Engine _engine;
    static readonly Mode[] Modes = { Mode.Xbox, Mode.PlayStation, Mode.KeyboardMouse, Mode.Off };
    static readonly string[] Short = { "Xbox", "PlayStation", "Keyboard & mouse", "Steam Controller" };
    int _sel;
    float U = 1;
    readonly Motion M;
    bool _closing;
    long _lastInput, _closeAt, _shownAt;
    readonly System.Windows.Forms.Timer _t = new() { Interval = 15 };
    public bool NavOpen => Visible;
    string? _name; // the program the pick is for

    public ModePopup(Engine engine)
    {
        _engine = engine;
        Instance = this;
        M = new Motion(this);
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        BackColor = Theme.L.Panel;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Opaque, true);
        Text = "Controller mode";
        _ = new StayInFront(this);
        _t.Tick += (_, _) => Step();
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x80 | 0x08000000 | 0x8; return cp; } }

    public void ShowPopup()
    {
        if (Visible) { Nav(NavKey.QAM); return; }
        _engine.CheckForeground(); // it may have come to the front a moment ago
        _name = OverlayMenu.ModeFor(_engine);
        _sel = Math.Max(0, Array.IndexOf(Modes, _engine.PickedMode));
        _closing = false; M.Clear();
        var sb = Screen.PrimaryScreen!.Bounds; U = Kit.Unit(sb.Size);
        int w = (int)(1560 * U), h = (int)(740 * U);
        Bounds = new Rectangle(sb.Left + (sb.Width - w) / 2, sb.Top + (sb.Height - h) / 2, w, h);
        using (var p = Theme.Round(new RectangleF(0, 0, w, h), Math.Max(1, 28 * U * Theme.L.Corner))) { Region?.Dispose(); Region = new Region(p); }
        Opacity = 0;
        _shownAt = _lastInput = Environment.TickCount64;
        Show();
        Win.SetWindowPos(Handle, Win.HWND_TOPMOST, 0, 0, 0, 0, Win.SWP_NOMOVE | Win.SWP_NOSIZE | Win.SWP_NOACTIVATE | Win.SWP_SHOWWINDOW);
        _engine.PushNav(this);
        _engine.Haptic();
        _t.Start();
    }

    public void Close2() { _engine.PopNav(this); _t.Stop(); Hide(); }

    void Step()
    {
        long now = Environment.TickCount64;
        if (_closing) { if (now >= _closeAt) Close2(); return; }
        double o = Math.Min(0.99, (now - _shownAt) / 140.0);
        if (Opacity != o) Opacity = o;
        if (now - _lastInput > 6000) Close2();
    }

    public void Nav(NavKey k)
    {
        if (_closing) return;
        _lastInput = Environment.TickCount64;
        switch (k)
        {
            case NavKey.Left: _sel = (_sel + Modes.Length - 1) % Modes.Length; _engine.Haptic(); break;
            case NavKey.Right: case NavKey.QAM: _sel = (_sel + 1) % Modes.Length; _engine.Haptic(); break;
            case NavKey.A: _engine.SetMode(Modes[_sel], _name); _engine.Haptic(); _closing = true; _closeAt = _lastInput + 320; break; // long enough to see the lever go down
            case NavKey.Y:
                if (_engine.Config.CaptureButton) { ThreadPool.QueueUserWorkItem(_ => SC2Switcher.Shell.Capture.SaveReplay(_engine.Config)); Close2(); return; }
                break;
            case NavKey.B: case NavKey.Menu: Close2(); return;
        }
        Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; float u = U;
        Theme.Setup(g);
        g.Clear(Theme.L.Panel);
        M.Begin();
        Theme.Line(g, "Controller mode", Theme.H(56 * u), Theme.L.Text, 60 * u, 72 * u);
        float tw = Theme.Width(g, "Controller mode", Theme.H(56 * u));
        Theme.Line(g, OverlayMenu.ModeForText(_name), Theme.T(30 * u), Theme.L.Mist, new RectangleF(96 * u + tw, 50 * u, Width - tw - 156 * u, 48 * u));
        var hues = new[] { Hue.Green, Hue.Blue, Hue.Amber, Hue.Violet };
        for (int i = 0; i < Modes.Length; i++)
        {
            float cx = (60 + 360 * i + 180) * u;
            bool cur = Modes[i] == _engine.PickedMode;
            float on = M.To("on" + i, cur ? 1 : 0, 300, true), f = M.To("pick" + i, i == _sel ? 1 : 0, 170);
            // the slot, lit when it's on, and its knob: up is off, down is on
            var slot = new RectangleF(cx - 30 * u, 150 * u, 60 * u, 300 * u);
            Theme.Fill(g, slot, 30 * u, Theme.L.Well);
            if (on > 0.02f) Theme.Fill(g, RectangleF.Inflate(slot, -8 * u, -8 * u), 22 * u, Theme.Fade(Theme.L.Go, Math.Clamp(on, 0, 1) * 0.9f));
            float r = (46 + 10 * f) * u, cy = slot.Y + (48 + 204 * on) * u;
            using (var arm = new Pen(Theme.Mix(Theme.L.Mist, Theme.L.Well, 0.35f), 14 * u)) g.DrawLine(arm, cx, slot.Y + slot.Height / 2, cx, cy);
            Theme.Dot_(g, cx, cy + 6 * u, r + 4 * u, Color.FromArgb(70, 0, 0, 0));
            Kit.Knob(g, new RectangleF(cx - r, cy - r, r * 2, r * 2), OverlayMenu.ModePic(Modes[i]), hues[i], f);
            var card = new RectangleF(cx - 168 * u, 500 * u, 336 * u, 118 * u);
            if (f > 0.01f) Kit.Plate(g, card, u, hues[i], f);
            Theme.Line(g, Short[i], Theme.T(33 * u, true), Theme.Mix(Theme.L.Text, Theme.L.Lit, f), new RectangleF(card.X + 8 * u, card.Y + 16 * u, card.Width - 16 * u, 44 * u), 0);
            Theme.Line(g, cur ? "On now" : About[i], Theme.T(25 * u), Theme.Mix(cur ? Theme.L.Go : Theme.L.Mist, Theme.L.Lit, f), new RectangleF(card.X + 8 * u, card.Y + 62 * u, card.Width - 16 * u, 36 * u), 0);
        }
        Kit.Prompts(g, u, 60 * u, Height - 56 * u, ("◀ ▶", "Pick"), ("A", "Switch"), ("Y", _engine.Config.CaptureButton ? "Save replay" : null), ("B", "Close"));
        M.End();
    }

    static readonly string[] About = { "Almost every PC game", "PlayStation games", "Mouse and key games", "Steam sees it as normal" };

    public void Render(string file)
    {
        U = 1; M.Still = true;
        Size = new Size(1560, 740);
        _sel = (Array.IndexOf(Modes, _engine.PickedMode) + 1) % Modes.Length;
        using var bmp = new Bitmap(Width, Height);
        using (var g = Graphics.FromImage(bmp)) OnPaint(new PaintEventArgs(g, new Rectangle(0, 0, Width, Height)));
        bmp.Save(file); M.Still = false;
    }
}
