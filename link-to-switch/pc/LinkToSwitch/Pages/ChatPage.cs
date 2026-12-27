using System.Text.Json.Nodes;
using LinkCore;
using LinkToSwitch.UI;

namespace LinkToSwitch;

/// <summary>Texts: conversations on the left, the open one on the right.</summary>
internal sealed class ChatPage : Page
{
    sealed record Thread(long Id, string Name, string[] To, string Text, DateTime Time, bool Read, bool Face);
    sealed record Msg(string Id, string From, string Text, string Pic, DateTime Time, bool Mine, string State);
    public override string Glyph => "\uE8BD"; public override string Title => "Messages";
    Rows? _r; List<Thread>? _threads; List<Msg>? _msgs; long _openId = -1, _loading = -1; string _why = ""; bool _in; float _up; // how far the chat is scrolled up
    readonly List<(long Thread, Msg M)> _sending = new(); readonly Dictionary<string, float> _tall = new(); int _seq; RectangleF _chat; float _most; readonly HashSet<long> _seen = new();

    public override void News(string what) { if (what == "all") { _threads = null; _msgs = null; _openId = -1; _in = false; _why = ""; _sending.Clear(); } if (what is "all" or "messages" or "contacts") { if (P is { On: true } && P.Can.Contains("messages")) { Load(); if (_openId >= 0) Read(_openId); } } }

    async void Load()
    {
        if (P is not { } p) return; int n = ++_seq;
        try { var a = await p.Ask("threads"); if (n != _seq) return; _threads = a.List("list").Select(t => new Thread(t.Num("id"), t.Str("name"), t.Strings("to").ToArray(), t.Str("text"), Hub.Time(t), t.Flag("read", true), t.Flag("face"))).ToList(); _why = ""; }
        catch (Exception e) { if (n == _seq) { _why = e.Message; _threads ??= new(); } }
        F.Invalidate();
    }
    async void Read(long id)
    {
        if (P is not { } p || _loading == id) return; _loading = id;
        try
        {
            var a = await p.Ask("thread", new JsonObject { ["id"] = id }); if (_openId != id) return;
            _msgs = a.List("list").Select(m => new Msg(m.Str("id"), m.Str("from"), m.Str("text"), m.Str("pic"), Hub.Time(m), m.Flag("mine"), m.Str("state"))).ToList();
            _sending.RemoveAll(s => s.Thread == id && s.M.State != "failed" && _msgs.Any(m => m.Mine && m.Text == s.M.Text && m.Time > s.M.Time.AddMinutes(-2)));
        }
        catch (Exception e) { if (_openId == id && _msgs == null) { _why = e.Message; _msgs = new(); } }
        finally { if (_loading == id) _loading = -1; }
        F.Invalidate();
    }
    Thread? Now => _threads != null && _r is { Any: true } && _r.Sel > 0 && _r.Sel <= _threads.Count ? _threads[_r.Sel - 1] : null;

