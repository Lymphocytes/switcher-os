using System.Buffers.Binary;
using System.Text.Json.Nodes;
using LinkCore;
using LinkToSwitch.UI;

namespace LinkToSwitch;

/// <summary>The phone's screen on this one, used with a controller, a mouse or a keyboard.</summary>
internal sealed class ScreenPage : Page
{
    public override string Glyph => "\uE7F4"; public override string Title => "Screen";
    /// <summary>The phone whose screen this is. It stays that one, also when the other pages go to another phone.</summary>
    Phone? _with;
    Rows? _r; Wire? _w; readonly Picture _pic = new(); int _run; bool _asking, _tap, _control; string _why = ""; int _vw, _vh; int _frames; long _bytes, _rateAt; string _rate = "";
    float _cx = 0.5f, _cy = 0.6f, _sx, _sy; bool _down, _mouse; long _shown, _scrollAt; readonly System.Windows.Forms.Timer _tick = new() { Interval = 15 }; long _last; int _pending;
    /// <summary>The picture is on now.</summary>
    public bool Live => _w != null;
    public override bool Whole => Live && F.Tab == Array.IndexOf(F.Pages, this);
    public override bool KeepsBumpers => Live;
    bool Front => Whole && F.Top_ == null && !F.Typing && !F.CallTakes;

    public ScreenPage() { _tick.Tick += (_, _) => Sticks(); }
    public override void News(string what) { if (what == "all" && (Live || _asking) && _with is not { On: true }) Stop("The phone disconnected"); }
    /// <summary>Control from the PC was allowed or taken back on the phone while its screen is on here.</summary>
    void Allowed(string what) { if (what != "all" || !Live || _with is not { } p) return; bool c = p.Can.Contains("control"); if (c == _control) return; if (!c) LetGo(); _control = c; _shown = Environment.TickCount64; F.Invalidate(); }

    /// <summary>Opens this page and asks for the phone's screen straight away.</summary>
    public void Go() { F.Open<ScreenPage>(); Start(); }
    void Start() => Start(P);
    void Start(Phone? on)
    {
        if (on is not { S: { Alive: true } s } p || _asking || Live) return;
        if (_with != null) _with.Changed -= Allowed; p.Changed += Allowed; _with = p; _asking = true; _tap = !p.Can.Contains("control"); _why = ""; int run = ++_run; F.Invalidate();
        var (size, rate) = Settings.Now.Picture switch { 0 => (1920, 20_000_000), 1 => (1440, 10_000_000), _ => (960, 3_500_000) };
        Task.Run(async () =>
        {
            try { var w = await s.Job("screen", new JsonObject { ["size"] = size, ["fps"] = 60, ["rate"] = rate }, 75000); Program.Ui(() => { if (run != _run || !_asking) { w.Dispose(); return; } _asking = false; Begin(w, run); }); }
            catch (Exception e) { Program.Ui(() => { if (run != _run) return; _asking = false; _why = e is TimeoutException ? "Nobody answered on the phone" : e.Message; F.Invalidate(); }); }
        });
    }
    void Begin(Wire w, int run)
    {
        _w = w; _cx = 0.5f; _cy = 0.6f; _shown = Environment.TickCount64; _tick.Start(); Pads.SticksTaken = true; _control = _with?.Can.Contains("control") == true;
        new Thread(() => Watch(w, run)) { IsBackground = true, Name = "phone screen", Priority = ThreadPriority.AboveNormal }.Start(); F.Invalidate();
    }
    unsafe void Watch(Wire w, int run)
    {
        Decoder? d = null; string why = "It stopped on the phone"; bool wait = true;
        try
        {
            while (true)
            {
                var (k, b) = w.Read();
                if (k == Wire.Json)
                {
                    var m = Wire.Parse(b); if (m.Str("t") != "format") continue; int nw = (int)m.Num("w"), nh = (int)m.Num("h"); if (nw is < 16 or > 4096 || nh is < 16 or > 4096) throw new InvalidDataException("size");
                    d?.Dispose(); d = new Decoder((p, st, ch, x, y, vw, vh) => { _pic.Take(p, st, ch, x, y, vw, vh); Interlocked.Increment(ref _frames); if (Interlocked.Exchange(ref _pending, 1) == 0) Program.Ui(() => { _pending = 0; if (Front || Whole) F.Invalidate(Where()); }); });
                    wait = true; bool c = m.Flag("control"); Program.Ui(() => { if (run != _run) return; _vw = nw; _vh = nh; _control = c; F.Invalidate(); }); continue;
                }
                if (d == null || b.Length < 6) continue; Interlocked.Add(ref _bytes, b.Length);
                if (wait && (b[0] & 3) == 0) continue; if ((b[0] & 2) != 0) wait = false; // nothing before the first whole picture
                try { d.Feed(b.AsSpan(5)); } catch (InvalidOperationException e) { Program.Log(e.Message); wait = true; w.Write(new JsonObject { ["t"] = "key" }); }
            }
        }
        catch (InvalidOperationException e) { Program.Log("screen: " + e.Message); why = "This Windows can't show the phone's video. The N editions need Microsoft's Media Feature Pack"; }
        catch (Exception e) { if (e is not (IOException or ObjectDisposedException)) Program.Log("screen: " + e.GetType().Name + " " + e.Message); }
        finally { d?.Dispose(); w.Dispose(); Program.Ui(() => { if (run == _run && Live) Stop(why); }); }
    }
    void Stop(string why = "") { _run++; _asking = false; _w?.Dispose(); _w = null; _tick.Stop(); Pads.SticksTaken = false; _down = _mouse = false; _pic.Dispose(); _vw = _vh = 0; _why = why; F.Invalidate(); }
    public override void Hidden() { LetGo(); Pads.SticksTaken = false; if (Live) Stop(); else if (_asking) { _run++; _asking = false; } }

