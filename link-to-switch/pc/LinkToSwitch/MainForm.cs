using LinkToSwitch.UI;

namespace LinkToSwitch;

/// <summary>One tab's screen.</summary>
internal abstract class Page
{
    public MainForm F = null!;
    public abstract string Glyph { get; }
    public abstract string Title { get; }
    protected float U => F.U;
    protected Motion M => F.M;
    protected Phone? P => Hub.Phone;
    /// <summary>Draws in the space between the tabs and the button guide.</summary>
    public abstract void Draw(Graphics g, float u, RectangleF a);
    public abstract void Nav(NavKey k);
    public abstract (string, string?)[] Prompts();
    public virtual void Shown() { } public virtual void Hidden() { }
    public virtual void Click(PointF p) { }
    public virtual void Wheel(int d) { Nav(d > 0 ? NavKey.Up : NavKey.Down); }
    /// <summary>True when B did something here (a chat was closed), so the window stays.</summary>
    public virtual bool Back() => false;
    /// <summary>The page fills the whole window: no tabs, no guide.</summary>
    public virtual bool Whole => false;
    /// <summary>The phone or its data changed.</summary>
    public virtual void News(string what) { }
    /// <summary>LB and RB belong to the page now.</summary>
    public virtual bool KeepsBumpers => false;
}

/// <summary>Something on top of the page that has the buttons to itself.</summary>
internal abstract class Overlay
{
    public MainForm F = null!; protected Motion M => F.M;
    public abstract void Draw(Graphics g, float u, SizeF s);
    public abstract void Nav(NavKey k);
    public virtual void Click(PointF p) { } public virtual void Wheel(int d) => Nav(d > 0 ? NavKey.Up : NavKey.Down);
    public virtual void Closed() { }
    public virtual void News(string what) { }
    public virtual bool Whole => false;
    /// <summary>A typed letter, when no keyboard is open.</summary>
    public virtual void Char(char c) { }
    /// <summary>Plus and minus are letters here, not the triggers.</summary>
    public virtual bool Types => false;
}

/// <summary>A list with one lit row, made of the same parts everywhere.</summary>
internal sealed class Rows
{
    public List<RowLook> L = new(); public List<Action?> Do = new(); int _sel; string? _was;
    public int Sel { get => _sel; set { _sel = value; _was = null; } }
    readonly ListMotion _m; readonly Motion _mo; readonly List<(RectangleF R, int I)> _hits = new();
    public Rows(Motion m, string key) { _mo = m; _m = new ListMotion(m, key); }
    /// <summary>Empties the list to fill it again. The picked row stays picked when it comes back in another place.</summary>
    public void Clear() { if (L.Count > 0) _was = KeyNow; L.Clear(); Do.Clear(); }
    public void Add(RowLook r, Action? go = null) { L.Add(r); Do.Add(go); }
    public void Head(string t) => Add(new RowLook { Header = t });
    bool Ok(int i) => i >= 0 && i < L.Count && L[i].Header == null;
    public bool Any => L.Any(r => r.Header == null);
    /// <summary>Keeps the picked row valid after the list changed.</summary>
    public void Fix() { if (L.Count == 0) { Sel = 0; return; } if (_was is { Length: > 0 } was && KeyNow != was && L.FindIndex(r => r.Header == null && (r.Key ?? r.Title) == was) is >= 0 and var at) Sel = at; Sel = Math.Clamp(Sel, 0, L.Count - 1); if (!Ok(Sel)) { int n = Enumerable.Range(Sel, L.Count - Sel).Concat(Enumerable.Range(0, Sel).Reverse()).FirstOrDefault(Ok, Sel); Sel = n; } }
    public void Step(int d) { Fix(); if (Any) Sel = ListStep.Step(Sel, d, L.Count, Ok); }
    public void Go() { Fix(); if (Any && !L[Sel].Dim) Do[Sel]?.Invoke(); }
    public string KeyNow => Ok(Sel) ? L[Sel].Key ?? L[Sel].Title : "";
    public void Draw(Graphics g, float u, RectangleF v, bool focus = true, float rowH = 84, float pull = 22, float knob = 56) { Fix(); Kit.List(g, u, _m, _mo, v, L, Sel, _hits, rowH, pull, focus, knob); }
    /// <summary>Picks the row at a point; true when there was one.</summary>
    public bool Hit(PointF p) { foreach (var (r, i) in _hits) if (r.Contains(p) && Ok(i)) { Sel = i; return true; } return false; }
    public void Top() { Sel = 0; _m.Reset(); }
}

