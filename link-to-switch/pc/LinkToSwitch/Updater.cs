using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using LinkCore;

namespace LinkToSwitch;

/// <summary>
/// Looks at the published releases on GitHub for a newer Link to Switch, checks the download against the SHA-256 that GitHub gives for it,
/// and puts it in place while nobody is using this program. Nothing about this PC or its phones is sent.
/// </summary>
internal static class Updater
{
    public const string Repo = Releases.Repo;
    public static Version Installed { get; } = Releases.Short(typeof(Updater).Assembly.GetName().Version ?? new(0, 0));
    /// <summary>What to show: the last thing that happened, in a few words.</summary>
    public static string Status { get; private set; } = "Looks on GitHub twice a day";
    /// <summary>This copy came with Switcher OS, in its own protected folder. Then Switcher OS's updates bring the new versions.</summary>
    public static bool WithSwitcher { get; } = File.Exists(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Environment.ProcessPath!)!) ?? "", "SC2Switcher.exe"));
    public static Version? Ready { get; private set; }
    static string _new = "", _hash = ""; static long _size; static int _busy; static System.Threading.Timer? _look, _put;
    static string Dir => Path.Combine(Program.Folder, "updates");
    static string Zip => Path.Combine(Dir, "LinkToSwitch-PC.zip");

    public static void Start()
    {
        Task.Run(() => { try { if (Directory.Exists(Dir)) Directory.Delete(Dir, true); } catch { } }); // what the last update left
        _mark = new(_ => Program.Ui(Mark), null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
        if (WithSwitcher) { Status = "New versions come with Switcher OS's updates"; return; }
        _look = new(_ => { if (Settings.Now.AutoUpdate) _ = Look(); }, null, TimeSpan.FromMinutes(2), TimeSpan.FromHours(12));
        _put = new(_ => Program.Ui(() => { if (Ready != null && Settings.Now.AutoUpdate && Quiet) Put(false); }), null, TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(1));
    }
    static void Say(string s) { Status = s; Program.Ui(Hub.Touch); }

    /// <summary>Nothing here is in use: no window, no call, no sound, no phone as a controller, no file on its way, and nobody at the PC for two minutes.</summary>
    static bool Quiet => !InUse && Idle.Ms > 120_000;
    static bool InUse => Tray.Main is { Visible: true } || Hub.Phones.Any(p => p.Call != null || Input_.PadOn(p)) || Sounds.InUse || Hub.Host.Pairing.Open || Hub.Moving;

    static System.Threading.Timer? _mark; static Mutex? _inUse;
    /// <summary>Switcher OS's updates close this program too. They wait for as long as this name exists.</summary>
    static void Mark()
    {
        bool now = InUse;
        if (now && _inUse == null) try { _inUse = new Mutex(false, @"Local\LinkToSwitch.InUse"); } catch (Exception e) { Program.Log("in use: " + e.GetType().Name); }
        if (!now) { _inUse?.Dispose(); _inUse = null; }
    }

    /// <summary>Asks GitHub, and downloads a newer version when there is one.</summary>
    public static async Task Look()
    {
        if (WithSwitcher || Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            Say("Looking for updates");
            using var http = new HttpClient(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(15) }) { Timeout = TimeSpan.FromMinutes(10) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("LinkToSwitch-Updater"); http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            var best = Releases.Newest(await http.GetStringAsync(Releases.Api), Installed, Releases.Pc, Releases.Zip);
            if (best == null) { Say($"Up to date ({Installed})"); return; }
            if (Ready == best.Version) { Say($"{best.Version} is ready"); return; }
            Say($"Downloading {best.Version}"); Directory.CreateDirectory(Dir); var part = Zip + ".part";
            using (var r = await http.GetAsync(best.Url, HttpCompletionOption.ResponseHeadersRead))
            {
                r.EnsureSuccessStatusCode(); await using var from = await r.Content.ReadAsStreamAsync(); await using var to = File.Create(part);
                var b = new byte[81920]; long n = 0; int k;
                // the time limit above ends when the file starts to arrive: a connection that goes silent after that would keep this waiting for good
                async Task<int> Next() { using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(60)); return await from.ReadAsync(b, stop.Token); }
                while ((k = await Next()) > 0) { if ((n += k) > best.Size) throw new InvalidDataException("size"); await to.WriteAsync(b.AsMemory(0, k)); }
            }
            if (new FileInfo(part).Length != best.Size || Hash(part) != best.Sha256) { File.Delete(part); Say("The download didn't match, so it was thrown away"); Program.Log("update: checksum"); return; }
            File.Move(part, Zip, true); _hash = best.Sha256; _size = best.Size; Ready = best.Version;
            Say(Settings.Now.AutoUpdate ? $"{best.Version} is ready. It goes in by itself when you're not using this" : $"{best.Version} is ready");
        }
        catch (Exception e) { Say(e is HttpRequestException { StatusCode: null } or TaskCanceledException ? "Couldn't reach GitHub" : "Couldn't look for updates"); Program.Log("update: " + e.GetType().Name + " " + e.Message); }
        finally { _busy = 0; }
    }
    static string Hash(string f) { using var s = File.OpenRead(f); return Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant(); }

    /// <summary>Unpacks the update and lets the new version take this one's place.</summary>
    public static void Put(bool show)
    {
        if (Ready == null) return;
        try
        {
            if (!File.Exists(Zip) || new FileInfo(Zip).Length != _size || Hash(Zip) != _hash) { Ready = null; Say("The download changed, so it wasn't used"); return; }
            _new = Path.Combine(Dir, "new"); if (Directory.Exists(_new)) Directory.Delete(_new, true); ZipFile.ExtractToDirectory(Zip, _new);
            var exe = Directory.GetFiles(_new, "LinkToSwitch.exe", SearchOption.AllDirectories).Single(); var here = Path.GetDirectoryName(Environment.ProcessPath!)!;
            var i = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! };
            foreach (var a in new[] { "--replace", here, Environment.ProcessId.ToString(), show ? "show" : "quiet" }) i.ArgumentList.Add(a);
            foreach (var a in Program.Args) i.ArgumentList.Add(a);
            Process.Start(i)!.Dispose(); Program.Log("updating to " + Ready); Application.Exit();
        }
        catch (Exception e) { Ready = null; Say("The update couldn't be put in place"); Program.Log("update: " + e.GetType().Name + " " + e.Message); }
    }

    /// <summary>Runs in the new version: waits for the old one to close, takes its place, and puts the old one back if that fails.</summary>
    public static int Replace(string to, int pid, bool show, string[] args)
    {
        try { using var p = Process.GetProcessById(pid); if (!p.WaitForExit(20000)) return 1; } catch (ArgumentException) { }
        var from = Path.GetDirectoryName(Environment.ProcessPath!)!; var exe = Path.Combine(to, "LinkToSwitch.exe"); if (!File.Exists(exe)) return 1;
        var done = new List<string>(); int code = 0;
        try
        {
            foreach (var f in Directory.GetFiles(from))
            {
                var t = Path.Combine(to, Path.GetFileName(f));
                for (int n = 0; ; n++) try { if (File.Exists(t)) File.Move(t, t + ".old", true); break; } catch (Exception e) when (n < 20 && e is IOException or UnauthorizedAccessException) { Thread.Sleep(250); }
                done.Add(t); File.Copy(f, t, true);
            }
        }
        catch (Exception e)
        {
            Program.Log("update undone: " + e.GetType().Name + " " + e.Message); code = 1;
            foreach (var t in done) try { if (File.Exists(t + ".old")) File.Move(t + ".old", t, true); } catch { }
        }
        if (code == 0) foreach (var t in done) try { File.Delete(t + ".old"); } catch { }
        var i = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = to }; if (!show) i.ArgumentList.Add("--background"); foreach (var a in args) i.ArgumentList.Add(a);
        try { Process.Start(i)!.Dispose(); } catch (Exception e) { Program.Log("update start: " + e.Message); return 1; }
        return code;
    }
}

internal static class Idle
{
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct Last { public uint Size, Time; }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetLastInputInfo(ref Last l);
    /// <summary>How long nobody has touched the mouse or the keyboard.</summary>
    public static long Ms { get { var l = new Last { Size = 8 }; return GetLastInputInfo(ref l) ? unchecked((uint)Environment.TickCount - l.Time) : 0; } }
}
