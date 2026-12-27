using LinkCore;
using LinkToSwitch.UI;
using QRCoder;

namespace LinkToSwitch;

/// <summary>A question with a yes and a no.</summary>
internal sealed class AskView : Overlay
{
    readonly string _t, _s, _y, _n; readonly Action _run; readonly long _at = Environment.TickCount64; RectangleF _yes, _no;
    public AskView(string t, string s, string y, string n, Action run) { _t = t; _s = s; _y = y; _n = n; _run = run; }
    public override void Draw(Graphics g, float u, SizeF s)
    {
        float w = 1020 * u, sh = Math.Max(40 * u, Theme.Tall(g, _s, Theme.T(28 * u), w - 100 * u)), h = sh + 260 * u;
        var r = new RectangleF((s.Width - w) / 2, (s.Height - h) / 2, w, h); Box(g, u, r);
        Theme.Line(g, _t, Theme.H(44 * u), Theme.L.Text, new RectangleF(r.X + 50 * u, r.Y + 38 * u, w - 100 * u, 60 * u));
        Theme.Para(g, _s, Theme.T(28 * u), Theme.L.Mist, new RectangleF(r.X + 50 * u, r.Y + 112 * u, w - 100 * u, sh + 10 * u));
        (_yes, _no) = Two(g, u, r, _y, _n);
    }
    public static void Box(Graphics g, float u, RectangleF r) { Theme.Fill(g, r, 28 * u, Theme.L.Panel); Theme.Ring(g, r, 28 * u, Theme.Fade(Theme.L.Edge, 0.35f), Math.Max(1, 2 * u)); }
    public static (RectangleF, RectangleF) Two(Graphics g, float u, RectangleF r, string y, string n)
    {
        var a = ("A", (string?)y); var b = ("B", (string?)n); float x = r.X + 50 * u, my = r.Bottom - 74 * u, w = Kit.PromptsWidth(g, u, 52, 32, 60, a), w2 = Kit.PromptsWidth(g, u, 52, 32, 60, b);
        Kit.PromptsAt(g, u, x, my, 52, 32, 60, a, b);
        return (new RectangleF(x - 16 * u, my - 42 * u, w + 40 * u, 84 * u), new RectangleF(x + w + 40 * u, my - 42 * u, w2 + 40 * u, 84 * u));
    }
    public override void Nav(NavKey k) { if (k == NavKey.B) F.Close(this); else if (k == NavKey.A && Environment.TickCount64 - _at > 350) { F.Close(this); _run(); } }
    public override void Click(PointF p) { if (_yes.Contains(p)) Nav(NavKey.A); else if (_no.Contains(p)) Nav(NavKey.B); }
    public override void Wheel(int d) { }
}

/// <summary>A few things to pick from.</summary>
internal sealed class MenuView : Overlay
{
    readonly string _t, _s; readonly (string, string, Hue, Action)[] _i; Rows? _r; RectangleF _box;
    public MenuView(string t, string s, (string, string, Hue, Action)[] i) { _t = t; _s = s; _i = i; }
    public override void Draw(Graphics g, float u, SizeF s)
    {
        if (_r == null) { _r = new Rows(M, "menu" + GetHashCode()); foreach (var (gl, l, hue, run) in _i) _r.Add(new RowLook { Glyph = gl, Title = l, Hue = hue }, () => { F.Close(this); run(); }); }
        float w = 860 * u, sh = _s.Length > 0 ? 46 * u : 0, lh = Math.Min(_i.Length * 84 * u, s.Height - 400 * u), h = 128 * u + sh + lh + 110 * u;
        var r = _box = new RectangleF((s.Width - w) / 2, (s.Height - h) / 2, w, h); AskView.Box(g, u, r);
        Theme.Line(g, _t, Theme.H(42 * u), Theme.L.Text, new RectangleF(r.X + 46 * u, r.Y + 32 * u, w - 92 * u, 60 * u));
        if (sh > 0) Theme.Line(g, _s, Theme.T(26 * u), Theme.L.Mist, new RectangleF(r.X + 46 * u, r.Y + 92 * u, w - 92 * u, 40 * u));
        _r.Draw(g, u, new RectangleF(r.X + 28 * u, r.Y + 112 * u + sh, w - 78 * u, lh));
        Kit.PromptsAt(g, u, r.X + 46 * u, r.Bottom - 48 * u, 40, 26, 40, ("A", "Choose"), ("B", "Back"));
    }
    public override void Nav(NavKey k) { if (k == NavKey.B) F.Close(this); else if (k == NavKey.A) _r?.Go(); else if (k == NavKey.Up) _r?.Step(-1); else if (k == NavKey.Down) _r?.Step(1); }
    public override void Click(PointF p) { if (_r != null && _r.Hit(p)) _r.Go(); else if (!_box.Contains(p)) F.Close(this); }
}