/// <summary>The window: tabs along the top, one page, the button guide, and whatever is asking something on top.</summary>
internal sealed class MainForm : Form
{
    public readonly Motion M; public float U = 1;
    public readonly Page[] Pages; int _at; RectangleF[] _tabHits = Array.Empty<RectangleF>();
    readonly List<Overlay> _over = new();
    public readonly OnScreenKeyboard Keys_; Action<string>? _typed; Action? _live; string _typing = "";
    string? _toast; bool _bad; long _toastUntil; readonly System.Windows.Forms.Timer _slow = new() { Interval = 1000 }; int _minute;
    bool _dirty; bool _max; FormWindowState _was;
    public ScreenPage Screen_ = null!;

    public MainForm()
    {
        M = new Motion(this);
        Text = "Link to Switch"; Icon = Theme.AppIcon(new Size(32, 32)); BackColor = Color.Black; KeyPreview = true; AllowDrop = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Opaque | ControlStyles.ResizeRedraw, true);
        StartPosition = FormStartPosition.Manual; MinimumSize = new Size(960, 600);
        var w = Screen.PrimaryScreen!.WorkingArea; Bounds = new Rectangle(w.X + w.Width / 8, w.Y + w.Height / 8, w.Width * 3 / 4, w.Height * 3 / 4);
        Full(Settings.Now.FullScreen);
        Keys_ = new OnScreenKeyboard(() => { if (Keys_ != null) { if (Keys_.IsOpen) _live?.Invoke(); Invalidate(); } });
        Screen_ = new ScreenPage();
        Pages = new Page[] { new PhonePage(), new NoticePage(), new ChatPage(), new CallsPage(), new PhotosPage(), Screen_, new FilesPage(), new PlayPage(), new SettingsPage() };
        foreach (var p in Pages) p.F = this;
        _slow.Tick += (_, _) =>
        {
            bool d = _dirty; _dirty = false;
            if (_toast != null && Environment.TickCount64 > _toastUntil) { _toast = null; d = true; }
            if (DateTime.Now.Minute != _minute || Hub.Phone?.Media is { Running: true } && _at == 0 || Hub.Phone?.Call != null) d = true;
            Looks.Pick();
            if (d) Invalidate();
        };
        Theme.Changed += () => { M.Clear(); Invalidate(); };
        Backdrop.Ready += () => Program.Ui(Invalidate);
        Hub.Changed += () => { if (Visible) Invalidate(); };
        Hub.Say += s => { if (Visible && Pads.Active) Toast(s); else Popup.Note(s); };
        Hub.Linked += (p, on) => { Follow(); if (on && _over.LastOrDefault() is not PairView && (Settings.Now.Popups || Visible && Pads.Active)) Hub.Tell(p.Name + " is linked"); };
        Hub.Paired += d => { foreach (var o in _over.OfType<PairView>().ToList()) o.Done(d); };
        Hub.CallChanged += p => { _callAt = Environment.TickCount64; if (Rings(p) && !(Visible && Pads.Active)) Popup.Ring(p); else Popup.CallOver(p); Invalidate(); };
        Hub.NewNotice += (p, n) => { if (Settings.Now.Popups && n.Pkg.Length > 0 && !(Visible && Pads.Active && _at is 1)) Popup.Show(p, n); };
        Hub.Hey += p => { HeyPc.Ring(); Popup.Note(p.Name + " is looking for this PC"); };
        Hub.Host.ConfirmNumbers = (name, n, ct) => { var t = new TaskCompletionSource<bool>(); Program.Ui(() => { Bring(); var v = new NumbersView(name, n, t); Put(v); Hub.ToFront(Handle); ct.Register(() => Program.Ui(() => { t.TrySetResult(false); Close(v); })); }); return t.Task; };
        Pads.Pressed += (k, again) => { bool was = UI.Kit.Keys; UI.Kit.Keys = UI.Kit.Mouse = false; if (was) Invalidate(); _padAt = Environment.TickCount64; _padKey = k; Go(k, again); };
        Pads.Start();
        // another resolution, or the TV went on: a full screen window fills the new one
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => Program.Ui(() => { if (_max && WindowState == FormWindowState.Normal) { Bounds = Screen.FromRectangle(Bounds).Bounds; M.Clear(); Invalidate(); } });
        FormClosing += (_, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Away(); } };
        Follow();
    }

    Phone? _followed; bool _on;
    /// <summary>Listens to the phone the screens are about, and tells the pages when that's another one.</summary>
    public void Follow()
    {
        var p = Hub.Phone; bool on = p is { On: true };
        if (!ReferenceEquals(p, _followed)) { if (_followed != null) _followed.Changed -= News; _followed = p; if (p != null) p.Changed += News; News("all"); }
        else if (on != _on) News("all");
        _on = on;
    }
    void News(string what) { if (what == "contacts") Pics.Forget("face"); foreach (var p in Pages) p.News(what); foreach (var o in _over.ToList()) o.News(what); Invalidate(); }

    // ------------------------------------------------------------------ the window itself

    public void Full(bool on)
    {
        if (on == _max) return; _max = on;
        if (on) { _was = WindowState; WindowState = FormWindowState.Normal; FormBorderStyle = FormBorderStyle.None; _small = Bounds; Bounds = Screen.FromRectangle(Bounds).Bounds; }
        else { FormBorderStyle = FormBorderStyle.Sizable; if (_small.Width > 0) Bounds = _small; WindowState = _was; }
    }
    Rectangle _small;
    public bool IsFull => _max;

    public void Bring()
    {
        if (!Visible) { M.Clear(); if (_max) Bounds = Screen.FromRectangle(Bounds).Bounds; Show(); Pages[_at].Shown(); }
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Win.Front(Handle); Activate(); _slow.Start(); Follow(); Invalidate();
        if (Hub.Phones.Count == 0 && _over.Count == 0) Pair();
    }
    /// <summary>Back to what was behind. The link stays up.</summary>
    public void Away() { Pages[_at].Hidden(); foreach (var o in _over.ToList()) Close(o); StopTyping(); Pads.Active = false; Hide(); if (!Settings.Now.MetPhone && Hub.Phones.Count > 0) { Settings.Now.MetPhone = true; Settings.Save(); Popup.Note("Link to Switch keeps running, so your phone stays linked"); } }

    /// <summary>A ringing call shows in the window while that's in front, and in the corner while it isn't.</summary>
    void CallCards() { foreach (var p in Hub.Phones.ToList()) if (Pads.Active || !Rings(p)) Popup.CallOver(p); else if (!Popup.Rings(p)) Popup.Ring(p); }

    protected override void OnActivated(EventArgs e) { base.OnActivated(e); Pads.Active = true; CallCards(); Clips.Changed(); Invalidate(); }
    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); Pads.Active = false; Screen_.LetGo(); CallCards(); }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); try { Win.AddClipboardFormatListener(Handle); } catch { } }
    protected override void WndProc(ref Message m) { if (m.Msg == 0x031D) Program.Ui(Clips.Changed); base.WndProc(ref m); }

    // ------------------------------------------------------------------ tabs and what's on top

    public int Tab => _at;
    public T Page<T>() where T : Page => Pages.OfType<T>().First();
    public void Open(int i) { i = (i + Pages.Length) % Pages.Length; if (i == _at) return; Pages[_at].Hidden(); _at = i; Pages[i].Shown(); Invalidate(); }
    public T Open<T>() where T : Page { var p = Page<T>(); Open(Array.IndexOf(Pages, p)); return p; }

    public void Put(Overlay o) { o.F = this; _over.Add(o); M.Forget("over"); Invalidate(); }
    public void Close(Overlay o) { if (_over.Remove(o)) { o.Closed(); Invalidate(); } }
    public Overlay? Top_ => _over.LastOrDefault();
    public void Pair() { if (!_over.OfType<PairView>().Any()) Put(new PairView()); }
    public void Ask(string title, string sub, string yes, Action run, string no = "Cancel") => Put(new AskView(title, sub, yes, no, run));
    public void Choose(string title, string sub, params (string Glyph, string Label, Hue Hue, Action Run)[] items) => Put(new MenuView(title, sub, items));

    public void Toast(string s, bool bad = false) { _toast = s; _bad = bad; _toastUntil = Environment.TickCount64 + 2800; Invalidate(); }

    /// <summary>Runs a request to the phone and shows what went wrong, if anything did.</summary>
    public async void Try(Func<Task> what, string? done = null)
    {
        try { await what(); if (done != null) Toast(done); } catch (Exception e) { Toast(e.Message, true); }
        Invalidate();
    }

    // ------------------------------------------------------------------ typing

    /// <summary>Opens the keyboard. live: called with every change, for boxes that show the text themselves.</summary>
    public void Type(string prompt, string text, Action<string> done, Action? live = null) { _typed = done; _live = live; _typing = prompt; Keys_.Strip = live == null; Keys_.Open(prompt, text); Invalidate(); }
    public bool Typing => Keys_.IsOpen;
    public void StopTyping() { Keys_.Close(); _typed = null; _live = null; }
    void Finish(string? s) { if (s != null) { var t = _typed; _typed = null; _live = null; Keys_.Close(); t?.Invoke(s); } else if (!Keys_.IsOpen) { _typed = null; _live = null; } Invalidate(); }

    // ------------------------------------------------------------------ buttons, keys, mouse

    long _padAt, _callAt; NavKey _padKey;
    readonly HashSet<(string, long)> _callHidden = new(); (string, long)? _callFirst;
    static (string, long) Which(Phone p) => (p.Device.Id, p.Call?.At ?? 0);
    bool Rings(Phone p) => p is { On: true, Call.State: "ringing" } && !_callHidden.Contains(Which(p));
    /// <summary>The phone whose call card is up: the one the screens are about, or else any other that rings.</summary>
    Phone? Caller => Hub.Phone is { } p && Rings(p) ? p : Hub.Phones.FirstOrDefault(Rings);
    public bool CallShown => Caller != null;
    /// <summary>Someone is typing or using the phone's screen, so a call has to wait until it's picked.</summary>
    bool Busy => Typing || Screen_.Whole && _over.Count == 0;
    /// <summary>The buttons are for the call card now.</summary>
    public bool CallTakes => Caller is { } p && (!Busy || _callFirst == Which(p));
    void PickCall() { if (Caller is not { } p) return; Screen_.LetGo(); _callFirst = Which(p); _callAt = 0; Invalidate(); }

    public void Go(NavKey k, bool again = false)
    {
        ListStep.Repeating = again; ListStep.AtEnd = false;
        bool quiet = Screen_.Live && _at == Array.IndexOf(Pages, Screen_) && _over.Count == 0 && !Typing;
        Nav(k);
        ListStep.Repeating = false;
        if (Settings.Now.Sounds && !quiet && !(again && ListStep.AtEnd)) UiSound.ForKey(k);
        Invalidate();
    }

    void Nav(NavKey k)
    {
        if (k == NavKey.View && CallShown && !CallTakes) { PickCall(); return; }
        if (CallTakes && k is NavKey.A or NavKey.X or NavKey.B)
        {
            if (Environment.TickCount64 - _callAt < 600) return; // a press meant for what was there before doesn't answer a call
            var p = Caller!;
            if (k == NavKey.B) _callHidden.Add(Which(p)); else Try(async () => await p.Ask(k == NavKey.A ? "answer" : "hangup"), k == NavKey.A ? "Answered. Talk through the phone" : "Declined");
            return;
        }
        if (CallTakes && Busy) return;
        if (Typing) { Finish(Keys_.Nav(k)); return; }
        if (_over.Count > 0) { _over[^1].Nav(k); return; }
        var pg = Pages[_at];
        if (k is NavKey.LB or NavKey.RB && !pg.KeepsBumpers) { Open(_at + (k == NavKey.LB ? -1 : 1)); return; }
        if (k == NavKey.B && !pg.Whole) { if (!pg.Back()) Away(); return; }
        pg.Nav(k);
    }

    protected override bool ProcessCmdKey(ref Message m, Keys d) { if (d is Keys.Tab or (Keys.Tab | Keys.Shift)) { UsedKeys(false); Go(d == Keys.Tab ? NavKey.RB : NavKey.LB); return true; } return base.ProcessCmdKey(ref m, d); }
    void UsedKeys(bool mouse) { if (!UI.Kit.Keys || UI.Kit.Mouse != mouse) { UI.Kit.Keys = true; UI.Kit.Mouse = mouse; Invalidate(); } }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.F11 || e.Alt && e.KeyCode == Keys.Enter) { Full(!_max); Settings.Now.FullScreen = _max; Settings.Save(); e.Handled = e.SuppressKeyPress = true; return; }
        if (e.Alt) return;
        bool call = CallTakes; if (CallShown && !call && e.KeyCode == Keys.F2) { UsedKeys(false); PickCall(); e.SuppressKeyPress = true; return; }
        if (!call && Screen_.Live && _over.Count == 0 && _at == Array.IndexOf(Pages, Screen_) && Screen_.Key(e)) { e.Handled = true; return; }
        if (!call && Typing)
        {
            if (e.Control && e.KeyCode == Keys.V) { if (Clips.Text() is { } t) { Keys_.Paste(t.Length > 5000 ? t[..5000] : t); } e.SuppressKeyPress = true; return; }
            if (e.KeyCode == Keys.Escape) { UsedKeys(false); Finish(Keys_.Nav(NavKey.B)); e.SuppressKeyPress = true; return; }
            NavKey? a = e.KeyCode switch { Keys.Up => NavKey.Up, Keys.Down => NavKey.Down, _ => null };
            int? to = e.KeyCode switch { Keys.Left => -1, Keys.Right => 1, Keys.Home => int.MinValue, Keys.End => int.MaxValue, _ => null };
            if (to is { } d) { UsedKeys(false); Keys_.Cursor(d); e.SuppressKeyPress = true; } else if (e.KeyCode == Keys.Delete) { UsedKeys(false); Keys_.Delete(); e.SuppressKeyPress = true; }
            if (a is { } ak) { Keys_.Nav(ak); e.SuppressKeyPress = true; }
            return; // letters come as key presses
        }
        if (e.Control && e.KeyCode == Keys.V && _over.Count == 0 && !Busy) { e.SuppressKeyPress = true; Paste(); return; }
        if (e.Control) return;
        NavKey? k = e.KeyCode switch
        {
            Keys.Up => NavKey.Up, Keys.Down => NavKey.Down, Keys.Left => NavKey.Left, Keys.Right => NavKey.Right,
            Keys.Enter or Keys.Space => NavKey.A, Keys.Escape or Keys.Back => NavKey.B, Keys.Delete => NavKey.X, Keys.Insert => NavKey.Y,
            Keys.Subtract or Keys.OemMinus => NavKey.LT, Keys.Add or Keys.Oemplus => NavKey.RT, Keys.PageUp => NavKey.LB, Keys.PageDown => NavKey.RB, Keys.Apps or Keys.F1 => NavKey.Menu, Keys.F2 => NavKey.View, _ => null,
        };
        if (k is not { } key || key is NavKey.LT or NavKey.RT && _over.Count > 0 && _over[^1].Types) return;
        // Some controller programs also press keys: the same thing twice at once counts once.
        if (key == _padKey && Environment.TickCount64 - _padAt < 70) { e.SuppressKeyPress = true; return; }
        UsedKeys(false); e.SuppressKeyPress = true;
        bool again = _held == e.KeyCode; _held = e.KeyCode;
        if (again && key is not (NavKey.Up or NavKey.Down or NavKey.Left or NavKey.Right)) return;
        Go(key, again);
    }
    Keys _held;
    protected override void OnKeyUp(KeyEventArgs e) { base.OnKeyUp(e); _held = Keys.None; }
    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        if (CallTakes && Busy) { e.Handled = true; return; }
        if (Typing) { UsedKeys(false); Finish(Keys_.Typed(e.KeyChar)); e.Handled = true; return; }
        if (Screen_.Live && _over.Count == 0 && _at == Array.IndexOf(Pages, Screen_)) { Screen_.Char(e.KeyChar); e.Handled = true; return; }
        if (_over.Count > 0) _over[^1].Char(e.KeyChar);
    }
    void Paste()
    {
        if (Hub.Phone is not { On: true } p) { Toast("The phone isn't linked right now"); return; }
        try { if (Clipboard.ContainsFileDropList()) { Hub.Give(p, Clipboard.GetFileDropList().Cast<string>()); return; } } catch { }
        if (Clips.Text() is { Length: > 0 } t) Try(() => Clips.Send(p, t), "Copied to the phone"); else Toast("There's nothing copied");
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e); UsedKeys(true);
        var p = new PointF(e.X, e.Y);
        bool live = Screen_.Live && _at == Array.IndexOf(Pages, Screen_) && _over.Count == 0;
        if (CallShown && e.Button == MouseButtons.Left && _callBox.Contains(p))
        {
            if (!CallTakes) PickCall(); else if (_callYes.Contains(p)) { _callAt = 0; Go(NavKey.A); } else if (_callNo.Contains(p)) { _callAt = 0; Go(NavKey.X); }
            return;
        }
        if (live && !CallTakes && Screen_.Mouse(e, 0)) return;
        if (e.Button == MouseButtons.Right || e.Button == MouseButtons.XButton1) { Go(NavKey.B); return; }
        if (e.Button != MouseButtons.Left) return;
        if (Typing) { if (p.Y >= Height - OnScreenKeyboard.Units * U) { var was = Keys_.IsOpen; Keys_.Click(p); if (was && !Keys_.IsOpen) Finish(Keys_.Text); } else StopTyping(); Invalidate(); return; }
        if (_over.Count > 0) { _over[^1].Click(p); Invalidate(); return; }
        if (!Pages[_at].Whole) for (int i = 0; i < _tabHits.Length; i++) if (_tabHits[i].Contains(p)) { Open(i); if (Settings.Now.Sounds) UiSound.Move(); return; }
        Pages[_at].Click(p); Invalidate();
    }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (_over.Count == 0 && Screen_.Live && _at == Array.IndexOf(Pages, Screen_)) Screen_.Mouse(e, 1); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (Screen_.Live) Screen_.Mouse(e, 2); }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e); UsedKeys(true); if (Typing) return;
        ListStep.Repeating = true; // the wheel stops at the end of a list instead of going round
        if (_over.Count > 0) _over[^1].Wheel(e.Delta); else if (Screen_.Live && _at == Array.IndexOf(Pages, Screen_)) Screen_.Scroll(e); else Pages[_at].Wheel(e.Delta);
        ListStep.Repeating = false; Invalidate();
    }

    protected override void OnDragEnter(DragEventArgs e) { base.OnDragEnter(e); e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true && Hub.Phone is { On: true } ? DragDropEffects.Copy : DragDropEffects.None; }
    protected override void OnDragDrop(DragEventArgs e) { base.OnDragDrop(e); if (e.Data?.GetData(DataFormats.FileDrop) is string[] f && Hub.Phone is { } p) { Hub.Give(p, f); Open<FilesPage>(); } }

    // ------------------------------------------------------------------ drawing

    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnResize(EventArgs e) { base.OnResize(e); if (ClientSize.Width > 0) U = Math.Max(0.3f, UI.Kit.Unit(ClientSize)); M?.Clear(); }
    RectangleF _callBox, _callYes, _callNo;

    protected override void OnPaint(PaintEventArgs pe)
    {
        var g = pe.Graphics; float u = U; Theme.Setup(g); _minute = DateTime.Now.Minute;
        M.Begin();
        var s = ClientSize; var pg = Pages[_at];
        if (pg.Whole && _over.All(o => !o.Whole)) { pg.Draw(g, u, new RectangleF(0, 0, s.Width, s.Height)); g.ResetClip(); }
        else
        {
            Backdrop.Draw(g, s);
            if (!_over.Any(o => o.Whole))
            {
                _tabHits = UI.Kit.Tabs(g, u, 96 * u, 44 * u, Pages.Select(p => (p.Glyph, p.Title)).ToArray(), _at, M, "tabs", true);
                Status(g, u, s);
                pg.Draw(g, u, new RectangleF(96 * u, 150 * u, s.Width - 192 * u, s.Height - 270 * u)); g.ResetClip();
                if (_over.Count == 0 && !Typing) UI.Kit.Prompts(g, u, 96 * u, s.Height - 62 * u, pg.Prompts());
            }
        }
        foreach (var o in _over.ToList())
        {
            if (!o.Whole) { using var dim = new SolidBrush(Color.FromArgb((int)(170 * M.To("over", 1, 160)), 0, 0, 0)); g.FillRectangle(dim, 0, 0, s.Width, s.Height); }
            o.Draw(g, u, s); g.ResetClip();
        }
        if (Typing) Keys_.Paint(g, new Rectangle(0, 0, s.Width, s.Height), u);
        if (CallShown) DrawCall(g, u, s);
        if (_toast != null) UI.Kit.Toast(g, u, s, _toast, _bad);
        M.End();
    }

    void Status(Graphics g, float u, Size s)
    {
        var L = Theme.L; var t = DateTime.Now.ToString("t"); var f = Theme.H(44 * u); float my = 76 * u, x = s.Width - 96 * u - Theme.Width(g, t, f);
        Theme.Line(g, t, f, L.Text, x, my);
        if (Hub.Phone is not { } p) return;
        x -= 34 * u; var tf = Theme.T(26 * u, true);
        if (!p.On) { var no = "Not linked"; x -= Theme.Width(g, no, tf); Theme.Line(g, no, tf, Theme.Warn, x, my); }
        else if (p.Battery >= 0)
        {
            var b = p.Battery + "%"; x -= Theme.Width(g, b, tf); Theme.Line(g, b, tf, p.Battery <= 15 && !p.Charging ? Theme.Bad : L.Mist, x, my); x -= 44 * u;
            Theme.Pic(g, p.Charging ? "\uEA93" : p.Battery > 85 ? "\uF00E" : p.Battery > 55 ? "\uE83F" : p.Battery > 25 ? "\uF007" : "\uF006", 36 * u, p.Battery <= 15 && !p.Charging ? Theme.Bad : L.Mist, new RectangleF(x, my - 18 * u, 36 * u, 36 * u));
        }
        x -= 46 * u; Theme.Pic(g, "\uE8EA", 36 * u, p.On ? L.Go : L.Mist, new RectangleF(x, my - 18 * u, 36 * u, 36 * u));
    }

    void DrawCall(Graphics g, float u, Size s)
    {
        var p = Caller!; var c = p.Call!; var L = Theme.L; float a = M.To("call " + c.At, 1, 200), w = 1040 * u;
        var r = _callBox = new RectangleF((s.Width - w) / 2, 36 * u, w, 190 * u);
        Theme.Fill(g, RectangleF.Inflate(r, 10 * u, 10 * u), 36 * u, Color.FromArgb(120, 0, 0, 0)); Theme.Fill(g, r, 28 * u, L.Panel); Theme.Ring(g, r, 28 * u, L.Go, 3 * u);
        Face(g, u, p, c.Name, c.Number, c.Face, new RectangleF(r.X + 34 * u, r.Y + 35 * u, 120 * u, 120 * u));
        Theme.Line(g, c.Name.Length > 0 ? c.Name : c.Number.Length > 0 ? c.Number : "Someone", Theme.H(48 * u), L.Text, new RectangleF(r.X + 184 * u, r.Y + 26 * u, w - 220 * u, 62 * u));
        if (Hub.Phones.Count > 1) Theme.Line(g, "On " + p.Name, Theme.T(26 * u), L.Mist, new RectangleF(r.X + 184 * u, r.Y + 8 * u, w - 220 * u, 34 * u), 1);
        if (!CallTakes) { _callYes = _callNo = default; UI.Kit.PromptsAt(g, u, r.X + 184 * u, r.Y + 134 * u, 48, 30, 44, ("View", "Answer or decline")); return; }
        var items = new (string, string?)[] { ("A", "Answer"), ("X", "Decline"), ("B", "Not now") }; float x = r.X + 184 * u, y = r.Y + 134 * u;
        UI.Kit.PromptsAt(g, u, x, y, 48, 30, 44, items);
        float w1 = UI.Kit.PromptsWidth(g, u, 48, 30, 44, items[0]), w2 = UI.Kit.PromptsWidth(g, u, 48, 30, 44, items[1]);
        _callYes = new RectangleF(x - 14 * u, y - 36 * u, w1 + 34 * u, 72 * u); _callNo = new RectangleF(x + w1 + 24 * u, y - 36 * u, w2 + 40 * u, 72 * u);
    }

    /// <summary>A contact's picture, or the first letters of the name.</summary>
    public static void Face(Graphics g, float u, Phone? p, string name, string number, bool has, RectangleF r, float lit = 0)
    {
        var b = has ? Pics.Get(p, "face", number, 160, true) : null;
        if (b != null) { g.DrawImage(b, r); return; }
        var hues = new[] { Hue.Blue, Hue.Violet, Hue.Pink, Hue.Teal, Hue.Amber, Hue.Green };
        var h = hues[(uint)name.Aggregate(7, (a, c) => a * 31 + c) % hues.Length];
        Theme.Dot_(g, r.X + r.Width / 2, r.Y + r.Height / 2, r.Width / 2, Theme.Mix(Theme.Plate(h), Color.White, lit * 0.25f));
        var letters = string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(x => char.IsLetter(x[0])).Take(2).Select(x => char.ToUpper(x[0])));
        if (letters.Length > 0) Theme.Line(g, letters, Theme.T(r.Width * 0.42f, true), Color.White, r, 0); else Theme.Pic(g, "\uE77B", r.Width * 0.6f, Color.White, r);
    }

    /// <summary>"12:40", "Yesterday", "Mon", "3 May".</summary>
    public static string Ago(DateTime t)
    {
        var d = (DateTime.Today - t.Date).Days;
        return d <= 0 ? t.ToString("t") : d == 1 ? "Yesterday" : d < 7 ? t.ToString("ddd") : t.Year == DateTime.Today.Year ? t.ToString("d MMM") : t.ToString("d MMM yyyy");
    }
}
