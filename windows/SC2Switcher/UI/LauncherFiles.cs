using System.Text;
using System.Text.RegularExpressions;

namespace SC2Switcher.UI;

/// <summary>Reads the files game launchers keep about their games. Nothing here touches Windows, so src/Tests can check it.</summary>
internal static class LauncherFiles
{
    // ------------------------------------------------------------------ Battle.net's product.db (protocol buffers)

    public sealed record BlizzardGame(string Uid, string Code, string Folder, bool Installed, bool Playable, bool UpToDate, string Version, long Total, long Left);

    public static List<BlizzardGame> Blizzard(byte[] db)
    {
        var list = new List<BlizzardGame>();
        foreach (var p in Fields(db, 1))
        {
            string uid = Str(p, 1), code = Str(p, 2);
            if (uid.Length == 0 || code is "agent" or "bna" or "agent_beta") continue;
            var state = Sub(p, 4); var b = Sub(state, 1); var up = Sub(state, 4);
            list.Add(new BlizzardGame(uid, code, Str(Sub(p, 3), 1).Replace('/', '\\'), Num(b, 1) != 0, Num(b, 2) != 0, Num(b, 3) != 0, Str(b, 7) is { Length: > 0 } v ? v : Str(b, 6), Num(up, 4), Num(up, 5)));
        }
        return list;
    }

    static IEnumerable<ReadOnlyMemory<byte>> Fields(ReadOnlyMemory<byte> m, int field) => Walk(m).Where(f => f.No == field && f.Wire == 2).Select(f => f.Body);
    static ReadOnlyMemory<byte> Sub(ReadOnlyMemory<byte> m, int field) => Fields(m, field).LastOrDefault();
    static string Str(ReadOnlyMemory<byte> m, int field) => Encoding.UTF8.GetString(Sub(m, field).Span);
    static long Num(ReadOnlyMemory<byte> m, int field) => Walk(m).Where(f => f.No == field && f.Wire == 0).Select(f => f.Value).LastOrDefault();

    static List<(int No, int Wire, long Value, ReadOnlyMemory<byte> Body)> Walk(ReadOnlyMemory<byte> m)
    {
        var l = new List<(int, int, long, ReadOnlyMemory<byte>)>();
        var s = m.Span; int i = 0;
        while (i < s.Length)
        {
            if (!Var(s, ref i, out ulong tag)) break;
            int no = (int)(tag >> 3), wire = (int)(tag & 7);
            if (wire == 0) { if (!Var(s, ref i, out ulong v)) break; l.Add((no, 0, (long)v, default)); }
            else if (wire == 2)
            {
                if (!Var(s, ref i, out ulong len) || len > (ulong)(s.Length - i)) break;
                l.Add((no, 2, 0, m.Slice(i, (int)len))); i += (int)len;
            }
            else if (wire is 1 or 5) i += wire == 1 ? 8 : 4;
            else break;
        }
        return l;
    }

    static bool Var(ReadOnlySpan<byte> s, ref int i, out ulong v)
    {
        v = 0;
        for (int shift = 0; shift < 64; shift += 7)
        {
            if (i >= s.Length) return false;
            byte b = s[i++]; v |= (ulong)(b & 127) << shift;
            if (b < 128) return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ Ubisoft Connect's configurations (YAML inside a binary file)

    /// <summary>The picture file names of an installed game: its cover and its wide background.</summary>
    public static (string? Cover, string? Wide) Ubisoft(string text, string id)
    {
        int at = text.IndexOf($"Launcher\\Installs\\{id}\\InstallDir", StringComparison.OrdinalIgnoreCase);
        if (at < 0) return (null, null);
        int from = Math.Max(0, text.LastIndexOf("root:", at, StringComparison.Ordinal)), to = text.IndexOf("root:", at, StringComparison.Ordinal);
        var part = text[from..(to < 0 ? text.Length : to)];
        return (Value(part, "thumb_image"), Value(part, "background_image"));
    }

    static string? Value(string yaml, string key)
    {
        var v = Clean(Regex.Match(yaml, @"(?m)^\s*" + key + @":[ \t]*(.+?)\s*$").Groups[1].Value);
        // a name like "l3" stands for a line in the list of translations
        if (v.Length > 0 && !v.Contains('.')) v = Clean(Regex.Match(yaml, @"(?m)^\s+" + Regex.Escape(v) + @":[ \t]*(.+?)\s*$").Groups[1].Value);
        return v.Contains('.') && v.IndexOfAny(new[] { '/', '\\', ':' }) < 0 ? v : null;
    }
    static string Clean(string s) => s.Trim().Trim('"', '\'');

    // ------------------------------------------------------------------ what changed since the last look

    public sealed class Seen { public string Name { get; set; } = ""; public string Version { get; set; } = ""; public string? Folder { get; set; } public bool WasReady { get; set; } public bool Waiting { get; set; } }

    /// <summary>What's worth telling you about one game, comparing it with how it was before. Updates "seen".</summary>
    public static string? News(Dictionary<string, Seen> seen, string key, string name, string version, string? folder, bool ready, bool waiting, bool first)
    {
        string? say = null;
        if (!seen.TryGetValue(key, out var s))
        {
            seen[key] = new Seen { Name = name, Version = version, Folder = folder, WasReady = ready, Waiting = waiting };
            return !first && ready ? "Ready to play" : null;
        }
        if (ready && !s.WasReady) say = "Ready to play";
        else if (ready && version.Length > 0 && s.Version.Length > 0 && version != s.Version) say = "Updated to the newest version";
        else if (waiting && !s.Waiting && s.WasReady) say = "Needs an update before you can play";
        s.Name = name; s.Folder = folder; s.WasReady |= ready; s.Waiting = waiting;
        if (ready && version.Length > 0) s.Version = version;
        return say;
    }

    /// <summary>The program an EA game starts with, from its installerdata.xml: the part after "...\Install Dir]".</summary>
    public static List<string> EaPrograms(string xml) =>
        Regex.Matches(xml, @"<launcher\b[^>]*>(.*?)</launcher>", RegexOptions.Singleline | RegexOptions.IgnoreCase).Select(m => m.Groups[1].Value)
            .Where(b => !Regex.IsMatch(b, @"<trial>\s*(1|true)", RegexOptions.IgnoreCase))
            .Select(b => Regex.Match(b, @"<filePath>\s*(.*?)\s*</filePath>", RegexOptions.Singleline | RegexOptions.IgnoreCase).Groups[1].Value)
            .Select(p => p[(p.LastIndexOf(']') + 1)..].TrimStart('\\', '/').Replace('/', '\\')).Where(p => p.Length > 0).ToList();
}
