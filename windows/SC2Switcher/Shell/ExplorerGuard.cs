using System.Runtime.InteropServices;
using System.Text;

namespace SC2Switcher.Shell;

/// <summary>
/// In game mode, File Explorer windows never stay on screen: whenever one opens (an app or game asked for a folder,
/// a download finished, a USB stick went in), it's closed and the same folder opens in Files instead.
/// </summary>
internal sealed class ExplorerGuard
{
    readonly Engine _engine;
    readonly System.Windows.Forms.Timer _t = new() { Interval = 350 };
    readonly HashSet<IntPtr> _seen = new(), _unsure = new();

    readonly HashSet<IntPtr> _old = new(); // folders that were open already when game mode began
    bool _entering = true;

    public ExplorerGuard(Engine engine)
    {
        _engine = engine;
        _t.Tick += (_, _) => Check();
        _t.Start();
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

    void Check()
    {
        if (!_engine.InGameMode || ShellMode.OpenFiles == null) { _seen.Clear(); _old.Clear(); _entering = true; return; }
        var found = new List<IntPtr>();
        foreach (var cls in new[] { "CabinetWClass", "ExploreWClass" })
            for (IntPtr h = IntPtr.Zero; (h = FindWindowEx(IntPtr.Zero, h, cls, null)) != IntPtr.Zero && found.Count < 100;)
                if (IsWindowVisible(h)) found.Add(h);
        _seen.IntersectWith(found); _unsure.IntersectWith(found);
        if (_entering) { _old.UnionWith(found); _entering = false; }
        _old.IntersectWith(found);
        foreach (var h in found)
        {
            if (_seen.Contains(h)) continue;
            string? path = FolderOf(h);
            if (path == null && _unsure.Add(h)) continue; // it may still be opening, and not know yet what it shows: ask once more
            _unsure.Remove(h); _seen.Add(h);
            if (ExplorerPageRule.ControlPanel(path))
            {
                // Windows doesn't always let it come to the front by itself: then it would sit unseen behind the screen you opened it from.
                if (!_old.Contains(h) && WindowFit.OpenedFromHere()) { Program.Trace("Control Panel page: brought to the front"); Foreground.Bring(h); }
                continue;
            }
            PostMessage(h, 0x0010 /*WM_CLOSE*/, IntPtr.Zero, IntPtr.Zero);
            if (_old.Contains(h)) continue; // left open on the desktop, nobody asks for it now: Home stays in front
            try { ShellMode.OpenFiles(path); } catch { }
        }
    }

    /// <summary>The folder an Explorer window shows: from the shell's window list, else guessed from its title.</summary>
    static string? FolderOf(IntPtr h)
    {
        try
        {
            var t = Type.GetTypeFromProgID("Shell.Application");
            if (t != null)
            {
                dynamic sh = Activator.CreateInstance(t)!;
                foreach (dynamic w in sh.Windows())
                {
                    try
                    {
                        if ((long)w.HWND != h.ToInt64()) continue;
                        string p = w.Document.Folder.Self.Path;
                        if (p.StartsWith("::{645FF040-5081-101B-9F08-00AA002F954E}", StringComparison.OrdinalIgnoreCase)) return "shell:RecycleBinFolder";
                        return Directory.Exists(p) || ExplorerPageRule.ControlPanel(p) ? p : null;
                    }
                    catch { }
                }
            }
        }
        catch { }
        var sb = new StringBuilder(260);
        GetWindowText(h, sb, 260);
        var title = sb.ToString().Replace(" - File Explorer", "").Trim();
        if (title.Equals("Recycle Bin", StringComparison.OrdinalIgnoreCase)) return "shell:RecycleBinFolder";
        if (Directory.Exists(title)) return title; // "Show full path in title bar"
        foreach (var sf in new[] { Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.DesktopDirectory })
        {
            var p = Environment.GetFolderPath(sf);
            if (Path.GetFileName(p).Equals(title, StringComparison.OrdinalIgnoreCase)) return p;
        }
        var dl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        if (title.Equals("Downloads", StringComparison.OrdinalIgnoreCase) && Directory.Exists(dl)) return dl;
        return null;
    }
}
