using SC2Switcher.Controller;

namespace SC2Switcher.UI;

/// <summary>
/// The screen for "Fix controller" and "Report a problem": choices on the left and a drawing of the controller on the right
/// that lights up with whatever you press, so you can see at once if a fix helped. Works with a controller, the keyboard
/// (arrows, Enter, Esc) and the mouse, because it has to be usable when the controller isn't.
/// </summary>
internal sealed class HelpMenu : ScreenForm, IOverlayNav, ITestsButtons
{
    public sealed class Item
    {
        public string Glyph = "", Title = "", Sub = "";
        public Hue Hue = Hue.Blue;
        public Action? Run;
        public bool Header;
    }

    readonly Func<HelpMenu, List<Item>> _build;
    List<Item> _items = new();
    int _sel;
    readonly ListMotion _list; readonly List<(RectangleF R, int I)> _hits = new();
    /// <summary>What the last choice did, shown under the title. Set by the choices.</summary>
    public string Status = "";
    public Color? StatusColor;

    // what the controller is doing, for the drawing
    readonly System.Windows.Forms.Timer _live = new() { Interval = 33 };
    TritonState _state; string? _worked; long _workedAt;

    /// <summary>What the controller may do here. Pressing: it's asked for button presses, so none of them work the menu.
    /// Holding: a fix is being tried, so presses are for testing and only holding A chooses.</summary>
    public enum Testing { No, Pressing, Holding }
    volatile Testing _testing;
    /// <summary>Something is running: nothing else can be chosen until it's done.</summary>
    public bool Busy { get => _busy; set { _busy = value; if (!value) _worked = null; } }   // what worked before a fix says nothing about after it
    volatile bool _busy;
    /// <summary>The highlight went to another choice.</summary>
    public Action<HelpMenu>? Moved;
    const int HoldMs = 900, QuietMs = 700;
    readonly object _testLock = new();
    TritonButtons _before; bool _settling, _letGo; long _pressedAt, _holdFrom = -1;
    const TritonButtons Dpad = TritonButtons.DpadUp | TritonButtons.DpadDown | TritonButtons.DpadLeft | TritonButtons.DpadRight;
    const TritonButtons Touch = TritonButtons.LeftStickTouch | TritonButtons.RightStickTouch | TritonButtons.LeftGripTouch |
                                TritonButtons.RightGripTouch | TritonButtons.LeftPadTouch | TritonButtons.RightPadTouch;

    /// <summary>Starts or ends a test. When one ends the highlight goes to the first choice, and presses still under way are ignored
    /// until there has been a short pause.</summary>
    public void SetTesting(Testing t)
    {
        lock (_testLock)
        {
            if (t == Testing.No && _testing != Testing.No) { _settling = true; _pressedAt = Environment.TickCount64; }
            _testing = t; _holdFrom = -1; _letGo = false;
        }
        if (t == Testing.Holding) _worked = null;
        Rebuild();
        _sel = First(); Invalidate();
    }

    public bool TestingNow { get { lock (_testLock) return _testing != Testing.No || _settling; } }

    /// <summary>Every controller state while this screen is open (reader thread).</summary>
    public void Test(ref TritonState s)
    {
        lock (_testLock)
        {
            long now = Environment.TickCount64;
            var buttons = s.Buttons & ~Touch;
            if ((buttons & ~_before) != 0) _pressedAt = now;
            _before = buttons;
            if (_testing == Testing.No && _settling && now - _pressedAt >= QuietMs) _settling = false;
            if (_testing == Testing.No && !_settling) return;
            if (_testing == Testing.Holding)
            {
                bool a = s.Has(TritonButtons.A);
                if (!a) { _letGo = true; _holdFrom = -1; }
                else if (_letGo && _holdFrom < 0) _holdFrom = now;   // not the press that started the trial
                s.Buttons &= Dpad;
            }
            else { s.Buttons = 0; s.LeftX = s.LeftY = 0; }
        }
    }

    /// <summary>A held long enough? Checked on a timer, because some controllers only report changes.</summary>
    void CheckHold()
    {
        lock (_testLock)
        {
            if (_testing != Testing.Holding || _holdFrom < 0 || Environment.TickCount64 - _holdFrom < HoldMs) return;
            _holdFrom = -1; _letGo = false;
        }
        Nav(NavKey.A);
    }

    public HelpMenu(Engine engine, string title, Func<HelpMenu, List<Item>> build) : base(engine, title)
    {
        _build = build; _list = new ListMotion(M, "help");
        TopMost = true;
        _live.Tick += (_, _) => Look();
    }

    public void Open()
    {
        _sel = 0; _worked = null; _list.Reset();
        Rebuild();
        _sel = First();
        OpenScreen();
        _state = _engine.LastState;
        _live.Start();
    }

