using SC2Switcher.Native;
using SC2Switcher.Shell;

namespace SC2Switcher.UI;

/// <summary>
/// Instant replay with the controller, down the left side of the screen over the game: save the last minutes, turn it on or off,
/// how much it keeps, record, take a screenshot, and the clips. The game keeps the focus, because only the game in front is kept.
/// </summary>
internal sealed class ReplayMenu : Form, INavigable, IOverlayNav
{
    public const string Glyph = "\uE777";
    sealed record Item(RowLook Look, Action Run, Action<int>? Adjust = null, string A = "Select");

    static ReplayMenu? _one;
    readonly Engine _engine;
    readonly Motion M; readonly ListMotion _list;
    readonly System.Windows.Forms.Timer _t = new() { Interval = 1000 }, _length = new() { Interval = 1500 };
    List<Item> _items = new(); readonly List<(RectangleF R, int I)> _hits = new();
    int _sel; float U = 1;
    bool? _turning;              // on its way to on or off
    bool _on; int _seconds, _clips; int? _recording;
    string _said = ""; long _saidUntil;

    public bool NavOpen => Visible;
    public static bool IsOpen => _one is { Visible: true };
    public static void Shut() => _one?.HideMenu();
    public static void Open(Engine engine) { if (_one is not { IsDisposed: false }) _one = new ReplayMenu(engine); _one.ShowMenu(); }

    /// <summary>For the menus: what replay is doing now.</summary>
    public static string Summary() => Replay.Recording() is { } s ? "Recording now, " + ReplayRule.Clock(s) : Replay.On ? "On, keeps the " + ReplayRule.Last(Replay.Seconds) : "Off. Save clips, record and watch them";

    /// <summary>Saves a replay from anywhere, with messages over the game.</summary>
    public static void Save(Engine engine) => Replay.Save(engine.Config, t => engine.Ui.Post(_ => Osd.Show(t), null));

    /// <summary>Starts or stops a recording from anywhere, and says over the game which of the two it was.</summary>
    public static void Record(Engine engine) => Replay.Record(engine.Config, t => engine.Ui.Post(_ => Osd.Show(t), null));

    static long _askedAt = ReplayRule.NotAsked;

    /// <summary>••• held in a game: asks for a second hold before a recording starts, so none starts by accident.</summary>
    public static void Held(Engine engine)
    {
        long now = Environment.TickCount64;
        if (ReplayRule.HoldRecords(Replay.Recording() != null, now, _askedAt)) { _askedAt = ReplayRule.NotAsked; Record(engine); }
        else { _askedAt = now; Osd.Show(ReplayRule.AskHold(Replay.Amd)); }
    }

