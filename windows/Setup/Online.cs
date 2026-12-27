using System.Diagnostics;
using System.Net;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SwitcherOSSetup;

/// <summary>
/// The two things setup can use the internet for, both optional and both only when you choose them:
/// looking for a newer Switcher OS, and sending a problem report to the project. Setup itself never needs a connection.
/// </summary>
static class Online
{
    const string Repo = "Lymphocytes/switcher-os", Asset = "SwitcherOS-Setup.exe";
    /// <summary>Where reports go: set when setup is built (-p:ReportMailbox=...). Empty: reports are only saved on the PC.</summary>
    static readonly string Mailbox = typeof(Installer).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
        .Cast<System.Reflection.AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "ReportMailbox")?.Value?.TrimEnd('/') ?? "";
    public static readonly string ReportsDir = Path.Combine(Program.Dest, "reports");

    // ------------------------------------------------------------------ updates

    /// <summary>The newest published setup that is newer than this one: its version, address, checksum and size. Null when this one is current.</summary>
    public static (Version v, string url, string sha256, long size)? Newer()
    {
        using var http = Client(TimeSpan.FromSeconds(20));
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        using var doc = JsonDocument.Parse(http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases?per_page=30").GetAwaiter().GetResult());
        var mine = Version.Parse(Flow.Version); (Version, string, string, long)? best = null;
        foreach (var rel in doc.RootElement.EnumerateArray())
        {
            if (rel.TryGetProperty("draft", out var d) && d.GetBoolean()) continue;
            if (rel.TryGetProperty("prerelease", out var pre) && pre.GetBoolean()) continue;   // a test version is only for who went to get it
            var m = Regex.Match(rel.GetProperty("tag_name").GetString() ?? "", @"\d+(\.\d+){1,3}");
            if (!m.Success || !Version.TryParse(m.Value, out var v) || v <= mine || (best != null && v <= best.Value.Item1)) continue;
            foreach (var a in rel.GetProperty("assets").EnumerateArray())
            {
                if (a.GetProperty("name").GetString() != Asset) continue;
                var u = a.GetProperty("browser_download_url").GetString();
                var dg = a.TryGetProperty("digest", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
                // Only this project's own release files, and only when GitHub gives a checksum to hold the download against.
                if (u == null || !u.StartsWith($"https://github.com/{Repo}/releases/download/", StringComparison.Ordinal) || dg == null || !dg.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) continue;
                best = (v, u, dg[7..].ToLowerInvariant(), a.GetProperty("size").GetInt64());
            }
        }
        return best;
    }

    /// <summary>Downloads the newer setup, checks it against GitHub's checksum, and returns where it is. Throws with plain words if anything is off.</summary>
    public static string Download((Version v, string url, string sha256, long size) n, Action<int> percent)
    {
        if (n.size <= 0 || n.size > 1L << 30) throw new InvalidOperationException("The update's size looks wrong, so it wasn't downloaded.");
        ClearDownloads();
        var file = Path.Combine(OwnFolder(), $"SwitcherOS-Setup-{n.v}.exe");
        using var http = Client(TimeSpan.FromMinutes(30));
        using (var resp = http.GetAsync(n.url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
        {
            resp.EnsureSuccessStatusCode();
            using var src = resp.Content.ReadAsStream(); using var dst = File.Create(file);
            try { SwitcherOS.Updating.Fetch.Copy(src, dst, n.size, SwitcherOS.Updating.Fetch.Silence, done => percent((int)(done * 100 / n.size))).GetAwaiter().GetResult(); }
            catch (TimeoutException) { throw new InvalidOperationException("The connection went silent, so the download was stopped. Try again."); }
        }
        using (var f = File.OpenRead(file))
            if (Convert.ToHexString(SHA256.HashData(f)).ToLowerInvariant() != n.sha256) { File.Delete(file); throw new InvalidOperationException("The download didn't match GitHub's checksum, so it was thrown away. Try again later."); }
        return file;
    }

    const string OwnName = "SwitcherOS-Setup-";
    static string WindowsTemp => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp");

    /// <summary>A new folder for one download, for administrators only from the moment it exists: the file in it is started with the rights setup has.</summary>
    static string OwnFolder()
    {
        var only = new DirectorySecurity(); only.SetAccessRuleProtection(true, false);
        foreach (var sid in new[] { "S-1-5-32-544", "S-1-5-18" })
            only.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid), FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        only.SetOwner(new SecurityIdentifier("S-1-5-32-544"));
        return only.CreateDirectory(Path.Combine(WindowsTemp, OwnName + Guid.NewGuid().ToString("N"))).FullName;
    }

    /// <summary>What earlier downloads left. The setup that runs from such a folder now can't be deleted yet: the next one does.</summary>
    static void ClearDownloads()
    {
        try
        {
            foreach (var d in Directory.GetDirectories(WindowsTemp, OwnName + "*"))
            {
                SwitcherOS.Updating.Downloads.Clear(d);
                try { if (!new DirectoryInfo(d).Attributes.HasFlag(FileAttributes.ReparsePoint)) Directory.Delete(d); } catch { }   // only when empty
            }
        }
        catch { }
    }

    static HttpClient Client(TimeSpan timeout)
    {
        var http = new HttpClient { Timeout = timeout };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("SwitcherOS-Setup");   // generic: nothing about this PC or its user
        return http;
    }

    // ------------------------------------------------------------------ problem reports

    /// <summary>
    /// What a report holds: which page you were on, this setup's own log lines, the Windows version, and install logs found on a
    /// Switcher OS stick. Your user name and PC name are taken out, and only plain letters are kept. Nothing else is read.
    /// </summary>
    public static string Compose(string page, IEnumerable<string> log)
    {
        var sb = new StringBuilder();
        sb.AppendLine("SETUP REPORT").AppendLine("page: " + page).AppendLine("setup: " + Flow.Version + (Installer.PayloadIsComplete() ? "" : " (payload without .NET)"));
        sb.AppendLine("windows: " + Environment.OSVersion.Version + (Environment.Is64BitOperatingSystem ? " x64" : " x86"));
        sb.AppendLine("memory GB: " + (GC.GetGCMemoryInfo().TotalAvailableMemoryBytes >> 30));
        sb.AppendLine("--- this run");
        foreach (var l in log.TakeLast(60)) sb.AppendLine(l);
        foreach (var f in LogFiles())
        {
            sb.AppendLine("--- " + Path.GetFileName(f));
            try { foreach (var l in File.ReadLines(f).TakeLast(70)) sb.AppendLine(l); } catch { }
        }
        return Clean(sb.ToString());
    }

    static IEnumerable<string> LogFiles()
    {
        var l = new List<string>();
        foreach (var name in new[] { "setup.log", "update.log", "install-from-stick.log" }) { var f = Path.Combine(Program.Dest, name); if (File.Exists(f)) l.Add(f); }
        // An install that failed before Windows was on the disk leaves its log on the stick.
        foreach (var d in DriveInfo.GetDrives())
            try { if (d.IsReady && Directory.Exists(Path.Combine(d.Name, "SwitcherOS", "reports"))) l.AddRange(Directory.GetFiles(Path.Combine(d.Name, "SwitcherOS", "reports"), "*.log").OrderByDescending(File.GetLastWriteTime).Take(2)); }
            catch { }
        return l.Take(4);
    }

    /// <summary>The same random number the installed app uses for its own reports.</summary>
    static string InstallId()
    {
        var f = Path.Combine(Installer.RealConfigDir, "install-id.txt");
        try { var t = File.ReadAllText(f).Trim(); if (Regex.IsMatch(t, "\\A[0-9a-f]{32}\\z")) return t; } catch { }
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        try { Directory.CreateDirectory(Installer.RealConfigDir); File.WriteAllText(f, id); } catch { }
        return id;
    }

    /// <summary>For the build's own check: what Clean does to a sample.</summary>
    public static string CleanForTest(string s) => Clean(s);

    static string Clean(string s)
    {
        // Mail addresses first: a user name inside one would hide it from the pattern.
        s = Regex.Replace(s, @"[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(\.[A-Za-z0-9\-]+)+", "(email)");
        foreach (var secret in new[] { Environment.UserName, Environment.MachineName, Environment.UserDomainName }.Where(x => x.Length > 0).Distinct())
            // A name of one or two letters is part of many words, so it's only taken out where an account name stands: PC\ab
            s = Regex.Replace(s, secret.Length > 2 ? Regex.Escape(secret) : @"(?<=\\)" + Regex.Escape(secret) + @"(?![A-Za-z0-9._\-])", "(name)", RegexOptions.IgnoreCase);
        // Any profile folder (also another account's), and anything that looks like a serial number or hardware ID.
        s = Regex.Replace(s, @"(?i)([\\/]Users[\\/])[^\\/\r\n""']+", "$1(name)");
        s = Regex.Replace(s, @"(?i)\b(serial(\s*(number|no\.?))?|S/N)\s*[:=#]?\s*[A-Z0-9_\-]{5,}", "serial (removed)");
        s = Regex.Replace(s, @"\b[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\b", "(id)");
        // Account IDs, Bluetooth and network card addresses (also as they stand in device IDs), and addresses in a home network.
        s = Regex.Replace(s, @"(?i)\bS-1-(5-21|12-1)(-\d+)+", "(account)");
        s = Regex.Replace(s, @"(?i)(?<![0-9a-f:\-])([0-9a-f]{2}[:\-]){5}[0-9a-f]{2}(?![0-9a-f:\-])", "(address)");
        s = Regex.Replace(s, @"(?i)(?<=[&_])[0-9a-f]{12}(?![0-9a-f])", "(address)");
        s = Regex.Replace(s, @"(?<![\d.])(10(\.\d{1,3}){3}|192\.168(\.\d{1,3}){2}|172\.(1[6-9]|2\d|3[01])(\.\d{1,3}){2})(?!\.?\d)", "(address)");
        s = Regex.Replace(s, @"(?i)(?<![0-9a-f:])f(e80|[cd][0-9a-f]{2}):[0-9a-f:]+", "(address)");
        s = Regex.Replace(s, @"[^\n\r\t\x20-\x7e]", "?");
        return s.Length > 11_500 ? s[..5_000] + "\n...\n" + s[^6_000..] : s;
    }

    const string Later = ".unsent.txt";
    static string TempReports => Path.GetTempPath();

    /// <summary>The newest report from the last 90 days that was saved here but couldn't be sent. Null when there is none.</summary>
    public static (string File, string Text, DateTime When)? Unsent()
    {
        foreach (var f in new[] { ReportsDir, TempReports }
            .SelectMany(d => { try { return Directory.GetFiles(d, "*setup-report-*" + Later); } catch { return Array.Empty<string>(); } })
            .OrderByDescending(File.GetLastWriteTime))
            try { if (File.GetLastWriteTime(f) > DateTime.Now.AddDays(-90) && File.ReadAllText(f) is { Length: > 0 } text) return (f, Clean(text), File.GetLastWriteTime(f)); } catch { }
        return null;
    }

    /// <summary>Always saves the report on this PC, unless it is one saved before. Sends it when there is a connection. Returns plain words to show.</summary>
    public static string Send(string report, string? saved = null)
    {
        if (saved == null)
        {
            string name = $"setup-report-{DateTime.Now:yyyyMMdd-HHmmss}" + Later;
            try { Directory.CreateDirectory(ReportsDir); saved = Path.Combine(ReportsDir, name); File.WriteAllText(saved, report); }
            catch { try { saved = Path.Combine(TempReports, "switcheros-" + name); File.WriteAllText(saved, report); } catch { saved = ""; } }
        }
        string kept = saved.Length > 0 ? " It's saved in " + saved + "." : "", later = saved.Length > 0 ? " To send it later, open this setup and choose Report a problem." : "";
        if (!Mailbox.StartsWith("https://", StringComparison.Ordinal)) return "This build has nowhere to send reports, so nothing was sent." + kept;
        if (!Installer.Online()) return "No internet connection, so the report wasn't sent." + kept + later;
        try
        {
            var body = JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["app_version"] = Flow.Version, ["windows_version"] = Environment.OSVersion.Version.ToString(3),
                ["install_id"] = InstallId(),   // a random number kept on this PC, only used to limit reports to three a day
                ["problem"] = "other", ["report"] = report, ["note"] = "Setup or install problem",
            });
            using var http = Client(TimeSpan.FromSeconds(25));
            using var resp = http.PostAsync(Mailbox + "/v1/reports", new StringContent(body, Encoding.UTF8, "application/json")).GetAwaiter().GetResult();
            if (resp.StatusCode == (HttpStatusCode)429) return "Three reports were already sent from this PC today, so this one wasn't sent." + kept + later;
            if (!resp.IsSuccessStatusCode) return $"The project's mailbox didn't take the report ({(int)resp.StatusCode})." + kept + later;
            // Sent: it isn't offered again.
            if (saved.EndsWith(Later, StringComparison.Ordinal))
                try { var done = saved[..^Later.Length] + ".txt"; File.Move(saved, done, true); kept = " A copy is in " + done + "."; } catch { }
            return "Sent. There is no reply to a setup report; fixes arrive as a new version of Switcher OS." + kept;
        }
        catch (Exception e) { return "The report couldn't be sent (" + e.Message + ")." + kept + later; }
    }
}