/// <summary>Adding a phone: one code that brings the app and pairs it.</summary>
internal sealed class PairView : Overlay
{
    public override bool Whole => true;
    Bitmap? _qr; string _for = "", _ip = ""; int _step; string _phone = ""; long _made; readonly System.Windows.Forms.Timer _t = new() { Interval = 1500 };
    RectangleF _allow, _wall;
    public PairView()
    {
        Firewall.Look(); Make(); Hub.AppDownload += Got;
        _t.Tick += (_, _) => { if (_step < 3) Make(); }; _t.Start();
    }
    void Got(bool done) { if (_step < 3) { _step = done ? 2 : 1; F.Invalidate(); } }
    /// <summary>The code stays good while this is open: new addresses or a used secret make a new one.</summary>
    void Make()
    {
        var l = Hub.Code(); var url = l.Url(Hub.PageUrl); _ip = l.Addresses.FirstOrDefault() ?? "";
        if (url == _for) return; _for = url; _made = Environment.TickCount64;
        using var q = new QRCodeGenerator().CreateQrCode(url, QRCodeGenerator.ECCLevel.L, true);
        var m = q.ModuleMatrix; int n = m.Count; // with its white edge
        var b = new Bitmap(n, n); for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) b.SetPixel(x, y, m[y][x] ? Color.FromArgb(255, 8, 12, 36) : Color.White);
        _qr?.Dispose(); _qr = b; F?.Invalidate();
    }
    public void Done(Device d) { _step = 3; _phone = d.Name; Hub.Host.Pairing.End(); if (Settings.Now.Sounds) UiSound.Open(); F.Invalidate(); }
    public override void Closed() { _t.Dispose(); Hub.AppDownload -= Got; Hub.Host.Pairing.End(); _qr?.Dispose(); _qr = null; }

    public override void Draw(Graphics g, float u, SizeF s)
    {
        var L = Theme.L; float cx = s.Width / 2;
        Theme.Line(g, _step == 3 ? "Paired" : "Add a phone", Theme.H(72 * u), L.Text, new RectangleF(cx - 824 * u, 70 * u, 1600 * u, 92 * u));
        if (_step == 3)
        {
            Theme.Line(g, $"{_phone} and this PC know each other now.", Theme.T(38 * u, true), L.Text, new RectangleF(cx - 824 * u, 220 * u, 1600 * u, 60 * u));
            Theme.Para(g, "On the phone, choose what the PC may see: notifications, messages, calls and photos. Everything stays between the two, on your own network.", Theme.T(32 * u), L.Mist, new RectangleF(cx - 824 * u, 300 * u, 1300 * u, 200 * u));
            Kit.Lever(g, cx - 834 * u, 520 * u, 3 * u, M.To("paired", 1, 500, true));
            Kit.Prompts(g, u, cx - 824 * u, s.Height - 62 * u, ("A", "Done")); return;
        }
        float q = 640 * u; var r = new RectangleF(cx - 824 * u, 214 * u, q, q);
        Theme.Fill(g, r, 28 * u, Color.White);
        if (Firewall.Allowed == false)
        {
            var ink = Color.FromArgb(255, 8, 12, 36); Theme.Pic(g, "\uE72E", 110 * u, ink, new RectangleF(r.X, r.Y + 130 * u, q, 130 * u)); Theme.Para(g, "First let phones in", Theme.T(40 * u, true), ink, new RectangleF(r.X + 60 * u, r.Y + 300 * u, q - 120 * u, 60 * u));
            Theme.Para(g, $"Press {Kit.Say("X")} and say yes to Windows. Then the code appears here. Only your own network can reach this PC.", Theme.T(30 * u), ink, new RectangleF(r.X + 60 * u, r.Y + 370 * u, q - 120 * u, 220 * u)); _wall = r;
        }
        else if (_qr != null)
        {
            _wall = default; float cell = MathF.Floor((q - 30 * u) / (_qr.Width - 4)), all = cell * _qr.Width, ox = r.X + (q - all) / 2, oy = r.Y + (q - all) / 2; // whole pixels, so every camera reads it
            var was = g.Save(); g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor; g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
            using (var cl = Theme.Round(r, 28 * u)) g.SetClip(cl, System.Drawing.Drawing2D.CombineMode.Intersect);
            g.DrawImage(_qr, new RectangleF(MathF.Round(ox), MathF.Round(oy), all, all), new RectangleF(0, 0, _qr.Width, _qr.Height), GraphicsUnit.Pixel); g.Restore(was);
        }
        float x = r.Right + 80 * u, w = cx + 824 * u - x, y = 224 * u;
        void Step(int n, string t, string sub, bool now)
        {
            Theme.Dot_(g, x + 32 * u, y + 34 * u, 32 * u, now ? Theme.Plate(Hue.Blue) : L.Well); Theme.Line(g, n.ToString(), Theme.T(34 * u, true), now ? L.Lit : L.Mist, new RectangleF(x, y + 2 * u, 64 * u, 64 * u), 0);
            Theme.Line(g, t, Theme.T(36 * u, true), L.Text, new RectangleF(x + 90 * u, y, w - 90 * u, 48 * u));
            float h = Theme.Tall(g, sub, Theme.T(28 * u), w - 90 * u); Theme.Para(g, sub, Theme.T(28 * u), L.Mist, new RectangleF(x + 90 * u, y + 52 * u, w - 90 * u, h + 8 * u)); y += 52 * u + h + 34 * u;
        }
        Step(1, "Point the phone's camera at the code", "A page opens with the app. Download it and install it. Android may ask you to allow that first.", _step == 0);
        Step(2, _step == 1 ? "Downloading to the phone…" : "Tap Pair on that same page", "Already have the app? Open it, tap Scan the code, and point it here. The same code pairs it.", _step > 0);
        Step(3, "No camera? Use the numbers", "In the app, choose Pair without the camera. Both screens then show the same six numbers.", false);
        y += 4 * u; _allow = default;
        if (Hub.OwnPage && _ip.Length > 0) { Theme.Line(g, "Or type this in the phone's browser: " + Hub.PageUrl.TrimEnd('/')[7..], Theme.T(26 * u), L.Mist, new RectangleF(x, y, w, 40 * u)); y += 52 * u; }
        void Warn(string t, Color c) { float h = Theme.Tall(g, t, Theme.T(27 * u, true), w - 60 * u); Theme.Pic(g, "\uE7BA", 36 * u, c, new RectangleF(x, y, 40 * u, 40 * u)); Theme.Para(g, t, Theme.T(27 * u, true), c, new RectangleF(x + 60 * u, y + 2 * u, w - 60 * u, h + 8 * u)); y += h + 22 * u; }
        if (_ip.Length == 0) Warn("This PC isn't on a network. Connect it to the same Wi-Fi as the phone.", Theme.Bad);
        if (Addresses.HasVpn()) Warn("A VPN is on. If the phone can't find this PC, allow local network access in the VPN's settings, or pause it.", Theme.Warn);
        if (Hub.OwnPage && !File.Exists(Hub.Apk)) Warn("The phone app isn't next to this program, so the page can't offer it.", Theme.Bad);
        Theme.Line(g, "The phone and this PC must be on the same Wi-Fi or network.", Theme.T(26 * u), L.Mist, new RectangleF(r.X, r.Bottom + 24 * u, q + 60 * u, 40 * u));
        Kit.Prompts(g, u, cx - 824 * u, s.Height - 62 * u, ("B", "Close"), ("X", Firewall.Allowed == false ? "Allow phones in" : null));
    }
    public override void Nav(NavKey k)
    {
        if (k == NavKey.B || _step == 3 && k == NavKey.A) F.Close(this);
        else if (k == NavKey.X && Firewall.Allowed == false) F.Try(async () => { if (!await Firewall.Ask()) throw new Exception("Not allowed yet. Windows asks for an administrator"); }, "Phones on your network can reach this PC now");
    }
    public override void Click(PointF p) { if (_allow.Contains(p) || _wall.Contains(p)) Nav(NavKey.X); else if (_step == 3) F.Close(this); }
}

