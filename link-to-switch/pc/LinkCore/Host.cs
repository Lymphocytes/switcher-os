using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace LinkCore;

/// <summary>Waits for phones, checks who they are, and hands over the ones that belong here.</summary>
public sealed class LinkHost : IDisposable
{
    public const int DefaultPort = 47811, Version = 1;
    readonly TcpListener _l; volatile bool _stop;
    int _strangers;
    public readonly Devices Devices;
    public readonly Pairing Pairing = new();
    public UdpDoor? Udp;
    public int Port { get; }
    public string PcName = Environment.MachineName;
    /// <summary>Extra facts for the phone when it connects (the look in use).</summary>
    public Func<JsonObject> Welcome = () => new JsonObject();
    public Action<string> Log = _ => { };

    public event Action<PhoneSession>? Connected, Disconnected;
    public event Action<Device>? Paired;
    /// <summary>A phone without a camera wants in: show the numbers and answer with yes or no. Null when nobody's looking.</summary>
    public Func<string, string, CancellationToken, Task<bool>>? ConfirmNumbers;
    /// <summary>A file the phone sends: gets its name, size and connection, on a thread of its own.</summary>
    public Action<PhoneSession, JsonObject, Wire>? Incoming;

    readonly object _lock = new();
    readonly List<PhoneSession> _sessions = new();
    public List<PhoneSession> Sessions { get { lock (_lock) return _sessions.ToList(); } }

    public LinkHost(Devices devices, int port = DefaultPort)
    {
        Devices = devices;
        _l = new TcpListener(Addresses.Listen, port);
        if (OperatingSystem.IsWindows()) _l.ExclusiveAddressUse = true;
        _l.Start(64);
        Port = ((IPEndPoint)_l.LocalEndpoint).Port;
        Udp = new UdpDoor(Port, () => new JsonObject { ["id"] = devices.Identity.PcId, ["name"] = PcName, ["port"] = Port, ["pair"] = Pairing.Open }.ToJsonString());
        new Thread(Loop) { IsBackground = true, Name = "link door" }.Start();
    }

    void Loop()
    {
        while (!_stop)
        {
            TcpClient c;
            try { c = _l.AcceptTcpClient(); } catch { if (_stop) return; Thread.Sleep(50); continue; }
            // At most this many connections that haven't said who they are, so a noisy network can't fill memory.
            if (Interlocked.Increment(ref _strangers) > 40) { Interlocked.Decrement(ref _strangers); c.Dispose(); continue; }
            new Thread(() => Serve(c)) { IsBackground = true, Name = "link in" }.Start();
        }
    }

