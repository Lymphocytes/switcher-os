using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SC2Switcher.Shell;

/// <summary>
/// Makes leaving an app close it, like on a console. Many apps (and Android apps) close their window
/// when you back out with B but keep running in the background. This watches the apps you've had in front: once an
/// app has had no window on screen for a few seconds, it's ended. Android: when the last Android app's window is gone,
/// the Android subsystem is shut down. Launchers that are meant to sit in the tray (Steam, Discord...) are left alone.
/// </summary>
internal sealed class AppReaper
{
    internal static readonly string[] Keep = { "steam", "steamwebhelper", "discord", "epicgameslauncher", "eadesktop", "battle.net", "upc", "ubisoftconnect",
        "onedrive", "radeonsoftware", "amdrsserv", "spotify", "explorer", "applicationframehost", "systemsettings", "textinputhost", "sc2switcher",
        "brave", "switcherbrowser", "msedge", "msedgewebview2", "shellexperiencehost", "startmenuexperiencehost", "searchhost", "lockapp", "dwm", "csrss", "winlogon",
        "powershell", "pwsh", "cmd", "conhost", "windowsterminal", "openconsole", "gamebar", "gamebarftserver", "xboxpcapp", "wsasettings",
        "msiexec", "setup", "taskmgr", "mmc", "obs64", "vigembus", "hidhide",
        "magpie", "losslessscaling", "bittorrent", "utorrent", "qbittorrent",
        // apps that close to the tray and are meant to keep running without a window
        "claude", "slack", "teams", "ms-teams", "whatsapp", "telegram", "signal", "zoom", "skype", "1password", "bitwarden", "keepassxc",
        "dropbox", "googledrivefs", "nordvpn", "nvidia app", "nvcontainer", "logioptionsplus", "parsecd", "sunshine", "anydesk", "teamviewer",
        "everything", "powertoys", "sharex", "greenshot", "ditto", "rainmeter", "msiafterburner", "rtss", "signalrgb", "icue", "razer synapse",
        "goggalaxy", "riotclientservices", "riotclientux", "amazon games ui", "galaxyclient", "playnite.desktopapp", "heroic", "itch", "rockstarservice", "launcher", "socialclubhelper" };

    sealed class Watched { public string Name = ""; public string? Path; public long Seen; public long GoneSince; }

    readonly Engine _engine;
    readonly Dictionary<uint, Watched> _apps = new();
    readonly System.Windows.Forms.Timer _t = new() { Interval = 1000 };
    long _androidAt, _androidGoneSince; bool _androidSeen;

    public AppReaper(Engine engine)
    {
        _engine = engine;
        _t.Tick += (_, _) => { try { Tick(); } catch { } };
        _t.Start();
    }

