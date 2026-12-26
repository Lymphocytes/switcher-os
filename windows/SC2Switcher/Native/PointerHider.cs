using System.Runtime.InteropServices;

namespace SC2Switcher.Native;

/// <summary>
/// Hides the mouse pointer everywhere by swapping every system cursor for a blank one,
/// and brings the user's own cursors back with SPI_SETCURSORS (which reloads them from the registry).
/// A marker file lets the watcher or the next start bring them back if the app dies while hidden.
/// </summary>
internal static class PointerHider
{
    static readonly uint[] Ids = { 32512, 32513, 32514, 32515, 32516, 32642, 32643, 32644, 32645, 32646, 32648, 32649, 32650, 32651, 32671, 32672 };
    static bool _hidden;
    static string Marker => Path.Combine(Config.Dir, "pointer-hidden.txt");

    public static bool Hidden => _hidden;

    public static void Hide()
    {
        if (_hidden) return;
        var andMask = Enumerable.Repeat((byte)0xFF, 32 * 32 / 8).ToArray();
        var xorMask = new byte[32 * 32 / 8];
        foreach (var id in Ids)
        {
            var blank = CreateCursor(IntPtr.Zero, 0, 0, 32, 32, andMask, xorMask);
            if (blank != IntPtr.Zero) SetSystemCursor(blank, id); // the system takes ownership of the handle
        }
        _hidden = true;
        try { Directory.CreateDirectory(Config.Dir); File.WriteAllText(Marker, "1"); } catch { }
    }

    public static void Show()
    {
        if (!_hidden && !File.Exists(Marker)) return;
        Restore();
    }

    /// <summary>Puts the user's cursors back (safe to call any time).</summary>
    public static void Restore()
    {
        SystemParametersInfo(0x57 /*SPI_SETCURSORS*/, 0, IntPtr.Zero, 0);
        _hidden = false;
        try { File.Delete(Marker); } catch { }
    }

    public static void RestoreIfLeftHidden() { if (File.Exists(Marker)) Restore(); }

    [DllImport("user32.dll")] static extern IntPtr CreateCursor(IntPtr inst, int x, int y, int w, int h, byte[] andPlane, byte[] xorPlane);
    [DllImport("user32.dll")] static extern bool SetSystemCursor(IntPtr cursor, uint id);
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint param, IntPtr pv, uint winIni);
}