    public override void CloseScreen() { _live.Stop(); base.CloseScreen(); }
    public new void Close() => CloseScreen();

    void Look()
    {
        CheckHold();
        var s = _engine.LastState;
        bool changed = false;
        foreach (var k in PadArt.Parts.Keys)
        {
            float a = PadArt.Pressed(_state, k), b = PadArt.Pressed(s, k);
            if (Math.Abs(a - b) > 0.02f) changed = true;
            if (b > 0.6f && a <= 0.6f) { _worked = k; _workedAt = Environment.TickCount64; }
        }
        if (!changed) return;
        _state = s; Invalidate();
    }

    /// <summary>Builds the choices again (after one ran), keeping the selection where it was if it can.</summary>
    public void Rebuild()
    {
        var keep = _sel >= 0 && _sel < _items.Count ? _items[_sel].Title : null;
        _items = _build(this);
        int i = _items.FindIndex(x => !x.Header && x.Title == keep);
        _sel = i >= 0 ? i : Math.Min(_sel, _items.Count - 1);
        if (_sel < 0 || _items[_sel].Header) _sel = First();
        Invalidate();
    }

    int First() => Math.Max(0, _items.FindIndex(x => !x.Header));

    public override void Nav(NavKey key)
    {
        switch (key)
        {
            case NavKey.Up: Move(-1); break;
            case NavKey.Down: Move(1); break;
            case NavKey.A: if (!Busy && _sel < _items.Count) { _engine.Haptic(); _items[_sel].Run?.Invoke(); } break;
            case NavKey.B: CloseScreen(); break;
        }
    }

    void Move(int d)
    {
        int n = Kit.Step(_sel, d, _items.Count, i => !_items[i].Header);
        if (n == _sel) return;
        _sel = n; _engine.Haptic(); Invalidate();
        Moved?.Invoke(this);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (Busy) return;
        foreach (var (r, i) in _hits) if (r.Contains(e.Location) && !_items[i].Header)
            {
                if (i != _sel) { _sel = i; Moved?.Invoke(this); }
                Invalidate(); _items[i].Run?.Invoke(); return;
            }
    }
    protected override void OnMouseWheel(MouseEventArgs e) => Move(e.Delta > 0 ? -1 : 1);

    protected override void Draw(Graphics g, float u)
    {
        Kit.Header(g, u, Width, Text, _engine);
        // Long advice (such as an answer to a report) gets the room it needs, and the list starts below it.
        var sf = Theme.T(28 * u);
        float tall = Math.Clamp(Theme.Tall(g, Status, sf, 900 * u) + 4 * u, 82 * u, Height * 0.45f), top = 146 * u + tall + 16 * u;
        Theme.Para(g, Status, sf, StatusColor ?? Theme.L.Mist, new RectangleF(96 * u, 146 * u, 900 * u, tall));
        var rows = _items.Select(it => it.Header ? new RowLook { Header = it.Title } : new RowLook { Title = it.Title, Sub = it.Sub, Glyph = it.Glyph, Hue = it.Hue, Key = it.Title }).ToList();
        Kit.List(g, u, _list, M, new RectangleF(70 * u, top, 930 * u, Height - 126 * u - top), rows, _sel, _hits, 90, 16);

        float px = 1090 * u, pw = 740 * u, ty = 280 * u + pw / 1.7f + 60 * u;
        var st = _state;
        PadArt.Draw(g, PadArt.Box(px, 280 * u, pw), k => PadArt.Pressed(st, k));
        bool there = _engine.Connected;
        string head = _worked != null ? $"{PadArt.NameOf(_worked)} works" : there ? "Waiting for a button" : "No controller found";
        string sub = _worked != null || there ? "Every button you press lights up here" : "Plug it in or turn it on, or use the arrow keys and Enter";
        Theme.Line(g, head, Theme.H(50 * u), _worked != null ? Theme.L.Go : Theme.L.Text, new RectangleF(px, ty, pw, 64 * u), 0);
        Theme.Line(g, sub, Theme.T(27 * u), Theme.L.Mist, new RectangleF(px - 40 * u, ty + 68 * u, pw + 80 * u, 40 * u), 0);
        if (Kit.Keys || _testing == Testing.No) Kit.Prompts(g, u, 96 * u, Height - 66 * u, ("A", "Select"), ("B", "Close"));
        else if (_testing == Testing.Holding) Kit.Prompts(g, u, 96 * u, Height - 66 * u, ("A", "Hold to choose"));
    }

    /// <summary>For pictures: the menu as it would look, drawn to a file.</summary>
    public void RenderTo(string file, int sel, bool pressed = false)
    {
        _items = _build(this); _sel = Math.Clamp(sel, 0, _items.Count - 1); if (_items[_sel].Header) _sel = First();
        if (pressed) { _state.Buttons = TritonButtons.LB; _worked = "LB"; }
        Shot(file);
    }
}
