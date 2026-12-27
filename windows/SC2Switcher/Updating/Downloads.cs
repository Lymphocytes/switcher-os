namespace SwitcherOS.Updating;

/// <summary>Clears away setup files that updates leave behind: 267 MB each.</summary>
public static class Downloads
{
    /// <summary>Deletes the setups in a folder except the one still needed. Only files named like our downloads, and nothing when the
    /// folder, or the one it is in, is a link to another place. One that is still running stays until the next time.</summary>
    public static void Clear(string folder, string? keep = null)
    {
        try
        {
            var d = new DirectoryInfo(folder);
            if (!d.Exists || IsLink(d) || (d.Parent is { } up && IsLink(up))) return;
            foreach (var f in d.GetFiles("SwitcherOS-Setup-*.exe*"))
                if (!string.Equals(f.FullName, keep, StringComparison.OrdinalIgnoreCase)) try { f.Delete(); } catch { }
        }
        catch { }
    }

    /// <summary>The same for a folder that isn't used any more: it goes too once it is empty, and so does the one it is in.</summary>
    public static void Leave(string folder)
    {
        Clear(folder);
        try
        {
            var d = new DirectoryInfo(folder);
            if (!d.Exists || IsLink(d) || IsLink(d.Parent!)) return;
            d.Delete(); d.Parent!.Delete();   // both only when empty
        }
        catch { }
    }

    static bool IsLink(DirectoryInfo d) => d.Attributes.HasFlag(FileAttributes.ReparsePoint);
}
