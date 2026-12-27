using SC2Switcher.Controller;

namespace SC2Switcher.UI;

/// <summary>Marks a screen that reads the keyboard itself: arrow keys and Enter aren't turned into controller navigation.</summary>
public interface IRawKeys { }

/// <summary>
/// Button setup for a generic controller: asks for each button, stick and trigger in turn and saves what the pad sends
/// for its model (VID:PID), so every pad of that model works the same afterwards. Works with only that controller
/// (press a button you've already set to skip one) or with a keyboard (Enter skips, Backspace goes back, Esc cancels).
/// While it's open the controller input doesn't drive anything else.
/// </summary>
internal sealed class ControllerSetupScreen : Form, INavigable, IOverlayNav, IRawKeys
{
    static readonly (string key, string prompt, string hint, string part)[] Steps =
    {
        ("A", "Press the bottom button", "Usually marked A or Cross", "A"),
        ("B", "Press the right button", "Usually marked B or Circle", "B"),
        ("X", "Press the left button", "Usually marked X or Square", "X"),
        ("Y", "Press the top button", "Usually marked Y or Triangle", "Y"),
        ("Up", "Press up on the D-pad", "", "Up"),
        ("Down", "Press down on the D-pad", "", "Down"),
        ("Left", "Press left on the D-pad", "", "Left"),
        ("Right", "Press right on the D-pad", "", "Right"),
        ("LB", "Press the left bumper", "Usually marked LB or L1", "LB"),
        ("RB", "Press the right bumper", "Usually marked RB or R1", "RB"),
        ("LT", "Pull the left trigger", "All the way, then let go", "LT"),
        ("RT", "Pull the right trigger", "All the way, then let go", "RT"),
        ("Back", "Press the small left button", "Usually View, Select, Share or Back", "View"),
        ("Start", "Press the small right button", "Usually Menu, Start or Options", "Menu"),
        ("Home", "Press the Home button", "In the middle, sometimes with a logo", "Steam"),
        ("L3", "Click the left stick in", "Push it straight down", "L3"),
        ("R3", "Click the right stick in", "Push it straight down", "R3"),
        ("LX", "Push the left stick to the right", "All the way, then let go", "L3"),
        ("LY", "Push the left stick up", "All the way, then let go", "L3"),
        ("RX", "Push the right stick to the right", "All the way, then let go", "R3"),
        ("RY", "Push the right stick up", "All the way, then let go", "R3"),
    };
    static bool IsStick(string k) => k is "LX" or "LY" or "RX" or "RY";

    readonly Engine _engine;
    readonly GenericHidPad _pad;
    readonly Dictionary<string, string> _map = new();
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
    int _step;
    bool _armed;
    readonly SetupInput _input = new();
    GenericHidPad.Raw? _rest;
    string _flash = "";
    long _flashUntil;
    float _u = 1;
    readonly Motion M;
    long _lastProgress = Environment.TickCount64;
    readonly Dictionary<IPad, TritonButtons> _otherPrev = new();
    const int GiveUpMs = 60_000;   // nothing from the controller for a minute: give up, so nobody is stuck here

    /// <summary>
    /// Report a problem: record what each button sends, for the report, and change nothing. Called once at the end
    /// with the inputs (fix notation: b1, h0, a48+), or with null when it's cancelled.
    /// </summary>
    public Action<Dictionary<string, string>?>? Recorded;
    bool _recordedSent;

    public bool NavOpen => Visible;
    public void Nav(NavKey key) { }   // the controller is being set up: its presses are read raw

