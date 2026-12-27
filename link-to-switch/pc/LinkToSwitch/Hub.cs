using System.Collections.Specialized;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using LinkCore;
using LinkToSwitch.UI;

namespace LinkToSwitch;

internal sealed record Notice(string Key, string Pkg, string App, string Title, string Text, DateTime Time, bool Reply, bool Clear, bool Face, bool Quiet, string Code, (int I, string Title)[] Actions);
internal sealed record Playing(bool On, string Title, string Artist, string App, bool Running, long Pos, long Len, string Art, long At);
internal sealed record Call(string State, string Number, string Name, bool Face, long At);

/// <summary>What this PC knows about one phone. Everything here belongs to the interface thread.</summary>
internal sealed class Phone
{
    public readonly Device Device;
    public PhoneSession? S;
    public bool On => S is { Alive: true };
    public JsonObject Facts = new();
    public HashSet<string> Can = new();
    public List<Notice> Notices = new();
    public Playing? Media; public Call? Call;
    public bool Ringing;
    public Phone(Device d) => Device = d;

    public int Battery => (int)Facts.Num("battery", -1);
    public bool Charging => Facts.Flag("charging");
    public string Name => Device.Name;

    /// <summary>Something on the phone changed: messages, photos, calls or contacts.</summary>
    public event Action<string>? Changed;
    public void Raise(string what) => Changed?.Invoke(what);

    /// <summary>A question to the phone. The answer comes on the interface thread; what went wrong as a sentence.</summary>
    public async Task<JsonObject> Ask(string what, JsonObject? args = null, int ms = 15000)
    {
        if (S is not { Alive: true } s) throw new Exception("The phone isn't linked right now");
        JsonObject a;
        try { a = await s.Ask(what, args, ms); }
        catch (TimeoutException) { throw new Exception("The phone didn't answer"); }
        catch (IOException) { throw new Exception("The phone disconnected"); }
        if (a.Str("error") is { Length: > 0 } e) throw new Exception(e);
        return a;
    }
    public void Send(string t, params (string, JsonNode?)[] more) => S?.Send(t, more);
}

/// <summary>A file on its way, for the list and the line at the bottom.</summary>
internal sealed class Moving
{
    public string Name = "", Path = "", Why = ""; public bool ToPhone; public long Size = -1, Done; public int State; // 0 going, 1 done, 2 failed
    public DateTime At = DateTime.Now; public volatile bool Stop;
    public float Part => Size > 0 ? Math.Clamp(Done / (float)Size, 0, 1) : 0;
}

/// <summary>The link with the phones, for the screens. Its events come on the interface thread.</summary>
internal static class Hub
{
    public static LinkHost Host = null!;
    static WebDoor? _web;
    public static readonly List<Phone> Phones = new();
    public static readonly List<Moving> Files = new();
    public static bool Moving => Files.Any(f => f.State == 0);
    public static event Action? Changed;
    public static event Action<Phone, Notice>? NewNotice;
    public static event Action<Phone>? CallChanged;
    /// <summary>A short line for the person.</summary>
    public static event Action<string>? Say;
    public static event Action<Device>? Paired;
    public static event Action<Phone, bool>? Linked;
    public static event Action<bool>? AppDownload;
    public static event Action<Phone>? Hey;
    public static event Action<Phone, JsonObject>? Other;
    /// <summary>This program's window has a question, so a menu that's open makes way for it.</summary>
    public static event Action<IntPtr>? Front;
    public static void ToFront(IntPtr window) => Front?.Invoke(window);
    public static void Touch() => Changed?.Invoke();
    public static void Tell(string s) => Say?.Invoke(s);

    static byte[] Lock(byte[] b) => ProtectedData.Protect(b, null, DataProtectionScope.CurrentUser);
    static byte[] Unlock(byte[] b) => ProtectedData.Unprotect(b, null, DataProtectionScope.CurrentUser);

