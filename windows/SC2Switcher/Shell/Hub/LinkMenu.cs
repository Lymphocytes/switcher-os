using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace SC2Switcher.Shell.Hub;

/// <summary>One row of Link to Switch's menu, for any layout to draw.</summary>
internal sealed class LinkRow
{
    public string Id = "", Glyph = "", Title = "", Sub = "", End = "", Hue = "";
    /// <summary>A group's name, a row that only tells something, a second line that may wrap, a press that should be asked twice.</summary>
    public bool Head, Info, Long, Sure;
    public bool? On; public float? Level;
    /// <summary>What the buttons do here, and what to call it.</summary>
    public bool A, X, Y, Adjust; public string ALabel = "", XLabel = "", YLabel = "";
    /// <summary>A small picture for the front, or with PicHeight (in units) a big one that is the whole row.</summary>
    public Image? Pic; public float PicHeight;
    internal string Go = "", Ask = "", Start = "", AskY = "", StartY = "", Phone = "";
}

/// <summary>
/// Link to Switch's menu. Link to Switch runs as its own program, not as administrator; this asks it for a page of rows and tells it which one was pressed.
/// Everything here is called, and every event raised, on the interface thread. Nothing runs while no menu is open.
/// </summary>
internal static class LinkMenu
{
    public const string Pipe = "LinkToSwitch.Menu";
    static readonly string Mine = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    /// <summary>The copy that came with Switcher OS, next to this program, or else one the person put on the PC.</summary>
    static string Exe { get { var ours = Path.Combine(AppContext.BaseDirectory, "Link to Switch", "LinkToSwitch.exe"); return File.Exists(ours) ? ours : Path.Combine(Mine, "Programs", "Link to Switch", "LinkToSwitch.exe"); } }
    /// <summary>A phone has been added. Until then nothing needs to run before the Phone section is opened.</summary>
    public static bool Paired { get { try { return _pretend || new FileInfo(Path.Combine(Mine, "LinkToSwitch", "link", "phones.json")) is { Exists: true, Length: > 10 }; } catch { return false; } } }
    static bool _there; static long _looked = -100000;
    /// <summary>Link to Switch is on this PC.</summary>
    public static bool Installed { get { if (Environment.TickCount64 - _looked > 5000) { _looked = Environment.TickCount64; _there = _pretend || File.Exists(Exe); } return _there; } }
    static readonly bool _pretend = Environment.GetEnvironmentVariable("SWITCHER_LINK_TEST") == "1";

    /// <summary>The rows, the title or the page changed.</summary>
    public static event Action? Changed;
    /// <summary>A short line for the person.</summary>
    public static event Action<string>? Said;
    /// <summary>Link to Switch's own window was asked for and is ready: close the menu, then call the action.</summary>
    public static event Action<Action>? Window;
    /// <summary>A text is needed: the prompt, what's there already, and where the finished text goes.</summary>
    public static event Action<string, string, Action<string>>? Ask;

    public static List<LinkRow> Rows { get; private set; } = new();
    public static string Title { get; private set; } = "Phone";
    public static string Page => _at[^1];
    public static bool Deep => _at.Count > 1;
    /// <summary>How many notifications wait on the phone.</summary>
    public static int Count { get; private set; }
    /// <summary>True until the first rows of a page are here.</summary>
    public static bool Waiting { get; private set; }

    static readonly List<string> _at = new() { "main" };
    static readonly Dictionary<string, Image> _pics = new();
    static NamedPipeClientStream? _p; static SynchronizationContext? _ui; static int _run; static bool _open;

    /// <summary>With a phone added, Link to Switch runs from the start, so the phone links again after a restart or an update without the menu being opened first.
    /// It closes itself again when it's already running.</summary>
    public static void StartQuietly()
    {
        if (_pretend || !Paired || !Installed) return;
        new Thread(() =>
        {
            Thread.Sleep(5000); // Home comes first
            try { ShellMode.LaunchAs(Exe, "--background", Path.GetDirectoryName(Exe), true); } catch (Exception e) { Program.Trace("link: not started, " + e.GetType().Name + " " + e.Message); }
        }) { IsBackground = true, Name = "link start" }.Start();
    }

