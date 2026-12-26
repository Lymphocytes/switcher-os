using System.Text.Json;

namespace LinkCore;

/// <summary>Finds the newest Link to Switch among the releases on GitHub. Its files sit in the releases of Switcher OS and carry their own version in their name: LinkToSwitch-PC-1.2.zip and LinkToSwitch-1.2.apk. The release's own number says nothing about them.</summary>
public static class Releases
{
    public const string Repo = "Lymphocytes/switcher-os", Pc = "LinkToSwitch-PC-", Zip = ".zip";
#if TRYOUT // for testing against a made-up GitHub on this machine; never in a build that's handed out
    public const string Api = "http://127.0.0.1:8099/releases", Files = "http://127.0.0.1:8099/download/";
#else
    public const string Api = "https://api.github.com/repos/" + Repo + "/releases?per_page=50", Files = "https://github.com/" + Repo + "/releases/download/";
#endif
    public sealed record Found(Version Version, string Url, string Sha256, long Size);

    public static Version Short(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));
    /// <summary>The version in a file's name, or null when it isn't exactly this kind of file.</summary>
    public static Version? Read(string? name, string start, string end)
    {
        if (name == null || !name.StartsWith(start, StringComparison.Ordinal) || !name.EndsWith(end, StringComparison.Ordinal) || name.Length <= start.Length + end.Length) return null; var t = name[start.Length..^end.Length];
        return t.All(c => char.IsAsciiDigit(c) || c == '.') && t.Count(c => c == '.') is 1 or 2 && Version.TryParse(t, out var v) ? Short(v) : null;
    }
    /// <summary>The newest file of this kind above a version, in any published release. Drafts, try-outs, files from elsewhere and files without a checksum don't count.</summary>
    public static Found? Newest(string json, Version have, string start, string end)
    {
        using var d = JsonDocument.Parse(json); Found? best = null; if (d.RootElement.ValueKind != JsonValueKind.Array) return null;
        foreach (var r in d.RootElement.EnumerateArray())
        {
            if (r.ValueKind != JsonValueKind.Object || Yes(r, "draft") || Yes(r, "prerelease") || !r.TryGetProperty("assets", out var all) || all.ValueKind != JsonValueKind.Array) continue;
            foreach (var a in all.EnumerateArray())
                if (Read(Text(a, "name"), start, end) is { } v && v > have && (best == null || v > best.Version) && Text(a, "browser_download_url") is { } u && u.StartsWith(Files, StringComparison.Ordinal)
                    && Text(a, "digest") is { Length: 71 } h && h.StartsWith("sha256:", StringComparison.Ordinal) && a.TryGetProperty("size", out var s) && s.TryGetInt64(out var n) && n is > 0 and < 300_000_000) best = new(v, u, h[7..].ToLowerInvariant(), n);
        }
        return best;
    }
    static bool Yes(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
    static string? Text(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