    /// <summary>Windows' programs that show other apps' windows: Store apps and Android apps.</summary>
    internal static bool IsHost(string name) => name.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase) || name.Equals("WsaClient", StringComparison.OrdinalIgnoreCase);

    /// <summary>Never ended when its window goes: launchers and chat apps that live in the tray, and Windows' own programs.</summary>
    internal static bool AlwaysRuns(string name, string? path) => Keep.Contains(name, StringComparer.OrdinalIgnoreCase) || RunsInBackground(path);

    /// <summary>The same, and the apps you set to keep running.</summary>
    internal static bool StaysRunning(string name, string? path, Config cfg) => AlwaysRuns(name, path) || Config.Has(cfg.AppsKeepRunning, name);

    /// <summary>How long after something was opened Android isn't shut down: its app may still be loading, with no window yet.</summary>
    internal const int AndroidStart = 30_000;

    void Tick()
    {
        if (!_engine.Config.CloseAppsFully || !_engine.InGameMode) { _apps.Clear(); return; }
        long now = Environment.TickCount64;
        int self = Environment.ProcessId;

        // Remember the app in front.
        var fg = GetForegroundWindow();
        if (fg != IntPtr.Zero)
        {
            GetWindowThreadProcessId(fg, out uint pid);
            if (pid != 0 && pid != self && !_apps.ContainsKey(pid))
            {
                try
                {
                    using var p = Process.GetProcessById((int)pid);
                    string name = p.ProcessName;
                    if (p.SessionId != 0)
                    {
                        string? path = null; try { path = p.MainModule?.FileName; } catch { }
                        // Installers and anything in Windows' own folder are left alone.
                        bool system = path != null && path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase);
                        if (!system && !StaysRunning(name, path, _engine.Config) && !name.Contains("setup", StringComparison.OrdinalIgnoreCase) && !name.Contains("install", StringComparison.OrdinalIgnoreCase))
                            _apps[pid] = new Watched { Name = name, Path = path, Seen = now };
                    }
                }
                catch { }
            }
        }

        foreach (var (pid, w) in _apps.ToList())
        {
            bool alive;
            try { using var p = Process.GetProcessById((int)pid); alive = !p.HasExited; } catch { alive = false; }
            if (!alive) { _apps.Remove(pid); continue; }
            if (HasVisibleWindow(pid)) { w.GoneSince = 0; continue; }
            if (Config.Has(_engine.Config.AppsKeepRunning, w.Name)) { _apps.Remove(pid); continue; } // switched on while it was open
            if (w.GoneSince == 0) { w.GoneSince = now; continue; }
            // Android apps are handled together below.
            if (w.Name.Equals("WsaClient", StringComparison.OrdinalIgnoreCase)) continue;
            // Only apps you actually used (in front for a while), and give them time to save.
            if (now - w.Seen < 10000 || now - w.GoneSince < 8000) continue;
            // A launcher whose window went away may have started the game itself (its child): leave it alone then,
            // and never end a whole process tree, which would take the game down with it.
            if (ChildCount(pid) > 0) { w.GoneSince = now; continue; }
            _apps.Remove(pid);
            try { using var p = Process.GetProcessById((int)pid); p.Kill(false); Program.Trace($"closed {w.Name} ({pid}): no window left"); } catch { }
        }

        // Android: shut the subsystem down once no Android app is on screen. Finding it means listing every process, so not every second.
        if (now - _androidAt < 4000) return;
        _androidAt = now;
        bool androidVisible = false; string? wsaPath = null;
        foreach (var p in Process.GetProcessesByName("WsaClient"))
            using (p)
            {
                try { wsaPath ??= p.MainModule?.FileName; } catch { }
                if (HasVisibleWindow((uint)p.Id)) androidVisible = true;
            }
        // Set to keep running, or an app that was just opened may be an Android one that has no window yet.
        if (Config.Has(_engine.Config.AppsKeepRunning, "WsaClient") || now - ShellMode.LastLaunch < AndroidStart) { _androidSeen |= androidVisible; _androidGoneSince = 0; }
        else if (androidVisible) { _androidSeen = true; _androidGoneSince = 0; }
        else if (_androidSeen)
        {
            if (_androidGoneSince == 0) _androidGoneSince = now;
            else if (now - _androidGoneSince > 6000)
            {
                _androidSeen = false; _androidGoneSince = 0;
                if (wsaPath != null)
                {
                    try { Process.Start(new ProcessStartInfo(wsaPath, "/shutdown") { UseShellExecute = false, CreateNoWindow = true }); Program.Trace("android: last app closed, shutting down"); } catch { }
                }
                foreach (var k in _apps.Where(a => a.Value.Name.Equals("WsaClient", StringComparison.OrdinalIgnoreCase)).Select(a => a.Key).ToList()) _apps.Remove(k);
            }
        }
    }

    /// <summary>
    /// Programs built to live in the tray when their window closes: Electron apps (Claude, Discord, Slack...) and
    /// anything that puts itself in Windows' startup list. Closing their window isn't quitting them.
    /// </summary>
    internal static bool RunsInBackground(string? path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        if (path.EndsWith(@"\LinkToSwitch.exe", StringComparison.OrdinalIgnoreCase)) return true; // keeps the phone linked from the tray
        try
        {
            var dir = System.IO.Path.GetDirectoryName(path)!;
            if (File.Exists(System.IO.Path.Combine(dir, "resources", "app.asar")) || File.Exists(System.IO.Path.Combine(dir, "app", "resources", "app.asar"))) return true;
            var exe = System.IO.Path.GetFileName(path);
            foreach (var root in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
            {
                using var k = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
                if (k == null) continue;
                foreach (var v in k.GetValueNames())
                    if ((k.GetValue(v) as string)?.Contains(exe, StringComparison.OrdinalIgnoreCase) == true) return true;
            }
        }
        catch { }
        return false;
    }

    /// <summary>Whether a program still has a window you could be using: the one in front, one with a title, or one with no title
    /// that's a real size (some games have none). The tiny or hidden untitled helper windows programs leave behind don't count.</summary>
    internal static bool HasVisibleWindow(uint pid)
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out uint front);
        if (front == pid) return true;
        bool found = false;
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out uint wp);
            if (wp == pid && IsWindowVisible(h) && (GetWindowTextLength(h) > 0 || RealSize(h))) { found = true; return false; }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    static bool RealSize(IntPtr h)
    {
        if ((GetWindowLongPtr(h, -20).ToInt64() & (0x80 /*TOOLWINDOW*/ | 0x20 /*TRANSPARENT*/)) != 0) return false;
        if (DwmGetWindowAttribute(h, 14 /*CLOAKED*/, out int cloaked, 4) == 0 && cloaked != 0) return false;
        if (IsIconic(h)) return true; // minimized: its size says nothing
        return GetWindowRect(h, out var r) && r.Right - r.Left >= 200 && r.Bottom - r.Top >= 150;
    }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int size);

    /// <summary>How many running processes were started by this one.</summary>
    static int ChildCount(uint pid) => Processes() is { } all ? all.Count(p => p.Parent == pid && p.Pid != pid) : 1; // can't tell: be safe

    /// <summary>The programs this one started, and the ones those started.</summary>
    internal static List<(uint Pid, string Name)> StartedBy(uint pid)
    {
        var all = Processes() ?? new(); var found = new List<(uint, string)>(); var seen = new HashSet<uint> { pid }; var next = new Queue<uint>(seen);
        while (next.TryDequeue(out uint parent))
            foreach (var p in all) if (p.Parent == parent && seen.Add(p.Pid)) { found.Add((p.Pid, Path.GetFileNameWithoutExtension(p.Name))); next.Enqueue(p.Pid); }
        return found;
    }

    static List<(uint Pid, uint Parent, string Name)>? Processes()
    {
        var l = new List<(uint, uint, string)>();
        IntPtr snap = CreateToolhelp32Snapshot(2 /* TH32CS_SNAPPROCESS */, 0);
        if (snap == new IntPtr(-1)) return null;
        try
        {
            var e = new PROCESSENTRY32 { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32>() };
            for (bool ok = Process32First(snap, ref e); ok; ok = Process32Next(snap, ref e))
                l.Add((e.th32ProcessID, e.th32ParentProcessID, e.szExeFile));
        }
        finally { CloseHandle(snap); }
        return l;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PROCESSENTRY32 { public uint dwSize, cntUsage, th32ProcessID; public IntPtr th32DefaultHeapID; public uint th32ModuleID, cntThreads, th32ParentProcessID; public int pcPriClassBase; public uint dwFlags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile; }
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32First(IntPtr snap, ref PROCESSENTRY32 e);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32Next(IntPtr snap, ref PROCESSENTRY32 e);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
}