/// <summary>Pairing without a camera: do both screens show the same?</summary>
internal sealed class NumbersView : Overlay
{
    readonly string _name, _n; readonly TaskCompletionSource<bool> _t; readonly long _at = Environment.TickCount64; RectangleF _yes, _no;
    public NumbersView(string name, string n, TaskCompletionSource<bool> t) { _name = name; _n = n; _t = t; }
    public override void Draw(Graphics g, float u, SizeF s)
    {
        float w = 1020 * u, h = 500 * u; var r = new RectangleF((s.Width - w) / 2, (s.Height - h) / 2, w, h); AskView.Box(g, u, r);
        Theme.Line(g, "Does the phone show these numbers?", Theme.H(44 * u), Theme.L.Text, new RectangleF(r.X + 50 * u, r.Y + 38 * u, w - 100 * u, 60 * u));
        Theme.Line(g, _name + " wants to pair with this PC. If it shows other numbers, choose No.", Theme.T(27 * u), Theme.L.Mist, new RectangleF(r.X + 50 * u, r.Y + 104 * u, w - 100 * u, 44 * u));
        Theme.Line(g, _n.Insert(3, " "), Theme.H(150 * u), Theme.L.Text, new RectangleF(r.X, r.Y + 160 * u, w, 200 * u), 0);
        (_yes, _no) = AskView.Two(g, u, r, "Yes, they match", "No");
    }
    public override void Nav(NavKey k) { if (k == NavKey.B) { _t.TrySetResult(false); F.Close(this); } else if (k == NavKey.A && Environment.TickCount64 - _at > 700) { _t.TrySetResult(true); F.Close(this); } }
    public override void Click(PointF p) { if (_yes.Contains(p)) Nav(NavKey.A); else if (_no.Contains(p)) Nav(NavKey.B); }
    public override void Closed() => _t.TrySetResult(false);
    public override void Wheel(int d) { }
}

