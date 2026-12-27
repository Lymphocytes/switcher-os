using System.Drawing.Imaging;
using System.IO.Pipes;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;
using LinkCore;
using LinkToSwitch.UI;

namespace LinkToSwitch;

/// <summary>
/// Everything here as a menu of plain rows, for Switcher OS's Home-button menu. It asks for a page, gets the rows as text, and sends back which one was pressed.
/// Only programs of the same Windows user can connect, and nothing runs while no menu is open.
/// </summary>
internal static class MenuServer
{
    public const string Pipe = "LinkToSwitch.Menu";
    public static void Start() => new Thread(() => { while (true) { try { var p = new NamedPipeServerStream(Pipe, PipeDirection.InOut, 4, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly); p.WaitForConnection(); new Thread(() => new MenuTalk(p).Run()) { IsBackground = true, Name = "menu" }.Start(); } catch (Exception e) { Program.Log("menu: " + e.GetType().Name); Thread.Sleep(2000); } } }) { IsBackground = true, Name = "menu door" }.Start();
}

/// <summary>One row. A, X, Y, Adjust: what the buttons do. Go: the page A opens. Ask: A wants a text first.</summary>
internal sealed class MRow
{
    public string Id = "", Glyph = "", Title = "", Sub = "", End = "", Hue = ""; public bool Head, Info, Long, Sure; public bool? On; public float? Level;
    public Action? A, X, Y; public Action<int>? Adjust; public string AL = "", XL = "", YL = "", Go = ""; public (string Prompt, string Start, Action<string> Done)? Ask, AskY; public Bitmap? Pic; public float PicH;
    /// <summary>The phone this row is about.</summary>
    public Phone? P;
}

/// <summary>One open menu.</summary>
internal sealed class MenuTalk
{
    readonly NamedPipeServerStream _p; readonly object _w = new(); volatile bool _gone;
    string _page = ""; string _sent = ""; List<MRow> _rows = new(); readonly HashSet<string> _pics = new(); bool _queued; Phone? _heard;
    static readonly ConditionalWeakTable<Bitmap, string[]> _drawn = new(); static int _n;
    // what the phone answered for the page that's open
    readonly Dictionary<string, (List<JsonObject> L, string Why)> _got = new(); readonly HashSet<string> _asking = new(); string _find = ""; readonly Dictionary<string, (string Name, string Number)> _who = new(); readonly HashSet<string> _saved = new();
    bool _pairing;
    // Rows that ask for a text, by phone. Writing takes a while, and by then the page may be about another phone or the row may be gone.
    readonly Dictionary<(string, string), MRow> _asks = new(); Phone? _for;

