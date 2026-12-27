using System.Text.Json.Nodes;
using LinkCore;
using LinkToSwitch.UI;

namespace LinkToSwitch;

/// <summary>The first tab: how the phone is doing, what's playing, and the quick switches.</summary>
internal sealed class PhonePage : Page
{
    public override string Glyph => "\uE8EA"; public override string Title => "Phone";
    Rows? _r; RectangleF _phone; bool _onPhone = true;

    void Do(string what, JsonObject? a = null, string? done = null) { if (P is { } p) F.Try(async () => await p.Ask(what, a), done); }

    void Fill(Phone p)
    {
        var r = _r!; r.Clear();
        if (!p.On)
        {
            r.Add(new RowLook { Glyph = "\uE946", Hue = Hue.Amber, Title = "Why isn't it linked?", Sub = "What to check on the phone and here" }, () => F.Ask("Looking for " + p.Name, "Open Link to Switch on the phone and check that it's on the same Wi-Fi as this PC." + (Addresses.HasVpn() ? " A VPN is on here: allow local network access in its settings, or pause it." : "") + (Firewall.Allowed == false ? " Windows Firewall also doesn't let phones in yet: turn that on under Settings." : ""), "OK", () => { }, "Close"));
            r.Add(new RowLook { Glyph = "\uED14", Hue = Hue.Blue, Title = "Pair it again, or add another", Sub = "Shows the code to scan" }, F.Pair);
            return;
        }
        if (p.Media is { } m) r.Add(new RowLook { Glyph = m.Running ? "\uE769" : "\uE768", Hue = Hue.Violet, Key = "media", Title = m.Title.Length > 0 ? m.Title : m.App, Sub = (m.Artist.Length > 0 ? m.Artist + ", " : "") + (m.Running ? "playing in " : "paused in ") + m.App }, () => p.Send("media", ("do", "play")));
        r.Add(new RowLook { Glyph = "\uEA8F", Hue = Hue.Red, Key = "ring", Title = p.Ringing ? "Stop ringing" : "Find my phone", Sub = p.Ringing ? "It's ringing now" : "Rings loudly, even on silent" }, () => { p.Send("ring", ("on", !p.Ringing)); });
        r.Add(new RowLook { Glyph = "\uE71D", Hue = Hue.Teal, Key = "app", Title = "Open an app on it", Sub = "Starts on the phone" }, () => F.Put(PickView.App(pkg => Do("launch", new JsonObject { ["pkg"] = pkg }, "Opened on the phone"))));
        r.Add(new RowLook { Glyph = "\uE708", Hue = Hue.Violet, Key = "dnd", Title = "Do Not Disturb", On = p.Facts.Flag("dnd"), Sub = p.Can.Contains("dnd") ? "" : "Allow it on the phone first" }, () => Do("dnd", new JsonObject { ["on"] = !p.Facts.Flag("dnd") }));
        var ring = p.Facts.Str("ringer", "on");
        r.Add(new RowLook { Glyph = ring == "silent" ? "\uE74F" : "\uE767", Hue = Hue.Green, Key = "ringer", Title = "Ringer", Value = ring switch { "silent" => "Silent", "vibrate" => "Vibrate", _ => "On" } }, () => Do("ringer", new JsonObject { ["to"] = ring switch { "on" => "vibrate", "vibrate" => "silent", _ => "on" } }));
        r.Add(new RowLook { Glyph = "\uE77F", Hue = Hue.Amber, Key = "clip", Title = "Copy my clipboard to it", Sub = "What you copied on this PC" }, () => { if (Clips.Text() is { Length: > 0 } t) F.Try(() => Clips.Send(p, t), "Copied to the phone"); else F.Toast("There's no text on the clipboard"); });
        if (Hub.Phones.Count > 1) r.Add(new RowLook { Glyph = "\uE8AB", Hue = Hue.Grey, Key = "other", Title = "Switch phones", Sub = $"{Hub.Phones.Count} are paired" }, () => F.Choose("Which phone?", "", Hub.Phones.Select(x => ("\uE8EA", x.Name + (x.On ? "" : " (not linked)"), x.On ? Hue.Green : Hue.Grey, (Action)(() => { Settings.Now.Phone = x.Device.Id; Settings.Save(); F.Follow(); if (!x.On) F.Toast(x.Name + " is used as soon as it's linked again"); }))).ToArray()));
    }