    // ------------------------------------------------------------------ drawing

    Rectangle Where()
    {
        var s = F.ClientSize; int w = _pic.W > 0 ? _pic.W : _vw > 0 ? _vw : 9, h = _pic.H > 0 ? _pic.H : _vh > 0 ? _vh : 20; float k = Math.Min(s.Width / (float)w, s.Height / (float)h);
        int dw = (int)MathF.Round(w * k), dh = (int)MathF.Round(h * k); return new Rectangle((s.Width - dw) / 2, (s.Height - dh) / 2, dw, dh);
    }
    public override void Draw(Graphics g, float u, RectangleF a)
    {
        if (Live) { DrawLive(g, u, a); return; }
        _r ??= new Rows(M, "screen"); var L = Theme.L;
        if ((_asking ? _with : P) is not { On: true } p) { Blank.Ok(g, u, a, P, "", ""); return; }
        if (_asking)
        {
            Kit.Loading(g, u, new RectangleF(a.X, a.Y, a.Width, a.Height - 120 * u), Hub.Phones.Count(x => x.On) > 1 ? "Say yes on " + p.Name : "Say yes on the phone", M);
            Theme.Line(g, _tap ? "The phone shows a notification. Tap it, then choose to share the whole screen" : "Android asks this every time. Choose to share the whole screen", Theme.T(29 * u), L.Mist, new RectangleF(a.X, a.Y + a.Height / 2 + 30 * u, a.Width, 44 * u), 0); return;
        }
        Theme.Line(g, "The phone's screen, right here", Theme.H(64 * u), L.Text, new RectangleF(a.X, a.Y + 20 * u, a.Width, 80 * u));
        Theme.Para(g, _why.Length > 0 ? _why + "." : p.Can.Contains("control") ? "Move the pointer with the left stick and press A to tap. Hold A and move to swipe. Mouse and keyboard work too." : "You can look at it now. To tap and type from here as well, allow Control from the PC in the app on the phone.", Theme.T(31 * u), _why.Length > 0 ? Theme.Warn : L.Mist, new RectangleF(a.X, a.Y + 112 * u, 1240 * u, 130 * u));
        _r.Clear(); _r.Add(new RowLook { Glyph = "\uE7F4", Hue = Hue.Blue, Title = "Show it", Sub = "The phone asks first", Key = "go" }, Start);
        _r.Add(new RowLook { Glyph = "\uE71D", Hue = Hue.Teal, Title = "Open an app and show it", Sub = "Starts on the phone", Key = "app" }, () => F.Put(PickView.App(pkg => F.Try(async () => { await p.Ask("launch", new JsonObject { ["pkg"] = pkg }); Start(p); }))));
        _r.Add(new RowLook { Glyph = "\uE91B", Hue = Hue.Violet, Title = "Picture", Value = Settings.Now.Picture switch { 0 => "Sharpest", 1 => "Balanced", _ => "Light on the Wi-Fi" }, Key = "pic" }, () => { Settings.Now.Picture = (Settings.Now.Picture + 1) % 3; Settings.Save(); });
        _r.Add(new RowLook { Glyph = "\uE962", Hue = Hue.Green, Title = "Pointer speed", Sub = "For the left stick", Value = Settings.Now.PointerSpeed switch { < 0.9f => "Slow", > 1.1f => "Fast", _ => "Normal" }, Key = "speed" }, () => { Settings.Now.PointerSpeed = Settings.Now.PointerSpeed switch { < 0.9f => 1, > 1.1f => 0.6f, _ => 1.6f }; Settings.Save(); });
        _r.Draw(g, u, new RectangleF(a.X, a.Y + 270 * u, 900 * u, a.Height - 270 * u), rowH: 100);
    }
    void DrawLive(Graphics g, float u, RectangleF a)
    {
        var L = Theme.L; var r = Where(); var clip = g.VisibleClipBounds; bool only = clip.X >= r.X - 1 && clip.Right <= r.Right + 1 && clip.Width < a.Width - 2;
        if (!only) g.Clear(Theme.Mix(L.Ink, Color.Black, 0.5f));
        if (_pic.Any) _pic.Put(g, r); else { g.SetClip(r); g.Clear(Color.Black); g.ResetClip(); Kit.Loading(g, u, r, "Starting…", M); }
        if (_control && !_mouse && !Kit.Mouse && Pads.Now.Any)
        {
            float x = r.X + _cx * r.Width, y = r.Y + _cy * r.Height, d = (_down ? 17 : 22) * u; Theme.Dot_(g, x, y, d + 4 * u, Color.FromArgb(110, 0, 0, 0)); Theme.Dot_(g, x, y, d, Color.FromArgb(_down ? 235 : 170, L.Lit)); Theme.Dot_(g, x, y, d * 0.55f, L.GoDeep);
        }
        if (only) return;
        // the guide sits beside the picture, or fades away when there's no room
        float left = r.X - 60 * u; bool side = left > 330 * u;
        var items = _control ? new (string, string)[] { ("A", "Tap, hold to swipe"), ("B", "Back"), ("Y", "Phone's home"), ("X", "Type"), ("LB", "Open apps"), ("RB", "Notifications"), ("Menu", "Close") } : new[] { ("Menu", "Close") };
        if (Kit.Keys) items = _control ? new[] { ("B", "Back"), ("Menu", "Close") } : new[] { ("Menu", "Close") };
        if (side)
        {
            float y = a.Bottom - 70 * u - (items.Length - 1) * 62 * u; foreach (var (b, t) in items) { Kit.PromptsAt(g, u, 48 * u, y, 42, 26, 30, (b, t)); y += 62 * u; }
            Theme.Line(g, _with?.Name ?? "", Theme.H(40 * u), L.Text, new RectangleF(48 * u, 40 * u, left - 48 * u, 56 * u)); Theme.Line(g, _rate, Theme.T(24 * u), L.Mist, new RectangleF(48 * u, 98 * u, left - 48 * u, 36 * u));
            if (!_control) Theme.Para(g, "To tap and type from here, allow Control from the PC in the app on the phone.", Theme.T(26 * u), L.Mist, new RectangleF(48 * u, 160 * u, left - 70 * u, 300 * u));
        }
        else if (Environment.TickCount64 - _shown < 5000) { using var sh = new SolidBrush(Color.FromArgb(190, 0, 0, 0)); g.FillRectangle(sh, 0, a.Bottom - 96 * u, a.Width, 96 * u); Kit.PromptsAt(g, u, 48 * u, a.Bottom - 48 * u, 40, 25, 34, items.Select(i => (i.Item1, (string?)i.Item2)).ToArray()); }
    }

