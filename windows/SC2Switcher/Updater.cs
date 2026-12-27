using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using SwitcherOS.Updating;

namespace SC2Switcher;

/// <summary>
/// Automatic updates for the public Switcher OS build. Looks at the published releases of the GitHub repo,
/// downloads a newer SwitcherOS-Setup.exe, checks it against the SHA-256 GitHub reports for that file, and runs
/// it with --update only when it's safe: on the Home screen with no controller input for a while (never in a game).
/// Settings and profiles are kept by the installer. Only active in the public build installed in C:\SwitcherOS.
/// </summary>
internal sealed class Updater : IDisposable
{
    public const string Repo = "Lymphocytes/switcher-os";
    public const string AssetName = "SwitcherOS-Setup.exe";
    static readonly string DownloadPrefix = $"https://github.com/{Repo}/releases/download/";
    static readonly string Folder = @"C:\SwitcherOS\updates";   // in the program folder, which setup keeps for administrators
    static readonly string OldFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SwitcherOS", "updates");   // up to 2.0.2

    public static Updater? Current { get; private set; }
    readonly Engine _engine;
    readonly System.Threading.Timer _check, _apply;
    readonly object _gate = new();
    bool _busy;
    public static Version Installed { get; } = Trim(typeof(Updater).Assembly.GetName().Version ?? new Version(0, 0));
    string _status = "Not checked yet";
    public string Status { get => _status; private set { _status = value; Changed?.Invoke(); } }
    /// <summary>The status or the version that is ready changed. Raised on any thread.</summary>
    public static event Action? Changed;
    readonly SwitcherOS.Updating.Tries _tries = new(Path.Combine(Folder, "tried.txt"));
    int _missed;   // checks in a row that didn't get through
    public Version? PendingVersion { get; private set; }
    string? _pendingFile, _pendingHash;