    public override void Draw(Graphics g, float u, RectangleF a)
    {
        var L = Theme.L; _r ??= new Rows(M, "phone");
        if (P is not { } p)
        {
            Theme.Line(g, "Your phone, on the big screen", Theme.H(72 * u), L.Text, new RectangleF(a.X, a.Y + 60 * u, a.Width, 90 * u));
            Theme.Para(g, "Notifications, texts, calls, photos, files and the phone's own screen, straight over your own network. Nothing goes through a company's servers, and there's no account.", Theme.T(34 * u), L.Mist, new RectangleF(a.X, a.Y + 170 * u, 1200 * u, 200 * u));
            _r.Clear(); _r.Add(new RowLook { Glyph = "\uED14", Hue = Hue.Blue, Title = "Add a phone", Sub = "One code brings the app and pairs it" }, F.Pair); _r.Draw(g, u, new RectangleF(a.X, a.Y + 390 * u, 760 * u, 110 * u), rowH: 100);
            return;
        }
        // the phone on the left with its name above it, what you can do on the right
        float cw = 560 * u, top = 172 * u, ph = a.Height - top - 14 * u, pw = Math.Min(cw - 90 * u, ph / PhoneArt.Height(p, 1)); ph = PhoneArt.Height(p, pw);
        Theme.Line(g, p.Name, Theme.H(58 * u), L.Text, new RectangleF(a.X, a.Y - 6 * u, cw, 70 * u));
        var model = PhoneArt.Model(p); Theme.Line(g, p.On ? (model.Length > 0 ? model + ", " : "") + Where(p) : PhoneArt.Net(p), Theme.T(26 * u, true), p.On ? L.Go : Theme.Warn, new RectangleF(a.X, a.Y + 62 * u, cw, 38 * u));
        if (p.On && p.Battery >= 0) { PhoneArt.Battery(g, new RectangleF(a.X, a.Y + 114 * u, 46 * u, 23 * u), p, L.Text); Theme.Line(g, p.Battery + "%" + (p.Charging ? ", charging" : ""), Theme.T(26 * u, true), L.Text, new RectangleF(a.X + 60 * u, a.Y + 107 * u, cw - 60 * u, 38 * u)); }
        _phone = new RectangleF(a.X + 24 * u, a.Y + top, pw, ph); float f = M.To("phone picked", _onPhone ? 1 : 0, 160); PhoneArt.Draw(g, _phone, p, f);
        Fill(p); float lx = a.X + cw + 60 * u; _r.Draw(g, u, new RectangleF(lx, a.Y, Math.Min(a.Right - lx, 1040 * u), a.Height), focus: !_onPhone, rowH: 92);
    }

    static string Where(Phone p)
    {
        var net = p.Facts.Str("net") switch { "wifi" => "Wi-Fi", "mobile" => "mobile data", _ => "" };
        var c = p.Facts.Str("carrier"); long bars = p.Facts.Num("bars", -1);
        return "Linked" + (c.Length > 0 ? "   " + c + (bars >= 0 ? bars switch { 0 => ", no signal", 1 => ", weak signal", 2 => ", fair signal", _ => ", good signal" } : "") : "") + (net.Length > 0 ? "   On " + net : "");
    }