    /// <summary>The phone the screens are about: the one picked, or else one that's linked.</summary>
    public static Phone? Phone => Phones.FirstOrDefault(p => p.Device.Id == Settings.Now.Phone && p.On) ?? Phones.FirstOrDefault(p => p.On) ?? Phones.FirstOrDefault(p => p.Device.Id == Settings.Now.Phone) ?? Phones.FirstOrDefault();

    public static string Apk => Path.Combine(AppContext.BaseDirectory, "LinkToSwitch.apk");
    /// <summary>Where the QR code sends phones that don't have the app yet.</summary>
    public static string PageUrl => Settings.Now.Page.Length > 0 ? Settings.Now.Page : $"http://{Addresses.Local().FirstOrDefault()?.ToString() ?? "127.0.0.1"}:{_web?.Port ?? 47812}/";
    public static bool OwnPage => Settings.Now.Page.Length == 0;

    public static void Start(int port)
    {
        Task.Run(Tidy); Firewall.Read(); _dev = new Devices(Path.Combine(Program.Folder, "link"), Lock, Unlock);
        Addresses.Closed = Addresses.Only == null && (Firewall.Allowed == false || _dev.All.Count == 0); // nothing on the network before there is a phone, or one is being added
        foreach (var d in _dev.All) Phones.Add(new Phone(d));
        Open(port);
    }
    static Devices _dev = null!;
    /// <summary>Phones may come in now, so start listening to the network too.</summary>
    public static void OpenUp(bool pairing = false)
    {
        if (!Addresses.Closed || Firewall.Allowed == false || Host == null || !pairing && Phones.Count == 0) return; Addresses.Closed = false; var old = Host; int port = old.Port;
        try { _web?.Dispose(); old.Dispose(); Open(port); Host.ConfirmNumbers = old.ConfirmNumbers; }
        catch (System.Net.Sockets.SocketException e) { Program.Log("open: " + e.Message); Tell("Restart Link to Switch to let phones in"); }
    }
    /// <summary>The code for adding a phone. From here on phones can reach this PC, if Windows Firewall lets them.</summary>
    public static LinkCore.PairLink Code() { OpenUp(true); return Host.Link(); }
    static void Open(int port)
    {
        Host = new LinkHost(_dev, port) { PcName = Environment.MachineName, Log = Program.Log, Incoming = Receive };
        Host.Welcome = () => new JsonObject { ["look"] = Looks.WireName, ["colors"] = Looks.WireColors };
        Host.Connected += s => Program.Ui(() => Came(s));
        Host.Disconnected += s => Program.Ui(() => Left(s));
        Host.Paired += d => Program.Ui(() => { Phones.RemoveAll(p => p.Device.Id == d.Id); Phones.Add(new Phone(d)); Settings.Now.Phone = d.Id; Settings.Save(); Paired?.Invoke(d); Touch(); });
        var page = new StreamReader(typeof(Hub).Assembly.GetManifestResourceStream("link.html")!).ReadToEnd();
        try { _web = new WebDoor(port + 1, page, Apk, () => Host.Pairing.Open); } catch (System.Net.Sockets.SocketException) { try { _web = new WebDoor(0, page, Apk, () => Host.Pairing.Open); } catch (Exception e) { Program.Log("web: " + e.Message); } }
        if (_web != null) _web.Download += done => Program.Ui(() => AppDownload?.Invoke(done));
    }
    public static void Stop() { Hands.TurnOff(); try { _web?.Dispose(); Host?.Dispose(); } catch { } }