    ReplayMenu(Engine engine)
    {
        _engine = engine;
        M = new Motion(this); _list = new ListMotion(M, "replay");
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true;
        BackColor = Theme.L.Panel; KeyPreview = true; Text = "Instant Replay";
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Opaque, true);
        _ = new StayInFront(this);
        Theme.Changed += () => { BackColor = Theme.L.Panel; if (Visible) { M.Clear(); Invalidate(); } };
        _t.Tick += (_, _) => { Read(); Build(); };
        _length.Tick += (_, _) => { _length.Stop(); Task.Run(Replay.Restart); };
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x80 | 0x08000000 | 0x8; return cp; } }

    void ShowMenu()
    {
        if (Visible) return;
        var front = OverlayMenu.FrontApp();
        var sb = (front is { } f ? Screen.FromHandle(f.Item1) : Screen.PrimaryScreen!).Bounds;
        U = Kit.Unit(sb.Size); Bounds = new Rectangle(sb.Left, sb.Top, (int)(704 * U), sb.Height);
        M.Clear(); _list.Reset(); _said = ""; _sel = 0;
        Read(); Build(); CountClips();
        Show();
        Win.SetWindowPos(Handle, Win.HWND_TOPMOST, 0, 0, 0, 0, Win.SWP_NOMOVE | Win.SWP_NOSIZE | Win.SWP_NOACTIVATE | Win.SWP_SHOWWINDOW);
        _engine.PushNav(this);
        _engine.Haptic();
        _t.Start();
    }

    void HideMenu() { _engine.PopNav(this); _t.Stop(); Hide(); }

    void Read() { _on = _turning ?? Replay.On; if (!_length.Enabled) _seconds = Replay.Seconds; _recording = Replay.Recording(); }

    void CountClips() => Task.Run(() => Replay.Files().Count).ContinueWith(t => Ui(() => { _clips = t.Result; Build(); }));
    void Ui(Action a) { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch { } }

    void Build()
    {
        string? was = _sel < _items.Count ? _items[_sel].Look.Key : null;
        var l = new List<Item>();
        var save = new Item(new RowLook { Key = "save", Glyph = "\uE896", Hue = Hue.Green, Title = "Save the " + ReplayRule.Last(_seconds), Sub = "What just happened, as a clip" }, () => Away(() => Save(_engine)), A: "Save");
        var flip = new Item(new RowLook { Key = "on", Glyph = Glyph, Hue = Hue.Blue, Title = "Instant Replay", Sub = _turning is { } to ? to ? "Turning on" : "Turning off" : _on ? "Keeps the end of what you play" : "Turn it on first, then you can save clips", On = _on }, Flip, A: _on ? "Turn off" : "Turn on");
        // The one you need first is at the top: the switch while it's off, saving once it's on.
        if (_on && _turning == null) l.Add(save);
        l.Add(flip);
        l.Add(new Item(new RowLook { Key = "length", Glyph = "\uE916", Hue = Hue.Amber, Title = "How much to keep", Value = ReplayRule.Say(_seconds) }, () => Longer(1, true), d => Longer(d, false), "Next"));
        l.Add(new Item(new RowLook { Header = "Capture" }, () => { }));
        l.Add(new Item(new RowLook { Key = "record", Glyph = "\uE714", Hue = Hue.Red, Title = _recording is { } s ? "Stop recording" : "Start or stop recording", Sub = _recording != null ? "Recording now" : "Or hold ••• twice in a game", Value = _recording is { } r ? ReplayRule.Clock(r) : null },
            () => Away(() => Record(_engine))));
        l.Add(new Item(new RowLook { Key = "shot", Glyph = "\uE91B", Hue = Hue.Teal, Title = "Take a screenshot", Sub = "Without this menu in it" }, () => Away(() => SC2Switcher.Shell.Capture.Screenshot(_engine.Config))));
        l.Add(new Item(new RowLook { Key = "clips", Glyph = "\uE768", Hue = Hue.Violet, Title = "My clips", Sub = _clips == 0 ? "None yet" : _clips == 1 ? "1 clip or screenshot" : $"{_clips} clips and screenshots", End = "\uE76C" }, () => { HideMenu(); ClipsScreen.Open(_engine); }, A: "Open"));
        _items = l;
        int i = was == null ? -1 : l.FindIndex(x => x.Look.Key == was);
        _sel = i >= 0 ? i : 0;
        Invalidate();
    }

    /// <summary>Closes the menu, and does it once the menu is off the screen: it isn't part of the picture then.</summary>
    void Away(Action a) { HideMenu(); Task.Delay(300).ContinueWith(_ => { try { a(); } catch (Exception e) { Program.Trace("replay menu: " + e.Message); } }); }

    void Flip()
    {
        if (_turning != null) return;
        bool to = !_on; _turning = to; _length.Stop(); Read(); Build();
        Task.Run(() => Replay.Set(to)).ContinueWith(t => Ui(() =>
        {
            _turning = null; Read();
            bool ok = t.IsCompletedSuccessfully && t.Result;
            Note(!ok ? Replay.By + " didn't answer. Restart the PC and try again" : to ? "On. Play for a moment, then save" : "Instant Replay is off");
            Build();
            if (ok && to && _items.FindIndex(x => x.Look.Key == "save") is >= 0 and var i) _sel = i;
        }));
    }

    void Longer(int d, bool round)
    {
        int n = ReplayRule.Step(_seconds, d, Replay.Amd);
        if (round && n == _seconds) n = ReplayRule.Lengths(Replay.Amd)[0];
        if (n == _seconds) return;
        _seconds = n; Replay.SetSeconds(n); Build();
        if (_on && _turning == null) { _length.Stop(); _length.Start(); } // once you've stopped choosing
    }

    void Note(string t) { _said = t; _saidUntil = Environment.TickCount64 + 4000; Invalidate(); }

    public void Nav(NavKey k)
    {
        var it = _sel < _items.Count ? _items[_sel] : null;
        switch (k)
        {
            case NavKey.Up: Step(-1); break;
            case NavKey.Down: Step(1); break;
            case NavKey.Left: if (it?.Adjust != null) { it.Adjust(-1); _engine.Haptic(); } break;
            case NavKey.Right: if (it?.Adjust != null) { it.Adjust(1); _engine.Haptic(); } break;
            case NavKey.A: _engine.Haptic(); it?.Run(); break;
            case NavKey.B: case NavKey.Menu: HideMenu(); break;
            case NavKey.QAM: HideMenu(); ModePopup.Instance?.ShowPopup(); break;
        }
    }

    void Step(int d)
    {
        int n = Kit.Step(_sel, d, _items.Count, i => _items[i].Look.Header == null);
        if (n != _sel) { _sel = n; _engine.Haptic(); Invalidate(); }
    }

    protected override void OnMouseDown(MouseEventArgs e) { _engine.KeysUsed(true); base.OnMouseDown(e); if (e.Button == MouseButtons.Right) Nav(NavKey.B); }
    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        foreach (var (r, i) in _hits) if (r.Contains(e.Location)) { _sel = i; Nav(NavKey.A); return; }
    }
    protected override void OnMouseWheel(MouseEventArgs e) => Step(e.Delta > 0 ? -1 : 1);

    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; float u = U;
        Theme.Setup(g); g.Clear(Theme.L.Panel); M.Begin();
        Theme.Line(g, "Instant Replay", Theme.H(56 * u), Theme.L.Text, 44 * u, 84 * u);
        Theme.Line(g, "With " + Replay.By, Theme.T(27 * u), Theme.L.Mist, 46 * u, 142 * u);
        Kit.List(g, u, _list, M, new RectangleF(28 * u, 200 * u, Width - 56 * u, Height - 400 * u), _items.Select(i => i.Look).ToList(), _sel, _hits, 92, 18);
        if (_said.Length > 0 && Environment.TickCount64 < _saidUntil)
        {
            var nr = new RectangleF(36 * u, Height - 178 * u, Width - 72 * u, 64 * u);
            Theme.Fill(g, nr, 20 * u, Theme.L.Key); Theme.Line(g, _said, Theme.T(26 * u, true), Theme.L.Text, RectangleF.Inflate(nr, -22 * u, 0), 0);
        }
        var it = _sel < _items.Count ? _items[_sel] : null;
        Kit.PromptsAt(g, u, 36 * u, Height - 56 * u, 42, 27, 28, ("A", it?.A), ("◀ ▶", it?.Adjust != null ? "Change" : null), ("B", "Close"));
        M.End();
    }

    /// <summary>For checking the look: the menu with replay on and off, drawn to pictures.</summary>
    public static void Render(Engine engine, string dir)
    {
        using var m = new ReplayMenu(engine);
        m.U = 1; m.Size = new Size(704, 1080); m.M.Still = true; m._clips = 12;
        foreach (var (on, name) in new[] { (false, "off"), (true, "on") })
        {
            m._on = on; m._seconds = 120; m._recording = on ? 83 : null; m._items = new(); m._sel = 0; m.Build(); m._list.Reset();
            using var bmp = new Bitmap(m.Width, m.Height);
            using (var g = Graphics.FromImage(bmp)) m.OnPaint(new PaintEventArgs(g, new Rectangle(0, 0, m.Width, m.Height)));
            bmp.Save(Path.Combine(dir, "replay-" + name + ".png"));
        }
    }
}