/// <summary>A long list with a search box: contacts, or the phone's apps.</summary>
internal sealed class PickView : Overlay
{
    public sealed record Item(string Name, string Sub, string Key, bool Face);
    public override bool Whole => true;
    readonly string _title, _what; readonly Func<Phone, Task<List<Item>>> _load; readonly Action<Item> _done; readonly bool _numbers;
    List<Item>? _all; List<Item> _shown = new(); string _q = "", _why = ""; Rows? _r; RectangleF _box; bool _asked;
    public PickView(string title, string what, bool numbers, Func<Phone, Task<List<Item>>> load, Action<Item> done) { _title = title; _what = what; _numbers = numbers; _load = load; _done = done; }

    /// <summary>Someone to call or text: a contact, or a number typed in.</summary>
    public static PickView Contact(string title, Action<string, string> done) => new(title, "face", true, async p => (await p.Ask("contacts")).List("list").Select(c => new Item(c.Str("name"), c.Str("number"), c.Str("number"), c.Flag("face"))).ToList(), i => done(i.Name, i.Key));
    public static PickView App(Action<string> done) => new("Open an app on the phone", "icon", false, async p => (await p.Ask("apps", null, 30000)).List("list").Select(c => new Item(c.Str("name"), "", c.Str("pkg"), true)).ToList(), i => done(i.Key));