    static void Came(PhoneSession s)
    {
        if (!s.Alive) return;
        var p = Phones.FirstOrDefault(p => p.Device.Id == s.Device.Id);
        if (p == null) Phones.Add(p = new Phone(s.Device));
        bool was = p.On;
        p.S = s; p.Notices.Clear(); p.Call = null; p.Media = null; p.Ringing = false;
        TakeFacts(p, s.Hello.Obj("facts") ?? new());
        s.Message += m => Program.Ui(() => { if (ReferenceEquals(p.S, s)) Got(p, m); });
        Input_.Watch(p, s); Sounds.Came(p);
        s.Attach();
        Linked?.Invoke(p, true); p.Raise("all"); Touch();
    }
    static void Left(PhoneSession s)
    {
        var p = Phones.FirstOrDefault(p => ReferenceEquals(p.S, s)); if (p == null) return;
        Input_.Gone(p); Sounds.Gone(p);
        p.S = null; bool call = p.Call != null; p.Call = null; p.Media = null; p.Ringing = false; p.Notices.Clear();
        if (call) CallChanged?.Invoke(p);
        Linked?.Invoke(p, false); Touch();
    }
    static void TakeFacts(Phone p, JsonObject f)
    {
        var can = f.Strings("can").ToHashSet(); bool more = !can.SetEquals(p.Can);
        p.Facts = (JsonObject)f.DeepClone(); p.Can = can;
        if (more) p.Raise("all");
    }

    static string Text(JsonObject o, string k, int max = 4000) { var s = o.Str(k); return s.Length > max ? s[..max] : s; }
    static DateTime When(long ms) { try { return DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime; } catch { return DateTime.Now; } }
    public static DateTime Time(JsonObject o) => When(o.Num("time"));

    static Notice Read(JsonObject o) => new(Text(o, "key", 500), Text(o, "pkg", 200), Text(o, "app", 80), Text(o, "title", 300), Text(o, "text"), Time(o), o.Flag("reply"), o.Flag("clear", true), o.Flag("face"), o.Flag("quiet"), Text(o, "code", 12),
        o.List("actions").Select(a => ((int)a.Num("i"), Text(a, "title", 60))).ToArray());

    static void Got(Phone p, JsonObject m)
    {
        switch (m.Str("t"))
        {
            case "facts": TakeFacts(p, m); break;
            case "notifs": p.Notices = m.List("list").Take(200).Select(Read).OrderByDescending(n => n.Time).ToList(); break;
            case "notif":
            {
                var n = Read(m); var old = p.Notices.FirstOrDefault(x => x.Key == n.Key);
                p.Notices.RemoveAll(x => x.Key == n.Key); p.Notices.Insert(0, n);
                if (p.Notices.Count > 200) p.Notices.RemoveAt(200);
                if (!n.Quiet && (old == null || old.Text != n.Text || old.Title != n.Title)) NewNotice?.Invoke(p, n);
                break;
            }
            case "notifGone": { var k = m.Str("key"); p.Notices.RemoveAll(x => x.Key == k); break; }
            case "media": p.Media = m.Flag("on") ? new Playing(true, Text(m, "title", 300), Text(m, "artist", 300), Text(m, "app", 80), m.Flag("playing"), m.Num("pos"), m.Num("len"), Text(m, "art", 60), Environment.TickCount64) : null; break;
            case "call":
            {
                var st = m.Str("state"); var was = p.Call;
                p.Call = st == "idle" ? null : new Call(st, Text(m, "number", 60), Text(m, "name", 100), m.Flag("face"), was?.State == st ? was.At : Environment.TickCount64);
                CallChanged?.Invoke(p); break;
            }
            case "changed": p.Raise(m.Str("what")); break;
            case "clip": Clips.FromPhone(Text(m, "text", 2_000_000), p); break;
            case "link":
                // Only web pages: anything else a program could register for stays shut.
                if (Uri.TryCreate(m.Str("url"), UriKind.Absolute, out var u) && (u.Scheme == "http" || u.Scheme == "https")) { Win.Open(u.AbsoluteUri); Tell("Opened a page from " + p.Name); }
                break;
            case "hey": Hey?.Invoke(p); break;
            case "ringing": p.Ringing = m.Flag("on"); break;
            case "keys": Input_.Keys(p, m); break;
            case "pad": Input_.Pad(p, m.Flag("on")); break;
            case "audio": case "output": Sounds.Got(p, m); break;
            default: Other?.Invoke(p, m); break;
        }
        Touch();
    }

