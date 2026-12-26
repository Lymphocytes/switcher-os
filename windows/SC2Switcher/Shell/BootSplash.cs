using System.Drawing.Drawing2D;
using System.Media;
using SC2Switcher.UI;

namespace SC2Switcher.Shell;

/// <summary>
/// The Switcher OS start-up scene: the logo's block of switches on a dark circuit board. The switches flip back and forth
/// while things load; then they go on one after another, stop, and light runs out along the board's traces to a laptop, a
/// desktop, a handheld and other kinds of PC, in different places every time. It covers the screen from the moment the
/// switcher starts until Home is ready underneath, then fades away into Home, so the rough start-up never shows.
/// Runs on its own thread so it stays smooth while the rest of the app loads.
/// </summary>
internal sealed class BootSplash : Form
{
    static BootSplash? _f;
    static readonly ManualResetEventSlim _shown = new();
    static volatile bool _homeReady;

    /// <summary>Shows the scene right away (on its own thread).</summary>
    public static void Start()
    {
        if (_f != null) return;
        var t = new Thread(() =>
        {
            try
            {
                _f = new BootSplash();
                _f.Shown += (_, _) => _shown.Set();
                Application.Run(_f);
            }
            catch { _shown.Set(); }
        }) { IsBackground = true, Name = "boot splash" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        _shown.Wait(1500);
    }

    /// <summary>Home is on screen underneath: finish the scene and fade into it.</summary>
    public static void HomeReady() { _homeReady = true; Verbose("home ready"); }

    // ------------------------------------------------------------------ the start-up details

    static readonly System.Collections.Concurrent.ConcurrentQueue<(float At, string Text)> _incoming = new();
    static readonly long _boot0 = Environment.TickCount64;
    static volatile bool _coreUp, _closed;
    readonly List<(float At, string Text)> _lines = new();

    /// <summary>A line for the start-up details (shown while the switches flip).</summary>
    public static void Verbose(string m)
    {
        if (m.StartsWith("engine started")) _coreUp = true;
        if (_closed || _incoming.Count > 200) return;
        _incoming.Enqueue(((Environment.TickCount64 - _boot0) / 1000f, Friendly(m)));
    }

    static string Friendly(string m) => m switch
    {
        _ when m.StartsWith("main start") => "Starting Switcher OS",
        "ctor: windows built" => "Building the interface",
        "engine start" => "Starting the controller engine",
        "engine started" => "Controller engine running",
        "hide taskbar" => "Hiding the Windows taskbar",
        "show home" => "Loading Home",
        "home shown" => "Home drawn",
        "home ready" => "Ready",
        _ when m.StartsWith("shell mode") => "Shell mode on, " + m.Split(',').Skip(1).Select(x => x.Trim()).Aggregate((a, b) => a + ", " + b),
        _ => m,
    };

    /// <summary>What Windows and the drivers look like right now, as the first details lines.</summary>
    static void SystemLines()
    {
        try
        {
            _incoming.Enqueue((0, $"Windows {Environment.OSVersion.Version.Build}, signed in as {Environment.UserName}"));
            _incoming.Enqueue((0, $"Up {Environment.TickCount64 / 60000}:{Environment.TickCount64 / 1000 % 60:00} since power on, {Environment.ProcessorCount} CPU threads"));
            foreach (var (svc, label) in new[] { ("HidHide", "Controller hiding (HidHide)"), ("ViGEmBus", "Virtual gamepad (ViGEmBus)"), ("Audiosrv", "Sound"), ("WlanSvc", "Wi-Fi") })
            {
                string st;
                try
                {
                    using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + svc);
                    st = k == null ? "not installed" : (k.GetValue("Start") is int sv && sv == 4 ? "turned off" : "OK");
                }
                catch { st = "unknown"; }
                Verbose(label + ": " + st);
            }
            Verbose("Steam: " + (System.Diagnostics.Process.GetProcessesByName("steam").Length > 0 ? "running" : "not running yet"));
            var nic = System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable();
            Verbose("Network: " + (nic ? "connected" : "waiting"));
        }
        catch { }
    }

    // ------------------------------------------------------------------ scene. Drawn in units of a 1920 by 1080 screen.

