using System.Text;

namespace SC2Switcher.Shell.Perf;

/// <summary>Reads and changes single values in one of Steam's settings files, leaving every other character as it was.</summary>
public static class VdfEdit
{
    readonly record struct Token(char Kind, int From, int To, string Text); // Kind: " text, { or }

    static IEnumerable<Token> Tokens(string s)
    {
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c is '{' or '}') { yield return new(c, i, i + 1, ""); continue; }
            if (c != '"') continue;
            int from = i; var b = new StringBuilder();
            for (i++; i < s.Length && s[i] != '"'; i++) { if (s[i] == '\\' && i + 1 < s.Length) b.Append(s[i++]); b.Append(s[i]); }
            if (i >= s.Length) throw new FormatException("a text without an end");
            yield return new('"', from, i + 1, b.ToString());
        }
    }

    /// <summary>The values directly in a section one level down, and where its opening brace is (-1: no such section).</summary>
    static (Dictionary<string, Token> Values, int Open, int RootOpen) Section(string s, string section)
    {
        var found = new Dictionary<string, Token>(StringComparer.OrdinalIgnoreCase); int depth = 0, open = -1, root = -1; bool inside = false; Token? key = null;
        foreach (var t in Tokens(s))
        {
            if (t.Kind == '{')
            {
                if (key == null) throw new FormatException("a block without a name");
                if (++depth == 1 && root < 0) root = t.To;
                else if (depth == 2 && open < 0 && key.Value.Text.Equals(section, StringComparison.OrdinalIgnoreCase)) { inside = true; open = t.To; }
                key = null;
            }
            else if (t.Kind == '}') { if (key != null || --depth < 0) throw new FormatException("a block that ends too early"); if (depth == 1) inside = false; }
            else if (key == null) key = t;
            else { if (inside && depth == 2) found.TryAdd(key.Value.Text, t); key = null; }
        }
        if (depth != 0 || root < 0 || key != null) throw new FormatException("half a file");
        return (found, open, root);
    }

    public static string? Get(string file, string section, string key) => Section(file, section).Values.TryGetValue(key, out var t) ? t.Text : null;

    /// <summary>The file with these values set. Throws when the file isn't whole, so a half-written one is never built on.</summary>
    public static string Set(string file, string section, params (string Key, string Value)[] values)
    {
        string nl = file.Contains("\r\n") ? "\r\n" : "\n";
        foreach (var (key, value) in values)
        {
            var (now, open, root) = Section(file, section);
            if (now.TryGetValue(key, out var t)) file = file[..t.From] + '"' + value + '"' + file[t.To..];
            else if (open >= 0) file = file[..open] + $"{nl}\t\t\"{key}\"\t\t\"{value}\"" + file[open..];
            else file = file[..root] + $"{nl}\t\"{section}\"{nl}\t{{{nl}\t\t\"{key}\"\t\t\"{value}\"{nl}\t}}" + file[root..];
        }
        return file;
    }
}