    public static void TellLook() { foreach (var p in Phones) p.Send("look", ("name", Looks.WireName), ("colors", Looks.WireColors)); }
    public static void Forget(Phone p) { var id = p.Device.Id; if (p.S is { } s) Left(s); Phones.Remove(p); Task.Run(() => Host.Forget(id)); Touch(); }

    // ------------------------------------------------------------------ files

    static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase) { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };
    /// <summary>A name that's safe on Windows and can't leave the folder.</summary>
    public static string SafeName(string s)
    {
        var bad = Path.GetInvalidFileNameChars();
        s = new string(s.Select(c => bad.Contains(c) || c is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|' || char.IsControl(c) || c is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069' ? '_' : c).ToArray()).Trim().TrimEnd('.', ' ');
        var ext = Path.GetExtension(s); var stem = Path.GetFileNameWithoutExtension(s);
        if (ext.Length > 16) { stem += ext; ext = ""; }
        if (stem.Length > 120) stem = stem[..120];
        if (stem.Length == 0) stem = "file";
        if (Reserved.Contains(stem.Split('.')[0])) stem = "_" + stem;
        return stem + ext;
    }
    static readonly object Naming = new();
    /// <summary>Moves a finished file to its name, or name (2) when that's taken.</summary>
    static string Land(string part, string dir, string name)
    {
        lock (Naming)
        {
            var stem = Path.GetFileNameWithoutExtension(name); var ext = Path.GetExtension(name); var to = Path.Combine(dir, name);
            for (int i = 2; File.Exists(to) || Directory.Exists(to); i++) to = Path.Combine(dir, $"{stem} ({i}){ext}");
            File.Move(part, to); return to;
        }
    }

    static void Receive(PhoneSession s, JsonObject h, Wire w)
    {
        var f = new Moving { Name = SafeName(h.Str("name", "file")), Size = h.Num("size", -1) };
        bool photo = h.Str("kind") == "photo"; string? part = null;
        void No(string why) { f.State = 2; f.Why = why; try { w.Write(new JsonObject { ["t"] = "no", ["why"] = why }); w.Read(16); } catch { } }
        try
        {
            var dir = photo ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Link to Switch") : Settings.Now.Files; Directory.CreateDirectory(dir);
            Program.Ui(() => { Files.Insert(0, f); if (Files.Count > 60) Files.RemoveAt(60); Touch(); });
            if (f.Size > 0 && Room(dir) < f.Size + 200_000_000) { No("The PC has no room for it"); return; }
            part = Path.Combine(dir, "." + Guid.NewGuid().ToString("N") + ".part"); long last = 0;
            using (var o = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 17))
            {
                while (true)
                {
                    var (k, d) = w.Read();
                    if (k == Wire.Json) { var e = Wire.Parse(d); if (e.Str("t") != "end" || e.Num("size", f.Done) != f.Done) throw new IOException("It didn't arrive complete"); break; }
                    if (f.Stop) { No("Stopped on the PC"); return; }
                    if (f.Done / 100_000_000 != (f.Done + d.Length) / 100_000_000 && Room(dir) < 200_000_000) { No("The PC has no room for it"); return; }
                    o.Write(d); f.Done += d.Length;
                    if (Environment.TickCount64 - last > 100) { last = Environment.TickCount64; Program.Ui(Touch); }
                }
            }
            f.Path = Land(part, dir, f.Name); part = null; f.Name = Path.GetFileName(f.Path); f.State = 1;
            w.Write(new JsonObject { ["t"] = "ok" }); try { w.Read(16); } catch { }
            Program.Ui(() => Tell((photo ? "Saved in Pictures: " : "Saved: ") + f.Name));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ObjectDisposedException or Org.BouncyCastle.Tls.TlsException)
        {
            if (f.State == 0) { bool ours = e is UnauthorizedAccessException; if (ours) No("The PC can't write to its folder"); else { f.State = 2; f.Why = "It stopped halfway"; } }
            Program.Log("file in: " + e.GetType().Name);
        }
        finally { if (part != null) try { File.Delete(part); } catch { } Program.Ui(Touch); }
    }
    /// <summary>Throws away files that were still arriving when the program or the PC stopped.</summary>
    static void Tidy()
    {
        foreach (var dir in new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Link to Switch"), Settings.Now.Files })
            try { if (Directory.Exists(dir)) foreach (var f in Directory.GetFiles(dir, ".*.part")) if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(f)[1..], "N", out _) && File.GetLastWriteTimeUtc(f) < Started) File.Delete(f); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
    static readonly DateTime Started = DateTime.UtcNow;
    static long Room(string dir) { try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))!).AvailableFreeSpace; } catch { return long.MaxValue; } }

    /// <summary>Sends files to the phone's Downloads, one after the other.</summary>
    public static void Give(Phone p, IEnumerable<string> paths)
    {
        if (p.S is not { Alive: true } s) { Tell("The phone isn't linked right now"); return; }
        var all = paths.ToList(); int left = all.Count(Directory.Exists); var list = all.Where(File.Exists).Select(x => new Moving { Name = Path.GetFileName(x), Path = x, ToPhone = true, Size = new FileInfo(x).Length }).ToList();
        if (list.Count == 0) { Tell("Only files can be sent, not folders"); return; }
        foreach (var f in list) Files.Insert(0, f);
        while (Files.Count > 60) Files.RemoveAt(60);
        Touch();
        Task.Run(async () =>
        {
            int ok = 0; string why = "";
            foreach (var f in list)
            {
                if (f.Stop) { f.State = 2; f.Why = "Stopped"; continue; }
                try
                {
                    using var from = new FileStream(f.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 17);
                    f.Size = from.Length;
                    using var w = await s.Job("file", new JsonObject { ["name"] = f.Name, ["size"] = f.Size });
                    var b = new byte[128 * 1024]; long last = 0;
                    while (f.Done < f.Size)
                    {
                        int n = from.Read(b, 0, (int)Math.Min(b.Length, f.Size - f.Done)); if (n == 0) throw new IOException("The file changed while it was being sent");
                        if (f.Stop) throw new OperationCanceledException();
                        w.Write(Wire.Raw, b.AsSpan(0, n)); f.Done += n;
                        if (Environment.TickCount64 - last > 100) { last = Environment.TickCount64; Program.Ui(Touch); }
                    }
                    w.Write(new JsonObject { ["t"] = "end" });
                    var a = w.ReadJson(); if (a.Str("t") != "ok") throw new IOException(a.Str("why", "The phone couldn't save it"));
                    f.State = 1; ok++;
                }
                catch (OperationCanceledException) { f.State = 2; f.Why = "Stopped"; }
                catch (Exception e) { f.State = 2; f.Why = why = e is TimeoutException ? "The phone didn't answer" : e.Message; }
                Program.Ui(Touch);
            }
            var skip = left > 0 ? ". Folders can't be sent" : "";
            Program.Ui(() => Tell(ok == list.Count ? ok == 1 ? "Sent: " + list[0].Name + skip : $"{ok} files sent" + skip : ok == 0 ? "Not sent. " + why : $"{ok} of {list.Count} files sent" + skip));
        });
    }
}