    public static bool Supported
    {
        get
        {
            var exe = Environment.ProcessPath ?? "";
            return exe.StartsWith(@"C:\SwitcherOS\", StringComparison.OrdinalIgnoreCase);
        }
    }

    public Updater(Engine engine)
    {
        _engine = engine;
        Current = this;
        if (!Supported) { Status = "Updates come with this build's own installer"; _check = new(_ => { }); _apply = new(_ => { }); return; }
        ThreadPool.QueueUserWorkItem(_ => SwitcherOS.Updating.Downloads.Leave(OldFolder));   // what earlier updates left there
        _check = new System.Threading.Timer(_ => { if (_engine.Config.AutoUpdate) _ = CheckAsync(); }, null, TimeSpan.FromMinutes(2), TimeSpan.FromHours(6));
        _apply = new System.Threading.Timer(_ => TryApply(false), null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
    }

    static Version Trim(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    static readonly string? InstalledName = typeof(Updater).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
        .Cast<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion;

    /// <summary>"v1.2", "v1.1.1", "v1.1-preview" → 1.2.0 / 1.1.1 / 1.1.0.</summary>
    public static Version? ParseTag(string? tag)
    {
        if (string.IsNullOrEmpty(tag)) return null;
        var t = tag.TrimStart('v', 'V');
        int dash = t.IndexOfAny(new[] { '-', '+', ' ' });
        if (dash >= 0) t = t[..dash];
        if (!t.Contains('.')) t += ".0";
        return Version.TryParse(t, out var v) ? Trim(v) : null;
    }

    /// <summary>Checks GitHub and downloads a newer installer if there is one. Never installs by itself.</summary>
    public async Task CheckAsync()
    {
        if (!Supported) return;
        lock (_gate) { if (_busy) return; _busy = true; }
        try
        {
            Status = "Checking...";
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("SwitcherOS-Updater");   // generic: nothing about this PC or its user
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            var json = await http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases?per_page=30");
            _missed = 0;
            using var doc = JsonDocument.Parse(json);
            Version? best = null; string? url = null, digest = null; long size = 0;
            foreach (var rel in doc.RootElement.EnumerateArray())
            {
                if (rel.TryGetProperty("draft", out var d) && d.GetBoolean()) continue;
                var tag = rel.GetProperty("tag_name").GetString();
                if (ReleaseRule.IsPreview(tag, rel.TryGetProperty("prerelease", out var pre) && pre.GetBoolean())) continue;
                var v = ParseTag(tag);
                if (v == null || !ReleaseRule.Replaces(v, Installed, InstalledName) || (best != null && v <= best)) continue;
                foreach (var a in rel.GetProperty("assets").EnumerateArray())
                {
                    if (a.GetProperty("name").GetString() != AssetName) continue;
                    var u = a.GetProperty("browser_download_url").GetString();
                    var dg = a.TryGetProperty("digest", out var dge) && dge.ValueKind == JsonValueKind.String ? dge.GetString() : null;
                    if (u == null || !u.StartsWith(DownloadPrefix, StringComparison.Ordinal)) continue;   // only files of this repo's releases
                    if (dg == null || !dg.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) continue; // nothing to check it against
                    best = v; url = u; digest = dg[7..].ToLowerInvariant(); size = a.GetProperty("size").GetInt64();
                }
            }
            if (best == null || url == null || digest == null) { Status = $"Up to date ({Installed.ToString(3)})"; SwitcherOS.Updating.Downloads.Clear(Folder); return; }
            if (PendingVersion == best && _pendingFile != null && File.Exists(_pendingFile)) { Status = Ready(best); return; }
            if (size <= 0 || size > 1L << 30) { Status = "The update's size looks wrong; skipped"; return; }

            Status = $"Downloading {best.ToString(3)}...";
            Directory.CreateDirectory(Folder);
            var file = Path.Combine(Folder, $"SwitcherOS-Setup-{best.ToString(3)}.exe");
            SwitcherOS.Updating.Downloads.Clear(Folder, keep: file);
            if (await Matches(file, size, digest)) { Take(best, file, digest); Program.Trace($"update {best} was downloaded before"); return; }
            var part = file + ".part";
            int shown = -1;
            using (var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
            {
                resp.EnsureSuccessStatusCode();
                await using var src = await resp.Content.ReadAsStreamAsync();
                await using var dst = File.Create(part);
                await SwitcherOS.Updating.Fetch.Copy(src, dst, size, SwitcherOS.Updating.Fetch.Silence, n => { int p = (int)(n * 100 / size); if (p != shown) { shown = p; Status = $"Downloading {best.ToString(3)}: {p}%"; } });
            }
            if (!await Matches(part, size, digest))
            {
                File.Delete(part);
                Status = "The download didn't match GitHub's checksum, so it was thrown away";
                Program.Trace($"update {best}: checksum mismatch");
                return;
            }
            File.Move(part, file, true);
            Take(best, file, digest);
            Program.Trace($"update {best} downloaded and verified ({digest})");
        }
        catch (Exception e)
        {
            bool net = e is HttpRequestException or TaskCanceledException or TimeoutException or HttpIOException;
            // Without internet two minutes after the start, the next look used to be six hours later.
            if (net) try { _check.Change(TimeSpan.FromMinutes(Math.Min(5 << Math.Min(_missed++, 6), 360)), TimeSpan.FromHours(6)); } catch (ObjectDisposedException) { }
            Status = net ? "Couldn't reach GitHub. It tries again by itself" + (_engine.Config.AutoUpdate ? "" : " when automatic updates are on") : e is IOException or UnauthorizedAccessException ? "Couldn't save the update: is the disk full?" : "Couldn't check for updates";
            Program.Trace("update check: " + e.GetType().Name + " " + e.Message);
        }
        finally { lock (_gate) _busy = false; }
    }

    /// <summary>The file is there, and is the one GitHub describes.</summary>
    static async Task<bool> Matches(string file, long size, string sha256)
    {
        if (!File.Exists(file) || new FileInfo(file).Length != size) return false;
        await using var f = File.OpenRead(file);
        return Convert.ToHexString(await SHA256.HashDataAsync(f)).ToLowerInvariant() == sha256;
    }

    void Take(Version v, string file, string hash)
    {
        _pendingFile = file; _pendingHash = hash; PendingVersion = v; Interlocked.Exchange(ref _applying, 0); // a fresh download may be tried again
        Status = Ready(v);
    }

    /// <summary>What happens next with a version that is downloaded, in words.</summary>
    string Ready(Version v) => v.ToString(3) + (_tries.Count(v) > 0 ? @" is ready, but couldn't be installed last time. C:\SwitcherOS\update.log says why. You can choose Install to try again now"
        : _engine.Config.AutoUpdate ? " is ready: it installs the next time you're on Home" : " is ready: choose Install to put it in");

    /// <summary>
    /// Installs a downloaded update. Unless <paramref name="now"/>, only on the Home screen after 90 s with no
    /// controller input, or (outside shell mode) with no switcher screen open, no full-screen game and 10 min idle.
    /// </summary>
    public bool TryApply(bool now)
    {
        if (!Supported || _pendingFile == null || !File.Exists(_pendingFile)) return false;
        if (!now)
        {
            if (!_engine.Config.AutoUpdate || PendingVersion == null || !_tries.Due(PendingVersion, DateTime.UtcNow)) return false;
            // Idle means no controller input AND no mouse or keyboard input (on the desktop you may be typing
            // with the controller put down).
            long idle = Math.Min(Environment.TickCount64 - _engine.LastActivityAt, SystemIdleMs());
            if (!SwitcherOS.Updating.WaitRule.Quiet(_engine.Config.ShellMode, _engine.OnHome, _engine.TopNavType != null, SC2Switcher.Native.Win.ForegroundIsFullscreen(), idle)) return false;
            // Nobody touched anything for a while, but a paused game, a download or a call may be going on behind Home.
            var says = PendingVersion.ToString(3) + " is ready: it waits until ";
            if (NowInUse().Until is { } until) { if (Status != says + until) Status = says + until; return false; }
            if (Status.StartsWith(says, StringComparison.Ordinal)) Status = Ready(PendingVersion);
        }
        // One at a time: checking the file can take longer than the 30 s between tries (a big file on a busy PC),
        // and every try that got in used to start its own copy of setup. Once setup has been started, no further try starts another.
        if (Interlocked.Exchange(ref _applying, 1) == 1) return false;
        bool started = false;
        try
        {
            // Check it once more right before running it, in case the file was changed since the download.
            string h;
            using (var f = File.OpenRead(_pendingFile)) h = Convert.ToHexString(SHA256.HashData(f)).ToLowerInvariant();
            if (h != _pendingHash) { Program.Trace("update: file changed after download; not run"); _pendingFile = null; PendingVersion = null; Status = "The downloaded update changed on disk, so it wasn't run"; return false; }
            Program.Trace("installing update " + PendingVersion);
            _tries.Note(PendingVersion!, DateTime.UtcNow);   // before the start: setup closes this program
            var setup = Process.Start(new ProcessStartInfo(_pendingFile, "--update") { UseShellExecute = false, WorkingDirectory = Folder })!;
            started = true;
            Status = "Installing " + PendingVersion!.ToString(3) + "...";
            _ = Task.Run(() => Watch(setup, PendingVersion!));
            return true;
        }
        catch (Exception e) { Program.Trace("update start: " + e.Message); Status = "Windows didn't let the update start"; return false; }
        finally { if (!started) Interlocked.Exchange(ref _applying, 0); }
    }
    int _applying;

    static SwitcherOS.Updating.InUse NowInUse()
    {
        bool browser = false, link = false;
        try { foreach (var p in Process.GetProcessesByName("SwitcherBrowser")) using (p) browser = true; } catch { }
        // Link to Switch keeps this for as long as there is a call, a file on its way, sound, or a phone used as a controller.
        try { if (Mutex.TryOpenExisting(@"Local\LinkToSwitch.InUse", out var m)) { m.Dispose(); link = true; } } catch (UnauthorizedAccessException) { link = true; } catch { }
        return new(SC2Switcher.Shell.Perf.SteamDisplay.GameRunning || SC2Switcher.Native.Win.AnyFullscreen(), browser, SC2Switcher.Shell.FilesScreen.Working, link);
    }

    /// <summary>Setup closes this program to replace it. When setup is gone and this still runs, nothing was installed, and it may be tried again.</summary>
    void Watch(Process setup, Version v)
    {
        using (setup)
        {
            setup.WaitForExit();
            int code = setup.ExitCode;
            Program.Trace($"update {v}: setup left with {code}, this version still runs");
            Status = code == 5 ? $"There isn't enough free space on the disk to install {v.ToString(3)}" : Ready(v);
            Interlocked.Exchange(ref _applying, 0);
        }
    }

    public void Dispose() { _check.Dispose(); _apply.Dispose(); if (Current == this) Current = null; }

    /// <summary>An update went in a moment ago and setup started this program again, maybe in the middle of the night: no animation and no sound then.</summary>
    public static bool JustUpdated
    {
        get
        {
            try { var age = DateTime.UtcNow - File.GetLastWriteTimeUtc(@"C:\SwitcherOS\update.done"); return Supported && age >= TimeSpan.Zero && age < TimeSpan.FromMinutes(2); }   // a file that isn't there counts as very old
            catch { return false; }
        }
    }

    static long SystemIdleMs()
    {
        var li = new LASTINPUTINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<LASTINPUTINFO>() };
        if (!GetLastInputInfo(ref li)) return 0;   // unknown: treat as busy
        return (uint)Environment.TickCount - li.dwTime;
    }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize, dwTime; }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO li);
}