    public ControllerSetupScreen(Engine engine, GenericHidPad pad)
    {
        _engine = engine; _pad = pad;
        M = new Motion(this);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = Screen.PrimaryScreen!.Bounds;
        BackColor = Theme.Bg;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Opaque, true);
        Text = "Set up a controller"; Icon = Theme.AppIcon(new Size(32, 32));
        KeyPreview = true;
        TopMost = true;
        ShowInTaskbar = false;
        _timer.Tick += (_, _) => Tick();
    }

    public void Begin()
    {
        _engine.PausedInput += OnOtherPad;
        _engine.InputPaused = true;
        _engine.PushNav(this);
        Show(); Activate();
        _timer.Start();
        Program.Trace("controller setup: started for " + _pad.ModelKey);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _timer.Stop();
        _engine.PausedInput -= OnOtherPad;
        _engine.InputPaused = false;
        _engine.PopNav(this);
        if (Recorded != null && !_recordedSent) { _recordedSent = true; Recorded(null); }
        base.OnFormClosed(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { Program.Trace("controller setup: cancelled"); Close(); }
        else if (e.KeyCode == Keys.Enter) Next(null);
        else if (e.KeyCode == Keys.Back && _step > 0) { _lastProgress = Environment.TickCount64; _step--; _map.Remove(Steps[_step].key); _armed = false; Invalidate(); }
        e.Handled = true;
    }

    /// <summary>B or Home on any other controller cancels the setup (reader thread).</summary>
    void OnOtherPad(IPad dev, TritonState s)
    {
        if (ReferenceEquals(dev, _pad)) return;
        TritonButtons prev;
        lock (_otherPrev) { _otherPrev.TryGetValue(dev, out prev); _otherPrev[dev] = s.Buttons; }
        var down = s.Buttons & ~prev;
        if ((down & (TritonButtons.B | TritonButtons.Steam)) != 0)
            try { BeginInvoke(() => { if (!IsDisposed) { Program.Trace("controller setup: cancelled from another controller"); Close(); } }); } catch { }
    }

    void Tick()
    {
        if (_step < Steps.Length && Environment.TickCount64 - _lastProgress > GiveUpMs)
        {
            Program.Trace("controller setup: nothing pressed for a minute; cancelled");
            Close();
            return;
        }
        var raw = _pad.LastRaw;
        if (raw == null || _step >= Steps.Length) return;
        if (!_armed)
        {
            // Wait until everything is let go, then remember the resting position (some triggers rest at -1).
            if (raw.Buttons.Count == 0 && raw.Hat < 0 && (_rest == null || raw.Axes.All(a => !_rest.Axes.TryGetValue(a.Key, out var r) || Math.Abs(a.Value - r) < 0.25)))
            { _rest = raw; _armed = true; }
            else if (_rest == null && raw.Buttons.Count == 0 && raw.Hat < 0) { _rest = raw; _armed = true; }
            return;
        }
        string key = Steps[_step].key;
        string? button = null, axis = null;
        var newButton = raw.Buttons.FirstOrDefault(b => !_rest!.Buttons.Contains(b));
        if (newButton != 0) button = "b" + newButton;
        else if (raw.Hat >= 0) button = "h" + raw.Hat;
        if (button == null || key is "LT" or "RT")
        {
            foreach (var (u, v) in raw.Axes)
            {
                double r = _rest!.Axes.TryGetValue(u, out var rr) ? rr : 0, d = v - r;
                if (Math.Abs(d) < 0.6) continue;
                string sign = d > 0 ? "+" : "-";
                axis = IsStick(key) ? $"a{u}{sign}" : $"a{u}{sign}@{r.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}";
                break;
            }
        }
        if (_input.Take(key, button, axis, Environment.TickCount64) is not { } src) return;
        _armed = false;
        // A stick needs a stick: a button or the D-pad there means "skip this one".
        if (IsStick(key) && !src.StartsWith("a")) { Next(null); return; }
        // The same input again (outside the sticks) means "skip this one".
        string bare(string x) => x.Split('@')[0];
        if (!IsStick(key) && _map.Values.Any(v => bare(v) == bare(src))) { Next(null); return; }
        Next(src);
    }

    void Next(string? src)
    {
        if (_step >= Steps.Length) return;
        _lastProgress = Environment.TickCount64;
        var key = Steps[_step].key;
        if (src != null) _map[key] = src; else _map.Remove(key);
        _flash = src != null ? "Got it" : "Skipped";
        _flashUntil = Environment.TickCount64 + 700;
        _step++;
        _armed = false;
        if (_step >= Steps.Length) Finish();
        Invalidate();
    }

    void Finish()
    {
        if (Recorded != null)
        {
            _recordedSent = true;
            Program.Trace($"controller setup: recorded {_map.Count} inputs for a report");
            Recorded(new Dictionary<string, string>(_map));
            _timer.Stop();
            var rt = new System.Windows.Forms.Timer { Interval = 1400 };
            rt.Tick += (_, _) => { rt.Dispose(); Close(); };
            rt.Start();
            return;
        }
        var c = _engine.Config;
        // A new dictionary, swapped in whole: the controller's reader thread reads the old one meanwhile.
        c.PadMaps.TryGetValue(_pad.ModelKey, out var before);
        var saved = SetupInput.Saved(_map, before);
        c.PadMaps = new Dictionary<string, Dictionary<string, string>>(c.PadMaps) { [_pad.ModelKey] = saved };
        c.Save();
        try { ControllerFix.ButtonsSetUp(_pad.ModelKey, saved); } catch { }
        Program.Trace($"controller setup: saved {_map.Count} inputs for {_pad.ModelKey}");
        _timer.Stop();
        var t = new System.Windows.Forms.Timer { Interval = 1400 };
        t.Tick += (_, _) => { t.Dispose(); Close(); };
        t.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Theme.Setup(g);
        float u = _u = Kit.Unit(ClientSize); float w = ClientSize.Width, h = ClientSize.Height;
        Backdrop.Draw(g, ClientSize, _engine.Config.HomeWallpaper, M.Still);
        M.Begin();
        Kit.Header(g, u, w, Recorded != null ? "Show what each button does" : "Set up a new controller", null, _pad?.Name);
        bool done = _step >= Steps.Length, flash = Environment.TickCount64 < _flashUntil;
        var step = Steps[Math.Min(_step, Steps.Length - 1)]; string? last = _step > 0 ? Steps[_step - 1].part : null;
        // amber: this one next. Green: got it. When it's finished the whole controller lights up.
        float pulse = M.Still ? .8f : .45f + .35f * MathF.Sin(Environment.TickCount64 / 160f);
        var box = PadArt.Box(w / 2 - 430 * u, 200 * u, 860 * u);
        if (done) PadArt.Draw(g, box, _ => 1);
        else if (flash && last != null) PadArt.Draw(g, box, k => k == last ? 1 : 0, _flash == "Skipped" ? Theme.L.Mist : Theme.L.Go);
        else PadArt.Draw(g, box, k => k == step.part ? pulse : 0, Theme.Warn);
        string head = done ? "All set" : flash ? _flash : step.prompt;
        string sub = done ? Recorded != null ? "It's in your report. Nothing was changed." : "Every controller of this model works this way from now on." : flash ? "" : !_armed ? "Let go of everything first" : step.hint;
        Theme.Line(g, head, Theme.H(80 * u), done || flash && _flash != "Skipped" ? Theme.L.Go : Theme.L.Text, new RectangleF(0, 742 * u, w, 100 * u), 0);
        if (sub.Length > 0) Theme.Line(g, sub, Theme.T(32 * u), Theme.L.Mist, new RectangleF(0, 846 * u, w, 48 * u), 0);
        float to = M.To("bar", _step / (float)Steps.Length, 240);
        Kit.Slider(g, new RectangleF(w / 2 - 300 * u, 926 * u, 600 * u, 14 * u), to, 0, false);
        if (!done) Theme.Line(g, "No such button? Press one you've already set to skip it. On a keyboard, Enter skips, Backspace goes back and Esc cancels.", Theme.T(26 * u), Theme.L.Mist, new RectangleF(96 * u, h - 90 * u, w - 192 * u, 48 * u), 0);
        if (!done) M.Keep(); // the next button pulses
        M.End();
    }

    /// <summary>For checking the look.</summary>
    public static void Render(Engine engine, string file)
    {
        using var s = new ControllerSetupScreen(engine, null!); s.Bounds = new Rectangle(0, 0, 1920, 1080); s.M.Still = true; s._armed = true; s._step = 8;
        using var bmp = new Bitmap(1920, 1080);
        using (var g = Graphics.FromImage(bmp)) s.OnPaint(new PaintEventArgs(g, new Rectangle(0, 0, 1920, 1080)));
        bmp.Save(file);
    }
}
