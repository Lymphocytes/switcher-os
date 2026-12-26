using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Win32;
using SC2Switcher.Shell;

namespace SC2Switcher.UI;

/// <summary>One game launcher: how to find its games, start them, and reach the rest of it.</summary>
internal sealed class Launcher
{
    public string Id = "";              // Game.Source
    public string Name = "";            // as you'd say it
    public string Glyph = Theme.GlyphGame;
    public Func<IEnumerable<Game>> Read = () => Array.Empty<Game>();
    public Func<string?> Exe = () => null;
    public string? AppId;               // a Store app instead of a program
    public string[] Processes = Array.Empty<string>();
    public string Store = "";           // the shop's page for the web browser
    public string Search = "";          // the shop's search, {0} = the game's name
    public bool Downloads;              // says what it's downloading
    public bool Plays;                  // says when you last played
    public Func<Game, string>? Repair, Uninstall; // links

    public void Open()
    {
        if (AppId != null) { ShellMode.LaunchApp(AppId); return; }
        if (Id == "Steam") { SteamScreen.EnsureRunning(); ShellMode.Launch("steam://open/main"); return; }
        if (Exe() is { } e) ShellMode.Launch(e, "", Path.GetDirectoryName(e));
    }

    public bool Running { get { foreach (var n in Processes) { var p = Process.GetProcessesByName(n); foreach (var x in p) x.Dispose(); if (p.Length > 0) return true; } return false; } }
}

/// <summary>Every launcher the switcher knows. Each one gets its own page on Home once it has a game.</summary>
internal static class Launchers
{
    const int Downloading = 1048576, UpdateNeeded = 2, Paused = 512;
    static string Data => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
    static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    public static readonly Launcher[] All =
    {
        new() { Id = "Steam", Name = "Steam", Glyph = Theme.GlyphSteam, Read = GameLibrary.Steam, Exe = () => SteamScreen.SteamExe, Processes = new[] { "steam" }, Downloads = true, Plays = true,
            Store = "https://store.steampowered.com/", Search = "https://store.steampowered.com/search/?term={0}" },
        new() { Id = "Xbox", Name = "Xbox", Read = Xbox, AppId = "Microsoft.GamingApp_8wekyb3d8bbwe!Microsoft.Xbox.App", Processes = new[] { "XboxPcApp" }, Downloads = true,
            Store = "https://www.xbox.com/games/all-games/pc", Search = "https://www.xbox.com/search?q={0}" },
        new() { Id = "Epic", Name = "Epic Games", Read = Epic, Exe = EpicExe, Processes = new[] { "EpicGamesLauncher" }, Downloads = true,
            Store = "https://store.epicgames.com/", Search = "https://store.epicgames.com/browse?q={0}", Repair = g => $"com.epicgames.launcher://apps/{g.Id}?action=verify" },
        new() { Id = "GOG", Name = "GOG Galaxy", Read = Gog, Exe = GogExe, Processes = new[] { "GalaxyClient" }, Plays = true,
            Store = "https://www.gog.com/games", Search = "https://www.gog.com/games?query={0}" },
        new() { Id = "EA", Name = "EA app", Read = Ea, Exe = () => Exists(Reg(@"SOFTWARE\Electronic Arts\EA Desktop", "LauncherAppPath")) ?? Exists(Reg(@"SOFTWARE\Electronic Arts\EA Desktop", "DesktopAppPath")), Processes = new[] { "EADesktop" },
            Store = "https://www.ea.com/games", Search = "https://www.ea.com/search?q={0}" },
        new() { Id = "Ubisoft", Name = "Ubisoft Connect", Read = Ubisoft, Exe = () => Exists(Path.Combine(Reg(@"SOFTWARE\Ubisoft\Launcher", "InstallDir") ?? "", "UbisoftConnect.exe")) ?? Exists(Path.Combine(Reg(@"SOFTWARE\Ubisoft\Launcher", "InstallDir") ?? "", "upc.exe")), Processes = new[] { "upc", "UbisoftConnect" },
            Store = "https://store.ubisoft.com/", Search = "https://store.ubisoft.com/search?q={0}", Uninstall = g => "uplay://uninstall/" + g.Id },
        new() { Id = "Battle.net", Name = "Battle.net", Read = Blizzard, Exe = BlizzardExe, Processes = new[] { "Battle.net" }, Downloads = true,
            Store = "https://shop.battle.net/", Search = "https://shop.battle.net/" },
        new() { Id = "Riot", Name = "Riot Games", Read = Riot, Exe = RiotExe, Processes = new[] { "RiotClientServices" }, Store = "https://www.riotgames.com/", Search = "https://www.riotgames.com/" },
        new() { Id = "Rockstar", Name = "Rockstar Games", Read = Rockstar, Exe = RockstarExe, Processes = new[] { "RockstarService" }, Store = "https://store.rockstargames.com/", Search = "https://store.rockstargames.com/" },
        new() { Id = "Amazon", Name = "Amazon Games", Read = Amazon, Exe = () => Exists(Path.Combine(Local, "Amazon Games", "App", "Amazon Games.exe")), Processes = new[] { "Amazon Games UI" }, Store = "https://gaming.amazon.com/", Search = "https://gaming.amazon.com/" },
        new() { Id = "itch.io", Name = "itch.io", Read = Itch, Exe = () => Exists(Path.Combine(Local, "itch", "itch-setup.exe")), Processes = new[] { "itch" }, Downloads = true, Plays = true,
            Store = "https://itch.io/games", Search = "https://itch.io/search?q={0}" },
    };

