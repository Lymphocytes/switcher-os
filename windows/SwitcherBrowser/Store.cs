using System.Text.Json;

namespace SwitcherBrowser;

internal sealed class Entry
{
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    public DateTime At { get; set; } = DateTime.Now;
}

internal sealed class Prefs
{
    public bool AdBlock { get; set; } = true;
    public string Search { get; set; } = "Google";
    public double Zoom { get; set; } = 1.25;
    public string MusicFolder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "SwitcherOS", "music");
    public string MusicLastId { get; set; } = "";
    public List<string> Session { get; set; } = new();
    public int SessionActive { get; set; }
    public bool ImportedBrave { get; set; }
}

/// <summary>Everything the browser keeps: bookmarks, history, settings and the open tabs. Plain JSON in %LocalAppData%\SwitcherBrowser.</summary>
internal static class Store
{
    public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwitcherBrowser");
    public static readonly string ProfileDir = Path.Combine(Dir, "Profile");

    public static List<Entry> Bookmarks = Load<List<Entry>>("bookmarks.json") ?? DefaultBookmarks();
    public static List<Entry> History = Load<List<Entry>>("history.json") ?? new();
    public static Prefs Prefs = Load<Prefs>("prefs.json") ?? new();

    static List<Entry> DefaultBookmarks() => new()
    {
        new() { Title = "YouTube", Url = "https://www.youtube.com/" },
        new() { Title = "Twitch", Url = "https://www.twitch.tv/" },
        new() { Title = "Steam Store", Url = "https://store.steampowered.com/" },
        new() { Title = "Reddit", Url = "https://www.reddit.com/" },
    };

    static readonly JsonSerializerOptions Opts = new() { WriteIndented = true };

    static T? Load<T>(string name)
    {
        try { var p = Path.Combine(Dir, name); return File.Exists(p) ? JsonSerializer.Deserialize<T>(File.ReadAllText(p)) : default; }
        catch { return default; }
    }

    static void Save<T>(string name, T value)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            var p = Path.Combine(Dir, name);
            File.WriteAllText(p + ".tmp", JsonSerializer.Serialize(value, Opts));
            File.Move(p + ".tmp", p, true);
        }
        catch { }
    }

    public static void SaveBookmarks() => Save("bookmarks.json", Bookmarks);
    public static void SavePrefs() => Save("prefs.json", Prefs);
    static long _histDirty;
    public static void SaveHistorySoon()
    {
        _histDirty = Environment.TickCount64;
        if (History.Count == 0) ClearIcons(); // cleared: the icons would still show where you've been
    }
    public static void Flush(bool force = false)
    {
        if (_histDirty != 0 && (force || Environment.TickCount64 - _histDirty > 3000)) { _histDirty = 0; Save("history.json", History); }
    }

    public static void AddHistory(string title, string url)
    {
        if (!url.StartsWith("http")) return;
        if (History.Count > 0 && History[0].Url == url) { History[0].Title = title; History[0].At = DateTime.Now; }
        else History.Insert(0, new Entry { Title = title, Url = url });
        if (History.Count > 5000) History.RemoveRange(5000, History.Count - 5000);
        SaveHistorySoon();
    }

    static string IconDir => Path.Combine(Dir, "icons");
    /// <summary>Where a site's icon is kept; null for a name that can't be a file.</summary>
    public static string? IconFile(string domain) => domain.Length is > 0 and < 200 && domain.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-') && !domain.StartsWith('.') ? Path.Combine(IconDir, domain.ToLowerInvariant() + ".png") : null;
    public static void SaveIcon(string domain, byte[] png)
    {
        if (IconFile(domain) is not { } f || png.Length is 0 or > 300_000) return;
        try { Directory.CreateDirectory(IconDir); if (!File.Exists(f) || new FileInfo(f).Length != png.Length) File.WriteAllBytes(f, png); } catch { }
    }
    public static void ClearIcons() { try { if (Directory.Exists(IconDir)) Directory.Delete(IconDir, true); } catch { } }

    public static bool IsBookmarked(string url) => Bookmarks.Any(b => b.Url == url);

    public static string SearchUrl(string q) => Prefs.Search switch
    {
        "Bing" => "https://www.bing.com/search?q=",
        "DuckDuckGo" => "https://duckduckgo.com/?q=",
        "Brave Search" => "https://search.brave.com/search?q=",
        _ => "https://www.google.com/search?q=",
    } + Uri.EscapeDataString(q);

    /// <summary>What was typed in the address bar: a web address, or a search.</summary>
    public static string ToUrl(string text)
    {
        text = text.Trim();
        if (text.Length == 0) return "";
        if (new[] { "http://", "https://", "file:", "about:" }.Any(s => text.StartsWith(s, StringComparison.OrdinalIgnoreCase))) return text;
        if (text.Any(char.IsWhiteSpace) || !Uri.TryCreate("https://" + text, UriKind.Absolute, out var u)) return SearchUrl(text);
        // the name as it was typed: "3.5" is a number to search for, although Windows reads it as the address 3.0.0.5
        var name = text.Split('/', '?', '#')[0]; name = name[(name.LastIndexOf('@') + 1)..].ToLowerInvariant();
        bool ip6 = name.StartsWith('['); if (!ip6) name = name.Split(':')[0];
        bool ip4 = name.Split('.') is { Length: 4 } p && p.All(x => byte.TryParse(x, out _));
        // routers, consoles and servers at home: hardly any of them do https
        if (ip4 || ip6 || name == "localhost" || name.EndsWith(".localhost") || name.EndsWith(".local") || name.EndsWith(".lan") || name.EndsWith(".home.arpa")) return "http://" + text;
        if (!name.Contains('.') || name.StartsWith('.') || name.EndsWith('.') && !name[..^1].Contains('.') || name.All(c => char.IsDigit(c) || c == '.')) return SearchUrl(text);
        return "https://" + text;
    }

    public static void Log(Exception? e)
    {
        try { Directory.CreateDirectory(Dir); var p = Path.Combine(Dir, "error.log"); if (new FileInfo(p) is { Exists: true, Length: > 2_000_000 }) return; File.AppendAllText(p, $"[{DateTime.Now:u}] {e}\n\n"); } catch { }
    }
}