    const float LoaderMin = 0.9f, LoaderMax = 8f;       // the switches flip about for at least this long
    const float FlipGap = 0.15f, FlipTime = 0.13f;      // then they go on, one after another
    const float RunAt = 0.85f, RunTime = 0.95f;         // a short stop, and the light runs out along the traces
    const float TitleAt = 1.55f, MinEnd = 3.1f, FadeTime = 0.5f, MaxLife = 25f;
    float _sceneAt = -1;
    bool _verbose = true, _sound = true;
    readonly System.Windows.Forms.Timer _t = new() { Interval = 15 };
    readonly long _t0 = Environment.TickCount64;
    float _fadeStart = -1;
    bool _clicked;
    float U = 1, OX, OY;
    readonly Random _rnd = new();
    Layer? _board;
    readonly List<Trace> _traces = new();
    readonly float[] _from = new float[4];              // where each switch was when the last flips began

    sealed class Trace { public PointF[] P = Array.Empty<PointF>(); public float Len, Delay; public int Device; public PointF At; }

    BootSplash()
    {
        try { var c = Config.Load(); _verbose = c.BootVerbose; _sound = c.BootSound; if (Theme.L.Id == "Switcher") Theme.Apply(c.Theme, ""); } catch { }
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Theme.L.Ink;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Opaque, true);
        Text = "Switcher OS";
        Bounds = Screen.PrimaryScreen!.Bounds;
        Fit();
        Cursor.Hide();
        Route();
        _t.Tick += (_, _) => Step();
        _t.Start();
        Task.Run(SystemLines);
    }

    void Fit()
    {
        U = Kit.Unit(Size); OX = (Width - 1920 * U) / 2; OY = (Height - 1080 * U) / 2;
        _board?.Dispose();
        _board = new Layer(Width, Height, DrawBoard);
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x80 | 0x8; return cp; } } // TOOLWINDOW TOPMOST

    float T => (Environment.TickCount64 - _t0) / 1000f;

    void Step()
    {
        while (_incoming.TryDequeue(out var l)) { _lines.Add(l); if (_lines.Count > 40) _lines.RemoveAt(0); }
        float now = T;
        if (_sceneAt < 0 && ((_coreUp && now >= LoaderMin) || now >= LoaderMax)) { for (int i = 0; i < 4; i++) _from[i] = Fiddle(i, now); _sceneAt = now; }
        if (_sceneAt >= 0)
        {
            float t = now - _sceneAt;
            if (!_clicked) { _clicked = true; if (_sound) Clicks(); }
            if (_fadeStart < 0 && ((_homeReady && t >= MinEnd) || now > MaxLife)) _fadeStart = t;
            if (_fadeStart >= 0)
            {
                float f = (t - _fadeStart) / FadeTime;
                if (f >= 1) { _t.Stop(); _closed = true; Cursor.Show(); Close(); return; }
                Opacity = 1 - f * f;
            }
        }
        Invalidate();
    }

    protected override void OnFormClosed(FormClosedEventArgs e) { base.OnFormClosed(e); _board?.Dispose(); _board = null; }

    protected override void OnPaint(PaintEventArgs e) => Paint2(e.Graphics, T, _sceneAt < 0 ? -1 : T - _sceneAt);

    /// <summary>While loading: each switch flips on its own beat. 0 is down, 1 is up.</summary>
    static float Fiddle(int i, float t)
    {
        const float beat = 0.62f;
        float at = t - i * 0.155f; if (at < 0) return 0;
        int n = (int)(at / beat); float k = Ease(Math.Clamp(at % beat / FlipTime, 0, 1));
        return n % 2 == 0 ? k : 1 - k;
    }

    /// <summary>The start-up details: time-stamped lines, bottom left, newest at the bottom.</summary>
    void PaintDetails(Graphics g, float alpha)
    {
        if (!_verbose || _lines.Count == 0) return;
        float k = Height / 1080f;
        using var f = new Font("Consolas", 18 * k, GraphicsUnit.Pixel);
        float lh = 25 * k, x = 34 * k, y = Height - 34 * k - lh;
        int n = Math.Min(_lines.Count, 7);
        for (int i = 0; i < n; i++)
        {
            var (at, text) = _lines[_lines.Count - 1 - i];
            float fade = (1 - i / (float)n * 0.7f) * alpha;
            bool ok = text.EndsWith(": OK") || text.EndsWith("running") || text.EndsWith("connected") || text == "Ready" || text == "Home drawn";
            using var tb = new SolidBrush(Theme.Fade(Theme.L.Mist, 0.55f * fade));
            using var mb = new SolidBrush(ok ? Theme.Fade(Theme.L.Go, 0.9f * fade) : Theme.Fade(Theme.L.Text, 0.85f * fade));
            var stamp = $"[{at,7:0.000}] ";
            g.DrawString(stamp, f, tb, x, y);
            g.DrawString(text, f, mb, x + g.MeasureString(stamp, f).Width - 4 * k, y);
            y -= lh;
        }
    }

    // ---- the still parts, drawn once

    static readonly PointF Mid = new(960, 500);
    static readonly RectangleF Block = new(960 - 236, 500 - 152, 472, 304);

    /// <summary>The dark board: groups of parallel traces with 45-degree bends, small holes, and a darker rim.</summary>
    void DrawBoard(Graphics g)
    {
        var L = Theme.L; var rnd = new Random(23);
        Theme.Setup(g);
        g.Clear(L.Ink);
        g.TranslateTransform(OX, OY); g.ScaleTransform(U, U);
        using (var glow = new GraphicsPath())
        {
            glow.AddEllipse(-100, -260, 2120, 1520);
            using var b = new PathGradientBrush(glow) { CenterPoint = Mid, CenterColor = Theme.Mix(L.Ink, L.Tile, 0.75f), SurroundColors = new[] { L.Ink } };
            g.FillPath(b, glow);
        }
        using var pen = new Pen(Color.FromArgb(34, L.Mist), 3) { LineJoin = LineJoin.Round };
        using var hole = new Pen(Color.FromArgb(46, L.Mist), 4);
        for (int bus = 0; bus < 22; bus++)
        {
            int n = rnd.Next(2, 7); bool across = rnd.Next(2) == 0; int turn = rnd.Next(2) == 0 ? 1 : -1;
            float x = rnd.Next(-1, 13) * 160, y = rnd.Next(-1, 8) * 150, a = rnd.Next(1, 5) * 90, b = rnd.Next(1, 4) * 60, c = rnd.Next(1, 6) * 100;
            for (int k = 0; k < n; k++)
            {
                float o = k * 14, o2 = o * 0.4142f * turn; // keeps the lines the same distance apart around a bend
                var p = across
                    ? new[] { new PointF(x, y + o), new PointF(x + a - o2, y + o), new PointF(x + a + b - o2, y + o + b * turn), new PointF(x + a + b + c, y + o + b * turn) }
                    : new[] { new PointF(x + o, y), new PointF(x + o, y + a - o2), new PointF(x + o + b * turn, y + a + b - o2), new PointF(x + o + b * turn, y + a + b + c) };
                g.DrawLines(pen, p);
                if (k % 2 == 0) { g.DrawEllipse(hole, p[0].X - 5, p[0].Y - 5, 10, 10); g.DrawEllipse(hole, p[3].X - 5, p[3].Y - 5, 10, 10); }
            }
        }
        for (int i = 0; i < 26; i++) { float x = rnd.Next(1920), y = rnd.Next(1080); g.DrawEllipse(hole, x, y, 12, 12); }
        g.ResetTransform();
        using (var rim = new GraphicsPath())
        {
            rim.AddEllipse(-Width * 0.25f, -Height * 0.25f, Width * 1.5f, Height * 1.5f);
            using var b = new PathGradientBrush(rim) { CenterColor = Color.FromArgb(0, L.Ink), SurroundColors = new[] { Color.FromArgb(235, L.Ink) }, FocusScales = new PointF(0.45f, 0.4f) };
            g.FillPath(b, rim);
        }
    }

    /// <summary>Picks which kinds of PC show up where this time, and the way to each from the block's eight legs.</summary>
    void Route()
    {
        // a laptop, a desktop and a handheld are always there; the other places go to any of the rest
        var kinds = Enumerable.Range(0, 3).Concat(Enumerable.Range(3, Devices.Length - 3).OrderBy(_ => _rnd.Next()).Take(5)).OrderBy(_ => _rnd.Next()).ToArray();
        float J(int by) => _rnd.Next(-by, by + 1);
        for (int i = 0; i < 8; i++)
        {
            bool left = i % 4 < 2, top = i < 4, outer = i % 4 is 0 or 3;
            float sx = left ? -1 : 1, sy = top ? -1 : 1;
            float px = Block.X + 68 + (i % 4) * 112, py = top ? Block.Y : Block.Bottom;
            var at = outer ? new PointF(960 + sx * (690 + J(45)), 500 + sy * (225 + J(40))) : new PointF(960 + sx * (400 + J(45)), 500 + sy * (350 + J(20)));
            float half = Half[kinds[i]] + 14;
            var p = new List<PointF> { new(px, py) };
            if (outer)
            {
                // out sideways close to the block, then a bend into the picture's side
                float y1 = py + sy * (34 + 45), d = Math.Abs(at.Y - y1), end = at.X - sx * half;
                p.Add(new(px, y1 - sy * 45)); p.Add(new(px + sx * 45, y1));
                p.Add(new(end - sx * (d + 24), y1)); p.Add(new(end - sx * 24, at.Y)); p.Add(new(end, at.Y));
            }
            else
            {
                float run = Math.Abs(at.Y - py) - 60, end = at.X - sx * half;
                p.Add(new(px, py + sy * run)); p.Add(new(px + sx * 60, at.Y)); p.Add(new(end, at.Y));
            }
            float len = 0; for (int k = 1; k < p.Count; k++) len += Dist(p[k - 1], p[k]);
            _traces.Add(new Trace { P = p.ToArray(), Len = len, Delay = (float)_rnd.NextDouble() * 0.22f, Device = kinds[i % kinds.Length], At = at });
        }
    }

    static float Dist(PointF a, PointF b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>The first part of a trace, this long.</summary>
    static (PointF[] Pts, PointF Head) Part(Trace t, float len)
    {
        var l = new List<PointF> { t.P[0] };
        for (int k = 1; k < t.P.Length; k++)
        {
            float d = Dist(t.P[k - 1], t.P[k]);
            if (len <= d) { float f = d <= 0 ? 1 : len / d; l.Add(new(t.P[k - 1].X + (t.P[k].X - t.P[k - 1].X) * f, t.P[k - 1].Y + (t.P[k].Y - t.P[k - 1].Y) * f)); break; }
            l.Add(t.P[k]); len -= d;
        }
        return (l.ToArray(), l[^1]);
    }

    // ---- each frame. now: since the start; t: since the last flips began, or less than 0 before that.

    void Paint2(Graphics g, float now, float t)
    {
        var L = Theme.L;
        Theme.Setup(g);
        if (_board == null) return;
        _board.Put(g);
        g.TranslateTransform(OX, OY); g.ScaleTransform(U, U);

        float run = t - RunAt;
        // the glow around the block grows as the light sets off
        float aura = Ease(Math.Clamp(run / 0.7f, 0, 1));
        if (aura > 0)
        {
            float breathe = 0.88f + 0.12f * MathF.Sin(now * 2.6f);
            Light(g, Mid, 300 + 420 * aura, 220 + 260 * aura, Color.FromArgb((int)(105 * aura * breathe), L.Go));
        }

        foreach (var tr in _traces)
        {
            float k = Math.Clamp((run - tr.Delay) / RunTime, 0, 1); k = 1 - (1 - k) * (1 - k);
            // the unlit trace is part of the board; only the way out of the block shows before the light comes
            using (var dim = new Pen(Color.FromArgb(70, L.Mist), 6) { LineJoin = LineJoin.Round }) g.DrawLines(dim, tr.P);
            if (k > 0)
            {
                var (pts, head) = Part(tr, tr.Len * k);
                if (pts.Length > 1)
                {
                    foreach (var (w, a) in new[] { (26f, 26), (15f, 52) }) using (var glow = new Pen(Color.FromArgb(a, L.Go), w) { LineJoin = LineJoin.Round, EndCap = LineCap.Round }) g.DrawLines(glow, pts);
                    using var core = new Pen(Theme.Mix(L.Go, Color.White, 0.25f), 6) { LineJoin = LineJoin.Round, EndCap = LineCap.Round };
                    g.DrawLines(core, pts);
                }
                if (k < 1) { Light(g, head, 46, 46, Color.FromArgb(220, Theme.Mix(L.Go, Color.White, 0.5f))); Theme.Dot_(g, head.X, head.Y, 8, Color.White); }
                else
                {
                    // small sparks of light keep travelling while Home gets ready
                    float q = (now * 0.42f + tr.Delay * 9) % 1; var (_, at) = Part(tr, tr.Len * q);
                    float fade = Math.Clamp((run - tr.Delay - RunTime) / 0.4f, 0, 1);
                    Theme.Dot_(g, at.X, at.Y, 7, Color.FromArgb((int)(235 * fade), 255, 255, 255));
                }
            }
            float lit = Math.Clamp((run - tr.Delay - RunTime * 0.86f) / 0.28f, 0, 1);
            DrawDevice(g, tr.Device, tr.At, lit);
        }

        // the block of switches
        using (var leg = new SolidBrush(Theme.Mix(L.Mist, L.Ink, 0.25f)))
            for (int i = 0; i < 4; i++) { float x = Block.X + 68 + i * 112; g.FillRectangle(leg, x - 11, Block.Y - 20, 22, 24); g.FillRectangle(leg, x - 11, Block.Bottom - 4, 22, 24); }
        for (int i = 3; i > 0; i--) Theme.Fill(g, RectangleF.Inflate(new RectangleF(Block.X, Block.Y + 10, Block.Width, Block.Height), i * 6, i * 6), 40 + i * 6, Color.FromArgb(34, 0, 0, 0));
        Theme.Fill(g, Block, 38, Theme.Mix(L.Panel, Color.White, 0.05f));
        Theme.Ring(g, Block, 38, Color.FromArgb(70, L.Mist), 2);
        for (int i = 0; i < 4; i++)
        {
            float v;
            if (t < 0) v = Fiddle(i, now);
            else { float f = Math.Clamp((t - i * FlipGap) / FlipTime, 0, 1); v = _from[i] + (1 - _from[i]) * (1 - (1 - f) * (1 - f)); }
            var slot = new RectangleF(Block.X + 32 + i * 112, Block.Y + 36, 72, Block.Height - 72);
            Theme.Fill(g, slot, 16, L.Well);
            if (v > 0.02f) Theme.Fill(g, slot, 16, Theme.Fade(L.Go, v));
            float kh = slot.Height * 0.5f; var kr = new RectangleF(slot.X + 8, slot.Bottom - 8 - kh - (slot.Height - kh - 16) * v, slot.Width - 16, kh);
            Theme.Fill(g, kr, 11, Color.White);
            using var grip = new Pen(Color.FromArgb(70, L.Panel), 4); // three small ridges, like the real thing
            for (int r = -1; r <= 1; r++) g.DrawLine(grip, kr.X + 14, kr.Y + kr.Height / 2 + r * 13, kr.Right - 14, kr.Y + kr.Height / 2 + r * 13);
        }

        float ta = Ease(Math.Clamp((t - TitleAt) / 0.5f, 0, 1));
        if (ta > 0)
        {
            Theme.Line(g, "Switcher OS", Theme.H(84), Theme.Fade(L.Text, ta), new RectangleF(560, 880 + (1 - ta) * 14, 800, 110), 0);
            float wait = t - MinEnd - 0.4f; // Home is taking its time: say what's going on
            if (wait > 0 && !_homeReady && _fadeStart < 0 && _verbose && _lines.Count > 0)
                Theme.Line(g, _lines[^1].Text, Theme.T(27), Theme.Fade(L.Mist, Math.Min(1, wait / 0.4f)), new RectangleF(460, 988, 1000, 44), 0);
        }
        g.ResetTransform();
        float da = t < 0 ? Math.Clamp(now / 0.3f, 0, 1) : 1 - Math.Clamp(t / 0.5f, 0, 1);
        if (da > 0) PaintDetails(g, da);
    }

    static float Ease(float x) => x * x * (3 - 2 * x);

    static void Light(Graphics g, PointF c, float rx, float ry, Color col)
    {
        if (col.A <= 0 || rx < 1 || ry < 1) return;
        using var path = new GraphicsPath();
        path.AddEllipse(c.X - rx, c.Y - ry, rx * 2, ry * 2);
        using var br = new PathGradientBrush(path) { CenterPoint = c, CenterColor = col, SurroundColors = new[] { Color.FromArgb(0, col) } };
        g.FillPath(br, path);
    }

    // ---- the kinds of PC, as line drawings about 200 by 150 around (0, 0)

    delegate void Drawing(Graphics g, Pen line, Brush body, Brush screen);

    static void Box(Graphics g, Pen p, Brush b, float x, float y, float w, float h, float r)
    {
        using var path = Theme.Round(new RectangleF(x, y, w, h), r); g.FillPath(b, path); g.DrawPath(p, path);
    }
    static void Dot(Graphics g, Pen p, float x, float y, float r) => g.DrawEllipse(p, x - r, y - r, r * 2, r * 2);

    static readonly float[] Half = { 74, 102, 102, 72, 98, 88, 60, 82, 56 }; // how far each reaches sideways, for the end of its trace
    static readonly Drawing[] Devices =
    {
        // laptop
        (g, p, b, s) => { Box(g, p, b, -72, -66, 144, 98, 10); Box(g, p, s, -58, -52, 116, 70, 4); g.FillPolygon(b, new[] { new PointF(-78, 32), new PointF(78, 32), new PointF(98, 62), new PointF(-98, 62) }); g.DrawPolygon(p, new[] { new PointF(-78, 32), new PointF(78, 32), new PointF(98, 62), new PointF(-98, 62) }); g.DrawLine(p, -22, 50, 22, 50); },
        // desktop: monitor and tower
        (g, p, b, s) => { Box(g, p, b, -100, -62, 128, 84, 8); Box(g, p, s, -88, -50, 104, 60, 3); g.DrawLine(p, -36, 22, -36, 52); g.DrawLine(p, -66, 54, -6, 54); Box(g, p, b, 42, -72, 58, 128, 8); Dot(g, p, 71, -44, 13); Dot(g, p, 71, -10, 13); g.DrawLine(p, 60, 34, 82, 34); },
        // Steam Deck and other handhelds
        (g, p, b, s) =>
        {
            Box(g, p, b, -100, -44, 200, 88, 30); Box(g, p, s, -54, -34, 108, 68, 4);
            Dot(g, p, -78, -16, 10); Dot(g, p, 78, -16, 10); Box(g, p, s, -88, 6, 20, 20, 4); Box(g, p, s, 68, 6, 20, 20, 4);
        },
        // mini PC
        (g, p, b, s) => { Box(g, p, b, -70, -22, 140, 62, 14); g.DrawLine(p, -70, 4, 70, 4); Box(g, p, s, -52, 14, 18, 12, 3); Box(g, p, s, -24, 14, 18, 12, 3); Dot(g, p, 48, 21, 7); g.DrawLine(p, -46, 48, -30, 48); g.DrawLine(p, 30, 48, 46, 48); },
        // TV with a console-sized PC under it
        (g, p, b, s) => { Box(g, p, b, -96, -72, 192, 108, 6); Box(g, p, s, -84, -60, 168, 84, 2); g.DrawLine(p, -56, 36, -62, 48); g.DrawLine(p, 56, 36, 62, 48); Box(g, p, b, -44, 46, 88, 20, 5); g.DrawLine(p, 20, 56, 32, 56); },
        // all-in-one
        (g, p, b, s) => { Box(g, p, b, -86, -72, 172, 112, 10); Box(g, p, s, -74, -60, 148, 78, 3); g.DrawLine(p, -8, 29, 8, 29); g.DrawLines(p, new[] { new PointF(-20, 40), new PointF(-28, 64), new PointF(28, 64), new PointF(20, 40) }); },
        // cube: small gaming PC
        (g, p, b, s) => { Box(g, p, b, -58, -62, 116, 116, 14); Dot(g, p, 0, -10, 36); Dot(g, p, 0, -10, 10); for (int i = 0; i < 6; i++) { double a = i * Math.PI / 3; g.DrawLine(p, (float)Math.Cos(a) * 13, -10 + (float)Math.Sin(a) * 13, (float)Math.Cos(a + .5) * 32, -10 + (float)Math.Sin(a + .5) * 32); } g.DrawLine(p, -34, 41, 34, 41); },
        // tablet with a keyboard cover
        (g, p, b, s) => { Box(g, p, b, -80, -66, 160, 104, 10); Box(g, p, s, -68, -54, 136, 80, 4); g.DrawLine(p, -88, 48, 88, 48); Box(g, p, b, -92, 48, 184, 16, 6); },
        // gaming tower with a glass side
        (g, p, b, s) => { Box(g, p, b, -54, -76, 108, 146, 10); Box(g, p, s, -40, -62, 62, 118, 5); Dot(g, p, -9, -34, 17); Dot(g, p, -9, 6, 17); g.DrawLine(p, 36, -58, 36, -30); Dot(g, p, 37, 48, 5); g.DrawLine(p, -28, 38, 10, 38); },
    };

    static void DrawDevice(Graphics g, int kind, PointF at, float lit)
    {
        var L = Theme.L; var st = g.Save();
        if (lit > 0) Light(g, at, 190, 150, Color.FromArgb((int)(70 * lit), L.Go));
        // a small jump as the light arrives
        float k = 1 + 0.09f * MathF.Sin(MathF.PI * Math.Min(1, lit));
        g.TranslateTransform(at.X, at.Y); g.ScaleTransform(k, k);
        using var p = new Pen(Theme.Mix(Theme.Mix(L.Mist, L.Ink, 0.55f), Color.White, lit), 5) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var b = new SolidBrush(Theme.Mix(L.Ink, L.Panel, 0.6f));
        using var s = new SolidBrush(Theme.Mix(Theme.Mix(L.Ink, L.Well, 0.6f), L.Go, lit * 0.85f));
        Devices[kind](g, p, b, s);
        g.Restore(st);
    }

    // ---- sound: four small switch clicks, then a soft hum as the light runs out. Made here (no files).

    static void Clicks()
    {
        try
        {
            const int rate = 22050; int n = (int)(rate * 2.6);
            var data = new short[n]; var r = new Random(3);
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)rate, v = 0;
                for (int k = 0; k < 4; k++)
                {
                    double c = t - k * FlipGap - 0.05; if (c < 0) continue;
                    v += (Math.Sin(2 * Math.PI * (1500 + 130 * k) * c) * 0.5 + (r.NextDouble() * 2 - 1) * 0.6) * Math.Exp(-c * 190) * 0.5 + Math.Sin(2 * Math.PI * 190 * c) * Math.Exp(-c * 60) * 0.35;
                }
                double h = t - RunAt;
                if (h > 0)
                {
                    double env = Math.Min(1, h / 0.7) * Math.Exp(-Math.Max(0, h - 0.7) * 2.6);
                    v += (Math.Sin(2 * Math.PI * 110 * h) + 0.6 * Math.Sin(2 * Math.PI * 165 * h) + 0.35 * Math.Sin(2 * Math.PI * 220 * h + Math.Sin(h * 5))) * env * 0.2;
                }
                data[i] = (short)(Math.Clamp(v * 0.7, -1, 1) * 30000);
            }
            var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms, System.Text.Encoding.ASCII, true))
            {
                w.Write("RIFF"u8.ToArray()); w.Write(36 + n * 2); w.Write("WAVE"u8.ToArray());
                w.Write("fmt "u8.ToArray()); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
                w.Write("data"u8.ToArray()); w.Write(n * 2);
                foreach (var s in data) w.Write(s);
            }
            ms.Position = 0;
            new SoundPlayer(ms).Play();
        }
        catch { }
    }

    /// <summary>For checking the look: the whole scene as frames, 30 a second, or a few of them.</summary>
    public static void RenderFrames(string folder, bool all = false)
    {
        using var f = new BootSplash();
        f._t.Stop();
        f.Bounds = new Rectangle(0, 0, 1920, 1080); f.Fit();
        Thread.Sleep(300); // let the system lines arrive
        while (_incoming.TryDequeue(out var l)) if (!l.Text.Contains("signed in as")) f._lines.Add(l);
        const float start = 1.6f; for (int i = 0; i < 4; i++) f._from[i] = Fiddle(i, start);
        var times = all ? Enumerable.Range(0, 30 * 5).Select(i => i / 30f) : new[] { 0.9f, 1.95f, 2.75f, 3.1f, 4.6f };
        int n = 0;
        foreach (var t in times)
        {
            using var big = new Bitmap(1920, 1080);
            using (var g = Graphics.FromImage(big)) f.Paint2(g, t, t < start ? -1 : t - start);
            if (all) big.Save(Path.Combine(folder, $"f{n++:000}.png")); else big.Save(Path.Combine(folder, $"boot-{t:0.00}.png"));
        }
        Cursor.Show();
    }
}
