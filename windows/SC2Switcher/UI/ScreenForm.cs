namespace SC2Switcher.UI;

/// <summary>
/// What every full-screen part of the switcher has in common: it fills the TV, sits on the darkened wallpaper, takes the
/// controller while it's open, shows short messages, keeps its clock right and redraws only when something changed.
/// </summary>
internal abstract class ScreenForm : Form, INavigable
{
    protected readonly Engine _engine;
    protected readonly Motion M;
    protected float U = 1;
    string? _toast; long _toastUntil;
    readonly System.Windows.Forms.Timer _slow = new() { Interval = 1000 };
    int _minute = -1;
    bool _wait; // pictures for checking: draw everything finished

    static readonly List<ScreenForm> _all = new();
    /// <summary>Closes every full-screen part that's open (going Home).</summary>
    public static void CloseAll() { foreach (var s in _all.Where(s => s.Visible).ToList()) s.CloseScreen(); }
    /// <summary>Gives the screen on top of Home the keyboard again. False when there's only Home, or nothing.</summary>
    public static bool BringFront()
    {
        var top = _all.Where(s => s.Visible && s is not IHome).MaxBy(s => s._opened);
        if (top == null) return false;
        SC2Switcher.Shell.Foreground.Bring(top.Handle);
        top._engine.PushNav(top);
        return true;
    }
    long _opened;

    /// <summary>The TV was turned on, or its resolution changed: what's open fills the new screen.</summary>
    static ScreenForm() => Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => { foreach (var s in _all.ToList()) s.Later(s.FillScreen); };