    /// <summary>A menu opened. Starts Link to Switch, without its window, when it isn't running.</summary>
    public static void Open()
    {
        if (_open || !Installed) return; _ui ??= SynchronizationContext.Current; _open = true; _at.Clear(); _at.Add("main"); Rows = new(); Waiting = true; Title = "Phone"; int run = ++_run;
        new Thread(() => Talk(run)) { IsBackground = true, Name = "link menu" }.Start();
    }
    public static void Close()
    {
        if (!_open) return; _open = false; _run++; var p = _p; _p = null; if (p != null) Task.Run(p.Dispose);
        Rows = new(); foreach (var i in _pics.Values) i.Dispose(); _pics.Clear();
    }
    /// <summary>One page up. False when this is the first page.</summary>
    public static bool Back() { if (_at.Count <= 1) return false; _at.RemoveAt(_at.Count - 1); Ask_(); return true; }
    public static void Press(LinkRow r)
    {
        if (r.Go.Length > 0) { _at.Add(r.Go); Ask_(); }
        else if (r.Ask.Length > 0) Ask?.Invoke(r.Ask, r.Start, t => Do(r, "a", t));
        else if (r.A) Do(r, "a", null);
    }
    public static void PressX(LinkRow r) { if (r.X) Do(r, "x", null); }
    public static void PressY(LinkRow r) { if (r.AskY.Length > 0) Ask?.Invoke(r.AskY, r.StartY, t => Do(r, "y", t)); else if (r.Y) Do(r, "y", null); }
    public static void Step(LinkRow r, int d) { if (r.Adjust) Do(r, d < 0 ? "left" : "right", null); }

