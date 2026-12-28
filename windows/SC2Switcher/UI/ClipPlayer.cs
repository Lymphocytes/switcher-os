using SC2Switcher.Native;
using SC2Switcher.Shell;

namespace SC2Switcher.UI;

/// <summary>Plays a clip on the whole screen, or shows a screenshot. What the buttons do and where the clip is stand in a bar that goes away while it plays.</summary>
internal sealed class ClipPlayer : ScreenForm, IOverlayNav
{
    const int Skip = 5, BarStays = 3500;
    static ClipPlayer? _one;
    readonly Panel _film = new() { BackColor = Color.Black, Visible = false };
    readonly Bar _bar;
    readonly System.Windows.Forms.Timer _t = new() { Interval = 200 };
    List<Replay.Clip> _clips = new(); int _at; bool _gone;
    Action<int, bool> _done = (_, _) => { };
    FilmPlayer? _play; Image? _pic; string? _problem; long _barUntil; bool _wasPlaying;

    ClipPlayer(Engine engine) : base(engine, "Clip")
    {
        _bar = new Bar(this);
        Controls.Add(_film);
        _film.MouseClick += (_, e) => OnMouseClick(e);
        _t.Tick += (_, _) => Tick();
    }

    protected override bool OnWallpaper => false;

    public static void Play(Engine engine, Form over, List<Replay.Clip> clips, int at, Action<int, bool> done)
    {
        if (_one is not { IsDisposed: false }) _one = new ClipPlayer(engine);
        var p = _one; p.Owner = over; p._clips = clips.ToList(); p._done = done; p._gone = false;
        p.OpenScreen(); p.Start(at);
    }

    Replay.Clip? Cur => _at < _clips.Count ? _clips[_at] : null;

    void Start(int at)
    {
        Stop(); _at = Math.Clamp(at, 0, Math.Max(0, _clips.Count - 1));
        if (Cur is not { } c) { CloseScreen(); return; }
        if (c.Film)
        {
            _film.Bounds = ClientRectangle; _film.Visible = true;
            try
            {
                _play = new FilmPlayer(c.Path, _film.Handle);
                _play.Failed += why => { Program.Trace($"clip: 0x{why:X8}"); Stop(); _problem = why == FilmPlayer.NoSound ? "Windows has no speakers or headphones to play this clip's sound on" : "This clip can't be played here"; ShowBar(); Invalidate(); };
                _play.Ended += () => { ShowBar(); };
            }
            catch (Exception e) { Program.Trace("clip: " + e.Message); Stop(); _problem = "This clip can't be played here"; }
        }
        else
        {
            try { using var ms = new MemoryStream(File.ReadAllBytes(c.Path)); using var im = Image.FromStream(ms); _pic = new Bitmap(im); }
            catch { _problem = "This picture can't be opened"; }
        }
        _t.Start(); ShowBar(); Invalidate();
    }

    void Stop()
    {
        _t.Stop(); _problem = null; _film.Visible = false;
        _play?.Dispose(); _play = null; _pic?.Dispose(); _pic = null;
    }

    public override void CloseScreen()
    {
        Stop(); _bar.Hide();
        base.CloseScreen();
        if (Owner is { Visible: true } o) { Foreground.Bring(o.Handle); if (o is INavigable n) _engine.PushNav(n); }
        _done(_at, _gone);
    }

    void Tick()
    {
        if (_bar.Visible)
        {
            if (_play is { Playing: true } && !Asking && Environment.TickCount64 > _barUntil) _bar.Hide(); else _bar.Invalidate();
        }
    }

    void ShowBar()
    {
        _barUntil = Environment.TickCount64 + BarStays;
        int h = (int)(170 * U);
        _bar.Bounds = new Rectangle(Left, Bottom - h, Width, h);
        if (!_bar.Visible) _bar.Show(this);
        _bar.Invalidate();
    }

