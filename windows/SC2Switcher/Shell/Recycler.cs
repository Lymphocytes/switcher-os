using System.Runtime.InteropServices;

namespace SC2Switcher.Shell;

/// <summary>
/// Deletes files the way File Explorer does. Only drives inside the PC (and external hard drives) have a Recycle Bin: USB sticks,
/// memory cards and network folders don't, and there Windows deletes for good without a word unless it's told to warn.
/// </summary>
internal static class Recycler
{
    /// <summary>False where deleting is always for good, so it has to be asked first.</summary>
    public static bool HasBin(string path)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(path));
            return !string.IsNullOrEmpty(root) && !root.StartsWith(@"\\") && new DriveInfo(root).DriveType == DriveType.Fixed;
        }
        catch { return false; }
    }

    /// <summary>Deletes, and says what is really gone. Where the bin can't take something (too big, or turned off), Windows itself asks.</summary>
    public static string Delete(List<string> items, bool forGood, IntPtr owner)
    {
        items = items.Where(There).ToList();
        if (items.Count == 0) return "It isn't there any more";
        var op = new SHFILEOPSTRUCT
        {
            hwnd = owner, wFunc = 3 /*FO_DELETE*/, pFrom = string.Join('\0', items) + "\0\0",
            // silent and no "are you sure" (Files asked already), but always a warning before something skips the bin
            fFlags = (ushort)(0x0004 | 0x0010 | (forGood ? 0 : 0x0040 /*FOF_ALLOWUNDO*/ | 0x4000 /*FOF_WANTNUKEWARNING*/)),
        };
        int r = SHFileOperation(ref op);
        int left = items.Count(There), gone = items.Count - left;
        if (left == 0) return forGood ? items.Count == 1 ? "Deleted forever" : $"Deleted {gone} items forever" : items.Count == 1 ? "Deleted" : $"Deleted {gone} items";
        if (gone > 0) return $"Deleted {gone} of {items.Count} items";
        return op.fAnyOperationsAborted || r == 0 ? "Nothing was deleted" : $"Windows couldn't delete {(items.Count == 1 ? "it" : "them")} ({r})";
    }

    static bool There(string p) => File.Exists(p) || Directory.Exists(p);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd; public uint wFunc; public string pFrom; public string? pTo; public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted; public IntPtr hNameMappings; public string? lpszProgressTitle;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")] static extern int SHFileOperation(ref SHFILEOPSTRUCT op);
}