    /// <summary>The phone was picked: its screen comes up here.</summary>
    void See()
    {
        if (P is { On: true }) F.Screen_.Go();
        else F.Toast((P?.Name ?? "The phone") + " isn't linked right now");
    }
    bool OnMedia => !_onPhone && P is { On: true, Media: not null } && _r?.KeyNow == "media";
    public override void Nav(NavKey k)
    {
        switch (k)
        {
            case NavKey.Up: if (!_onPhone) _r?.Step(-1); break; case NavKey.Down: if (!_onPhone) _r?.Step(1); break;
            case NavKey.A: if (_onPhone && P != null) See(); else _r?.Go(); break;
            case NavKey.Left: if (P != null) _onPhone = true; break; case NavKey.Right: _onPhone = false; break;
            case NavKey.X: case NavKey.Y: if (OnMedia) P!.Send("media", ("do", k == NavKey.X ? "back" : "next")); break;
            case NavKey.LT: case NavKey.RT: if (P is { On: true, Media: not null }) P.Send("volume", ("step", k == NavKey.LT ? -1 : 1)); break;
            case NavKey.Menu: F.Open<SettingsPage>(); break;
        }
    }
    public override (string, string?)[] Prompts() => new[] { ("A", _onPhone && P != null ? P.On ? "Open its screen" : null : OnMedia ? P!.Media!.Running ? "Pause" : "Play" : "Choose"), ("X", OnMedia ? "Previous" : null), ("Y", OnMedia ? "Next" : null), ("LT RT", P is { On: true, Media: not null } ? "Phone's volume" : null), ("LB RB", "Tabs"), ("B", (string?)"Close") };
    public override void Click(PointF p) { if (_r != null && _r.Hit(p)) { _onPhone = false; _r.Go(); } else if (P != null && _phone.Contains(p)) { _onPhone = true; See(); } }
}

/// <summary>Notifications, with the whole text next to the list.</summary>
internal sealed class NoticePage : Page
{
    public override string Glyph => "\uEA8F"; public override string Title => "Notifications";
    Rows? _r; string _key = "";
    /// <summary>Every linked phone's notifications, newest first. Two phones may use the same key, so a row's key has the phone in it.</summary>
    static List<(Phone P, Notice N)> All { get { var on = Hub.Phones.Where(p => p.On && p.Can.Contains("notifications")).ToList(); var l = on.SelectMany(p => p.Notices.Select(n => (P: p, N: n))); return (on.Count > 1 ? l.OrderByDescending(x => x.N.Time) : l).ToList(); } }
    static string Id(Phone p, string key) => p.Device.Id + "|" + key;
    (Phone P, Notice N)? Now { get { var k = _r?.KeyNow; foreach (var x in All) if (Id(x.P, x.N.Key) == k) return x; return null; } }

    /// <summary>Goes to one notification (its popup was clicked).</summary>
    public void Pick(Phone p, string key) { _key = Id(p, key); }