    // ------------------------------------------------------------------ touching

    void Touch(string a, float x, float y) { if (_control) _with?.Send("touch", ("a", a), ("x", Math.Round(x, 4)), ("y", Math.Round(y, 4))); }
    void Press(string k) { if (_control) _with?.Send("nav", ("k", k)); else F.Toast("Allow Control from the PC on the phone first"); }

    /// <summary>Sixty times a second while it's on: the left stick moves the pointer, A is the finger, the right stick scrolls.</summary>
    void Sticks()
    {
        long now = Environment.TickCount64; float dt = Math.Clamp((now - _last) / 1000f, 0, 0.05f); _last = now;
        if (now - _rateAt > 1000) { float s = Math.Max(1, now - _rateAt) / 1000f; _rateAt = now; int n = Interlocked.Exchange(ref _frames, 0); long b = Interlocked.Exchange(ref _bytes, 0); _rate = $"{n / s:0} pictures a second, {b * 8 / s / 1e6:0.0} Mbit/s"; if (Front) F.Invalidate(new Rectangle(0, 0, Where().X, (int)(150 * U))); }
        if (!Front || !Pads.Active) { LetGo(); return; }
        var p = Pads.Now; if (!p.Any || !_control || _mouse) return; var r = Where(); float ox = _cx, oy = _cy;
        static float Curve(float v) => Math.Sign(v) * v * v * (0.55f + 0.45f * Math.Abs(v)); float px = 1500 * U * Settings.Now.PointerSpeed * dt;
        _cx = Math.Clamp(_cx + Curve(p.LX) * px / r.Width, 0, 1); _cy = Math.Clamp(_cy - Curve(p.LY) * px / r.Height, 0, 1);
        bool moved = ox != _cx || oy != _cy;
        if (p.A && !_down && now - _shown > 400) { _down = true; Touch("down", _cx, _cy); moved = true; } else if (!p.A && _down) { _down = false; Touch("up", _cx, _cy); moved = true; } else if (_down && moved) Touch("move", _cx, _cy);
        if (Math.Abs(p.RY) > 0.3f && !_down && now - _scrollAt > 150) { _scrollAt = now; _with?.Send("nav", ("k", "scroll"), ("x", _cx), ("y", _cy), ("by", Math.Round(p.RY * 0.22f, 3))); }
        if (moved) { Kit.Keys = false; float m = 40 * U; foreach (var (x, y) in new[] { (ox, oy), (_cx, _cy) }) F.Invalidate(Rectangle.Intersect(r, Rectangle.Round(new RectangleF(r.X + x * r.Width - m, r.Y + y * r.Height - m, m * 2, m * 2)))); }
    }
    /// <summary>Lifts the finger, so nothing stays pressed on the phone when the window loses the controller.</summary>
    public void LetGo() { if (_down || _mouse) { _down = _mouse = false; Touch("up", _cx, _cy); } }