    public MenuTalk(NamedPipeServerStream p) => _p = p;
    /// <summary>How many menus are open.</summary>
    public static int Open; 
    public void Run()
    {
        Interlocked.Increment(ref Open);
        void Mark() { Later(); }
        void Front(IntPtr window) => Out(new() { ["front"] = window.ToInt64() });
        void Paired(Device d) { if (_page != "pair") return; Say("Paired with " + d.Name); Out(new() { ["goto"] = "main" }); }
        Program.Ui(() => { Hub.Changed += Mark; Hub.Say += Say; Hub.Paired += Paired; Hub.Front += Front; });
        try
        {
            using var r = new StreamReader(_p, new UTF8Encoding(false), false, 4096, true);
            while (r.ReadLine() is { } line)
            {
                if (line.Length > 100_000 || JsonNode.Parse(line) is not JsonObject m) break;
                Program.Ui(() => Got(m));
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or System.Text.Json.JsonException) { }
        finally { Interlocked.Decrement(ref Open); _gone = true; Program.Ui(() => { Hub.Changed -= Mark; Hub.Say -= Say; Hub.Paired -= Paired; Hub.Front -= Front; Hear(null); Page(""); }); try { _p.Dispose(); } catch { } }
    }
    void Out(JsonObject o)
    {
        if (_gone) return; var b = Encoding.UTF8.GetBytes(o.ToJsonString() + "\n");
        // never on the interface thread: a menu that hangs mustn't hang this program
        Task.Run(() => { try { lock (_w) _p.Write(b); } catch { } });
    }
    void Say(string s) => Out(new() { ["say"] = s });

    void Got(JsonObject m)
    {
        if (_gone) return;
        if (m.Str("open") is { Length: > 0 } page) { Page(page); Send(true); return; }
        var id = m.Str("do"); var text = m["text"] != null ? m.Str("text") : null; var ph = m["phone"] != null ? m.Str("phone") : _heard?.Device.Id ?? "";
        var r = _rows.FirstOrDefault(x => x.Id == id && (x.P?.Device.Id ?? "") == ph) ?? (text != null ? _asks.GetValueOrDefault((ph, id)) : null); if (r == null) { if (text != null) Say("Not sent, this isn't open any more"); return; }
        if (text?.Length > 5000) text = text[..5000];
        _for = r.P;
        try { switch (m.Str("b"))
        {
            case "a": if (r.Ask is { } q) { if (text != null) q.Done(text); } else r.A?.Invoke(); break;
            case "x": if (r.XL != "Call" || Twice(r)) r.X?.Invoke(); break; case "y": if (r.AskY is { } y) { if (text != null) y.Done(text); } else r.Y?.Invoke(); break;
            case "left": r.Adjust?.Invoke(-1); break; case "right": r.Adjust?.Invoke(1); break;
        } }
        finally { _for = null; }
        Later();
    }
    void Page(string p)
    {
        if (_page == p) return; _page = p; if (!p.StartsWith("to:")) _find = "";
        bool pair = p == "pair"; if (_pairing && !pair) Hub.Host.Pairing.End(); _pairing = pair;
        if (p == "main" || p == "settings" || pair) Firewall.Look();
        if (p.StartsWith("chat:") && _got.TryGetValue("threads", out var g) && g.L.FirstOrDefault(t => "chat:" + t.Num("id") == p) is { } th) { th["read"] = true; _read.Add(Seen(th)); }
    }
    /// <summary>Texts opened here, so their dot stays away while the phone still calls them new.</summary>
    static readonly HashSet<string> _read = new();
    static string Seen(JsonObject t) => (Hub.Phone?.Device.Id ?? "") + "|" + t.Num("id") + "|" + t.Num("time");
    string _once = ""; long _onceAt;
    /// <summary>One press too many mustn't ring someone: the second press within a few seconds does it.</summary>
    bool Twice(MRow r)
    {
        if (_once == r.Id && Environment.TickCount64 - _onceAt < 5000) { _once = ""; return true; }
        _once = r.Id; _onceAt = Environment.TickCount64; Say("Press again to call " + r.Title); return false;
    }
    void Later() { if (_queued || _gone) return; _queued = true; Task.Delay(120).ContinueWith(_ => Program.Ui(() => { _queued = false; Send(false); })); }

    void Hear(Phone? p) { if (ReferenceEquals(_heard, p)) return; if (_heard != null && p != null && _page.Split(':')[0] is "chat" or "person" or "photo" or "notice") Out(new() { ["goto"] = "main" }); _who.Clear(); if (_heard != null) _heard.Changed -= News; _heard = p; if (p != null) p.Changed += News; _got.Clear(); }
    void News(string what)
    {
        if (what is "all") _got.Clear();
        foreach (var k in _got.Keys.Where(k => what switch { "messages" => k is "threads" || k.StartsWith("thread:"), "calls" => k == "calls", "photos" => k == "photos", "contacts" => k is "contacts" or "threads" or "calls", _ => false }).ToList()) Load(k, true);
        Later();
    }
    void Send(bool force)
    {
        if (_gone || _page.Length == 0) return; Hear(Hub.Phone); string title;
        try { _rows = new(); title = Build(); } catch (Exception e) { Program.Log("menu page: " + e.GetType().Name + " " + e.Message); _rows = new() { Inf("bad", "Something went wrong here", "Go back and try again") }; title = "Link to Switch"; }
        var a = new JsonArray(); var pics = new JsonObject(); var seen = new HashSet<string>();
        foreach (var r in _rows)
        {
            if (r.Id.Length == 0) r.Id = r.Title; var was = r.Id; for (int i = 2; !seen.Add(r.Id); i++) r.Id = was + "#" + i;
            var o = new JsonObject { ["id"] = r.Id, ["title"] = r.Title };
            void S(string k, string v) { if (v.Length > 0) o[k] = v; } void B(string k, bool v) { if (v) o[k] = true; }
            S("glyph", r.Glyph); S("sub", r.Sub); S("end", r.End); S("hue", r.Hue); S("al", r.AL); S("xl", r.XL); S("yl", r.YL); S("go", r.Go);
            B("head", r.Head); B("info", r.Info); B("long", r.Long); B("sure", r.Sure); B("a", r.A != null || r.Go.Length > 0 || r.Ask != null); B("x", r.X != null); B("y", r.Y != null || r.AskY != null); B("adj", r.Adjust != null);
            if (r.On is { } on) o["on"] = on; if (r.Level is { } lv) o["level"] = MathF.Round(lv, 2); if (r.Ask is { } q) { o["ask"] = q.Prompt; S("start", q.Start); } if (r.AskY is { } qy) { o["asky"] = qy.Prompt; S("starty", qy.Start); }
            r.P = _heard; if (r.Ask != null || r.AskY != null) { if (_asks.Count > 3000) _asks.Clear(); _asks[(_heard?.Device.Id ?? "", r.Id)] = r; }
            if (r.Pic != null)
            {
                var d = _drawn.GetValue(r.Pic, Draw); o["pic"] = d[0]; if (r.PicH > 0) o["pich"] = r.PicH; if (_pics.Add(d[0])) pics[d[0]] = d[1];
            }
            a.Add(o);
        }
        var all = new JsonObject { ["page"] = _page, ["title"] = title, ["phone"] = _heard?.Device.Id ?? "", ["name"] = Hub.Phone?.Name ?? "", ["linked"] = Hub.Phone?.On == true, ["count"] = Hub.Phone is { On: true } p ? p.Notices.Count(n => !n.Quiet) : 0, ["rows"] = a };
        var t = all.ToJsonString(); if (!force && t == _sent && pics.Count == 0) return; _sent = t; if (pics.Count > 0) all["pics"] = pics; Out(all);
    }
    static string[] Draw(Bitmap b)
    {
        const int Max = 900; bool clear = b.Tag is "card"; float k = Math.Min(1, Max / (float)Math.Max(b.Width, b.Height)); using var ms = new MemoryStream();
        using (var c = new Bitmap(Math.Max(1, (int)(b.Width * k)), Math.Max(1, (int)(b.Height * k)), PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(c)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(b, new Rectangle(0, 0, c.Width, c.Height)); }
            if (c.Width * c.Height < 170_000 || clear) c.Save(ms, ImageFormat.Png); // small ones may be round, so they keep their clear corners
            else { using var f = new Bitmap(c.Width, c.Height, PixelFormat.Format24bppRgb); using (var g = Graphics.FromImage(f)) g.DrawImage(c, new Rectangle(0, 0, c.Width, c.Height)); f.Save(ms, ImageFormat.Jpeg); }
        }
        return new[] { "p" + ++_n, Convert.ToBase64String(ms.ToArray()) };
    }

    // ------------------------------------------------------------------ what the phone knows

    /// <summary>A list from the phone, asked for once. Null while it's on its way.</summary>
    List<JsonObject>? Get(string key) { if (_got.TryGetValue(key, out var g)) return g.L; Load(key, false); return null; }
    string Why(string key) => _got.TryGetValue(key, out var g) ? g.Why : "";
    async void Load(string key, bool again)
    {
        if (Hub.Phone is not { On: true } p || !_asking.Add(key)) return;
        try
        {
            var (what, args) = key.StartsWith("thread:") ? ("thread", new JsonObject { ["id"] = long.Parse(key[7..]) }) : key == "photos" ? ("photos", new JsonObject { ["from"] = 0, ["max"] = 40 }) : (key, (JsonObject?)null);
            var a = await p.Ask(what, args, 30000); if (ReferenceEquals(p, _heard)) { var l = a.List("list").ToList(); if (key == "threads") foreach (var t in l) if (_read.Contains(Seen(t))) t["read"] = true; _got[key] = (l, ""); }
        }
        catch (Exception e) { if (!again || !_got.ContainsKey(key)) _got[key] = (new(), e.Message); }
        finally { _asking.Remove(key); }
        Later();
    }
    /// <summary>Does something on the phone and says how it went.</summary>
    async void Do(string what, JsonObject? a, string done = "", int ms = 15000, Action? then = null)
    {
        try { if ((_for ?? Hub.Phone) is not { } p) throw new Exception("No phone is linked"); await p.Ask(what, a, ms); if (done.Length > 0) Say(done); then?.Invoke(); } catch (Exception e) { Say(e.Message); }
        Later();
    }
    /// <summary>The window of this program, on one of its pages. The menu goes away and puts it in front.</summary>
    void See() { if (Tray.Main is not { } f) return; f.Bring(); f.Screen_.Go(); Out(new() { ["front"] = f.Handle.ToInt64() }); }
    void Window<T>() where T : Page { if (Tray.Main is not { } f) return; f.Bring(); f.Open<T>(); Out(new() { ["front"] = f.Handle.ToInt64() }); }

    // ------------------------------------------------------------------ pages

    static MRow Hd(string t) => new() { Title = t, Id = "h " + t, Head = true };
    static MRow Inf(string id, string t, string sub, string glyph = "\uE946") => new() { Id = id, Title = t, Sub = sub, Glyph = glyph, Info = true, Hue = "Grey" };
    void Add(MRow r) => _rows.Add(r);
    static string One(string s) => s.Replace('\r', ' ').Replace('\n', ' ');
    static string Ago(DateTime t) => MainForm.Ago(t);
    static Bitmap? Face(Phone p, string number, bool face) => face ? Pics.Get(p, "face", number, 128, true) : null;

    /// <summary>False, with a line that says why, when the phone can't give this now.</summary>
    bool Ok(Phone? p, string can, string what)
    {
        if (p == null) { Add(new MRow { Id = "pair", Glyph = "\uED14", Hue = "Blue", Title = "Add a phone", Sub = "One code brings the app and pairs it", Go = "pair" }); return false; }
        if (!p.On) { Add(Inf("off", p.Name + " isn't linked right now", "It comes back by itself when the phone is near")); return false; }
        if (can.Length > 0 && !p.Can.Contains(can)) { Add(Inf("can", $"The phone doesn't share its {what} yet", "On the phone, open Link to Switch, then Settings, then What the PC may see")); return false; }
        return true;
    }
    bool Listed(string key, string wait, string none)
    {
        var l = Get(key); if (l == null) { Add(Inf("wait", wait, "", "\uE895")); return false; }
        if (l.Count == 0) { Add(Inf("none", Why(key).Length > 0 ? Why(key) : none, "")); if (Why(key).Length > 0) Add(new MRow { Id = "again", Glyph = "\uE72C", Hue = "Blue", Title = "Try again", A = () => _got.Remove(key) }); return false; }
        return true;
    }

    string Build()
    {
        var p = Hub.Phone; int c = _page.IndexOf(':'); var (what, arg) = c < 0 ? (_page, "") : (_page[..c], _page[(c + 1)..]);
        switch (what)
        {
            case "notices": Notices(p); return "Notifications";
            case "notice": return OneNotice(p, arg);
            case "texts": Texts(p); return "Messages";
            case "chat": return Chat(p, arg);
            case "calls": Calls(p); return "Calls";
            case "person": return Person(p, arg);
            case "to": To(p, arg); return arg == "call" ? "Who do you want to call?" : "Who's it for?";
            case "photos": Photos(p); return "Photos";
            case "photo": return OnePhoto(p, arg);
            case "apps": Apps(p); return "Open an app on it";
            case "play": Play(); return "Play and sound";
            case "outs": Outs(arg); return arg == "talk" ? "Voices come out of" : "Play this PC's sound through";
            case "files": Files(p); return "Files";
            case "phones": PhoneList(); return "Phones";
            case "settings": Options(); return "Link to Switch settings";
            case "pair": Pair(); return "Add a phone";
            default: Main(p); return "Phone";
        }
    }

    void Main(Phone? p)
    {
        if (Firewall.Allowed == false && Hub.Phones.Count > 0) Add(new MRow { Id = "wall", Glyph = "\uE72E", Hue = "Red", Title = "Allow phones in", Sub = "Windows asks for your OK. Only your own network can reach this PC", Long = true, A = Wall });
        if (p == null) { Ok(p, "", ""); Add(Inf("what", "Link to Switch", "Your phone's notifications, texts, calls, photos and files here, over your own network. No account needed.")); Add(new MRow { Id = "set", Glyph = "\uE713", Hue = "Violet", Title = "Settings", Go = "settings" }); return; }
        if (p.On && p.Call is { } call) CallRows(p, call);
        // the phone itself: picking it opens its screen
        Add(new MRow { Id = "phone", Glyph = "\uE8EA", Hue = "Green", Title = p.Name, Sub = PhoneArt.Net(p), Pic = PhoneArt.Card(p), PicH = PhoneArt.CardH, A = () => { if (p.On) See(); else Say(p.Name + " isn't linked right now"); }, AL = p.On ? "Open its screen" : "" });
        if (!p.On) { Ok(p, "", ""); if (Addresses.HasVpn()) Add(Inf("vpn", "A VPN is on", "If the phone can't find this PC, allow local network access in the VPN's settings, or pause it.")); }
        else
        {
            if (p.Media is { } m) Add(new MRow { Id = "media", Glyph = m.Running ? "\uE769" : "\uE768", Hue = "Violet", Title = m.Title.Length > 0 ? m.Title : m.App, Sub = (m.Artist.Length > 0 ? m.Artist + ", " : "") + m.App, Pic = m.Art.Length > 0 ? Pics.Get(p, "art", m.Art, 256) : null, A = () => p.Send("media", ("do", "play")), AL = m.Running ? "Pause" : "Play", Adjust = d => p.Send("media", ("do", d < 0 ? "back" : "next")), X = () => p.Send("volume", ("step", -1)), XL = "Quieter", Y = () => p.Send("volume", ("step", 1)), YL = "Louder" });
            int n = p.Notices.Count(x => !x.Quiet);
            Add(new MRow { Id = "notices", Glyph = "\uEA8F", Hue = "Amber", Title = "Notifications", Sub = p.Notices.FirstOrDefault(x => !x.Quiet) is { } f ? One(f.Title + ": " + f.Text) : p.Notices.Count > 0 ? $"Nothing new, {p.Notices.Count} silent" : "All caught up", End = n > 0 ? n.ToString() : "", Go = "notices" });
            Add(new MRow { Id = "texts", Glyph = "\uE8BD", Hue = "Blue", Title = "Messages", Sub = "Read and answer texts", Go = "texts" });
            Add(new MRow { Id = "calls", Glyph = "\uE717", Hue = "Green", Title = "Calls", Sub = "You talk through the phone", Go = "calls" });
            Add(new MRow { Id = "photos", Glyph = "\uE91B", Hue = "Pink", Title = "Photos", Sub = "Look at them and save them here", Go = "photos" });
        }
        Add(new MRow { Id = "play", Glyph = "\uE7FC", Hue = "Green", Title = "Play and sound", Sub = "Phone as controller, voice chat, sound output", Go = "play" });
        if (p.On)
        {
            Add(Hd("On the phone"));
            Add(new MRow { Id = "ring", Glyph = "\uEA8F", Hue = "Red", Title = p.Ringing ? "Stop ringing" : "Find my phone", Sub = p.Ringing ? "It's ringing now" : "Rings loudly, even on silent", A = () => p.Send("ring", ("on", !p.Ringing)) });
            Add(new MRow { Id = "dnd", Glyph = "\uE708", Hue = "Violet", Title = "Do Not Disturb", Sub = p.Can.Contains("dnd") ? "" : "Allow it on the phone first", On = p.Facts.Flag("dnd"), A = () => Do("dnd", new JsonObject { ["on"] = !p.Facts.Flag("dnd") }) });
            var ring = p.Facts.Str("ringer", "on"); Add(new MRow { Id = "ringer", Glyph = ring == "silent" ? "\uE74F" : "\uE767", Hue = "Green", Title = "Ringer", End = ring switch { "silent" => "Silent", "vibrate" => "Vibrate", _ => "On" }, AL = "Change", A = () => Do("ringer", new JsonObject { ["to"] = ring switch { "on" => "vibrate", "vibrate" => "silent", _ => "on" } }) });
            Add(new MRow { Id = "apps", Glyph = "\uE71D", Hue = "Teal", Title = "Open an app on it", Go = "apps" });
            Add(new MRow { Id = "clip", Glyph = "\uE77F", Hue = "Amber", Title = "Copy my clipboard to it", Sub = "What you copied on this PC", A = () => { if (Clips.Text() is { Length: > 0 } t) Do("clip", new JsonObject { ["text"] = t }, "Copied to the phone"); else Say("There's no text on the clipboard"); } });
        }
        Add(Hd("Link to Switch"));
        Add(new MRow { Id = "files", Glyph = "\uE8B7", Hue = "Blue", Title = "Files", Sub = "Sent and received", Go = "files" });
        Add(new MRow { Id = "set", Glyph = "\uE713", Hue = "Violet", Title = "Settings", Go = "settings" });
        Add(new MRow { Id = "win", Glyph = "\uE740", Hue = "Grey", Title = "Open the big window", Sub = "Everything on the whole screen", A = Window<PhonePage> });
    }
    async void Wall() { Say("Say yes to Windows on the screen"); if (!await Firewall.Ask()) Say("Not allowed yet"); Later(); }

    void CallRows(Phone p, Call c)
    {
        var who = c.Name.Length > 0 ? c.Name : c.Number.Length > 0 ? c.Number : "Hidden number"; var pic = Face(p, c.Number, c.Face);
        if (c.State == "ringing")
        {
            Add(new MRow { Id = "answer", Glyph = "\uE717", Hue = "Green", Title = "Answer " + who, Sub = "Then talk through the phone", Pic = pic, A = () => Do("answer", null, "Answered. Talk through the phone"), AL = "Answer", X = () => Do("hangup", null, "Declined"), XL = "Decline" });
            Add(new MRow { Id = "decline", Glyph = "\uE778", Hue = "Red", Title = "Decline", A = () => Do("hangup", null, "Declined") });
        }
        else Add(new MRow { Id = "hangup", Glyph = "\uE778", Hue = "Red", Title = "Hang up", Sub = "In a call with " + who, Pic = pic, A = () => Do("hangup", null) });
    }

    // ---- notifications
    void Notices(Phone? p)
    {
        if (!Ok(p, "notifications", "notifications")) return; if (p!.Notices.Count == 0) { Add(Inf("none", "All caught up", "New ones show up here", "\uE73E")); return; }
        foreach (var n in p.Notices.Take(40))
            Add(new MRow
            {
                Id = "n " + n.Key, Glyph = "\uEA8F", Title = n.Title.Length > 0 ? n.Title : n.App, Sub = n.App + ": " + One(n.Text), End = Ago(n.Time), Long = true, Pic = (n.Face ? Pics.Get(p, "notice", n.Key, 160, true) : null) ?? Pics.Get(p, "icon", n.Pkg, 128), Go = "notice:" + n.Key, AL = "Open",
                X = n.Clear ? () => { p.Notices.Remove(n); p.Send("dismiss", ("key", n.Key)); } : null, XL = "Clear", AskY = n.Reply ? ("Reply to " + n.Title, "", t => Reply(n, t)) : null, YL = "Reply",
            });
        Add(new MRow { Id = "clear", Glyph = "\uE74D", Hue = "Red", Title = "Clear all", Sub = "They go away on the phone too", Sure = true, A = () => p.Send("dismissAll") });
    }
    void Reply(Notice n, string t) { if (t.Trim().Length > 0) Do("reply", new JsonObject { ["key"] = n.Key, ["text"] = t }, "Sent"); }
    string OneNotice(Phone? p, string key)
    {
        if (!Ok(p, "notifications", "notifications")) return "Notification"; var n = p!.Notices.FirstOrDefault(x => x.Key == key); if (n == null) { Add(Inf("gone", "This notification is gone", "")); return "Notification"; }
        Add(new MRow { Id = "text", Glyph = "\uEA8F", Title = n.Title.Length > 0 ? n.Title : n.App, Sub = n.Text, End = Ago(n.Time), Info = true, Long = true, Pic = Pics.Get(p, "icon", n.Pkg, 128) });
        if (n.Code.Length > 0) Add(new MRow { Id = "code", Glyph = "\uE8C8", Hue = "Green", Title = "Copy the code " + n.Code, A = () => { if (Clips.Put(() => Clipboard.SetText(n.Code))) Say("Copied " + n.Code); } });
        if (n.Reply) Add(new MRow { Id = "reply", Glyph = "\uE8BD", Hue = "Blue", Title = "Reply", Ask = ("Reply to " + n.Title, "", t => Reply(n, t)) });
        foreach (var (i, t) in n.Actions) Add(new MRow { Id = "act" + i, Glyph = "\uE768", Hue = "Violet", Title = t, A = () => Do("press", new JsonObject { ["key"] = n.Key, ["i"] = i }, "Done") });
        Add(new MRow { Id = "app", Glyph = "\uE8EA", Hue = "Teal", Title = "Open the app on the phone", A = () => Do("launch", new JsonObject { ["pkg"] = n.Pkg }, "Opened on the phone") });
        if (n.Text.Length > 0) Add(new MRow { Id = "copy", Glyph = "\uE77F", Hue = "Amber", Title = "Copy the text", A = () => { if (Clips.Put(() => Clipboard.SetText(n.Text))) Say("Copied"); } });
        if (n.Clear) Add(new MRow { Id = "clear", Glyph = "\uE74D", Hue = "Red", Title = "Clear it", A = () => { p.Notices.Remove(n); p.Send("dismiss", ("key", n.Key)); } });
        return n.App;
    }

    // ---- texts
    async void Sms(string to, string text, long thread)
    {
        if (text.Trim().Length == 0 || (_for ?? Hub.Phone) is not { } p) return; Say("Sending…");
        try { Say(await Texting.Send(p, to, text)); if (ReferenceEquals(p, _heard)) { Load("threads", true); if (thread >= 0) Load("thread:" + thread, true); } } catch (Exception e) { Say(e.Message); }
        Later();
    }
    void Texts(Phone? p)
    {
        if (!Ok(p, "messages", "messages")) return; Add(new MRow { Id = "new", Glyph = "\uE710", Hue = "Green", Title = "New message", Go = "to:text" });
        if (!Listed("threads", "Getting your messages…", "No texts on the phone yet")) return;
        foreach (var t in Get("threads")!.Take(60))
        {
            var to = t.Strings("to").ToArray(); long id = t.Num("id"); var name = t.Str("name"); bool one = to.Length == 1;
            Add(new MRow { Id = "t " + id, Glyph = one ? "\uE77B" : "\uE716", Hue = "Blue", Title = name, Sub = One(t.Str("text")), End = (t.Flag("read", true) ? "" : "● ") + Ago(Hub.Time(t)), Pic = Face(p!, to.FirstOrDefault() ?? "", t.Flag("face")), Go = "chat:" + id, AL = "Open", AskY = one ? ("Text to " + name, Texting.Kept(p, to[0]), x => Sms(to[0], x, id)) : null, YL = "Write", X = one ? () => Dial(name, to[0]) : null, XL = "Call" });
        }
    }
    string Chat(Phone? p, string id)
    {
        if (!Ok(p, "messages", "messages")) return "Messages"; var t = Get("threads")?.FirstOrDefault(x => x.Num("id").ToString() == id); var to = t?.Strings("to").ToArray() ?? Array.Empty<string>(); var name = t?.Str("name") ?? "Messages";
        if (t != null && to.Length == 1)
        {
            Add(new MRow { Id = "write", Glyph = "\uE8AC", Hue = "Blue", Title = "Write", Ask = ("Text to " + name, Texting.Kept(p, to[0]), x => Sms(to[0], x, long.Parse(id))) });
            Add(new MRow { Id = "call", Glyph = "\uE717", Hue = "Green", Title = "Call", Sure = true, A = () => Dial(name, to[0]) });
        }
        else if (t != null) Add(Inf("group", "A group", "Group texts can be read here, but answered only on the phone"));
        if (!Listed("thread:" + id, "Opening…", "Nothing here yet")) return name;
        // newest first, right under the buttons
        foreach (var m in Get("thread:" + id)!.TakeLast(60).Reverse())
        {
            bool mine = m.Flag("mine"); var pic = m.Str("pic"); var st = m.Str("state"); var text = m.Str("text");
            Add(new MRow { Id = "m " + m.Str("id"), Glyph = mine ? "\uE72A" : "\uE8BD", Hue = mine ? "Blue" : "Teal", Title = mine ? "You" : m.Str("from") is { Length: > 0 } f ? f : name, Sub = text.Length > 0 ? text : pic.Length > 0 ? "Picture" : "", End = st == "failed" ? "Not sent" : st == "sending" ? "Sending…" : Ago(Hub.Time(m)), Long = true, A = text.Length > 0 ? () => { if (Clips.Put(() => Clipboard.SetText(text))) Say("Copied"); } : null, AL = "Copy" });
            if (pic.Length > 0) Add(new MRow { Id = "mp " + m.Str("id"), Title = "", Info = true, Pic = Pics.Get(p!, "mms", pic, 640), PicH = 420 });
        }
        return name;
    }

    // ---- calls
    void Dial(string name, string number) { if ((_for ?? Hub.Phone) is { } p && !p.Can.Contains("dial")) { Say("Allow calls on the phone first"); return; } Do("dial", new JsonObject { ["number"] = number }, "Calling on the phone"); }
    void Calls(Phone? p)
    {
        if (!Ok(p, "calls", "calls")) return; if (p!.Call is { } now) CallRows(p, now);
        Add(new MRow { Id = "dial", Glyph = "\uE717", Hue = "Green", Title = "Call someone", Sub = "Pick a contact or type a number", Go = "to:call" });
        if (!Listed("calls", "Getting your calls…", "No calls yet")) return; Add(Hd("Recent")); int i = 0;
        foreach (var c in Get("calls")!.Take(50))
        {
            var num = c.Str("number"); var name = c.Str("name"); var k = "c" + i++; _who[k] = (name, num); long s = c.Num("secs"); var t = Hub.Time(c);
            Add(new MRow { Id = "c " + t.Ticks, Glyph = c.Str("kind") switch { "in" => "\uE77E", "out" => "\uE77D", _ => "\uE77C" }, Hue = c.Str("kind") == "missed" ? "Red" : "Blue", Title = name, Sub = c.Str("kind") switch { "in" => "Came in", "out" => "You called", "missed" => "Missed", "declined" => "Declined", var o => o } + (s > 0 ? s < 60 ? $", {s} s" : $", {s / 60} min" : ""), End = Ago(t), Pic = Face(p, num, c.Flag("face")), Go = num.Length > 0 ? "person:" + k : "" });
        }
    }
    string Person(Phone? p, string key)
    {
        if (!Ok(p, "", "")) return "Calls"; if (!_who.TryGetValue(key, out var w)) { Add(Inf("gone", "This call isn't in the list any more", "")); return "Calls"; }
        Add(new MRow { Id = "call", Glyph = "\uE717", Hue = "Green", Title = "Call", Sub = w.Number, A = () => Dial(w.Name, w.Number) });
        Add(new MRow { Id = "text", Glyph = "\uE8BD", Hue = "Blue", Title = "Send a text", Ask = ("Text to " + w.Name, Texting.Kept(p, w.Number), t => Sms(w.Number, t, -1)) });
        Add(new MRow { Id = "copy", Glyph = "\uE77F", Hue = "Amber", Title = "Copy the number", A = () => { if (Clips.Put(() => Clipboard.SetText(w.Number))) Say("Copied"); } });
        return w.Name;
    }
    void To(Phone? p, string why)
    {
        if (!Ok(p, "", "")) return; bool call = why == "call"; var q = _find.Trim(); var digits = new string(q.Where(char.IsDigit).ToArray());
        Add(new MRow { Id = "find", Glyph = "\uE721", Hue = "Blue", Title = q.Length > 0 ? q : "Search, or type a number", Sub = q.Length > 0 ? "Search again" : "", Ask = ("Name or number", _find, t => _find = t) });
        void One(string id, string name, string number, Bitmap? pic) => Add(call ? new MRow { Id = id, Glyph = "\uE77B", Hue = "Teal", Title = name, Sub = number, Pic = pic, Sure = true, A = () => Dial(name, number), AL = "Call" } : new MRow { Id = id, Glyph = "\uE77B", Hue = "Teal", Title = name, Sub = number, Pic = pic, Ask = ("Text to " + name, Texting.Kept(p, number), t => Sms(number, t, -1)), AL = "Write" });
        if (digits.Length >= 3 && q.All(c => char.IsDigit(c) || " +-().".Contains(c))) One("num", q, "Use this number", null);
        if (_rows[^1].Id == "num") { var r = _rows[^1]; if (call) r.A = () => Dial(q, q); else r.Ask = ("Text to " + q, Texting.Kept(p, q), t => Sms(q, t, -1)); }
        if (!Listed("contacts", "Getting your contacts…", "No contacts on the phone")) return; int i = 0;
        foreach (var c in Get("contacts")!.Where(c => q.Length == 0 || c.Str("name").Contains(q, StringComparison.CurrentCultureIgnoreCase) || digits.Length >= 3 && new string(c.Str("number").Where(char.IsDigit).ToArray()).Contains(digits)).Take(150)) One("p" + i++ + c.Str("number"), c.Str("name"), c.Str("number"), i <= 40 ? Face(p!, c.Str("number"), c.Flag("face")) : null);
    }

    // ---- photos
    void Photos(Phone? p)
    {
        if (!Ok(p, "photos", "photos")) return; Add(new MRow { Id = "all", Glyph = "\uE91B", Hue = "Pink", Title = "All photos on the big screen", A = Window<PhotosPage> });
        if (!Listed("photos", "Getting your photos…", "No photos on the phone yet")) return;
        foreach (var x in Get("photos")!) { var id = x.Str("id"); Add(new MRow { Id = "f " + id, Glyph = "\uE91B", Hue = "Pink", Title = Hub.Time(x).ToString("ddd d MMM, ") + Hub.Time(x).ToString("t"), Sub = x.Str("album"), End = _saved.Contains(p!.Device.Id + id) ? "Saved" : "", Pic = Pics.Get(p!, "thumb", id, 360), Go = "photo:" + id, AL = "Look", X = () => Save(p, id), XL = "Save" }); }
    }
    void Save(Phone p, string id) { Say("Saving…"); Do("sendphoto", new JsonObject { ["id"] = id }, "", 600_000, () => _saved.Add(p.Device.Id + id)); }
    string OnePhoto(Phone? p, string id)
    {
        if (!Ok(p, "photos", "photos")) return "Photo"; var x = Get("photos")?.FirstOrDefault(y => y.Str("id") == id); var b = Pics.Get(p!, "photo", id, 1280) ?? Pics.Get(p!, "thumb", id, 360);
        Add(new MRow { Id = "pic", Title = "", Info = true, Pic = b, PicH = 640 });
        Add(new MRow { Id = "save", Glyph = "\uE896", Hue = "Green", Title = _saved.Contains(p!.Device.Id + id) ? "Saved in Pictures" : "Save on this PC", A = () => Save(p, id) });
        return x != null ? Hub.Time(x).ToString("d MMMM yyyy") : "Photo";
    }

    void Apps(Phone? p)
    {
        if (!Ok(p, "", "") || !Listed("apps", "Getting them from the phone…", "No apps found")) return; int i = 0;
        foreach (var a in Get("apps")!.Take(1000)) { var pkg = a.Str("pkg"); Add(new MRow { Id = pkg, Glyph = "\uE71D", Title = a.Str("name"), Pic = i++ < 60 ? Pics.Get(p!, "icon", pkg, 128) : null, A = () => Do("launch", new JsonObject { ["pkg"] = pkg }, "Opened on the phone") }); }
    }

    // ---- sound and controllers
    static void Set(Action a) { a(); Settings.Save(); }
    void Play()
    {
        var s = Settings.Now; var on = Hub.Phones.Where(p => p.On).ToList(); var outs = Sounds.Outputs; Add(Hd("Sound"));
        Add(new MRow { Id = "out", Glyph = "\uE767", Hue = "Violet", Title = "Play this PC's sound through", Sub = outs.FirstOrDefault(d => d.IsDefault)?.Name ?? "Nothing found", Go = "outs:pc" });
        foreach (var p in on) Add(new MRow { Id = "hear" + p.Device.Id, Glyph = "\uE8EA", Hue = "Blue", Title = "Also play it on " + p.Name, Sub = "Handy with earphones in the phone", On = Sounds.Hears(p), A = () => Sounds.Listen(p, !Sounds.Hears(p)) });
        Add(Hd("Voice chat")); foreach (var p in on) Add(new MRow { Id = "talk" + p.Device.Id, Glyph = "\uE720", Hue = Sounds.Talks(p) ? "Green" : "Grey", Title = p.Name, Sub = Sounds.Talks(p) ? "In the voice chat" : "On the phone: Play, then Voice chat", Info = true });
        Add(new MRow { Id = "mic", Glyph = "\uE720", Hue = "Teal", Title = "This PC's microphone joins in", Sub = "Phones that are listening hear it", On = s.PcMic, A = () => { Set(() => s.PcMic = !s.PcMic); Sounds.Again(); } });
        Add(new MRow { Id = "to", Glyph = "\uE8F2", Hue = "Amber", Title = "Voices from phones come out of", Sub = s.TalkTo.Length == 0 ? "Same as the PC's sound" : outs.FirstOrDefault(d => d.Id == s.TalkTo)?.Name ?? "Unplugged, so the usual one", Go = "outs:talk" });
        Add(Hd("Phone as a controller"));
        Add(new MRow { Id = "ctl", Glyph = "\uE7FC", Hue = "Green", Title = "Phones may control this PC", Sub = "Controller, touchpad and keyboard", On = s.PhonesControl, A = () => { Set(() => s.PhonesControl = !s.PhonesControl); if (!s.PhonesControl) foreach (var p in on) Input_.Pad(p, false); } });
        Add(new MRow { Id = "adm", Glyph = "\uE72E", Hue = "Blue", Title = "Touchpad and keyboard work everywhere", Sub = Hands.Asking ? "Windows is asking for the OK" : Hands.Trouble.Length > 0 ? Hands.Trouble : "Also here and in Home. Windows asks each time", On = Hands.On, A = () => { if (Hands.On) Hands.TurnOff(); else Hands.TurnOn(); } });
        foreach (var p in on.Where(Input_.PadOn)) Add(Inf("pad" + p.Device.Id, p.Name + " is a controller now", "Games see it as an Xbox-style controller", "\uE73E"));
        if (on.Count > 0) Add(Inf("how", "On the phone", "Open Link to Switch and tap Play. Every linked phone is its own controller and has its own voice."));
        if (Sounds.Trouble.Length > 0) Add(Inf("bad", Sounds.Trouble, ""));
    }
    void Outs(string which)
    {
        var s = Settings.Now; bool talk = which == "talk";
        if (talk) Add(new MRow { Id = "same", Glyph = "\uE767", Hue = "Green", Title = "Same as the PC's sound", End = s.TalkTo.Length == 0 ? "In use" : "", A = () => { Set(() => s.TalkTo = ""); Sounds.Again(); } });
        foreach (var d in Sounds.Outputs) Add(new MRow { Id = d.Id, Glyph = "\uE767", Hue = "Violet", Title = d.Name, End = (talk ? s.TalkTo == d.Id : d.IsDefault) ? "In use" : "", A = () => { if (talk) { Set(() => s.TalkTo = d.Id); Sounds.Again(); } else Sounds.Output(d.Id); } });
    }

    void Files(Phone? p)
    {
        Add(new MRow { Id = "send", Glyph = "\uE724", Hue = "Blue", Title = "Send files to the phone", Sub = "Pick them in the big window", A = Window<FilesPage> });
        Add(new MRow { Id = "dir", Glyph = "\uE8B7", Hue = "Amber", Title = "Open the folder", Sub = "Where files from the phone land", A = () => Win.Open(Settings.Now.Files) });
        if (Hub.Files.Count == 0) { Add(Inf("none", "Nothing sent or received yet", "On the phone, tap Send files, or Share and pick Link to Switch")); return; }
        Add(Hd("Latest")); int i = 0;
        foreach (var f in Hub.Files.Take(30)) Add(new MRow { Id = "f" + i++ + f.Name, Glyph = f.ToPhone ? "\uE74A" : "\uE896", Hue = f.State == 2 ? "Red" : "Teal", Title = f.Name, Sub = f.State == 2 ? f.Why : f.ToPhone ? "To the phone" : "From the phone", End = f.State == 0 ? (int)(f.Part * 100) + "%" : f.State == 1 ? "Done" : "", X = f.State == 0 ? () => f.Stop = true : null, XL = "Stop" });
    }

    void PhoneList()
    {
        foreach (var p in Hub.Phones) Add(new MRow { Id = p.Device.Id, Glyph = "\uE8EA", Hue = p.On ? "Green" : "Grey", Title = p.Name, Sub = p.On ? "Linked" : "Not linked, last seen " + Ago(p.Device.LastSeen.ToLocalTime()), End = ReferenceEquals(p, Hub.Phone) ? "In use" : "", AL = "Use this one", A = () => { Settings.Now.Phone = p.Device.Id; Settings.Save(); Tray.Main?.Follow(); if (!p.On) Say(p.Name + " is used as soon as it's linked again"); } });
        Add(new MRow { Id = "add", Glyph = "\uED14", Hue = "Blue", Title = "Add a phone", Sub = "One code brings the app and pairs it", Go = "pair" });
    }
    void Options()
    {
        var s = Settings.Now; Add(new MRow { Id = "phones", Glyph = "\uE8EA", Hue = "Green", Title = "Phones", Sub = Hub.Phones.Count == 0 ? "None yet" : string.Join(", ", Hub.Phones.Select(p => p.Name)), Go = "phones" });
        Add(new MRow { Id = "boot", Glyph = "\uE7E8", Hue = "Green", Title = "Start with Windows", Sub = "Quietly, in the background", On = Startup.On, A = () => Startup.On = !Startup.On });
        Add(new MRow { Id = "pop", Glyph = "\uEA8F", Hue = "Amber", Title = "Pop up notifications", Sub = "In the corner, also over games", On = s.Popups, A = () => Set(() => s.Popups = !s.Popups) });
        Add(new MRow { Id = "send", Glyph = "\uE77F", Hue = "Teal", Title = "Copy what I copy to the phone", On = s.SendClipboard, A = () => Set(() => s.SendClipboard = !s.SendClipboard) });
        if (Firewall.Allowed == true) Add(Inf("wall", "Windows lets phones in", "Only from your own network, and only to Link to Switch", "\uE73E")); else Add(new MRow { Id = "wall", Glyph = "\uE72E", Hue = "Red", Title = "Allow phones in", Sub = "Windows asks for your OK", A = Wall });
        if (Updater.WithSwitcher) Add(Inf("upd", "Updates", Updater.Status, "\uE895"));
        else Add(new MRow { Id = "upd", Glyph = "\uE895", Hue = "Green", Title = Updater.Ready is { } nv ? $"Update to {nv} now" : "Look for updates", Sub = Updater.Status, Long = true, A = () => { if (Updater.Ready != null) Updater.Put(false); else _ = Updater.Look(); } });
        if (!Updater.WithSwitcher) Add(new MRow { Id = "auto", Glyph = "\uE896", Hue = "Blue", Title = "Update by itself", Sub = "While you're not using it", On = s.AutoUpdate, A = () => Set(() => s.AutoUpdate = !s.AutoUpdate) });
        Add(new MRow { Id = "bug", Glyph = "\uE8BD", Hue = "Pink", Title = "Report a problem", Sub = "Sends us an issue on GitHub", A = () => { if (Tray.Main is not { } f) return; f.Bring(); Report.Begin(f); Out(new() { ["front"] = f.Handle.ToInt64() }); } });
    }
    void Pair()
    {
        if (Firewall.Allowed == false) { Add(new MRow { Id = "wall", Glyph = "\uE72E", Hue = "Red", Title = "First let phones in", Sub = "Press this and say yes to Windows. Then the code appears here", Long = true, A = Wall }); return; }
        if (Addresses.Local().Count == 0) { Add(Inf("net", "This PC isn't on a network", "Connect it to the same Wi-Fi as the phone")); return; }
        // the code stays good for as long as this page is open
        if (!_fresh) { _fresh = true; Task.Delay(60_000).ContinueWith(_ => Program.Ui(() => { _fresh = false; if (_page == "pair") Send(false); })); }
        var url = Hub.Code().Url(Hub.PageUrl); if (url != _qrFor) { _qr = Code(url); _qrFor = url; }
        Add(new MRow { Id = "qr", Title = "", Info = true, Pic = _qr, PicH = 450 });
        Add(Inf("how", "Point the phone's camera at the code", "It brings the app and pairs it. Already have the app? Tap Scan the code in it."));
        Add(Inf("num", "No camera? Use the numbers", "In the app, choose Pair without the camera. Both screens then show the same six numbers."));
        if (Hub.OwnPage) Add(Inf("type", "Or type this in the phone's browser", Hub.PageUrl.TrimEnd('/')[7..]));
        if (Addresses.HasVpn()) Add(Inf("vpn", "A VPN is on", "If the phone can't find this PC, allow local network access in the VPN's settings, or pause it."));
    }
    Bitmap? _qr; string _qrFor = ""; bool _fresh;
    static Bitmap Code(string url)
    {
        using var q = new QRCoder.QRCodeGenerator().CreateQrCode(url, QRCoder.QRCodeGenerator.ECCLevel.L, true); var m = q.ModuleMatrix; int n = m.Count, k = Math.Max(1, 880 / n); var b = new Bitmap(n * k, n * k);
        using var g = Graphics.FromImage(b); g.Clear(Color.White); using var ink = new SolidBrush(Color.FromArgb(255, 8, 12, 36)); for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) if (m[y][x]) g.FillRectangle(ink, x * k, y * k, k, k); return b;
    }
}