    public static Launcher? Find(string id) => All.FirstOrDefault(l => l.Id == id);

    // ------------------------------------------------------------------ reading, shared by every screen

    static readonly Dictionary<string, (long At, List<Game> Games)> _have = new();
    static readonly object _lock = new();

    /// <summary>A launcher's installed games. Every screen shares one answer until it's older than maxAge.</summary>
    public static List<Game> Games(Launcher l, int maxAge = 1500)
    {
        lock (_lock)
        {
            if (_have.TryGetValue(l.Id, out var h) && Environment.TickCount64 - h.At < maxAge) return h.Games;
            List<Game> list = new();
            try { list = l.Read().ToList(); } catch (Exception e) { Program.Trace($"{l.Id}: {e.Message}"); if (h.Games != null) list = h.Games; }
            // Games bought on Steam that start another launcher belong to Steam.
            if (l.Id != "Steam") list.RemoveAll(g => g.InstallDir?.Contains(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase) == true);
            foreach (var g in list) g.Source = l.Id;
            _have[l.Id] = (Environment.TickCount64, list);
            return list;
        }
    }

    public static bool On(Launcher l, Config c) => l.Id switch { "Steam" => c.ScanSteamLibrary, "Epic" => c.ScanEpicLibrary, _ => true };

    // ------------------------------------------------------------------ registry helpers

    static string? Reg(string path, string value)
    {
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
                try { using var b = RegistryKey.OpenBaseKey(hive, view); using var k = b.OpenSubKey(path); if (k?.GetValue(value) is string s && s.Length > 0) return s.Trim('"'); } catch { }
        return null;
    }

    /// <summary>Every subkey of a registry folder, from both the 32 and 64-bit halves, as name and values.</summary>
    static List<(string Key, Dictionary<string, string> V)> Subs(string path)
    {
        var l = new List<(string, Dictionary<string, string>)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
                try
                {
                    using var b = RegistryKey.OpenBaseKey(hive, view); using var k = b.OpenSubKey(path);
                    if (k == null) continue;
                    foreach (var n in k.GetSubKeyNames())
                    {
                        if (!seen.Add(n)) continue;
                        try
                        {
                            using var s = k.OpenSubKey(n); if (s == null) continue;
                            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            foreach (var v in s.GetValueNames()) if (s.GetValue(v) is { } o and (string or int)) d[v] = o.ToString()!;
                            l.Add((n, d));
                        }
                        catch { }
                    }
                }
                catch { }
        return l;
    }

