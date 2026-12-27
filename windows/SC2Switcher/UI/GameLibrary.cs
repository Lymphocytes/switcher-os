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
    static readonly string[] SteamSkip = { "Steamworks Common Redistributables", "Proton", "Steam Linux Runtime", "SteamVR", "Steam Audio", "DirectX", "Redistributable" };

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
            });
        }
        foreach (var l in Launchers.All) if (Launchers.On(l, cfg)) games.AddRange(Launchers.Games(l).Where(g => l.Id == "Steam" || SC2Switcher.Shell.SteamScreen.Here(g)));
        return games
            .GroupBy(g => g.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
            .OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToList();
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
                if (id == "" || name == "" || SteamSkip.Any(s => name.Contains(s, StringComparison.OrdinalIgnoreCase))) continue;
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