    public override void Draw(Graphics g, float u, RectangleF a)
    {
        _r ??= new Rows(M, "notices"); var L = Theme.L;
        var all = All; if (all.Count == 0 && !Blank.Ok(g, u, a, P, "notifications", "notifications")) { _r.Clear(); return; }
        bool many = Hub.Phones.Count(x => x.On) > 1; if (all.Count == 0) { _r.Clear(); Kit.Empty(g, u, a, "All caught up"); return; }
        var was = _key.Length > 0 ? _key : _r.KeyNow; int at = _r.Sel; _r.Clear();
        foreach (var (p, n) in all)
        {
            var it = n;
            _r.Add(new RowLook { Key = Id(p, n.Key), Title = n.Title, Hue = Hue.Blue, Paint = (gr, r, f) =>
            {
                float x = r.X + 22 * u + 10 * u * f; var ir = new RectangleF(x, r.Y + r.Height / 2 - 32 * u, 64 * u, 64 * u);
                Icon(gr, u, p, it, ir);
                var c = Theme.Mix(L.Text, L.Lit, f); var m = Theme.Mix(L.Mist, L.Lit, f); float tx = ir.Right + 22 * u; var t = (many ? p.Name + ", " : "") + MainForm.Ago(it.Time); var tf = Theme.T(23 * u); float w = Theme.Width(gr, t, tf), tw = r.Right - tx - 20 * u;
                Theme.Line(gr, t, tf, m, new RectangleF(r.Right - w - 22 * u, r.Y + 12 * u, w + 4 * u, 34 * u), 1);
                Theme.Line(gr, it.Title.Length > 0 ? it.Title : it.App, Theme.T(29 * u, true), c, new RectangleF(tx, r.Y + 10 * u, tw - w - 20 * u, 38 * u)); Theme.Line(gr, it.Text.Length > 0 ? it.Text.Replace('\n', ' ') : it.App, Theme.T(25 * u), m, new RectangleF(tx, r.Y + 50 * u, tw, 34 * u));
            } }, Act);
        }
        int i = _r.L.FindIndex(x => x.Key == was); _r.Sel = i >= 0 ? i : at; _key = "";
        float lw = 800 * u; _r.Draw(g, u, new RectangleF(a.X, a.Y, lw, a.Height), rowH: 98);
        if (Now is not var (sp, s)) return;
        var d = new RectangleF(a.X + lw + 60 * u, a.Y, a.Width - lw - 60 * u, a.Height); Theme.Fill(g, d, 28 * u, Theme.Fade(L.Panel, 0.85f));
        float px = d.X + 44 * u, pw = d.Width - 88 * u, y = d.Y + 40 * u; var big = new RectangleF(px, y, 96 * u, 96 * u); Icon(g, u, sp, s, big, true);
        Theme.Line(g, many ? s.App + " on " + sp.Name : s.App, Theme.T(26 * u, true), L.Mist, new RectangleF(px + 120 * u, y, pw - 120 * u, 40 * u)); Theme.Line(g, s.Title, Theme.H(42 * u), L.Text, new RectangleF(px + 120 * u, y + 38 * u, pw - 120 * u, 60 * u)); y += 132 * u;
        float ah = (s.Reply || s.Actions.Length > 0 || s.Code.Length > 0) ? 90 * u : 0, room = d.Bottom - y - 30 * u - ah; if (room > 40 * u) Theme.Para(g, s.Text, Theme.T(31 * u), L.Text, new RectangleF(px, y, pw, room));
        if (ah > 0)
        {
            float ax = px, ay = d.Bottom - 84 * u; var af = Theme.T(26 * u, true);
            foreach (var t in Can(s)) { float w = Theme.Width(g, t, af) + 44 * u; if (ax + w > d.Right - 30 * u) break; Theme.Fill(g, new RectangleF(ax, ay, w, 54 * u), 27 * u, L.Well); Theme.Line(g, t, af, L.Text, new RectangleF(ax, ay, w, 54 * u), 0); ax += w + 14 * u; }
        }
    }
    static IEnumerable<string> Can(Notice n) { if (n.Code.Length > 0) yield return "Copy " + n.Code; if (n.Reply) yield return "Reply"; foreach (var (_, t) in n.Actions) yield return t; }
    static void Icon(Graphics g, float u, Phone p, Notice n, RectangleF r, bool _ = false)
    {
        var app = Pics.Get(p, "icon", n.Pkg, 128); var face = n.Face ? Pics.Get(p, "notice", n.Key, 160, true) : null;
        if (face != null) { g.DrawImage(face, r); if (app != null) { float s = r.Width * 0.44f; g.DrawImage(app, r.Right - s * 0.8f, r.Bottom - s * 0.8f, s, s); } }
        else if (app != null) g.DrawImage(app, r); else { Theme.Fill(g, r, r.Width * 0.25f, Theme.L.Well); Theme.Pic(g, "\uEA8F", r.Width * 0.5f, Theme.L.Mist, r); }
    }