    void Serve(TcpClient c)
    {
        bool stranger = true;
        void Known() { if (stranger) { stranger = false; Interlocked.Decrement(ref _strangers); } }
        Wire? w = null;
        using var limit = new Timer(_ => c.Dispose(), null, 12000, Timeout.Infinite);
        void NoLimit() => limit.Change(Timeout.Infinite, Timeout.Infinite);
        try
        {
            c.NoDelay = true; c.ReceiveTimeout = 15000; c.SendTimeout = 15000;
            c.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
            var from = ((IPEndPoint)c.Client.RemoteEndPoint!).Address;
            var s = Devices.Identity.Accept(c.GetStream());
            w = new Wire(s, c.Dispose);
            var hello = w.ReadJson(16384);
            if (hello.Num("v") != Version) { No(w, "version"); return; }
            switch (hello.Str("t"))
            {
                case "pair": PairByCode(w, hello); return;
                case "pair?": limit.Change(130000, Timeout.Infinite); c.ReceiveTimeout = 125000; PairByNumbers(w, hello); return;
                case "hello": break;
                default: No(w, "what"); return;
            }
            var d = Devices.Check(hello.Str("id"), hello.Str("key"));
            if (d == null) { No(w, "unknown"); return; }
            NoLimit(); Known();
            var ch = hello.Str("ch", "main");
            if (ch == "main") { c.ReceiveTimeout = 35000; Main(w, d, hello, from); return; }
            PhoneSession? ps; lock (_lock) ps = _sessions.LastOrDefault(x => x.Device.Id == d.Id);
            if (ps == null) { No(w, "main first"); return; }
            w.Write(new JsonObject { ["t"] = "welcome" });
            switch (ch)
            {
                case "data": c.ReceiveTimeout = 0; ps.DataLoop(w); break;
                case "job": c.ReceiveTimeout = ps.CanBeStill(hello.Str("job")) ? 0 : 60000; c.SendTimeout = 60000; if (ps.TakeJob(hello.Str("job"), w)) w = null; break; // its new owner closes it
                case "put": c.ReceiveTimeout = 60000; if (Incoming != null) { Incoming(ps, hello, w); } break;
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ObjectDisposedException or SocketException or Org.BouncyCastle.Tls.TlsException or InvalidOperationException or NullReferenceException) { Log("connection: " + e.GetType().Name + " " + e.Message); }
        catch (Exception e) { Log("connection: " + e); }
        finally { Known(); w?.Dispose(); if (w == null && !stranger) { } else if (w == null) c.Dispose(); }
    }

    static void No(Wire w, string why) { w.Write(new JsonObject { ["t"] = "no", ["why"] = why, ["v"] = Version }); Thread.Sleep(50); }

    static string Clean(string s, int max) { s = new string(s.Where(ch => !char.IsControl(ch)).ToArray()).Trim(); return s.Length > max ? s[..max] : s; }

    void PairByCode(Wire w, JsonObject h)
    {
        var id = h.Str("id");
        if (id.Length is < 16 or > 64 || !Pairing.Use(B64.From(h.Str("secret")))) { No(w, "code"); return; }
        Finish(w, h);
    }

    void Finish(Wire w, JsonObject h, Task? hungUp = null)
    {
        var (d, key) = Devices.Add(h.Str("id"), Clean(h.Str("name", "Phone"), 60), Clean(h.Str("model"), 60));
        w.Write(new JsonObject { ["t"] = "paired", ["key"] = key, ["pc"] = Devices.Identity.PcId, ["name"] = PcName });
        List<PhoneSession> old; lock (_lock) old = _sessions.Where(s => s.Device.Id == d.Id).ToList();
        foreach (var s in old) s.Dispose();
        Paired?.Invoke(d);
        if (hungUp != null) hungUp.Wait(15000); else try { w.Read(16); } catch { } // the phone hangs up when it has saved the key
    }

    readonly SemaphoreSlim _asking = new(1);
    void PairByNumbers(Wire w, JsonObject h)
    {
        var id = h.Str("id"); var commit = B64.From(h.Str("commit"));
        if (id.Length is < 16 or > 64 || commit.Length != 32 || !Pairing.Open || ConfirmNumbers == null) { No(w, "closed"); return; }
        if (!_asking.Wait(1500)) { No(w, "busy"); return; }
        try
        {
            var mine = RandomNumberGenerator.GetBytes(16);
            w.Write(new JsonObject { ["t"] = "nonce", ["nonce"] = B64.To(mine) });
            var theirs = B64.From(w.ReadJson(4096).Str("nonce"));
            if (theirs.Length != 16 || !CryptographicOperations.FixedTimeEquals(SHA256.HashData(theirs), commit)) { No(w, "numbers"); return; }
            var numbers = Pairing.Numbers(Devices.Identity.Fingerprint, theirs, mine);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            var here = ConfirmNumbers(Clean(h.Str("name", "Phone"), 60), numbers, cts.Token);
            bool there;
            try { there = w.ReadJson(4096).Str("t") == "yes"; } catch { cts.Cancel(); throw; }
            if (!there) { cts.Cancel(); No(w, "phone said no"); return; }
            // The phone says nothing more now, so when this ends it has gone, and there's nothing left to agree to.
            var left = Task.Run(() => { try { w.Read(16); } catch { } });
            if (Task.WaitAny(here, left) == 1) { cts.Cancel(); throw new IOException("the phone left while pairing"); }
            // Whoever compared the numbers and said yes meant it, also when the page with the code was closed meanwhile.
            if (!here.GetAwaiter().GetResult()) { No(w, "pc said no"); return; }
            Pairing.End();
            Finish(w, h, left);
        }
        catch (OperationCanceledException) { No(w, "timeout"); }
        finally { _asking.Release(); }
    }

    void Main(Wire w, Device d, JsonObject hello, IPAddress from)
    {
        var s = new PhoneSession(this, d, hello, w, from);
        List<PhoneSession> old;
        lock (_lock) { old = _sessions.Where(x => x.Device.Id == d.Id).ToList(); _sessions.Add(s); }
        foreach (var o in old) o.Dispose(); // the phone came back on another network before we noticed it left
        Udp!.Add(s.Lane);
        Devices.Seen(d, Clean(hello.Str("name"), 60));
        var welcome = Welcome();
        welcome["t"] = "welcome"; welcome["name"] = PcName; welcome["pc"] = Devices.Identity.PcId;
        welcome["udp"] = new JsonObject { ["port"] = Udp.Port, ["s"] = s.Lane.Session, ["up"] = B64.To(s.Lane.UpKey), ["down"] = B64.To(s.Lane.DownKey) };
        welcome["at"] = new JsonArray(Addresses.Local().Select(a => (JsonNode)a.ToString()).ToArray());
        s.Send(welcome);
        Log("phone connected: " + d.Model);
        try { Connected?.Invoke(s); } catch (Exception e) { Log("connected: " + e); }
        s.ReadLoop();
    }

    internal void Ended(PhoneSession s)
    {
        lock (_lock) if (!_sessions.Remove(s)) return;
        Udp?.Remove(s.Lane);
        try { Disconnected?.Invoke(s); } catch (Exception e) { Log("disconnected: " + e); }
    }

    /// <summary>Takes a phone off the list and ends its connection.</summary>
    public void Forget(string id) { Devices.Remove(id); foreach (var s in Sessions.Where(s => s.Device.Id == id)) { s.Send("forgotten"); Thread.Sleep(80); s.Dispose(); } }

    public PairLink Link() => new(Addresses.Local().Take(4).Select(a => a.ToString()).ToArray(), Port, Devices.Identity.Fingerprint, Pairing.Begin(), PcName);

    public void Dispose() { _stop = true; _l.Stop(); Udp?.Dispose(); foreach (var s in Sessions) s.Dispose(); }
}

/// <summary>This PC's addresses on the home network, most likely one first. VPNs and virtual PCs are left out.</summary>
public static class Addresses
{
    static readonly string[] Not = { "vpn", "tunnel", "tap-", "wireguard", "nordlynx", "openvpn", "virtual", "hyper-v", "vmware", "virtualbox", "loopback", "vethernet", "wsl", "docker", "bluetooth" };

