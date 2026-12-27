namespace SC2Switcher.Shell;

/// <summary>Which File Explorer windows Files can stand in for. Apart from Windows, so it can be checked by the tests.</summary>
public static class ExplorerPageRule
{
    /// <summary>Control Panel pages, such as Network connections, are Explorer windows too, but there's no folder to show in Files.</summary>
    /// <param name="path">What Windows calls the page: a folder, or "::{...}" for a page of its own.</param>
    public static bool ControlPanel(string? path) =>
        path != null && Pages.Any(id => path.Contains(id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Explorer looks for a bare "ncpa.cpl" only in the folder the switcher was started from, and opens Documents if it isn't there.
    /// So it gets the whole path. Anything else stays as it is.</summary>
    public static string WithFolder(string target, string system, Func<string, bool> exists)
    {
        if (!target.EndsWith(".cpl", StringComparison.OrdinalIgnoreCase) || target.IndexOfAny(new[] { '\\', '/', ':' }) >= 0) return target;
        var full = Path.Combine(system, target);
        return exists(full) ? full : target;
    }

    static readonly string[] Pages =
    {
        "::{26EE0668-A00A-44D7-9371-BEB064C98683}", "::{21EC2020-3AEA-1069-A2DD-08002B30309D}", // Control Panel, and all its pages in one list
        "::{7007ACC7-3202-11D1-AAD2-00805FC1270E}", // Network connections
    };
}