    public override void Nav(NavKey k)
    {
        if (!Live) { if (k == NavKey.Up) _r?.Step(-1); else if (k == NavKey.Down) _r?.Step(1); else if (k == NavKey.A && !_asking && P is { On: true }) _r?.Go(); return; }
        switch (k)
        {
            case NavKey.B: Press("back"); break; case NavKey.Y: Press("home"); break; case NavKey.LB: Press("recents"); break; case NavKey.RB: Press("shade"); break;
            case NavKey.X: if (_control && _with is { } to) F.Type("Type on the phone", "", t => { if (t.Length > 0) to.Send("type", ("text", t), ("erase", 0), ("enter", false)); }); break;
            case NavKey.Menu: Stop(); break; case NavKey.View: Settings.Now.FullScreen = !F.IsFull; F.Full(!F.IsFull); Settings.Save(); break;
            case NavKey.Up: case NavKey.Down: _with?.Send("nav", ("k", "scroll"), ("x", 0.5), ("y", 0.5), ("by", k == NavKey.Up ? 0.3 : -0.3)); break;
            case NavKey.Left: case NavKey.Right: float x = k == NavKey.Left ? 0.25f : 0.75f; Touch("down", x, 0.5f); Touch("move", 1 - x, 0.5f); Touch("up", 1 - x, 0.5f); break;
        }
    }
    public override bool Back() { if (!_asking) return false; _run++; _asking = false; _why = ""; return true; }
    public override (string, string?)[] Prompts() => new[] { ("A", P is { On: true } && !_asking ? "Choose" : null), ("LB RB", "Tabs"), ("B", (string?)(_asking ? "Stop waiting" : "Close")) };
    public override void Click(PointF p) { if (!Live && !_asking && _r != null && _r.Hit(p)) _r.Go(); }

