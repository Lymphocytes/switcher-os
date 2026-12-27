using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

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
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SwitcherOS", "updates");

    public static Updater? Current { get; private set; }
    readonly Engine _engine;
    readonly System.Threading.Timer _check, _apply;
    readonly object _gate = new();
    bool _busy;
    public static Version Installed { get; } = Trim(typeof(Updater).Assembly.GetName().Version ?? new Version(0, 0));
    public string Status { get; private set; } = "Not checked yet";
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
        _check = new System.Threading.Timer(_ => { if (_engine.Config.AutoUpdate) _ = CheckAsync(); }, null, TimeSpan.FromMinutes(2), TimeSpan.FromHours(6));
        _apply = new System.Threading.Timer(_ => TryApply(false), null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
    }

    static Version Trim(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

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
            using var doc = JsonDocument.Parse(json);
            Version? best = null; string? url = null, digest = null; long size = 0;
            foreach (var rel in doc.RootElement.EnumerateArray())
            {
                if (rel.TryGetProperty("draft", out var d) && d.GetBoolean()) continue;
                var v = ParseTag(rel.GetProperty("tag_name").GetString());
                if (v == null || v <= Installed || (best != null && v <= best)) continue;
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
            if (best == null || url == null || digest == null) { Status = $"Up to date ({Installed.ToString(3)})"; return; }
            if (PendingVersion == best && _pendingFile != null && File.Exists(_pendingFile)) { Status = $"{best.ToString(3)} is ready: it installs the next time you're on Home"; return; }
            if (size <= 0 || size > 1L << 30) { Status = "The update's size looks wrong; skipped"; return; }

            Status = $"Downloading {best.ToString(3)}...";
            Directory.CreateDirectory(Folder);
            foreach (var old in Directory.GetFiles(Folder, "*.exe")) try { File.Delete(old); } catch { }
            var file = Path.Combine(Folder, $"SwitcherOS-Setup-{best.ToString(3)}.exe");
            var part = file + ".part";
            using (var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
            {
                resp.EnsureSuccessStatusCode();
                await using var src = await resp.Content.ReadAsStreamAsync();
                await using var dst = File.Create(part);
                await src.CopyToAsync(dst);
            }
            string hash;
            await using (var f = File.OpenRead(part)) hash = Convert.ToHexString(await SHA256.HashDataAsync(f)).ToLowerInvariant();
            if (hash != digest || new FileInfo(part).Length != size)
            {
                File.Delete(part);
                Status = "The download didn't match GitHub's checksum, so it was thrown away";
                Program.Trace($"update {best}: checksum mismatch ({hash} vs {digest})");
                return;
            }
            File.Move(part, file, true);
            _pendingFile = file; _pendingHash = hash; PendingVersion = best; Interlocked.Exchange(ref _applying, 0); // a fresh download may be tried again
            Status = $"{best.ToString(3)} is ready: it installs the next time you're on Home";
            Program.Trace($"update {best} downloaded and verified ({hash})");
        }
        catch (Exception e) { Status = "Couldn't check for updates (" + e.GetType().Name + ")"; Program.Trace("update check: " + e.Message); }
        finally { lock (_gate) _busy = false; }
    }

    /// <summary>
    /// Installs a downloaded update. Unless <paramref name="now"/>, only on the Home screen after 90 s with no
    /// controller input, or (outside shell mode) with no switcher screen open, no full-screen game and 10 min idle.
    /// </summary>
    public bool TryApply(bool now)
    {
        if (!Supported || _pendingFile == null || !File.Exists(_pendingFile)) return false;
        if (!now)
        {
            if (!_engine.Config.AutoUpdate) return false;
            // Idle means no controller input AND no mouse or keyboard input (on the desktop you may be typing
            // with the controller put down).
            long idle = Math.Min(Environment.TickCount64 - _engine.LastActivityAt, SystemIdleMs());
            bool safe = _engine.Config.ShellMode
                ? _engine.OnHome && idle >= 90_000
                : _engine.TopNavType == null && !_engine.FullscreenOverride && idle >= 600_000;
            if (!safe) return false;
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
            if (h != _pendingHash) { Program.Trace("update: file changed after download; not run"); _pendingFile = null; Status = "The downloaded update changed on disk, so it wasn't run"; return false; }
            Program.Trace("installing update " + PendingVersion);
            Process.Start(new ProcessStartInfo(_pendingFile, "--update") { UseShellExecute = false, WorkingDirectory = Folder });
            started = true;
            _pendingFile = null;
            return true;
        }
        catch (Exception e) { Program.Trace("update start: " + e.Message); return false; }
        finally { if (!started) Interlocked.Exchange(ref _applying, 0); }
    }
    int _applying;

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