    public static bool HasVpn() { try { return NetworkInterface.GetAllNetworkInterfaces().Any(n => n.OperationalStatus == OperationalStatus.Up && new[] { "vpn", "nordlynx", "wireguard", "tap-", "tunnel" }.Any(x => (n.Name + " " + n.Description).ToLowerInvariant().Contains(x)) && !n.Description.Contains("Teredo") && n.GetIPProperties().UnicastAddresses.Any(a => a.Address.AddressFamily == AddressFamily.InterNetwork)); } catch { return false; } }

    /// <summary>For trying things out on one PC.</summary>
    public static IPAddress? Only;
    /// <summary>Only this PC itself can connect. Used until the firewall lets phones in, because Windows asks its own question, and adds rules that block, as soon as a program listens to the network without a rule.</summary>
    public static bool Closed;
    public static IPAddress Listen => Closed ? IPAddress.Loopback : Only ?? IPAddress.Any;

    public static List<IPAddress> Local()
    {
        if (Only != null) return new() { Only };
        var found = new List<(int, IPAddress)>();
        try
        {
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var text = (n.Name + " " + n.Description).ToLowerInvariant();
                bool odd = Not.Any(text.Contains) && !text.Contains("wi-fi direct virtual"); // that one is the PC's own hotspot
                var p = n.GetIPProperties();
                bool gate = p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
                foreach (var u in p.UnicastAddresses)
                {
                    if (u.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    var b = u.Address.GetAddressBytes();
                    if (b[0] == 127 || b[0] == 169 && b[1] == 254) continue;
                    bool home = b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] is >= 16 and < 32;
                    // A PC's own hotspot (192.168.137.1) has no gateway but phones do connect to it.
                    int score = (odd ? 100 : 0) + (gate ? 0 : 20) + (home ? 0 : 10) + (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet ? 0 : 1);
                    found.Add((score, u.Address));
                }
            }
        }
        catch (NetworkInformationException) { }
        var good = found.Where(f => f.Item1 < 100).ToList();
        return (good.Count > 0 ? good : found).OrderBy(f => f.Item1).Select(f => f.Item2).Distinct().ToList();
    }
}
