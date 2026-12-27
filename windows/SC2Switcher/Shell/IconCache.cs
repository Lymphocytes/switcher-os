using System.Collections.Concurrent;

namespace SC2Switcher.Shell;

/// <summary>
/// Loads Start-menu app icons and the app list on one background STA thread (the shell COM objects want STA),
/// and hands results back to the UI thread.
/// </summary>
internal static class IconCache
{
    static readonly ConcurrentDictionary<string, Image?> _icons = new(StringComparer.OrdinalIgnoreCase);
    static readonly ConcurrentDictionary<string, long> _tried = new(StringComparer.OrdinalIgnoreCase);
    static readonly BlockingCollection<Action> _work = new();
    static readonly Thread _thread;
    static List<AppEntry>? _apps;
    static bool _appsLoading;
    public const int Size = 96;

    /// <summary>Raised (on the worker thread) when an icon or the app list finished loading.</summary>
    public static event Action? Changed;

    static IconCache()
    {
        _thread = new Thread(() => { foreach (var a in _work.GetConsumingEnumerable()) try { a(); } catch { } })
        { IsBackground = true, Name = "Shell icons", Priority = ThreadPriority.BelowNormal };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    /// <summary>The icon if loaded; otherwise null, and it gets queued.</summary>
    public static Image? Get(string appId)
    {
        long now = Environment.TickCount64;
        if (_icons.TryGetValue(appId, out var img) && (img != null || now - _tried.GetValueOrDefault(appId) < 60_000)) return img; // one that didn't load is tried again after a minute
        _icons[appId] = null; _tried[appId] = now;
        _work.Add(() => { _icons[appId] = AppCatalog.AppIcon(appId, Size); Changed?.Invoke(); });
        return null;
    }

    static readonly ConcurrentDictionary<string, Image?> _files = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Icon or thumbnail for a file or folder; null until loaded (then Changed fires).</summary>
    public static Image? GetFile(string path, bool thumbnail)
    {
        var key = (thumbnail ? "t|" : "i|") + path;
        if (_files.TryGetValue(key, out var img)) return img;
        _files[key] = null;
        _work.Add(() => { _files[key] = AppCatalog.ShellImage(path, thumbnail ? 400 : 128, thumbnail); Changed?.Invoke(); });
        return null;
    }

    /// <summary>Drop every file picture (Files is closed; they're read again next time).</summary>
    public static void ForgetFiles() => _files.Clear();

    /// <summary>Drop cached pictures for one folder (after files changed).</summary>
    public static void ForgetFolder(string dir)
    {
        foreach (var k in _files.Keys)
            if (k.Length > 2 && string.Equals(Path.GetDirectoryName(k[2..]), dir, StringComparison.OrdinalIgnoreCase)) _files.TryRemove(k, out _);
    }

    /// <summary>All Start-menu apps, or null while the list is still loading (it gets queued).</summary>
    public static List<AppEntry>? Apps()
    {
        if (_apps != null) return _apps;
        if (!_appsLoading)
        {
            _appsLoading = true;
            _work.Add(() => { _apps = AppCatalog.LoadApps(); _appsLoading = false; Changed?.Invoke(); });
        }
        return null;
    }

    /// <summary>Forget the app list so newly installed apps show up next time.</summary>
    public static void RefreshApps() { if (!_appsLoading) _apps = null; }
}