    /// <summary>phase: 0 pressed, 1 moved, 2 let go. True when the phone's screen took it.</summary>
    public bool Mouse(MouseEventArgs e, int phase)
    {
        if (!Live) return false; var r = Where(); float x = (e.X - r.X) / (float)r.Width, y = (e.Y - r.Y) / (float)r.Height;
        if (phase == 0)
        {
            if (e.Button == MouseButtons.Right || e.Button == MouseButtons.XButton1) { Press("back"); return true; } if (e.Button == MouseButtons.Middle) { Press("home"); return true; }
            if (e.Button != MouseButtons.Left || !r.Contains(e.Location)) return e.Button == MouseButtons.Left; if (!_control) { F.Toast("Allow Control from the PC on the phone first"); return true; } _mouse = true; _sx = _cx = x; _sy = _cy = y; Touch("down", x, y); return true;
        }
        if (!_mouse) return false; x = Math.Clamp(x, 0, 1); y = Math.Clamp(y, 0, 1);
        if (phase == 1) { if (Math.Abs(x - _sx) + Math.Abs(y - _sy) > 0.004f) { _sx = _cx = x; _sy = _cy = y; Touch("move", x, y); } } else if (e.Button == MouseButtons.Left) { _mouse = false; _cx = x; _cy = y; Touch("up", x, y); } else return false;
        return true;
    }
    public void Scroll(MouseEventArgs e) { var r = Where(); long now = Environment.TickCount64; if (now - _scrollAt < 90 || !_control) return; _scrollAt = now; _with?.Send("nav", ("k", "scroll"), ("x", Math.Clamp((e.X - r.X) / (float)r.Width, 0, 1)), ("y", Math.Clamp((e.Y - r.Y) / (float)r.Height, 0, 1)), ("by", e.Delta > 0 ? 0.25 : -0.25)); }
    /// <summary>A key on the keyboard while the picture is on. Letters come through <see cref="Char"/>.</summary>
    public bool Key(KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.F1: case Keys.Apps: Stop(); return true; case Keys.Escape: Press("back"); return true; case Keys.Home: Press("home"); return true; case Keys.F2: case Keys.PageUp: case Keys.PageDown: return false;
            case Keys.Up: case Keys.Down: case Keys.Left: case Keys.Right: Nav(e.KeyCode switch { Keys.Up => NavKey.Up, Keys.Down => NavKey.Down, Keys.Left => NavKey.Left, _ => NavKey.Right }); return true;
            case Keys.V when e.Control: if (Clips.Text() is { } t) _with?.Send("type", ("text", t.Length > 5000 ? t[..5000] : t), ("erase", 0), ("enter", false)); e.SuppressKeyPress = true; return true;
        }
        return !e.Control;
    }
    char _half;
    public void Char(char c)
    {
        if (!_control || c == 27) return;
        if (char.IsHighSurrogate(c)) { _half = c; return; } // half an emoji: the other half comes next
        if (char.IsLowSurrogate(c)) { if (_half != 0) _with?.Send("type", ("text", new string(new[] { _half, c })), ("erase", 0), ("enter", false)); _half = '\0'; return; }
        if (c == '\b') _with?.Send("type", ("text", ""), ("erase", 1), ("enter", false)); else if (c == '\r') _with?.Send("type", ("text", ""), ("erase", 0), ("enter", true)); else if (!char.IsControl(c)) _with?.Send("type", ("text", c.ToString()), ("erase", 0), ("enter", false));
    }
}