    async void Load()
    {
        _asked = true;
        try { _all = await _load(Hub.Phone ?? throw new Exception("No phone is linked")); } catch (Exception e) { _why = e.Message; _all = new(); }
        Filter(); F.Invalidate();
    }
    void Filter()
    {
        if (_all == null) return; var q = _q.Trim(); var digits = new string(q.Where(char.IsDigit).ToArray());
        _shown = _all.Where(i => q.Length == 0 || i.Name.Split(' ', '-').Any(w => w.StartsWith(q, StringComparison.CurrentCultureIgnoreCase)) || i.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase) || digits.Length >= 3 && new string(i.Sub.Where(char.IsDigit).ToArray()).Contains(digits)).Take(400).ToList();
        if (_numbers && digits.Length >= 3 && q.All(c => char.IsDigit(c) || " +-().".Contains(c))) _shown.Insert(0, new Item(q, "Use this number", q, false));
        _r?.Top();
    }
    void Search() => F.Type(_numbers ? "Name or number" : "Name of the app", _q, t => { _q = t; Filter(); if (_numbers && _all is { Count: 0 } && _shown.Count == 1) { F.Close(this); _done(_shown[0]); } }, () => { if (_q != F.Keys_.Text) { _q = F.Keys_.Text; Filter(); } });

    public override void Draw(Graphics g, float u, SizeF s)
    {
        if (!_asked) Load();
        float w = Math.Min(1300 * u, s.Width - 192 * u), x = (s.Width - w) / 2; _r ??= new Rows(M, "pick" + GetHashCode());
        Theme.Line(g, _title, Theme.H(60 * u), Theme.L.Text, new RectangleF(x, 40 * u, w, 80 * u));
        _box = new RectangleF(x, 134 * u, w, 84 * u); Kit.Field(g, _box, u, _q, _numbers ? "Search, or type a number" : "Search", 0, F.Typing, at: F.Typing ? F.Keys_.At : -1);
        var v = new RectangleF(x, 240 * u, w - 22 * u, s.Height - (F.Typing ? OnScreenKeyboard.Units + 20 : 130) * u - 240 * u);
        if (_all == null) { Kit.Loading(g, u, v, "Getting them from the phone…", M); return; }
        _r.Clear();
        foreach (var i in _shown)
        {
            var it = i; bool face = _what == "face";
            _r.Add(new RowLook
            {
                Title = i.Name, Sub = i.Sub, Key = i.Key + i.Name, Hue = Hue.Blue,
                Paint = (gr, r, f) =>
                {
                    var ir = new RectangleF(r.X + 26 * u + 10 * u * f, r.Y + r.Height / 2 - 30 * u, 60 * u, 60 * u);
                    if (face) MainForm.Face(gr, u, Hub.Phone, it.Name, it.Key, it.Face, ir, f); else if (Pics.Get(Hub.Phone, "icon", it.Key, 96) is { } b) gr.DrawImage(b, ir); else Theme.Fill(gr, ir, 14 * u, Theme.L.Well);
                    var c = Theme.Mix(Theme.L.Text, Theme.L.Lit, f); float tx = ir.Right + 24 * u, tw = r.Right - tx - 20 * u;
                    if (it.Sub.Length == 0) Theme.Line(gr, it.Name, Theme.T(31 * u, true), c, new RectangleF(tx, r.Y, tw, r.Height));
                    else { Theme.Line(gr, it.Name, Theme.T(31 * u, true), c, new RectangleF(tx, r.Y + 6 * u, tw, 40 * u)); Theme.Line(gr, it.Sub, Theme.T(25 * u), Theme.Mix(Theme.L.Mist, Theme.L.Lit, f), new RectangleF(tx, r.Y + 44 * u, tw, 32 * u)); }
                },
            }, () => { F.StopTyping(); F.Close(this); _done(it); });
        }
        if (_r.Any) _r.Draw(g, u, v, !F.Typing); else Kit.Empty(g, u, v, _why.Length > 0 && _q.Length == 0 ? _why : _numbers ? "Nobody found. Type a whole number to use it" : "Nothing found");
        if (!F.Typing) Kit.Prompts(g, u, x, s.Height - 62 * u, ("A", _shown.Count > 0 ? "Choose" : null), ("Y", "Search"), ("B", "Back"));
    }
    public override void Nav(NavKey k)
    {
        switch (k) { case NavKey.B: F.Close(this); break; case NavKey.Y: case NavKey.X: Search(); break; case NavKey.A: if (_r is { Any: true }) _r.Go(); else Search(); break; case NavKey.Up: _r?.Step(-1); break; case NavKey.Down: _r?.Step(1); break; case NavKey.LB: for (int i = 0; i < 8; i++) Skip(-1); break; case NavKey.RB: for (int i = 0; i < 8; i++) Skip(1); break; }
    }
    void Skip(int d) { ListStep.Repeating = true; _r?.Step(d); ListStep.Repeating = false; }
    public override bool Types => true;
    public override void Char(char c) { if (!char.IsControl(c) && c != ' ') { Search(); F.Keys_.Typed(c); } }
    public override void Click(PointF p) { if (_box.Contains(p)) Search(); else if (_r != null && _r.Hit(p)) _r.Go(); }
}

