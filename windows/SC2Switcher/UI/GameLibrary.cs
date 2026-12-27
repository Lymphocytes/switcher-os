using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace SC2Switcher.UI;

internal sealed class Game
{
    public string Name = "";
    public string Source = "";          // a launcher's Id, or Custom
    public string? ImagePath;
    public string? ExePath;
    public string? Target;              // a game added as a shortcut: the program it starts
    public string? HeroPath;            // wide background art (Steam library_hero)
    public string? LogoPath;            // transparent title logo (Steam logo.png)
    public Action Launch = () => { };
    public string? SteamAppId;          // Steam games
    public string? Id;                  // other launchers: their name for it
    public string Key => SteamAppId ?? Id ?? Name;
    public string Version = "";         // changes when the game is updated
    public string? IconPath;            // a square picture, for games without a cover
    public string? Remover;             // its uninstaller
    public string? InstallDir;          // the game's folder
    public long LastPlayed;             // Steam games: unix time
    public long Minutes;                // Steam games: time played
    public long SizeOnDisk;             // Steam games: bytes
    public int StateFlags = 4;          // 4 = ready to play; other values = updating, downloading or needs an update
    public long BytesToDownload, BytesDownloaded;
    public string? ManifestPath;

    /// <summary>The game's main program, for its controller profile: the known path, or the biggest program in its folder.</summary>
    public string? FindExe()
    {
        if (ExePath != null && ExePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return ExePath;
        if (Target != null) return Target;
        if (InstallDir == null || !Directory.Exists(InstallDir)) return null;
        string[] skip = { "unins", "crash", "report", "setup", "redist", "vc_", "dxsetup", "eac", "easyanticheat", "beservice", "helper", "launcherpatcher", "dotnet", "ue4prereq", "cefsharp", "updater" };
        try
        {
            return Directory.EnumerateFiles(InstallDir, "*.exe", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true })
                .Where(f => !skip.Any(s => Path.GetFileName(f).Contains(s, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault();
        }
        catch { return null; }
    }
}

/// <summary>Every game launch goes through here, so the controls screen can show first.</summary>
internal static class GameLaunch
{
    public static Action<Game>? ShowControls;
    public static void Play(Game g) { if (Simulator.Blocks(g.Name)) return; if (g.Source == "Custom" && SC2Switcher.Shell.ShellMode.Missing(g.ExePath)) { SC2Switcher.Shell.ShellMode.SayMissing(g.Name); return; } if (ShowControls != null) ShowControls(g); else g.Launch(); }
}

/// <summary>Finds installed games: every launcher's, plus games added by hand.</summary>
internal static class GameLibrary
{
    /// <summary>Steam's own tools, which it lists like games. By their whole name, so a game called "Proton Pulse" stays.</summary>
    internal static readonly Regex SteamTool = new(@"^(Steamworks Common Redistributables|Proton( (\d.*|Experimental|Hotfix|Next|EasyAntiCheat Runtime|BattlEye Runtime))?|Steam Linux Runtime.*|SteamVR|Steam Audio.*|(Microsoft )?DirectX( .*(Runtime|Redist).*)?|.*\bRedistributables?)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static List<Game> Load(Config cfg)
    {
        var games = new List<Game>();
        foreach (var c in cfg.CustomGames)
        {
            var cg = c;
            games.Add(new Game
            {
                Name = c.Name, Source = "Custom", ExePath = c.Path, Target = Shortcut.Program(c.Path), ImagePath = c.Image,
                Launch = () => Start(cg.Path, cg.Arguments, System.IO.Path.GetDirectoryName(cg.Path)),
                Id = IdOf(c), LastPlayed = c.Added,
            });
        }
        foreach (var l in Launchers.All) if (Launchers.On(l, cfg)) games.AddRange(Launchers.Games(l).Where(g => l.Id == "Steam" || SC2Switcher.Shell.SteamScreen.Here(g)));
        var plays = cfg.GamePlays;
        foreach (var g in games) if (plays.TryGetValue(PlayKey(g), out long at) && at > g.LastPlayed) g.LastPlayed = at;
        // The same name isn't the same game: it can be in two launchers. Only a game you added that a launcher also has is shown once.
        var added = games.Where(g => g.Source == "Custom").ToList();
        return games
            .Where(g => g.Source == "Custom" || !added.Any(a => Same(a, g)))
            .GroupBy(g => g.Source + "|" + g.Key, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
            .OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Whether a game you added yourself is this launcher's game: its own page, or a program in its folder.</summary>
    static bool Same(Game added, Game g)
    {
        var path = added.ExePath ?? "";
        if (g.InstallDir is { Length: > 3 } dir && path.StartsWith(dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return true;
        return g.SteamAppId != null ? path.EndsWith("rungameid/" + g.SteamAppId, StringComparison.OrdinalIgnoreCase)
            : g.Id is { Length: > 3 } id && path.Contains(id, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>One program can be several games, each with its own words after it (an emulator, say).</summary>
    static string IdOf(CustomGame c) => string.IsNullOrEmpty(c.Arguments) ? c.Path : c.Path + " " + c.Arguments;

    static string PlayKey(Game g) => g.Source + "|" + g.Key;

    /// <summary>Notes that a game was started now.</summary>
    public static void Played(Config cfg, Game g)
    {
        // a new list each time: other threads may be reading the old one
        var plays = new Dictionary<string, long>(cfg.GamePlays) { [PlayKey(g)] = DateTimeOffset.UtcNow.ToUnixTimeSeconds() };
        cfg.GamePlays = plays.Count <= 500 ? plays : plays.OrderByDescending(p => p.Value).Take(400).ToDictionary(p => p.Key, p => p.Value);
        cfg.Save();
    }

    /// <summary>Takes a game you added out of the list again.</summary>
    public static void Remove(Config cfg, Game g)
    {
        cfg.CustomGames.RemoveAll(c => string.Equals(IdOf(c), g.Id, StringComparison.OrdinalIgnoreCase));
        cfg.Save();
    }

    static void Start(string target, string args = "", string? dir = null)
    {
        // Through Explorer, so games run as a normal user even though this app is elevated.
        SC2Switcher.Shell.ShellMode.Launch(target, args, dir);
    }

    static readonly Dictionary<string, (DateTime At, long Read, Game? G)> _steam = new(StringComparer.OrdinalIgnoreCase);

    public static IEnumerable<Game> Steam()
    {
        var steamPath = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        if (string.IsNullOrEmpty(steamPath) || !Directory.Exists(steamPath)) yield break;
        steamPath = steamPath.Replace('/', '\\');
        var libs = new List<string> { Path.Combine(steamPath, "steamapps") };
        var vdf = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
            foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                libs.Add(Path.Combine(m.Groups[1].Value.Replace("\\\\", "\\"), "steamapps"));

        var cache = Path.Combine(steamPath, "appcache", "librarycache");
        foreach (var lib in libs.Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists))
        {
            foreach (var acf in Directory.EnumerateFiles(lib, "appmanifest_*.acf"))
            {
                // Read again only when it changed: this runs every few seconds.
                DateTime at; try { at = File.GetLastWriteTimeUtc(acf); } catch { continue; }
                if (_steam.TryGetValue(acf, out var had) && had.At == at && (had.G == null || had.G.ImagePath != null || Environment.TickCount64 - had.Read < 60000)) { if (had.G != null) yield return had.G; continue; }
                _steam[acf] = (at, Environment.TickCount64, null);
                string text;
                try { text = File.ReadAllText(acf); } catch { _steam.Remove(acf); continue; }
                var id = Regex.Match(text, "\"appid\"\\s+\"(\\d+)\"").Groups[1].Value;
                var name = Regex.Match(text, "\"name\"\\s+\"([^\"]+)\"").Groups[1].Value;
                if (id == "" || name == "" || SteamTool.IsMatch(name)) continue;
                var appId = id;
                var dirName = Regex.Match(text, "\"installdir\"\\s+\"([^\"]+)\"").Groups[1].Value;
                long.TryParse(Regex.Match(text, "\"LastPlayed\"\\s+\"(\\d+)\"").Groups[1].Value, out long last);
                long.TryParse(Regex.Match(text, "\"SizeOnDisk\"\\s+\"(\\d+)\"").Groups[1].Value, out long size);
                int.TryParse(Regex.Match(text, "\"StateFlags\"\\s+\"(\\d+)\"").Groups[1].Value, out int state);
                long.TryParse(Regex.Match(text, "\"BytesToDownload\"\\s+\"(\\d+)\"").Groups[1].Value, out long toDl);
                long.TryParse(Regex.Match(text, "\"BytesDownloaded\"\\s+\"(\\d+)\"").Groups[1].Value, out long dl);
                var game = new Game
                {
                    StateFlags = state, BytesToDownload = toDl, BytesDownloaded = dl, ManifestPath = acf,
                    SteamAppId = id, Version = Regex.Match(text, "\"buildid\"\\s+\"(\\d+)\"").Groups[1].Value, InstallDir = dirName.Length > 0 ? Path.Combine(lib, "common", dirName) : null, LastPlayed = last, SizeOnDisk = size,
                    Name = name, Source = "Steam", ImagePath = SteamArt(cache, id),
                    HeroPath = SteamFile(cache, id, "library_hero.jpg"), LogoPath = SteamFile(cache, id, "logo.png"),
                    Launch = () => Start("steam://rungameid/" + appId),
                };
                _steam[acf] = (at, Environment.TickCount64, game);
                yield return game;
            }
        }
    }

    static string? SteamArt(string cache, string id)
    {
        try
        {
            var old = Path.Combine(cache, id + "_library_600x900.jpg");
            if (File.Exists(old)) return old;
            var dir = Path.Combine(cache, id);
            if (!Directory.Exists(dir)) return null;
            return Directory.EnumerateFiles(dir, "library_600x900*.jpg", SearchOption.AllDirectories).FirstOrDefault()
                ?? Directory.EnumerateFiles(dir, "library_capsule*.jpg", SearchOption.AllDirectories).FirstOrDefault()
                ?? Directory.EnumerateFiles(dir, "header*.jpg", SearchOption.AllDirectories).FirstOrDefault();
        }
        catch { return null; }
    }

    static string? SteamFile(string cache, string id, string name)
    {
        try
        {
            var dir = Path.Combine(cache, id);
            if (!Directory.Exists(dir)) return null;
            var direct = Path.Combine(dir, name);
            if (File.Exists(direct)) return direct;
            return Directory.EnumerateFiles(dir, name, SearchOption.AllDirectories).FirstOrDefault();
        }
        catch { return null; }
    }
}