    public override void Draw(Graphics g, float u, RectangleF a)
    {
        _r ??= new Rows(M, "chats"); var L = Theme.L;
        if (!Blank.Ok(g, u, a, P, "messages", "messages")) return;
        if (_threads == null) { Kit.Loading(g, u, a, "Getting your messages…", M); return; }
        var p = P!; var was = _r.KeyNow; bool first = _r.L.Count == 0; int at = _r.Sel; _r.Clear();
        _r.Add(new RowLook { Glyph = "\uE710", Hue = Hue.Green, Title = "New message", Key = "new" }, New);
        foreach (var t in _threads)
        {
            var it = t;
            _r.Add(new RowLook { Key = t.Id.ToString(), Title = t.Name, Hue = Hue.Blue, Paint = (gr, r, f) =>
            {
                var ir = new RectangleF(r.X + 20 * u + 10 * u * f, r.Y + r.Height / 2 - 33 * u, 66 * u, 66 * u); MainForm.Face(gr, u, p, it.Name, it.To.FirstOrDefault() ?? "", it.Face, ir, f); bool nw = !it.Read && !_seen.Contains(it.Id);
                var c = Theme.Mix(L.Text, L.Lit, f); var m = Theme.Mix(nw ? L.Text : L.Mist, L.Lit, f); var tm = MainForm.Ago(it.Time); var tf = Theme.T(23 * u); float w = Theme.Width(gr, tm, tf), tx = ir.Right + 20 * u, tw = r.Right - tx - 20 * u;
                Theme.Line(gr, tm, tf, m, new RectangleF(r.Right - w - 22 * u, r.Y + 12 * u, w + 4 * u, 34 * u), 1); Theme.Line(gr, it.Name, Theme.T(29 * u, true), c, new RectangleF(tx, r.Y + 10 * u, tw - w - 20 * u, 38 * u));
                Theme.Line(gr, it.Text.Replace('\n', ' '), Theme.T(25 * u, nw), m, new RectangleF(tx, r.Y + 50 * u, tw - (nw ? 30 * u : 0), 34 * u)); if (nw) Theme.Dot_(gr, r.Right - 32 * u, r.Y + 68 * u, 8 * u, Theme.Mix(L.Go, L.Lit, f));
            } }, () => { _in = true; _up = 0; });
        }
        int i = _r.L.FindIndex(x => x.Key == was); _r.Sel = first ? Math.Min(1, _threads.Count) : i >= 0 ? i : at;
        float lw = 720 * u; _r.Draw(g, u, new RectangleF(a.X, a.Y, lw, a.Height), !_in, 98);
        var n = Now; _chat = new RectangleF(a.X + lw + 60 * u, a.Y, a.Width - lw - 60 * u, a.Height);
        Theme.Fill(g, _chat, 28 * u, Theme.Fade(L.Panel, 0.85f)); if (_in) Theme.Ring(g, _chat, 28 * u, L.Edge, 3 * u);
        if (n == null) { Kit.Empty(g, u, _chat, _threads.Count == 0 ? _why.Length > 0 ? _why : "No texts on the phone yet" : "Pick a conversation"); return; }
        if (_openId != n.Id) { _openId = n.Id; _msgs = null; _up = 0; _tall.Clear(); Read(n.Id); }
        Bubbles(g, u, n, p);
    }