/// <summary>Sending a text. One that doesn't go through is kept, so it's there again when the same person is written to.</summary>
internal static class Texting
{
    static readonly Dictionary<(string Phone, string To), string> _kept = new();
    /// <summary>What was written to this number and hasn't been sent, or nothing.</summary>
    public static string Kept(Phone? p, string to) => p != null && _kept.TryGetValue((p.Device.Id, to), out var t) ? t : "";
    /// <summary>Sends it and says how it went.</summary>
    public static async Task<string> Send(Phone p, string to, string text)
    {
        var k = (p.Device.Id, to); _kept[k] = text; JsonObject a;
        try { a = await p.Ask("sms", new JsonObject { ["to"] = to, ["text"] = text }, 40000); }
        catch (Exception e) { throw new Exception(e.Message + ". Your text is kept for when you write again"); }
        if (_kept.TryGetValue(k, out var t) && t == text) _kept.Remove(k);
        return a.Str("note").Length > 0 ? "The phone is still sending it" : "Sent";
    }
}

/// <summary>The clipboard, both ways.</summary>
internal static class Clips
{
    static string _last = ""; static long _lastAt; static uint _seen;
    public static void FromPhone(string t, Phone p)
    {
        if (t.Length == 0) return;
        if (!Put(() => Clipboard.SetText(t))) return;
        _last = t; _lastAt = Environment.TickCount64; _seen = Win.GetClipboardSequenceNumber(); Hub.Tell("Copied from " + p.Name);
    }
    public static bool Put(Action a) { for (int i = 0; i < 5; i++) try { a(); return true; } catch (System.Runtime.InteropServices.ExternalException) { Thread.Sleep(30); } return false; }

