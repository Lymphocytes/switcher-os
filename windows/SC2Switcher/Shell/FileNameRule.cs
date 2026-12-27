namespace SC2Switcher.Shell;

/// <summary>The rules for names typed in Files.</summary>
internal static class FileNameRule
{
    static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>What's wrong with a name, or null when Windows takes it as typed.</summary>
    public static string? Problem(string name)
    {
        if (name.Any(c => c < 32 || "\\/:*?\"<>|".Contains(c))) return "A name can't contain \\ / : * ? \" < > |";
        if (name.EndsWith('.')) return "A name can't end with a dot"; // Windows would quietly drop it, and ".." means the folder above
        return Reserved.Contains(name.Split('.')[0].TrimEnd()) ? $"Windows keeps the name {name} for itself" : null;
    }

    /// <summary>A file's new name, with its type put back when only that was left out ("notes" for "notes.txt").</summary>
    public static string KeepType(string old, string name) => Type(name).Length == 0 ? name + Type(old) : name;

    public static bool SameType(string old, string name) => Type(old).Equals(Type(name), StringComparison.OrdinalIgnoreCase);

    static string Type(string name) => name.LastIndexOf('.') > 0 ? Path.GetExtension(name) : ""; // ".gitignore" is all name
}