    void Bubbles(Graphics g, float u, Thread n, Phone p)
    {
        var L = Theme.L; var c = _chat; float x = c.X + 40 * u, w = c.Width - 80 * u, top = c.Y + 96 * u, bottom = c.Bottom - 26 * u;
        Theme.Line(g, n.Name, Theme.H(38 * u), L.Text, new RectangleF(x, c.Y + 22 * u, w, 56 * u));
        if (_msgs == null) { Kit.Loading(g, u, new RectangleF(c.X, top, c.Width, bottom - top), "Opening…", M); return; }
        var all = _msgs.Concat(_sending.Where(s => s.Thread == n.Id).Select(s => s.M)).ToList(); if (all.Count == 0) { Kit.Empty(g, u, c, _why); return; }
        var f = Theme.T(28 * u); var tf = Theme.T(23 * u); float bw = w * 0.76f, pad = 22 * u; bool group = n.To.Length > 1;
        var st = g.Save(); g.SetClip(new RectangleF(c.X, top - 4 * u, c.Width, bottom - top + 4 * u), System.Drawing.Drawing2D.CombineMode.Intersect);
        float Tall(Msg m) { var k = m.Id + (int)bw; if (!_tall.TryGetValue(k, out var h)) _tall[k] = h = Theme.Tall(g, m.Text, f, bw - pad * 2); return h; }
        float y = bottom + M.To("chat up", _up, 140), total = 0;
        for (int i = all.Count - 1; i >= 0; i--)
        {
            var m = all[i]; var pr = i > 0 ? all[i - 1] : null; bool day = pr == null || pr.Time.Date != m.Time.Date; bool tail = i == all.Count - 1 || all[i + 1].Mine != m.Mine || (all[i + 1].Time - m.Time).TotalMinutes > 8 || m.State.Length > 0;
            float th = m.Text.Length > 0 ? Tall(m) + pad * 1.3f : 0, ph = m.Pic.Length > 0 ? 300 * u : 0, meta = tail ? 34 * u : 0, from = group && !m.Mine && (pr == null || pr.From != m.From) ? 34 * u : 0, h = th + ph + (ph > 0 && th > 0 ? 8 * u : 0) + meta + from + 10 * u + (day ? 56 * u : 0);
            total += h; y -= h; if (y > bottom || y + h < top) continue;
            float by = y; if (day) { Theme.Line(g, m.Time.Date == DateTime.Today ? "Today" : m.Time.ToString("dddd d MMMM"), tf, L.Mist, new RectangleF(x, by + 6 * u, w, 40 * u), 0); by += 56 * u; }
            if (from > 0) { Theme.Line(g, m.From, Theme.T(23 * u, true), L.Mist, new RectangleF(x + 8 * u, by, w, 32 * u)); by += from; }
            if (ph > 0)
            {
                var b = Pics.Get(p, "mms", m.Pic, 640); float pw = b != null ? Math.Min(bw, ph * b.Width / b.Height) : 220 * u, hh = b != null ? pw * b.Height / b.Width : ph; var r = new RectangleF(m.Mine ? x + w - pw : x, by, pw, hh);
                if (b != null) { var s2 = g.Save(); using (var cl = Theme.Round(r, 20 * u)) g.SetClip(cl, System.Drawing.Drawing2D.CombineMode.Intersect); g.DrawImage(b, r); g.Restore(s2); } else { Theme.Fill(g, r, 20 * u, L.Well); Theme.Pic(g, "\uE91B", 60 * u, L.Mist, r); }
                by += ph + 8 * u;
            }
            if (th > 0)
            {
                float real = Math.Min(bw, g.MeasureString(m.Text, f, new SizeF(bw - pad * 2, 9000), StringFormat.GenericTypographic).Width + pad * 2 + 6 * u); var r = new RectangleF(m.Mine ? x + w - real : x, by, real, th);
                Theme.Fill(g, r, 24 * u, m.Mine ? m.State == "failed" ? Theme.Plate(Hue.Red) : Theme.Plate(Hue.Blue) : L.Well); Theme.Para(g, m.Text, f, m.Mine ? L.Lit : L.Text, new RectangleF(r.X + pad, r.Y + pad * 0.6f, real - pad * 2 + 8 * u, th)); by += th;
            }
            if (tail) Theme.Line(g, m.State == "failed" ? "Not sent" : m.State == "sending" ? "Sending…" : m.Time.ToString("t"), tf, m.State == "failed" ? Theme.Bad : L.Mist, new RectangleF(x + 6 * u, by + 2 * u, w - 12 * u, 32 * u), m.Mine ? 1 : -1);
        }
        _most = Math.Max(0, total - (bottom - top)); if (_up > _most) _up = _most;
        g.Restore(st);
    }

    void Write()
    {
        if (Now is not { } n || P is not { } p) return; _in = true;
        if (n.To.Length > 1) { F.Toast("Group texts can be read here, but answered only on the phone"); return; }
        F.Type("Text to " + n.Name, Texting.Kept(p, n.To[0]), t => Send(p, n.Id, n.To[0], t));
    }
    /// <summary>It goes through the phone it was started on, also when the screens are about another one by now.</summary>
    void Send(Phone p, long thread, string to, string text)
    {
        if (text.Trim().Length == 0) return;
        var m = new Msg("x" + Guid.NewGuid(), "", text, "", DateTime.Now, true, "sending"); if (ReferenceEquals(p, P)) { _sending.RemoveAll(s => s.Thread == thread && s.M.State == "failed" && s.M.Text == text); _sending.Add((thread, m)); _up = 0; }
        F.Try(async () =>
        {
            try { F.Toast(await Texting.Send(p, to, text)); if (!ReferenceEquals(p, P)) return; Load(); if (thread >= 0 && _openId == thread) Read(thread); }
            catch { int i = _sending.FindIndex(s => ReferenceEquals(s.M, m)); if (i >= 0) _sending[i] = (thread, m with { State = "failed" }); throw; }
        });
    }
    void New() => F.Put(PickView.Contact("Who's it for?", Start));
    /// <summary>Starts a text to somebody, also from Calls.</summary>
    public void Start(string name, string number) { if (P is { } p) F.Type("Text to " + name, Texting.Kept(p, number), t =>
    {
        var old = !ReferenceEquals(p, P) ? null : _threads?.FirstOrDefault(x => x.To.Length == 1 && Same(x.To[0], number)); if (old != null) { _r!.Sel = _threads!.IndexOf(old) + 1; _in = true; }
        Send(p, old?.Id ?? -1, number, t);
    }); }
    static bool Same(string a, string b) { string D(string s) { var d = new string(s.Where(char.IsDigit).ToArray()); return d.Length > 8 ? d[^8..] : d; } return D(a) == D(b) && D(a).Length > 0; }