    /// <summary>Sends whatever is copied on this PC: files, text or a picture. False when there's nothing to send.</summary>
    public static bool Give(Phone p, MainForm f)
    {
        try { if (Clipboard.ContainsFileDropList()) { Hub.Give(p, Clipboard.GetFileDropList().Cast<string>().ToList()); return true; } } catch { }
        if (Text() is { Length: > 0 } t) { f.Try(() => Send(p, t), "Copied to the phone"); return true; }
        if (Picture() is { } pic) { Hub.Give(p, new[] { pic }); return true; }
        return false;
    }
    /// <summary>A copied picture as a file, so it can go to the phone like one.</summary>
    static string? Picture()
    {
        try
        {
            using var png = Clipboard.GetData("PNG") as MemoryStream; using var i = png == null && Clipboard.ContainsImage() ? Clipboard.GetImage() : null; if (png == null && i == null) return null;
            var dir = Path.Combine(Path.GetTempPath(), "Link to Switch"); Directory.CreateDirectory(dir);
            foreach (var old in Directory.GetFiles(dir, "Copied *.png")) try { if (File.GetLastWriteTimeUtc(old) < DateTime.UtcNow.AddDays(-1)) File.Delete(old); } catch { }
            var to = Path.Combine(dir, $"Copied {DateTime.Now:yyyy-MM-dd HH.mm.ss}.png"); if (png != null) File.WriteAllBytes(to, png.ToArray()); else i!.Save(to, System.Drawing.Imaging.ImageFormat.Png); return to; // browsers and Snipping Tool copy a whole PNG too
        }
        catch (Exception e) { Program.Log("copied picture: " + e.Message); return null; }
    }
    public static string? Text() { try { return Clipboard.ContainsText() ? Clipboard.GetText() : null; } catch { return null; } }
    /// <summary>Password managers mark what they copy; that never leaves the PC by itself.</summary>
    static bool Secret() { try { var d = Clipboard.GetDataObject(); return d == null || d.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing") || d.GetDataPresent("Clipboard Viewer Ignore") || d.GetDataPresent("CanIncludeInClipboardHistory"); } catch { return true; } }

    /// <summary>Something was copied on the PC.</summary>
    public static void Changed()
    {
        if (!Settings.Now.SendClipboard || Hub.Phone is not { On: true } p) return;
        uint n = Win.GetClipboardSequenceNumber(); if (n == _seen) return; // each copy once, also the same words copied again later
        if (Secret() || Text() is not { Length: > 0 and < 200_000 } t || t == _last && Environment.TickCount64 - _lastAt < 1500) return;
        _last = t; _lastAt = Environment.TickCount64; _seen = n; _ = Send(p, t);
    }
    public static async Task Send(Phone p, string t) { await p.Ask("clip", new JsonObject { ["text"] = t }); }
}