    void Act()
    {
        if (Now is not var (p, n)) return;
        var l = new List<(string, string, Hue, Action)>();
        if (n.Code.Length > 0) l.Add(("\uE8C8", "Copy the code " + n.Code, Hue.Green, () => { if (Clips.Put(() => Clipboard.SetText(n.Code))) F.Toast("Copied " + n.Code); }));
        if (n.Reply) l.Add(("\uE8BD", "Reply", Hue.Blue, () => Reply(p, n)));
        foreach (var (i, t) in n.Actions) l.Add(("\uE768", t, Hue.Violet, () => F.Try(async () => await p.Ask("press", new JsonObject { ["key"] = n.Key, ["i"] = i }), "Done")));
        l.Add(("\uE8EA", "Open the app on the phone", Hue.Teal, () => F.Try(async () => await p.Ask("launch", new JsonObject { ["pkg"] = n.Pkg }), "Opened on the phone")));
        if (n.Text.Length > 0) l.Add(("\uE77F", "Copy the text", Hue.Amber, () => { if (Clips.Put(() => Clipboard.SetText(n.Text))) F.Toast("Copied"); }));
        if (n.Clear) l.Add(("\uE74D", "Clear it", Hue.Red, () => Clear(p, n)));
        F.Choose(n.Title.Length > 0 ? n.Title : n.App, n.App, l.ToArray());
    }
    void Reply(Phone p, Notice n) { F.Type("Reply to " + n.Title, "", t => { if (t.Trim().Length > 0) F.Try(async () => await p.Ask("reply", new JsonObject { ["key"] = n.Key, ["text"] = t }), "Sent"); }); }
    static void Clear(Phone p, Notice n) { p.Notices.Remove(n); p.Send("dismiss", ("key", n.Key)); }
    public override void Nav(NavKey k)
    {
        switch (k)
        {
            case NavKey.Up: _r?.Step(-1); break; case NavKey.Down: _r?.Step(1); break; case NavKey.A: _r?.Go(); break;
            case NavKey.X: if (Now is var (p, n) && n.Clear) Clear(p, n); break;
            case NavKey.Y: if (Now is var (rp, r) && r.Reply) Reply(rp, r); break;
            case NavKey.Menu: if (All.Select(x => x.P).Distinct().ToList() is { Count: > 0 } on) F.Ask("Clear all notifications?", (on.Count > 1 ? "They go away on the phones too." : "They go away on the phone too.") + " Ones that can't be cleared stay.", "Clear all", () => { foreach (var x in on) x.Send("dismissAll"); }); break;
        }
    }
    public override (string, string?)[] Prompts() => new[] { ("A", Now != null ? "Options" : null), ("Y", Now?.N.Reply == true ? "Reply" : null), ("X", Now?.N.Clear == true ? "Clear" : null), ("Menu", All.Count > 0 ? "Clear all" : null), ("B", (string?)"Close") };
    public override void Click(PointF p) { if (_r != null && _r.Hit(p)) _r.Go(); }
}

/// <summary>What an empty screen says: no phone, not linked, or not allowed.</summary>
internal static class Blank
{
    public static bool Ok(Graphics g, float u, RectangleF a, Phone? p, string can, string what)
    {
        string? big = p == null ? "Add a phone first" : !p.On ? p.Name + " isn't linked right now" : !p.Can.Contains(can) ? $"The phone doesn't share its {what} yet" : null;
        if (big == null) return true;
        var sub = p == null ? "You'll find it under Phone" : !p.On ? "It comes back by itself when the phone is near" : "On the phone, open Link to Switch, then Settings, then What the PC may see";
        float y = a.Y + a.Height / 2 - 70 * u; Theme.Line(g, big, Theme.H(48 * u), Theme.L.Text, new RectangleF(a.X, y, a.Width, 70 * u), 0); Theme.Line(g, sub, Theme.T(30 * u), Theme.L.Mist, new RectangleF(a.X, y + 74 * u, a.Width, 46 * u), 0);
        return false;
    }
}