    public override bool Back() { if (!_in) return false; _in = false; return true; }
    public override void Nav(NavKey k)
    {
        if (_in)
            switch (k)
            {
                case NavKey.Up: _up = Math.Min(_most, _up + 120 * U); break; case NavKey.Down: _up = Math.Max(0, _up - 120 * U); break;
                case NavKey.A: case NavKey.Y: Write(); break; case NavKey.Left: _in = false; break; case NavKey.X: CallNow(); break;
            }
        else
            switch (k)
            {
                case NavKey.Up: _r?.Step(-1); break; case NavKey.Down: _r?.Step(1); break; case NavKey.A: _r?.Go(); if (Now is { } t && _in) _seen.Add(t.Id); break;
                case NavKey.Right: if (Now != null) { _in = true; _seen.Add(Now.Id); } break; case NavKey.Y: Write(); break; case NavKey.X: CallNow(); break;
            }
    }
    void CallNow() { if (Now is { To.Length: 1 } n) F.Page<CallsPage>().Dial(n.Name, n.To[0]); }
    public override void Wheel(int d) { if (_in) _up = Math.Clamp(_up + d * U, 0, _most); else _r?.Step(d > 0 ? -1 : 1); }
    public override (string, string?)[] Prompts() => _in ? new[] { ("A", "Write"), ("Up Down", (string?)null), ("X", Now is { To.Length: 1 } ? "Call" : null), ("B", (string?)"Back") } : new[] { ("A", "Open"), ("Y", Now != null ? "Write" : null), ("X", Now is { To.Length: 1 } ? "Call" : null), ("B", (string?)"Close") };
    public override void Click(PointF p) { if (_chat.Contains(p) && Now != null) { if (_in) Write(); else { _in = true; _seen.Add(Now.Id); } } else if (_r != null && _r.Hit(p)) { _in = false; if (_r.Sel == 0) _r.Go(); } }
}