    protected ScreenForm(Engine engine, string title)
    {
        _engine = engine;
        M = new Motion(this);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        BackColor = Color.Black;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Opaque, true);
        KeyPreview = true;
        Text = title;
        Icon = Theme.AppIcon(new Size(32, 32));
        _slow.Tick += (_, _) =>
        {
            bool dirty = false;
            if (_toast != null && Environment.TickCount64 > _toastUntil) { _toast = null; dirty = true; }
            if (DateTime.Now.Minute != _minute) dirty = true;
            if (Second()) dirty = true;
            if (dirty) Invalidate();
        };
        Backdrop.Ready += () => Later(Invalidate);
        Theme.Changed += () => { ThemeChanged(); if (Visible) { M.Clear(); Invalidate(); } };
        _engine.StatusChanged += () => { if (Visible) Invalidate(); };
        _all.Add(this);
    }

    public virtual bool NavOpen => Visible;
    protected virtual void ThemeChanged() { }
    /// <summary>Once a second while open; true to redraw.</summary>
    protected virtual bool Second() => false;
    /// <summary>Shown over the wallpaper, or false for screens that draw their own background.</summary>
    protected virtual bool OnWallpaper => true;

    /// <summary>Runs something on the interface thread, if this screen is still showing.</summary>
    protected void Later(Action a)
    {
        try { if (!IsDisposed && IsHandleCreated && Visible) BeginInvoke(a); } catch { }
    }

    void FillScreen()
    {
        var b = Screen.PrimaryScreen!.Bounds;
        if (Bounds == b) return;
        Bounds = b; U = Kit.Unit(Size);
        M.Clear(); Resized(); Invalidate();
    }
    /// <summary>The screen has another size than before: pictures made for the old one are no use any more.</summary>
    protected virtual void Resized() { }

    protected void OpenScreen()
    {
        SC2Switcher.Shell.Quiet.Wake();
        _opened = Environment.TickCount64;
        FillScreen(); U = Kit.Unit(Size);
        if (!Visible) { M.Clear(); Show(); }
        SC2Switcher.Shell.Foreground.Bring(Handle);
        _engine.PushNav(this);
        _slow.Start();
        Invalidate();
    }

    public virtual void CloseScreen()
    {
        _engine.PopNav(this);
        _slow.Stop();
        _toast = null; EndAsk();
        Hide();
    }

    protected override void OnActivated(EventArgs e) { base.OnActivated(e); SC2Switcher.Shell.Quiet.Wake(); if (Visible) _engine.PushNav(this); }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; CloseScreen(); }
        base.OnFormClosing(e);
    }

    protected void Toast(string t, int ms = 2600) { _toast = t; _toastUntil = Environment.TickCount64 + ms; if (_slow.Enabled) { _slow.Stop(); _slow.Start(); } Invalidate(); }
    /// <summary>The message on screen right now.</summary>
    protected string? Toasted => _toast;
    protected void ClearToast() { _toast = null; Invalidate(); }

    // ------------------------------------------------------------------ asking before something is removed

    string? _askTitle, _askSub, _askYes; Action? _askRun; long _askAt;
    RectangleF _askYesHit, _askNoHit;

    /// <summary>
    /// Asks before something is taken away (a tile from Home, a pin). A (or Enter, or a click on the answer) does it, B keeps it.
    /// The button that opened the question never answers it, so pressing it twice by accident changes nothing.
    /// </summary>
    protected void Ask(string title, string sub, string yes, Action run)
    {
        _askTitle = title; _askSub = sub; _askYes = yes; _askRun = run; _askAt = Environment.TickCount64;
        M.Forget("ask"); Invalidate();
    }
    protected bool Asking => _askTitle != null;

    /// <summary>First line of a screen's Nav: true when a question is open and took the press.</summary>
    protected bool AskNav(NavKey k)
    {
        if (_askTitle == null) return false;
        if (k == NavKey.A && Environment.TickCount64 - _askAt >= 350) { var r = _askRun; EndAsk(); _engine.Haptic(); try { r?.Invoke(); } catch (Exception e) { Toast("Didn't work: " + e.Message); } }
        else if (k == NavKey.B) EndAsk();
        Invalidate();
        return true;
    }
    void EndAsk() { _askTitle = null; _askRun = null; }

    void DrawAsk(Graphics g, float u)
    {
        float a = _wait ? 1 : M.To("ask", 1, 160);
        using (var dim = new SolidBrush(Color.FromArgb((int)(170 * a), 0, 0, 0))) g.FillRectangle(dim, 0, 0, Width, Height);
        float w = 980 * u, h = 330 * u;
        var r = new RectangleF((Width - w) / 2, (Height - h) / 2 + (1 - a) * 18 * u, w, h);
        Theme.Fill(g, r, 28 * u, Theme.L.Panel);
        Theme.Ring(g, r, 28 * u, Theme.Fade(Theme.L.Edge, 0.9f), Math.Max(1, 2 * u));
        Theme.Line(g, _askTitle!, Theme.H(44 * u), Theme.L.Text, new RectangleF(r.X + 40 * u, r.Y + 44 * u, w - 80 * u, 60 * u), 0);
        Theme.Line(g, _askSub ?? "", Theme.T(28 * u), Theme.L.Mist, new RectangleF(r.X + 40 * u, r.Y + 118 * u, w - 80 * u, 44 * u), 0);
        var items = new (string, string?)[] { ("A", _askYes), ("B", "Keep it") };
        float pw = Kit.PromptsWidth(g, u, 52, 32, 70, items), px = r.X + (w - pw) / 2, py = r.Bottom - 84 * u;
        Kit.PromptsAt(g, u, px, py, 52, 32, 70, items);
        float half = Kit.PromptsWidth(g, u, 52, 32, 70, items[0]);
        _askYesHit = new RectangleF(px - 16 * u, py - 40 * u, half + 40 * u, 80 * u);
        _askNoHit = new RectangleF(px + half + 40 * u, py - 40 * u, pw - half - 24 * u, 80 * u);
    }

    /// <summary>While a question is open the mouse can only answer it: nothing underneath gets the click.</summary>
    protected override void WndProc(ref Message m)
    {
        if (_askTitle != null && m.Msg >= 0x0201 && m.Msg <= 0x0209)
        {
            _engine.KeysUsed(true);
            var pt = new PointF((short)(m.LParam.ToInt64() & 0xFFFF), (short)((m.LParam.ToInt64() >> 16) & 0xFFFF));
            if (m.Msg == 0x0202) { if (_askYesHit.Contains(pt)) AskNav(NavKey.A); else if (_askNoHit.Contains(pt)) AskNav(NavKey.B); }
            else if (m.Msg == 0x0205) AskNav(NavKey.B);   // right button up: keep it
            return;
        }
        // The click that went back is over: letting go of the button must not also click what the screen shows now.
        if (m.Msg == 0x0205 && _wentBack) { _wentBack = false; Capture = false; return; }
        base.WndProc(ref m);
    }

    /// <summary>Right click goes back, except on screens that use it for something of their own.</summary>
    protected virtual bool RightClickBack => true;
    bool _wentBack;

    public abstract void Nav(NavKey k);

    /// <summary>The on-screen keyboard of this screen, if it has one: a real keyboard then types into it.</summary>
    protected virtual SC2Switcher.Shell.OnScreenKeyboard? Typing => null;
    public virtual bool HoldX => Typing is { IsOpen: true };

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        if (Typing is { IsOpen: true } kb && !char.IsControl(e.KeyChar)) { _engine.KeysUsed(); kb.Type(e.KeyChar); e.Handled = true; return; }
        base.OnKeyPress(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Typing is { IsOpen: true } typing)
        {
            if (e.KeyCode == Keys.Back) { _engine.KeysUsed(); typing.Erase(); return; }
            if (e.KeyCode == Keys.Space) return;   // typed as a letter
        }
        NavKey? k = e.KeyCode switch
        {
            Keys.Up => NavKey.Up, Keys.Down => NavKey.Down, Keys.Left => NavKey.Left, Keys.Right => NavKey.Right,
            Keys.Enter or Keys.Space => NavKey.A, Keys.Escape or Keys.Back => NavKey.B, Keys.Delete => NavKey.X, Keys.Insert => NavKey.Y,
            Keys.PageUp => NavKey.LB, Keys.PageDown => NavKey.RB, Keys.Apps or Keys.F1 => NavKey.Menu, Keys.F2 => NavKey.View, Keys.F3 => NavKey.QAM, _ => null,
        };
        if (k is { } kk) { _engine.KeysUsed(); Nav(kk); }
    }

    /// <summary>The mouse: left click picks (each screen's own), the wheel moves through lists, right click goes back like B.</summary>
    protected override void OnMouseDown(MouseEventArgs e)
    {
        _engine.KeysUsed(true);
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Right) { _wentBack = RightClickBack; if (_wentBack) Nav(NavKey.B); }
    }

    /// <summary>Clicking the same key of the on-screen keyboard twice quickly is two letters, not a double click.</summary>
    protected override void OnMouseDoubleClick(MouseEventArgs e) { if (Typing is { IsOpen: true }) OnMouseClick(e); else base.OnMouseDoubleClick(e); }

    protected abstract void Draw(Graphics g, float u);

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs pe)
    {
        var g = pe.Graphics;
        Theme.Setup(g);
        _minute = DateTime.Now.Minute;
        if (OnWallpaper) Backdrop.Draw(g, Size, _engine.Config.HomeWallpaper, _wait);
        M.Begin();
        Draw(g, U);
        g.ResetClip();
        if (_askTitle != null) DrawAsk(g, U);
        if (_toast != null) Kit.Toast(g, U, Size, _toast);
        M.End();
    }

    /// <summary>For checking the look: this screen as it is now, drawn to a picture.</summary>
    protected void Shot(string file)
    {
        Bounds = new Rectangle(0, 0, 1920, 1080);
        U = Kit.Unit(Size); _wait = true; M.Still = true;
        using var bmp = new Bitmap(Width, Height);
        using (var g = Graphics.FromImage(bmp)) OnPaint(new PaintEventArgs(g, new Rectangle(0, 0, Width, Height)));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        bmp.Save(file);
        _wait = false; M.Still = false;
    }

    /// <summary>Text cut to one line with the right width for the space left of the clock and so on.</summary>
    protected Rectangle Full => new(0, 0, Width, Height);
}