/// <summary>Picking files with a controller: folders first, X marks more than one. Or picking one folder.</summary>
internal sealed class FileView : Overlay
{
    public override bool Whole => true;
    readonly Action<List<string>> _done = _ => { }; readonly Action<string>? _folder; string? _dir; readonly HashSet<string> _marked = new(StringComparer.OrdinalIgnoreCase); Rows? _r; string _why = ""; string _back = "";
    List<(string Path, string Name, string Sub, bool Dir)> _list = new();
    public FileView(Action<List<string>> done) { _done = done; Go(null); }
    public FileView(Action<string> folder) { _folder = folder; Go(null); }
    static (string, string)[] Places => new[]
    {
        ("Downloads", Folders.Downloads), ("Pictures", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)), ("Screenshots", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots")),
        ("Game captures", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Captures")), ("Videos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)), ("Music", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)),
        ("Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)), ("Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),
    };
    void Go(string? d)
    {
        _why = ""; var l = new List<(string, string, string, bool)>();
        try
        {
            if (d == null)
            {
                foreach (var (n, p) in Places) if (p.Length > 0 && Directory.Exists(p)) l.Add((p, n, "", true));
                foreach (var v in DriveInfo.GetDrives()) try { if (v.IsReady) l.Add((v.RootDirectory.FullName, (v.VolumeLabel.Length > 0 ? v.VolumeLabel + " " : "Drive ") + "(" + v.Name.TrimEnd('\\') + ")", Size(v.AvailableFreeSpace) + " free", true)); } catch { }
            }
            else
            {
                var i = new DirectoryInfo(d); var o = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
                l.AddRange(i.EnumerateDirectories("*", o).OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).Take(2000).Select(x => (x.FullName, x.Name, "", true)));
                if (_folder == null) l.AddRange(i.EnumerateFiles("*", o).OrderByDescending(x => x.LastWriteTime).Take(2000).Select(x => (x.FullName, x.Name, Size(x.Length) + ", " + MainForm.Ago(x.LastWriteTime), false)));
            }
        }
        catch (Exception e) { _why = e is UnauthorizedAccessException ? "Windows doesn't let this folder be opened" : e.Message; }
        _back = _dir ?? ""; _dir = d; _list = l; if (_r != null) { _r.Top(); int at = l.FindIndex(x => x.Item1 == _back); if (at > 0) _r.Sel = at; }
    }
    public static string Size(long n) => n < 1024 ? n + " bytes" : n < 1 << 20 ? $"{n / 1024.0:0} KB" : n < 1 << 30 ? $"{n / 1048576.0:0.#} MB" : $"{n / 1073741824.0:0.#} GB";
    public static (string, Hue) Kind(string f) => Path.GetExtension(f).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" or ".png" or ".gif" or ".webp" or ".bmp" or ".heic" => ("\uE91B", Hue.Pink), ".mp4" or ".mkv" or ".mov" or ".webm" or ".avi" => ("\uE8B2", Hue.Violet),
        ".mp3" or ".flac" or ".wav" or ".m4a" or ".ogg" or ".opus" => ("\uE767", Hue.Teal), ".zip" or ".7z" or ".rar" => ("\uE8B7", Hue.Amber), _ => ("\uE8A5", Hue.Blue),
    };
    public override void Draw(Graphics g, float u, SizeF s)
    {
        float w = Math.Min(1500 * u, s.Width - 192 * u), x = (s.Width - w) / 2;
        Theme.Line(g, _dir == null ? _folder != null ? "Pick a folder" : "Send a file" : Places.FirstOrDefault(p => p.Item2 == _dir).Item1 ?? Path.GetFileName(_dir.TrimEnd('\\')) switch { "" => _dir, var n => n }, Theme.H(60 * u), Theme.L.Text, new RectangleF(x, 40 * u, w, 80 * u));
        if (_marked.Count > 0) Theme.Line(g, $"{_marked.Count} marked", Theme.T(30 * u, true), Theme.L.Go, new RectangleF(x, 50 * u, w, 60 * u), 1);
        _r ??= new Rows(M, "files" + GetHashCode()); _r.Clear();
        foreach (var it in _list)
        {
            var (gl, h) = it.Dir ? ("\uE8B7", Hue.Amber) : Kind(it.Name); bool on = _marked.Contains(it.Path);
            _r.Add(new RowLook { Glyph = on ? "\uE73E" : gl, Hue = on ? Hue.Green : h, Title = it.Name, Value = it.Sub, Key = it.Path, End = it.Dir ? "\uE76C" : null }, () => { if (it.Dir) Go(it.Path); else { _marked.Add(it.Path); Send(); } });
        }
        var v = new RectangleF(x, 140 * u, w - 22 * u, s.Height - 270 * u);
        if (_r.Any) _r.Draw(g, u, v, rowH: 80); else Kit.Empty(g, u, v, _why.Length > 0 ? _why : _folder != null ? "No folders in here" : "This folder is empty");
        bool file = _r.Any && _r.Sel < _list.Count && !_list[_r.Sel].Dir;
        Kit.Prompts(g, u, x, s.Height - 62 * u, ("A", file ? "Send" : _r.Any ? "Open" : null), ("X", file ? _marked.Contains(_list[_r.Sel].Path) ? "Unmark" : "Mark" : null), ("Y", _folder != null ? _dir != null && _why.Length == 0 ? "Use this folder" : null : _marked.Count > 0 ? "Send marked" : null), ("B", "Back"));
    }
    void Send() { F.Close(this); _done(_marked.ToList()); }
    public override void Nav(NavKey k)
    {
        switch (k)
        {
            case NavKey.B: if (_dir == null) F.Close(this); else if (Places.Any(p => p.Item2 == _dir)) Go(null); else Go(Directory.GetParent(_dir)?.FullName); break;
            case NavKey.A: _r?.Go(); break;
            case NavKey.X: if (_r is { Any: true } && _r.Sel < _list.Count && !_list[_r.Sel].Dir) { var p = _list[_r.Sel].Path; if (!_marked.Remove(p)) _marked.Add(p); } break;
            case NavKey.Y when _folder != null: if (_dir is { } here && _why.Length == 0) { F.Close(this); _folder(here); } break;
            case NavKey.Y: if (_marked.Count > 0) Send(); break;
            case NavKey.Up: _r?.Step(-1); break; case NavKey.Down: _r?.Step(1); break;
            case NavKey.LB: case NavKey.RB: ListStep.Repeating = true; for (int i = 0; i < 8; i++) _r?.Step(k == NavKey.LB ? -1 : 1); ListStep.Repeating = false; break;
        }
    }
    public override void Click(PointF p) { if (_r != null && _r.Hit(p)) _r.Go(); }
}