    public override void Nav(NavKey k)
    {
        if (AskNav(k)) { if (!Asking && Visible) { if (_play is { } p) { _film.Visible = true; p.Resized(); if (_wasPlaying && !p.Playing) p.PlayOrPause(); } ShowBar(); } return; }
        _engine.Haptic();
        switch (k)
        {
            case NavKey.A:
                if (_problem != null && Cur is { } c) { CloseScreen(); ShellMode.Launch(c.Path); return; }
                _play?.PlayOrPause(); break;
            case NavKey.Left: _play?.Skip(-Skip); break;
            case NavKey.Right: _play?.Skip(Skip); break;
            case NavKey.LB: if (_at > 0) Start(_at - 1); break;
            case NavKey.RB: if (_at < _clips.Count - 1) Start(_at + 1); break;
            case NavKey.X: AskDelete(); return;
            case NavKey.B: CloseScreen(); return;
        }
        ShowBar();
    }

    void AskDelete()
    {
        if (Cur is not { } c) return;
        _wasPlaying = _play is { Playing: true }; _play?.Pause(); _film.Visible = false; _bar.Hide(); // the question is drawn where the film is
        bool bin = Recycler.HasBin(c.Path);
        Ask(c.Film ? "Delete this clip?" : "Delete this screenshot?", bin ? "It goes to the Recycle Bin" : "It's gone for good", "Delete", () =>
        {
            Stop(); // or the file is still in use
            string said = Recycler.Delete(new() { c.Path }, !bin, Handle);
            if (!File.Exists(c.Path)) { _clips.RemoveAt(_at); _gone = true; }
            if (_clips.Count == 0) { CloseScreen(); return; }
            Start(_at); Osd.Show(said);
        });
    }

    protected override void OnMouseClick(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Nav(NavKey.A); }
    protected override void OnMouseWheel(MouseEventArgs e) => Nav(e.Delta > 0 ? NavKey.Right : NavKey.Left);
    protected override void Resized() { _film.Bounds = ClientRectangle; _play?.Resized(); if (_bar.Visible) ShowBar(); }

    protected override void Draw(Graphics g, float u)
    {
        g.Clear(Color.Black);
        if (_pic != null) ClipsScreen.Fit(g, _pic, new RectangleF(0, 0, Width, Height), u);
        if (_problem != null) Theme.Line(g, _problem, Theme.T(34 * u), Color.White, new RectangleF(0, 0, Width, Height), 0);
    }

    void DrawBar(Graphics g, Size s)
    {
        float u = U; g.Clear(Theme.L.Panel);
        string title = Cur is { } c ? c.Name : "";
        string time = _play is { Seconds: > 0 } p ? ReplayRule.Clock(p.At) + " / " + ReplayRule.Clock(p.Seconds) : "";
        var tf = Theme.T(28 * u, true); float tw = Theme.Width(g, time, tf);
        Theme.Line(g, title, tf, Theme.L.Text, new RectangleF(96 * u, 14 * u, s.Width - 260 * u - tw, 40 * u));
        Theme.Line(g, time, tf, Theme.L.Mist, new RectangleF(s.Width - 96 * u - tw - 4 * u, 14 * u, tw + 4 * u, 40 * u));
        if (_play is { Seconds: > 0 } q) Kit.Slider(g, new RectangleF(96 * u, 66 * u, s.Width - 192 * u, 10 * u), (float)Math.Clamp(q.At / q.Seconds, 0, 1), 1);
        bool film = _play != null;
        Kit.Prompts(g, u, 96 * u, 122 * u, ("A", _problem != null ? "Open in another app" : film ? _play!.Playing ? "Pause" : "Play" : null), ("◀ ▶", film ? $"Skip {Skip} seconds" : null),
            ("LB", _at > 0 ? "Newer" : null), ("RB", _at < _clips.Count - 1 ? "Older" : null), ("X", "Delete"), ("B", "Back"));
    }

    /// <summary>The bar is a window of its own: nothing can be drawn over the film in its own window.</summary>
    sealed class Bar : Form
    {
        readonly ClipPlayer _p;
        public Bar(ClipPlayer p)
        {
            _p = p; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Text = "Clip controls"; Opacity = 0.9;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Opaque, true);
        }
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x80 | 0x08000000; return cp; } }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { Theme.Setup(e.Graphics); _p.DrawBar(e.Graphics, Size); }
    }
}