/// <summary>Recent calls and dialling. You talk through the phone.</summary>
internal sealed class CallsPage : Page
{
    sealed record Past(string Number, string Name, bool Known, bool Face, DateTime Time, long Secs, string Kind);
    public override string Glyph => "\uE717"; public override string Title => "Calls";
    /// <summary>What happened with a call, in words.</summary>
    public static string How(string kind, long secs) => kind switch { "in" => "Came in", "out" => "You called", "missed" => "Missed", "declined" => "Declined", "blocked" => "Blocked", "elsewhere" => "Answered on another device", "voicemail" => "Voicemail", var o => o } + (secs > 0 ? secs < 60 ? $", {secs} s" : $", {secs / 60} min" : "");
    Rows? _r; List<Past>? _all; string _why = "";
    public override void News(string what) { if (what == "all") _all = null; if (what is "all" or "calls" or "contacts" && P is { On: true } p && p.Can.Contains("calls")) Load(p); }
    async void Load(Phone p)
    {
        try { _all = (await p.Ask("calls")).List("list").Select(c => new Past(c.Str("number"), c.Str("name"), c.Flag("known"), c.Flag("face"), Hub.Time(c), c.Num("secs"), c.Str("kind"))).ToList(); _why = ""; } catch (Exception e) { _all ??= new(); _why = e.Message; }
        F.Invalidate();
    }
    public void Dial(string name, string number)
    {
        if (P is not { } p) return; if (!p.Can.Contains("dial")) { F.Toast("Allow calls on the phone first"); return; }
        F.Ask("Call " + name + "?", (name == number ? "" : number + ". ") + "The call runs on the phone, so talk and listen there.", "Call", () => F.Try(async () => await p.Ask("dial", new JsonObject { ["number"] = number }), "Calling on the phone"));
    }
    public override void Draw(Graphics g, float u, RectangleF a)
    {
        _r ??= new Rows(M, "calls"); var L = Theme.L; if (!Blank.Ok(g, u, a, P, "calls", "calls")) return; var p = P!;
        if (_all == null) { Kit.Loading(g, u, a, "Getting your calls…", M); return; }
        var was = _r.KeyNow; int at = _r.Sel; _r.Clear();
        if (p.Call is { State: "active" } now) { var s = TimeSpan.FromMilliseconds(Environment.TickCount64 - now.At); _r.Add(new RowLook { Glyph = "\uE778", Hue = Hue.Red, Key = "now", Title = "Hang up", Sub = "In a call" + (now.Name.Length > 0 ? " with " + now.Name : ""), Value = $"{(int)s.TotalMinutes}:{s.Seconds:00}" }, () => F.Try(async () => await p.Ask("hangup"))); }
        _r.Add(new RowLook { Glyph = "\uE717", Hue = Hue.Green, Key = "dial", Title = "Call someone", Sub = "Pick a contact or type a number" }, () => F.Put(PickView.Contact("Who do you want to call?", Dial)));
        if (_all.Count > 0) _r.Head("Recent");
        foreach (var c in _all)
        {
            var it = c;
            _r.Add(new RowLook { Key = c.Time.Ticks + c.Number, Title = c.Name, Hue = Hue.Blue, Paint = (gr, r, f) =>
            {
                var ir = new RectangleF(r.X + 20 * u + 10 * u * f, r.Y + r.Height / 2 - 33 * u, 66 * u, 66 * u); MainForm.Face(gr, u, p, it.Known ? it.Name : "", it.Number, it.Face, ir, f); bool miss = it.Kind == "missed"; var c1 = Theme.Mix(miss ? Theme.Bad : L.Text, L.Lit, f); var m = Theme.Mix(L.Mist, L.Lit, f); float tx = ir.Right + 22 * u;
                Theme.Line(gr, it.Name, Theme.T(30 * u, true), c1, new RectangleF(tx, r.Y + 8 * u, r.Width - 420 * u, 40 * u)); Theme.Pic(gr, it.Kind switch { "in" => "\uE77E", "out" => "\uE77D", _ => "\uE77C" }, 26 * u, m, new RectangleF(tx, r.Y + 50 * u, 28 * u, 28 * u));
                Theme.Line(gr, How(it.Kind, it.Secs), Theme.T(25 * u), m, new RectangleF(tx + 38 * u, r.Y + 47 * u, r.Width - 460 * u, 34 * u)); Theme.Line(gr, (it.Time.Date == DateTime.Today ? "" : MainForm.Ago(it.Time) + "  ") + it.Time.ToString("t"), Theme.T(26 * u), m, new RectangleF(r.Right - 330 * u, r.Y, 306 * u, r.Height), 1);
            } }, () => Pick(it));
        }
        int i = _r.L.FindIndex(x => x.Key == was); _r.Sel = i >= 0 ? i : at; float w = Math.Min(1300 * u, a.Width); _r.Draw(g, u, new RectangleF(a.X, a.Y, w, a.Height), rowH: 92);
        if (_all.Count == 0) Kit.Empty(g, u, new RectangleF(a.X, a.Y + 120 * u, a.Width, a.Height - 120 * u), _why.Length > 0 ? _why : "No calls yet");
    }
    void Pick(Past c)
    {
        if (c.Number.Length == 0) { F.Toast("That number was hidden"); return; }
        F.Choose(c.Name, c.Name == c.Number ? "" : c.Number, ("\uE717", "Call", Hue.Green, () => Dial(c.Name, c.Number)), ("\uE8BD", "Send a text", Hue.Blue, () => F.Page<ChatPage>().Start(c.Name, c.Number)), ("\uE77F", "Copy the number", Hue.Amber, () => { if (Clips.Put(() => Clipboard.SetText(c.Number))) F.Toast("Copied"); }));
    }
    public override void Nav(NavKey k) { if (k == NavKey.Up) _r?.Step(-1); else if (k == NavKey.Down) _r?.Step(1); else if (k == NavKey.A) _r?.Go(); else if (k == NavKey.X && P?.Call != null) F.Try(async () => await P!.Ask("hangup")); }
    public override (string, string?)[] Prompts() => new[] { ("A", "Choose"), ("X", P?.Call != null ? "Hang up" : null), ("LB RB", "Tabs"), ("B", (string?)"Close") };
    public override void Click(PointF p) { if (_r != null && _r.Hit(p)) _r.Go(); }
}