    static void Do(LinkRow r, string b, string? text) { if (text == null) Send(new { @do = r.Id, b, phone = r.Phone }); else if (_p == null) Said?.Invoke("Not sent, Link to Switch isn't answering"); else Send(new { @do = r.Id, b, phone = r.Phone, text }); }
    static void Ask_() { Rows = new(); Waiting = true; Send(new { open = Page }); Changed?.Invoke(); }
    static readonly object _w = new();
    static void Send(object o)
    {
        var p = _p; if (p == null) return; var b = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(o) + "\n");
        Task.Run(() => { try { lock (_w) p.Write(b); } catch { } });
    }

    static void Talk(int run)
    {
        bool started = false; long since = Environment.TickCount64;
        while (run == _run)
        {
            NamedPipeClientStream? p = null;
            try
            {
                // Link to Switch learns who asks, but can't act as this program
                p = new NamedPipeClientStream(".", Pipe, PipeDirection.InOut, PipeOptions.Asynchronous, System.Security.Principal.TokenImpersonationLevel.Identification);
                p.Connect(started ? 1000 : 300);
                if (run != _run) { p.Dispose(); return; }
                Post(run, () => { _p = p; Send(new { open = Page }); });
                using var r = new StreamReader(p, new UTF8Encoding(false), false, 1 << 16, true);
                while (r.ReadLine() is { } line) { if (line.Length > 60_000_000) break; var d = JsonDocument.Parse(line); Post(run, () => { using (d) Got(d.RootElement); }); }
            }
            catch (Exception e) when (e is TimeoutException or IOException or ObjectDisposedException or UnauthorizedAccessException or JsonException or InvalidOperationException) { }
            try { p?.Dispose(); } catch { }
            if (run != _run) return;
            if (!started) { started = true; if (!_pretend) ShellMode.LaunchAs(Exe, "--background", Path.GetDirectoryName(Exe)); }
            else if (Environment.TickCount64 - since > 15000) { Post(run, () => { Waiting = false; Rows = new() { new LinkRow { Id = "off", Glyph = "\uE946", Title = "Link to Switch isn't answering", Sub = "Close this menu and open it again", Info = true, Long = true } }; Changed?.Invoke(); }); since = long.MaxValue / 2; }
            Thread.Sleep(400);
        }
    }
    static void Post(int run, Action a) { void Go(object? _) { if (run == _run) try { a(); } catch (Exception e) { Program.Trace("link menu: " + e.GetType().Name + " " + e.Message); } } if (_ui != null) _ui.Post(Go, null); else Go(null); }

    static string S(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
    static bool B(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
    static float F(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : 0;

    static void Got(JsonElement m)
    {
        if (S(m, "say") is { Length: > 0 } s) { Said?.Invoke(s); return; }
        if (S(m, "goto") is { Length: > 0 } to) { _at.Clear(); _at.Add("main"); if (to != "main") _at.Add(to); Ask_(); return; }
        if (m.TryGetProperty("front", out var h) && h.TryGetInt64(out var hwnd)) { void Front() => SetForegroundWindow((IntPtr)hwnd); if (Window != null) Window(Front); else Front(); return; }
        if (!m.TryGetProperty("rows", out var rows)) return;
        if (m.TryGetProperty("pics", out var pics))
            foreach (var p in pics.EnumerateObject())
                try { using var ms = new MemoryStream(p.Value.GetBytesFromBase64()); using var i = Image.FromStream(ms); if (i.Width <= 2000 && i.Height <= 2000 && !_pics.ContainsKey(p.Name)) _pics[p.Name] = new Bitmap(i); } catch { }
        Count = (int)F(m, "count"); if (S(m, "page") != Page) return; // an answer for a page that was left already
        var l = new List<LinkRow>();
        foreach (var r in rows.EnumerateArray())
            l.Add(new LinkRow
            {
                Id = S(r, "id"), Glyph = S(r, "glyph"), Title = S(r, "title"), Sub = S(r, "sub"), End = S(r, "end"), Hue = S(r, "hue"), Head = B(r, "head"), Info = B(r, "info"), Long = B(r, "long"), Sure = B(r, "sure"),
                On = r.TryGetProperty("on", out var on) ? on.ValueKind == JsonValueKind.True : null, Level = r.TryGetProperty("level", out _) ? F(r, "level") : null,
                A = B(r, "a"), X = B(r, "x"), Y = B(r, "y"), Adjust = B(r, "adj"), ALabel = S(r, "al"), XLabel = S(r, "xl"), YLabel = S(r, "yl"), Go = S(r, "go"), Ask = S(r, "ask"), Start = S(r, "start"), AskY = S(r, "asky"), StartY = S(r, "starty"), Phone = S(m, "phone"),
                Pic = _pics.GetValueOrDefault(S(r, "pic")), PicHeight = F(r, "pich"),
            });
        Rows = l; Title = S(m, "title"); Waiting = false; Changed?.Invoke();
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
}

/// <summary>The controller keyboard over whatever is in front, for one text. The program in front keeps its place.</summary>
internal sealed class AskKeyboard : Form, INavigable, IOverlayNav
{
    static AskKeyboard? _one; readonly Engine _engine; readonly OnScreenKeyboard _kb; Action<string>? _done; float _u = 1;
    public bool NavOpen => Visible;
    public bool HoldX => true;
    public static void Open(Engine engine, string prompt, string start, Action<string> done) { (_one ??= new AskKeyboard(engine)).Show_(prompt, start, done); }
    public static void Shut() => _one?.Finish(null);

    AskKeyboard(Engine engine)
    {
        _engine = engine; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true; KeyPreview = true; BackColor = UI.Theme.L.Panel; Text = "Keyboard";
        SetStyle(ControlStyles.StandardDoubleClick, false); // the same key twice quickly is two letters
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Opaque, true); _kb = new OnScreenKeyboard(Invalidate);
    }
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x80 | 0x8; return cp; } }
    void Show_(string prompt, string start, Action<string> done)
    {
        _done = done; var b = Screen.PrimaryScreen!.Bounds; _u = UI.Kit.Unit(b.Size); int h = (int)(OnScreenKeyboard.Units * _u); Bounds = new Rectangle(b.Left, b.Bottom - h, b.Width, h);
        _kb.Open(prompt, start); if (!Visible) Show();
        Native.Win.SetWindowPos(Handle, Native.Win.HWND_TOPMOST, 0, 0, 0, 0, Native.Win.SWP_NOMOVE | Native.Win.SWP_NOSIZE | Native.Win.SWP_NOACTIVATE | Native.Win.SWP_SHOWWINDOW);
        // over our own screens a real keyboard may type here too; a game keeps the focus
        Native.Win.GetWindowThreadProcessId(Native.Win.GetForegroundWindow(), out uint pid); if (pid == Environment.ProcessId) Activate();
        _engine.PushNav(this); Invalidate();
    }
    void Finish(string? text)
    {
        if (!Visible) return; _kb.Close(); _engine.PopNav(this); Hide(); var d = _done; _done = null; if (text != null) d?.Invoke(text);
    }
    public void Nav(NavKey k) { var t = _kb.Nav(k); if (t != null) Finish(t); else if (!_kb.IsOpen) Finish(null); else Invalidate(); }
    protected override void OnPaint(PaintEventArgs e) { UI.Theme.Setup(e.Graphics); _kb.Paint(e.Graphics, new Rectangle(0, 0, Width, Height), _u); }
    protected override void OnMouseClick(MouseEventArgs e) { if (e.Button == MouseButtons.Right) { Finish(null); return; } if (!_kb.Click(e.Location)) return; if (!_kb.IsOpen) Finish(_kb.Text); else Invalidate(); }
    protected override void OnKeyPress(KeyPressEventArgs e) { if (!char.IsControl(e.KeyChar)) { _engine.KeysUsed(); _kb.Type(e.KeyChar); } base.OnKeyPress(e); }
    protected override void OnKeyDown(KeyEventArgs e) { switch (e.KeyCode) { case Keys.Back: _kb.Erase(); Invalidate(); break; case Keys.Enter: Finish(_kb.Text); break; case Keys.Escape: Finish(null); break; } base.OnKeyDown(e); }
}