    static List<(string Key, Dictionary<string, string> V)> Programs() => Subs(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
    static string? Exists(string? f) => !string.IsNullOrEmpty(f) && File.Exists(f) ? f : null;
    static string Get(this Dictionary<string, string> d, string k) => d.TryGetValue(k, out var v) ? v : "";
    static string VersionOf(string? exe) { try { return exe != null ? FileVersionInfo.GetVersionInfo(exe).FileVersion ?? "" : ""; } catch { return ""; } }
    static string Plain(string s) => Regex.Replace(s, "[\u2122\u00AE\u00A9]", "").Trim();

    // ------------------------------------------------------------------ Epic Games

    static string EpicData => Path.Combine(Data, "Epic", "EpicGamesLauncher", "Data");
    static string? EpicExe()
    {
        var m = Regex.Match(Registry.GetValue(@"HKEY_CLASSES_ROOT\com.epicgames.launcher\shell\open\command", "", null) as string ?? "", "\"([^\"]+\\.exe)\"");
        return m.Success ? Exists(m.Groups[1].Value) : null;
    }

    static (DateTime At, Dictionary<string, (string? Tall, string? Wide, string? Logo)> Art) _epicArt;

    /// <summary>Epic's own copy of its shop: where each game's pictures are.</summary>
    static Dictionary<string, (string? Tall, string? Wide, string? Logo)> EpicArt()
    {
        var f = Path.Combine(EpicData, "Catalog", "catcache.bin");
        if (!File.Exists(f)) return new();
        var at = File.GetLastWriteTimeUtc(f);
        if (at == _epicArt.At && _epicArt.Art != null) return _epicArt.Art;
        var map = new Dictionary<string, (string?, string?, string?)>();
        try
        {
            using var doc = JsonDocument.Parse(Convert.FromBase64String(File.ReadAllText(f)));
            foreach (var it in doc.RootElement.EnumerateArray())
            {
                if (!it.TryGetProperty("id", out var id) || !it.TryGetProperty("keyImages", out var pics) || pics.ValueKind != JsonValueKind.Array) continue;
                string? Url(string type) => pics.EnumerateArray().Where(p => p.TryGetProperty("type", out var t) && t.GetString() == type).Select(p => p.TryGetProperty("url", out var u) ? u.GetString() : null).FirstOrDefault();
                map[id.GetString() ?? ""] = (Url("DieselGameBoxTall"), Url("DieselGameBox"), Url("DieselGameBoxLogo"));
            }
        }
        catch { }
        _epicArt = (at, map);
        return map;
    }

    static IEnumerable<Game> Epic()
    {
        var dir = Path.Combine(EpicData, "Manifests");
        if (!Directory.Exists(dir)) yield break;
        var art = EpicArt(); bool? up = null;
        var pending = new List<string>();
        try { var pd = Path.Combine(dir, "Pending"); if (Directory.Exists(pd)) pending = Directory.GetFiles(pd, "*.item").ToList(); } catch { }
        var done = new Dictionary<string, Game>();
        foreach (var f in Directory.GetFiles(dir, "*.item").Concat(pending))
        {
            JsonElement j;
            try { using var doc = JsonDocument.Parse(File.ReadAllText(f)); j = doc.RootElement.Clone(); } catch { continue; }
            string S(string k) => j.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            bool B(string k) => j.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
            string name = S("DisplayName"), app = S("AppName");
            if (name == "" || app == "" || app.StartsWith("UE_") || name.Contains("Unreal Engine", StringComparison.OrdinalIgnoreCase) || name.Contains("Quixel", StringComparison.OrdinalIgnoreCase)) continue;
            if (S("MainGameAppName") is { Length: > 0 } main && main != app) continue; // an add-on
            bool waiting = pending.Contains(f), unfinished = B("bIsIncompleteInstall");
            if (waiting && done.TryGetValue(app, out var old))
            {
                if ((up ??= Find("Epic")!.Running) == true) old.StateFlags = 4 | Downloading; // an update to a game that's here
                continue;
            }
            var uri = $"com.epicgames.launcher://apps/{S("CatalogNamespace")}%3A{S("CatalogItemId")}%3A{app}?action=launch&silent=true";
            var folder = S("InstallLocation"); var exe = folder.Length > 0 && S("LaunchExecutable").Length > 0 ? Path.Combine(folder, S("LaunchExecutable")) : null;
            long size = j.TryGetProperty("InstallSize", out var sz) && sz.TryGetInt64(out var n) ? n : 0;
            var a = art.TryGetValue(S("CatalogItemId"), out var got) ? got : default;
            var g = new Game
            {
                Name = Plain(name), Id = app, ExePath = Exists(exe), InstallDir = folder, SizeOnDisk = size, Version = S("AppVersionString"),
                ImagePath = Pictures.For(a.Tall == null ? null : a.Tall + (a.Tall.Contains('?') ? "" : "?h=854&w=640&resize=1")), HeroPath = Pictures.For(a.Wide), LogoPath = Pictures.For(a.Logo),
                Launch = () => ShellMode.Launch(uri),
            };
            if (waiting || unfinished)
            {
                g.StateFlags = (up ??= Find("Epic")!.Running) == true ? Downloading : Paused;
                if (size > 0) { g.BytesToDownload = size; g.BytesDownloaded = Math.Min(size, FolderSize(folder)); }
            }
            done[app] = g;
        }
        foreach (var g in done.Values) yield return g;
    }

    static readonly Dictionary<string, (long At, long Bytes)> _sizes = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>How much of a game has arrived so far, counted at most every 15 seconds.</summary>
    static long FolderSize(string dir)
    {
        if (_sizes.TryGetValue(dir, out var s) && Environment.TickCount64 - s.At < 15000) return s.Bytes;
        long n = 0;
        try { n = new DirectoryInfo(dir).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }).Sum(f => f.Length); } catch { }
        _sizes[dir] = (Environment.TickCount64, n);
        return n;
    }

    // ------------------------------------------------------------------ GOG Galaxy

    static string GogDb => Path.Combine(Data, "GOG.com", "Galaxy", "storage", "galaxy-2.0.db");
    static string? GogExe()
    {
        var d = Reg(@"SOFTWARE\GOG.com\GalaxyClient\paths", "client");
        return d == null ? null : Exists(Path.Combine(d, Reg(@"SOFTWARE\GOG.com\GalaxyClient", "clientExecutable") ?? "GalaxyClient.exe"));
    }

    static (DateTime At, long Read, Dictionary<string, (long Min, long Last, string? Tall, string? Wide)> Info) _gog;

    /// <summary>Time played and pictures, from Galaxy's own list. It's a big file, so it's read again at most every 5 minutes.</summary>
    static Dictionary<string, (long Min, long Last, string? Tall, string? Wide)> GogInfo()
    {
        if (!File.Exists(GogDb)) return new();
        var at = File.GetLastWriteTimeUtc(GogDb);
        if (_gog.Info != null && (at == _gog.At || Environment.TickCount64 - _gog.Read < 300000)) return _gog.Info;
        var m = new Dictionary<string, (long Min, long Last, string? Tall, string? Wide)>();
        foreach (var r in SC2Switcher.Shell.Hub.Sqlite.Peek(GogDb, "SELECT releaseKey, SUM(minutesInGame) FROM GameTimes GROUP BY releaseKey"))
            m[Txt(r[0])] = (SC2Switcher.Shell.Hub.Sqlite.Num(r[1]), 0, null, null);
        foreach (var r in SC2Switcher.Shell.Hub.Sqlite.Peek(GogDb, "SELECT gameReleaseKey, MAX(lastPlayedDate) FROM LastPlayedDates GROUP BY gameReleaseKey"))
        {
            m.TryGetValue(Txt(r[0]), out var v);
            if (DateTime.TryParse(Txt(r[1]), null, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out var t)) m[Txt(r[0])] = v with { Last = new DateTimeOffset(t).ToUnixTimeSeconds() };
        }
        foreach (var r in SC2Switcher.Shell.Hub.Sqlite.Peek(GogDb, "SELECT p.releaseKey, p.value FROM GamePieces p JOIN GamePieceTypes t ON p.gamePieceTypeId = t.id WHERE t.type = 'originalImages' AND p.releaseKey LIKE 'gog_%'"))
            try
            {
                using var doc = JsonDocument.Parse(Txt(r[1])); m.TryGetValue(Txt(r[0]), out var v);
                string? U(string k) => doc.RootElement.TryGetProperty(k, out var e) && e.ValueKind == JsonValueKind.String ? e.GetString()!.Replace(".webp", ".jpg") : null;
                m[Txt(r[0])] = v with { Tall = U("verticalCover"), Wide = U("background") };
            }
            catch { }
        _gog = (at, Environment.TickCount64, m);
        return m;
    }
    static string Txt(object? o) => SC2Switcher.Shell.Hub.Sqlite.Text(o);

    static IEnumerable<Game> Gog()
    {
        var games = Subs(@"SOFTWARE\GOG.com\Games");
        if (games.Count == 0) yield break;
        var info = GogInfo(); var client = GogExe();
        foreach (var (key, v) in games)
        {
            string id = v.Get("gameID") is { Length: > 0 } g0 ? g0 : key, name = v.Get("gameName"), path = v.Get("path");
            if (name == "" || v.Get("dependsOn").Length > 0 || !Directory.Exists(path)) continue; // add-ons name the game they belong to
            info.TryGetValue("gog_" + id, out var i);
            var exe = Exists(v.Get("exe")); string args = v.Get("launchParam"), work = v.Get("workingDir");
            yield return new Game
            {
                Name = Plain(name), Id = id, ExePath = exe, InstallDir = path, Version = v.Get("ver"), Minutes = i.Min, LastPlayed = i.Last,
                ImagePath = Pictures.For(i.Tall), HeroPath = Pictures.For(i.Wide), Remover = Exists(v.Get("uninstallCommand")) ?? Exists(Path.Combine(path, "unins000.exe")),
                Launch = () => { if (client != null) ShellMode.LaunchAs(client, $"/command=runGame /gameId={id} /path=\"{path}\""); else if (exe != null) ShellMode.LaunchAs(exe, args, work); },
            };
        }
    }

    // ------------------------------------------------------------------ Xbox and Game Pass

    static (long At, List<Game> Games) _xbox;
    static IEnumerable<Game> Xbox()
    {
        if (_xbox.Games == null || Environment.TickCount64 - _xbox.At > 60000) _xbox = (Environment.TickCount64, XboxInstalled().ToList());
        foreach (var g in _xbox.Games) yield return g;
        foreach (var g in XboxComing()) yield return g;
    }

    static IEnumerable<Game> XboxInstalled()
    {
        foreach (var p in new Windows.Management.Deployment.PackageManager().FindPackagesForUser(""))
        {
            Game? g = null;
            try
            {
                if (p.IsFramework || p.IsResourcePackage || p.IsOptional) continue;
                var n = p.Id.Name;
                if (n.StartsWith("Microsoft.Xbox") || n.StartsWith("Microsoft.Gaming") || n is "Microsoft.GameInput" or "Microsoft.WindowsStore") continue;
                var dir = p.InstalledLocation.Path; var cfg = Path.Combine(dir, "MicrosoftGame.config");
                bool gdk = File.Exists(cfg);
                if (!gdk && !File.Exists(Path.Combine(dir, "xboxservices.config"))) continue;
                XElement? look = null; string? app = null;
                if (gdk)
                {
                    var x = XDocument.Load(cfg).Root!;
                    look = x.Descendants().FirstOrDefault(e => e.Name.LocalName == "ShellVisuals");
                    app = x.Descendants().FirstOrDefault(e => e.Name.LocalName == "Executable" && e.Attribute("Id") != null)?.Attribute("Id")!.Value;
                }
                app ??= XDocument.Load(Path.Combine(dir, "AppxManifest.xml")).Descendants().FirstOrDefault(e => e.Name.LocalName == "Application")?.Attribute("Id")?.Value ?? "Game";
                string? Pic(string a) => look?.Attribute(a)?.Value is { Length: > 0 } f ? Exists(Path.Combine(dir, f)) : null;
                var name = p.DisplayName; if (string.IsNullOrWhiteSpace(name) || name.StartsWith("ms-resource")) name = look?.Attribute("DefaultDisplayName")?.Value ?? n;
                if (name.StartsWith("ms-resource")) name = n.Split('.').Last();
                var id = p.Id.FamilyName + "!" + app; var v = p.Id.Version;
                g = new Game
                {
                    Name = Plain(name), Id = id, InstallDir = dir, Version = $"{v.Major}.{v.Minor}.{v.Build}.{v.Revision}",
                    IconPath = Pic("Square480x480Logo") ?? Pic("Square150x150Logo") ?? Pic("StoreLogo"), HeroPath = Pic("SplashScreenImage"),
                    Launch = () => ShellMode.LaunchApp(id),
                };
            }
            catch { }
            if (g != null) yield return g;
        }
    }

    static bool _xboxQueue = true;
    /// <summary>Games the Microsoft Store is bringing in now. Small app updates are left out.</summary>
    static List<Game> XboxComing()
    {
        var l = new List<Game>();
        if (!_xboxQueue) return l;
        try
        {
            foreach (var it in new Windows.ApplicationModel.Store.Preview.InstallControl.AppInstallManager().AppInstallItems)
            {
                var s = it.GetCurrentStatus(); long total = (long)s.DownloadSizeInBytes;
                var have = _xbox.Games.FirstOrDefault(g => g.Id!.StartsWith(it.PackageFamilyName + "!", StringComparison.OrdinalIgnoreCase));
                if (have == null && total < 1L << 30) continue;
                bool paused = s.InstallState.ToString().StartsWith("Paused");
                int flags = (have != null ? 4 : 0) | (paused ? Paused : Downloading); long done = total > 0 ? (long)s.BytesDownloaded : 0;
                if (have != null) { have.StateFlags = flags; have.BytesToDownload = total; have.BytesDownloaded = done; _touched.Add(have); continue; }
                l.Add(new Game { Name = Regex.Replace(it.PackageFamilyName.Split('_')[0].Split('.').Last(), "(?<=[a-z])(?=[A-Z0-9])", " "), Id = it.PackageFamilyName + "!", StateFlags = flags, BytesToDownload = total, BytesDownloaded = done });
            }
            foreach (var g in _touched.ToList()) if (!l.Contains(g) && !new Windows.ApplicationModel.Store.Preview.InstallControl.AppInstallManager().AppInstallItems.Any(i => g.Id!.StartsWith(i.PackageFamilyName + "!", StringComparison.OrdinalIgnoreCase)))
                { g.StateFlags = 4; g.BytesToDownload = g.BytesDownloaded = 0; _touched.Remove(g); _xbox.At = -100000; }
        }
        catch (Exception e) { _xboxQueue = false; Program.Trace("xbox: the Store doesn't share its downloads (" + e.GetType().Name + ")"); }
        return l;
    }
    static readonly HashSet<Game> _touched = new();

    // ------------------------------------------------------------------ EA app

    static IEnumerable<Game> Ea()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (_, v) in Programs().Concat(Subs(@"SOFTWARE\EA Games")).Concat(Subs(@"SOFTWARE\Origin Games")))
        {
            var dir = (v.Get("InstallLocation") is { Length: > 0 } a ? a : v.Get("Install Dir")).Trim('"').TrimEnd('\\');
            if (dir.Length < 4 || !seen.Add(dir)) continue;
            var f = Path.Combine(dir, "__Installer", "installerdata.xml");
            if (!File.Exists(f)) continue;
            string xml; try { xml = File.ReadAllText(f); } catch { continue; }
            var exe = LauncherFiles.EaPrograms(xml).Select(p => Exists(Path.Combine(dir, p))).FirstOrDefault(p => p != null);
            var name = v.Get("DisplayName"); if (name == "") name = Path.GetFileName(dir);
            var g = new Game { Name = Plain(name), Id = Path.GetFileName(dir), ExePath = exe, InstallDir = dir, Version = Regex.Match(xml, "gameVersion[^>]*version=\"([^\"]+)\"").Groups[1].Value };
            g.Launch = () => { if ((exe ?? g.FindExe()) is { } e) ShellMode.LaunchAs(e, "", Path.GetDirectoryName(e)); }; // the game starts the EA app itself
            yield return g;
        }
    }

    // ------------------------------------------------------------------ Ubisoft Connect

    static (DateTime At, string Text) _ubi;
    static IEnumerable<Game> Ubisoft()
    {
        var root = Reg(@"SOFTWARE\Ubisoft\Launcher", "InstallDir");
        if (root == null) yield break;
        var names = Programs().Where(p => p.Key.StartsWith("Uplay Install ")).ToDictionary(p => p.Key[14..], p => p.V.Get("DisplayName"));
        try
        {
            var cf = Path.Combine(root, "cache", "configuration", "configurations");
            if (File.Exists(cf) && File.GetLastWriteTimeUtc(cf) is var at && at != _ubi.At) _ubi = (at, Encoding.Latin1.GetString(File.ReadAllBytes(cf)));
        }
        catch { }
        foreach (var (id, v) in Subs(@"SOFTWARE\Ubisoft\Launcher\Installs"))
        {
            var dir = v.Get("InstallDir").Replace('/', '\\').TrimEnd('\\');
            if (!Directory.Exists(dir)) continue;
            var (cover, wide) = LauncherFiles.Ubisoft(_ubi.Text ?? "", id);
            string? Pic(string? n) => n == null ? null : Exists(Path.Combine(root, "cache", "assets", n));
            int state = 4; string ver = "";
            try
            {
                var sf = Path.Combine(dir, "uplay_install.state");
                if (File.Exists(sf)) { using var fs = new FileStream(sf, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); if (fs.ReadByte() is not (10 or -1)) state = 4 | UpdateNeeded; }
                var mf = Path.Combine(dir, "uplay_install.manifest"); if (File.Exists(mf)) ver = File.GetLastWriteTimeUtc(mf).Ticks.ToString();
            }
            catch { }
            yield return new Game
            {
                Name = Plain(names.TryGetValue(id, out var nm) && nm.Length > 0 ? nm : Path.GetFileName(dir)), Id = id, InstallDir = dir, Version = ver, StateFlags = state,
                ImagePath = Pic(cover), HeroPath = Pic(wide), Launch = () => ShellMode.Launch($"uplay://launch/{id}/0"),
            };
        }
    }

    // ------------------------------------------------------------------ Battle.net

    static readonly Dictionary<string, (string Code, string Name)> Codes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["s1"] = ("S1", "StarCraft"), ["s2"] = ("S2", "StarCraft II"), ["wow"] = ("WoW", "World of Warcraft"), ["wow_classic"] = ("WoW_wow_classic", "World of Warcraft Classic"),
        ["wow_classic_era"] = ("WoW_wow_classic_era", "World of Warcraft Classic Era"), ["prometheus"] = ("Pro", "Overwatch"), ["w3"] = ("W3", "Warcraft III: Reforged"),
        ["hs_beta"] = ("WTCG", "Hearthstone"), ["heroes"] = ("Hero", "Heroes of the Storm"), ["diablo3"] = ("D3", "Diablo III"), ["fenris"] = ("Fen", "Diablo IV"),
        ["osi"] = ("OSI", "Diablo II: Resurrected"), ["anbs"] = ("ANBS", "Diablo Immortal"), ["viper"] = ("VIPR", "Call of Duty: Black Ops 4"), ["odin"] = ("ODIN", "Call of Duty: Modern Warfare"),
        ["lazarus"] = ("LAZR", "Call of Duty: Modern Warfare 2 Campaign Remastered"), ["zeus"] = ("ZEUS", "Call of Duty: Black Ops Cold War"), ["fore"] = ("FORE", "Call of Duty: Vanguard"),
        ["auks"] = ("AUKS", "Call of Duty"), ["rtro"] = ("RTRO", "Blizzard Arcade Collection"), ["wlby"] = ("WLBY", "Crash Bandicoot 4: It's About Time"), ["cb4"] = ("CB4", "Crash Bandicoot 4: It's About Time"),
    };

    static string? BlizzardExe()
    {
        if (Programs().FirstOrDefault(p => p.Key == "Battle.net").V is not { } v) return null;
        return new[] { "Battle.net.exe", "Battle.net Launcher.exe" }.Select(n => Exists(Path.Combine(v.Get("InstallLocation"), n))).FirstOrDefault(f => f != null) ?? Exists(v.Get("DisplayIcon").Trim('"'));
    }

    static IEnumerable<Game> Blizzard()
    {
        var db = Path.Combine(Data, "Battle.net", "Agent", "product.db");
        if (!File.Exists(db)) yield break;
        byte[] bytes;
        using (var fs = new FileStream(db, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { using var ms = new MemoryStream(); fs.CopyTo(ms); bytes = ms.ToArray(); }
        var exe = BlizzardExe(); bool? up = null;
        foreach (var b in LauncherFiles.Blizzard(bytes))
        {
            if (!Directory.Exists(b.Folder)) continue;
            var (code, name) = Codes.TryGetValue(b.Uid, out var c) ? c : (b.Code.ToUpperInvariant(), Path.GetFileName(b.Folder));
            bool busy = b.Left > 0 && (up ??= Find("Battle.net")!.Running) == true;
            yield return new Game
            {
                Name = name, Id = b.Uid, InstallDir = b.Folder, Version = b.Version,
                StateFlags = (b.Installed || b.Playable ? 4 : 0) | (busy ? Downloading : b.Left > 0 ? Paused : !b.UpToDate ? UpdateNeeded : 0),
                BytesToDownload = b.Left > 0 ? b.Total : 0, BytesDownloaded = b.Left > 0 ? Math.Max(0, b.Total - b.Left) : 0,
                Launch = () => { if (exe != null) ShellMode.LaunchAs(exe, $"--exec=\"launch {code}\"", Path.GetDirectoryName(exe)); },
            };
        }
    }

    // ------------------------------------------------------------------ Riot, Rockstar, Amazon, itch.io

    static string? RiotExe()
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Data, "Riot Games", "RiotClientInstalls.json")));
            foreach (var k in new[] { "rc_default", "rc_live" }) if (doc.RootElement.TryGetProperty(k, out var v) && Exists(v.GetString()?.Replace('/', '\\')) is { } e) return e;
        }
        catch { }
        return null;
    }

    static IEnumerable<Game> Riot()
    {
        var meta = Path.Combine(Data, "Riot Games", "Metadata");
        if (!Directory.Exists(meta) || RiotExe() is not { } exe) yield break;
        foreach (var f in Directory.EnumerateFiles(meta, "*.product_settings.yaml", SearchOption.AllDirectories))
        {
            var part = Path.GetFileName(f).Split('.');
            if (part.Length < 4) continue;
            string code = part[0], line = part[1];
            string? name = code switch { "league_of_legends" => "League of Legends", "valorant" => "VALORANT", "bacon" => "Legends of Runeterra", "lion" => "2XKO", _ => null };
            if (name == null) continue;
            string text; try { text = File.ReadAllText(f); } catch { continue; }
            var dir = Regex.Match(text, "(?m)^product_install_full_path:\\s*\"?([^\"\\r\\n]+)").Groups[1].Value.Trim().Replace('/', '\\').TrimEnd('\\');
            if (!Directory.Exists(dir)) continue;
            yield return new Game { Name = line == "live" ? name : $"{name} ({line})", Id = code + "." + line, InstallDir = dir, Launch = () => ShellMode.LaunchAs(exe, $"--launch-product={code} --launch-patchline={line}") };
        }
    }

    static string? RockstarExe() => Reg(@"SOFTWARE\Rockstar Games\Launcher", "InstallFolder") is { } d ? Exists(Path.Combine(d, "Launcher.exe")) : null;
    static IEnumerable<Game> Rockstar()
    {
        if (RockstarExe() is not { } exe) yield break;
        foreach (var (key, v) in Subs(@"SOFTWARE\Rockstar Games"))
        {
            var dir = v.Get("InstallFolder").TrimEnd('\\');
            if (key.Contains("Launcher") || key.Contains("Social Club") || !Directory.Exists(dir)) continue;
            var g = new Game { Name = Plain(key), Id = key, InstallDir = dir, Launch = () => ShellMode.LaunchAs(exe, $"-launchTitleInFolder \"{dir}\"") };
            g.Version = VersionOf(Directory.EnumerateFiles(dir, "*.exe").FirstOrDefault(f => !Path.GetFileName(f).StartsWith("Play", StringComparison.OrdinalIgnoreCase)));
            yield return g;
        }
    }

    static IEnumerable<Game> Amazon()
    {
        foreach (var r in SC2Switcher.Shell.Hub.Sqlite.Query(Path.Combine(Local, "Amazon Games", "Data", "Games", "Sql", "GameInstallInfo.sqlite"), "SELECT Id, ProductTitle, InstallDirectory FROM DbSet WHERE Installed = 1", "amazon"))
        {
            string id = Txt(r[0]), dir = Txt(r[2]);
            if (Directory.Exists(dir)) yield return new Game { Name = Plain(Txt(r[1])), Id = id, InstallDir = dir, Launch = () => ShellMode.Launch("amazon-games://play/" + id) };
        }
    }

    static IEnumerable<Game> Itch()
    {
        var db = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "itch", "db", "butler.db");
        if (!File.Exists(db)) yield break;
        long N(object? o) => SC2Switcher.Shell.Hub.Sqlite.Num(o);
        long When(object? o) => DateTimeOffset.TryParse(Txt(o), out var t) ? t.ToUnixTimeSeconds() : 0;
        var here = new HashSet<string>();
        foreach (var r in SC2Switcher.Shell.Hub.Sqlite.Query(db, "SELECT c.id, g.title, l.path, c.install_folder_name, c.custom_install_folder, c.seconds_run, c.last_touched_at, c.installed_size, c.build_id FROM caves c JOIN games g ON g.id = c.game_id LEFT JOIN install_locations l ON l.id = c.install_location_id", "itch"))
        {
            string id = Txt(r[0]), dir = Txt(r[4]).Length > 0 ? Txt(r[4]) : Path.Combine(Txt(r[2]), Txt(r[3]));
            here.Add(Txt(r[1]));
            if (Directory.Exists(dir)) yield return new Game { Name = Txt(r[1]), Id = id, InstallDir = dir, Minutes = N(r[5]) / 60, LastPlayed = When(r[6]), SizeOnDisk = N(r[7]), Version = N(r[8]) > 0 ? N(r[8]).ToString() : "", Launch = () => ShellMode.Launch($"itch://caves/{id}/launch") };
        }
        if (!Find("itch.io")!.Running) yield break;
        foreach (var r in SC2Switcher.Shell.Hub.Sqlite.Query(db, "SELECT d.id, g.title FROM downloads d JOIN games g ON g.id = d.game_id WHERE d.finished_at IS NULL AND d.discarded = 0", "itch"))
            if (!here.Contains(Txt(r[1]))) yield return new Game { Name = Txt(r[1]), Id = Txt(r[0]), StateFlags = Downloading };
    }

    // ------------------------------------------------------------------ their pages

    static readonly Dictionary<string, SteamScreen> _panels = new();
    /// <summary>The launcher's page (library, downloads, shop). Made the first time it's needed.</summary>
    public static SteamScreen? Panel(string id)
    {
        if (id == "Steam") return ShellMode.SteamPanel;
        if (_panels.TryGetValue(id, out var p)) return p;
        return Find(id) is { } l && SC2Switcher.Shell.Hub.Hub.Engine is { } e ? _panels[id] = new SteamScreen(e, l) : null;
    }
}
