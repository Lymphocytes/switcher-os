using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;

namespace SC2Switcher.UI;

/// <summary>What a shortcut (.lnk) starts.</summary>
internal static class Shortcut
{
    static readonly ConcurrentDictionary<string, (DateTime At, string? Program)> _have = new(StringComparer.OrdinalIgnoreCase);

    // A shortcut to one of these starts something else through it, so the program says nothing about the game.
    static readonly HashSet<string> Starters = new(StringComparer.OrdinalIgnoreCase)
    {
        "steam", "epicgameslauncher", "eadesktop", "ealauncher", "upc", "ubisoftconnect", "battle.net", "battle.net launcher", "galaxyclient", "riotclientservices",
        "launcher", "itch", "playnite.desktopapp", "playnite.fullscreenapp", "explorer", "cmd", "powershell", "pwsh", "wscript", "cscript", "rundll32", "java", "javaw", "python", "pythonw",
        "wsaclient", "switcherbrowser", "brave", "chrome", "chrome_proxy", "msedge", "msedge_proxy", "firefox",
    };

    /// <summary>The program a shortcut starts, or null when it isn't a shortcut to a game's own program.</summary>
    public static string? Program(string path)
    {
        if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return null;
        DateTime at; try { if (!File.Exists(path)) return null; at = File.GetLastWriteTimeUtc(path); } catch { return null; }
        if (_have.TryGetValue(path, out var had) && had.At == at) return had.Program;
        string? exe = null;
        object? link = null;
        try
        {
            link = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"))!)!;
            ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Load(path, 0);
            var to = new StringBuilder(1024);
            ((IShellLink)link).GetPath(to, to.Capacity, IntPtr.Zero, 0);
            exe = Environment.ExpandEnvironmentVariables(to.ToString());
        }
        catch { }
        finally { if (link != null) Marshal.ReleaseComObject(link); }
        if (exe == null || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || Starters.Contains(Path.GetFileNameWithoutExtension(exe))) exe = null;
        _have[path] = (at, exe);
        return exe;
    }

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLink { void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, IntPtr find, uint flags); }
}
