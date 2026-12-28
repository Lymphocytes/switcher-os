using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SC2Switcher.Shell;

/// <summary>
/// Shell mode: the Home screen stands in for the taskbar and Start menu.
/// Explorer keeps running underneath (File Explorer, notifications and Store apps need it);
/// its taskbar is set to auto-hide and hidden, and put back exactly as it was when shell mode ends,
/// when the app exits or crashes, and by the --watch helper if the app was killed.
/// </summary>
internal static class ShellMode
{
    static readonly string StateFile = Path.Combine(Config.Dir, "taskbar-hidden.txt");
    static bool _hidden;

    public static bool TaskbarHidden => _hidden;

    /// <summary>Set by the tray app: turns shell mode on or off (used by the settings screen).</summary>
    public static Action<bool>? SetEnabled;
    /// <summary>Set by the tray app: opens the built-in file manager (null = Home of Files). Used instead of File Explorer windows.</summary>
    public static Action<string?>? OpenFiles;

    /// <summary>Hide the taskbar(s). Safe to call repeatedly (a timer calls it to keep explorer from bringing it back).</summary>
    public static void HideTaskbar()
    {
        try
        {
            if (!_hidden)
            {
                if (FindWindow("Shell_TrayWnd", null) == IntPtr.Zero) return; // not there (yet), so it can't say how you had it: the timer asks again
                // Remember the user's own auto-hide setting once, on disk, so a crash can't lose it.
                if (!File.Exists(StateFile))
                {
                    Directory.CreateDirectory(Config.Dir);
                    File.WriteAllText(StateFile, GetAutoHide() ? "autohide" : "normal");
                }
                SetAutoHide(true); // frees the screen space maximized windows would otherwise leave for the bar
                _hidden = true;
            }
            foreach (var h in Taskbars()) if (IsWindowVisible(h)) ShowWindow(h, SW_HIDE);
        }
        catch (Exception e) { Program.Trace("HideTaskbar: " + e.Message); }
    }

    /// <summary>Put the taskbar back the way the user had it.</summary>
    public static void RestoreTaskbar()
    {
        // No desktop running (game mode turned it off, or a Switcher OS install that never starts it): start it, as you.
        if (!WindowsParts.Explorer.TrayThere) WindowsParts.Explorer.Start(WindowsParts.Explorer.ShellValue);
        else WindowsParts.Explorer.ForgetStandIn(); // left by a restart that was cancelled after Windows had closed the switcher
        try
        {
            foreach (var h in Taskbars()) ShowWindow(h, SW_SHOWNA);
            bool wasAutoHide = File.Exists(StateFile) && File.ReadAllText(StateFile).Trim() == "autohide";
            if (File.Exists(StateFile) || _hidden) SetAutoHide(wasAutoHide);
            if (File.Exists(StateFile)) File.Delete(StateFile);
        }
        catch { }
        _hidden = false;
    }

    /// <summary>Used by the --watch helper and at startup: if a previous run hid the taskbar and died, put it back.</summary>
    public static void RestoreIfLeftHidden()
    {
        if (File.Exists(StateFile)) RestoreTaskbar();
    }

    static IEnumerable<IntPtr> Taskbars()
    {
        var list = new List<IntPtr>();
        var main = FindWindow("Shell_TrayWnd", null);
        if (main != IntPtr.Zero) list.Add(main);
        IntPtr h = IntPtr.Zero;
        while ((h = FindWindowEx(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero) list.Add(h);
        return list;
    }

    static bool GetAutoHide()
    {
        var abd = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>() };
        return ((long)SHAppBarMessage(ABM_GETSTATE, ref abd) & ABS_AUTOHIDE) != 0;
    }

    static void SetAutoHide(bool on)
    {
        var abd = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = FindWindow("Shell_TrayWnd", null) };
        abd.lParam = on ? ABS_AUTOHIDE : ABS_ALWAYSONTOP;
        SHAppBarMessage(ABM_SETSTATE, ref abd);
    }

    // ------------------------------------------------------------------ launching

    /// <summary>
    /// Starts an app, file or link through Explorer, so it runs as a normal (non-admin) program
    /// even though this app itself runs elevated.
    /// </summary>
    /// <summary>Set by the tray app: the controller-friendly Steam screen. Opening Steam itself goes there.</summary>
    public static Action? OpenSteam;
    /// <summary>Set by the tray app: the search screen (apps, settings, files, web).</summary>
    public static Action? OpenSearch;
    public static Action<string>? SearchFor;
    /// <summary>Set by the tray app: the Home wallpaper picker.</summary>
    public static Action? OpenWallpaper;
    /// <summary>Lets the person choose a file in Files: what it's for, the kinds allowed, where to start, and what to do with it.</summary>
    public static Action<string, string[], string?, Action<string>>? PickFile;
    /// <summary>Set by the tray app: the Steam screen, which Home also draws as a panel.</summary>
    public static SteamScreen? SteamPanel;

    /// <summary>When something was last opened (so a moment of bare desktop while it starts isn't mistaken for "everything closed").</summary>
    public static long LastLaunch;

    /// <summary>A program or file that was moved or deleted. Not one on a drive we can't see: this app runs as administrator, and
    /// your own network drives aren't there for it, though Explorer can still open what's on them.</summary>
    public static bool Missing(string? path) =>
        path != null && !path.StartsWith(@"\\") && Path.IsPathFullyQualified(path) && !File.Exists(path) && !Directory.Exists(path) && Directory.Exists(Path.GetPathRoot(path));

    public static void SayMissing(string name) => Say($"Can't find {name}. It may have been moved or deleted");

    /// <summary>A short message over whatever is on screen.</summary>
    static void Say(string text)
    {
        if (SynchronizationContext.Current is System.Windows.Forms.WindowsFormsSynchronizationContext) SC2Switcher.UI.Osd.Show(text);
    }

    static string NameOf(string target) => Path.IsPathRooted(target) ? Path.GetFileNameWithoutExtension(target) : "it";

    static string? _waitingFor;

    /// <summary>Store apps and Windows' own pages need the desktop. When game mode turned it off it takes a few seconds to come back:
    /// that's waited for in the background, and then the app is opened. True when it is being waited for.</summary>
    static bool AfterDesktop(string target, Action open)
    {
        if (WindowsParts.Explorer.TrayThere || !WindowsParts.NeedsDesktop(target)) return false;
        if (SynchronizationContext.Current is not { } ui) { WindowsParts.DesktopFor(target); return false; }
        if (_waitingFor == target) return true; // pressed again while waiting
        _waitingFor = target;
        Say("Getting Windows ready to open it. This takes a few seconds");
        Task.Run(() =>
        {
            try { WindowsParts.DesktopFor(target); } catch (Exception e) { Program.Trace("launch: desktop " + e.Message); }
            ui.Post(_ => { if (_waitingFor != target) return; _waitingFor = null; open(); }, null); // only what you picked last
        });
        return true;
    }

    public static void Launch(string target, string args = "", string? dir = null)
    {
        if (Simulator.Blocks(target)) return;
        target = ExplorerPageRule.WithFolder(target, Environment.SystemDirectory, File.Exists);
        if (Missing(target)) { Program.Trace("launch: not there: " + target); SayMissing(Path.GetFileNameWithoutExtension(target)); return; }
        LastLaunch = Environment.TickCount64;
        Program.Trace("launch: " + target);
        WindowFit.RefreshGames();
        if (OpenSteam != null && string.IsNullOrEmpty(args) && string.Equals(Path.GetFileName(target), "steam.exe", StringComparison.OrdinalIgnoreCase)) { OpenSteam(); return; }
        // Folders and File Explorer open in the built-in file manager.
        if (OpenFiles != null && string.IsNullOrEmpty(args))
        {
            if (string.Equals(Path.GetFileName(target), "explorer.exe", StringComparison.OrdinalIgnoreCase) || string.Equals(target, "explorer", StringComparison.OrdinalIgnoreCase)) { OpenFiles(null); return; }
            if (!target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) && Directory.Exists(target)) { OpenFiles(target); return; }
        }
        // This app runs as administrator, so it never starts a program itself: the desktop, the starter or your own sign-in token does.
        if (!AfterDesktop(target, () => Start(target, args, dir))) Start(target, args, dir);
    }

    static void Start(string target, string args, string? dir)
    {
        if (string.IsNullOrEmpty(args) && WindowsParts.Explorer.TrayThere)
        {
            // Older games look for their files in the folder they're started from: "explorer.exe <program>" can't be told which that is.
            if (!string.IsNullOrEmpty(dir) && Path.GetExtension(target).ToLowerInvariant() is ".exe" or ".bat" or ".cmd" or ".com" && ThroughDesktop(target, "", dir)) return;
            try { Process.Start(new ProcessStartInfo("explorer.exe", "\"" + target + "\"") { UseShellExecute = false }); return; }
            catch (Exception e) { Program.Trace("launch: not through Explorer (" + e.GetType().Name + ")"); }
        }
        StartAsYou(target, args, dir);
    }

    static void StartAsYou(string target, string args, string? dir)
    {
        if (LaunchViaBroker(target, args, dir)) return;
        if (Unelevated.Start(target, args, dir)) return;
        Program.Trace("launch: couldn't start " + target + " as you, so it wasn't started");
        Say($"Couldn't open {NameOf(target)}");
    }

    /// <summary>
    /// Sends a launch request to the unelevated launch service (shell.ps1 in the Switcher OS kit) over a named pipe,
    /// so apps start as a normal user even when Explorer isn't running. False if the service isn't there.
    /// </summary>
    /// <summary>Starts a program with arguments as you, not as administrator: File Explorer's desktop is asked to do it, since it runs as you.</summary>
    /// <remarks>quiet: it starts without a window, so it doesn't count as an app that is being opened.</remarks>
    public static void LaunchAs(string exe, string args, string? dir = null, bool quiet = false)
    {
        if (args.Length == 0) { Launch(exe, "", dir); return; }
        if (Simulator.Blocks(exe + " " + args)) return;
        if (!quiet) LastLaunch = Environment.TickCount64;
        Program.Trace("launch: " + exe + " " + args);
        void Go() { if (!WindowsParts.Explorer.TrayThere || !ThroughDesktop(exe, args, dir)) StartAsYou(exe, args, dir); }
        if (!AfterDesktop(exe, Go)) Go();
    }

    /// <summary>Asks File Explorer's desktop to start a program, which runs as you. False when it can't be asked.</summary>
    static bool ThroughDesktop(string exe, string args, string? dir)
    {
        try
        {
            dynamic windows = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"))!)!;
            object at = 0, none = 0; int h;
            dynamic desktop = windows.FindWindowSW(ref at, ref none, 8, out h, 1);
            desktop.Document.Application.ShellExecute(exe, args, dir ?? "", "open", 1);
            return true;
        }
        catch (Exception e) { Program.Trace("launch: not through Explorer (" + e.GetType().Name + ")"); return false; }
    }

    static bool LaunchViaBroker(string target, string args, string? dir)
    {
        try
        {
            if (Directory.GetFiles(@"\\.\pipe\", "SC2SwitcherLaunch").Length == 0) return false;
            using var pipe = new System.IO.Pipes.NamedPipeClientStream(".", "SC2SwitcherLaunch", System.IO.Pipes.PipeDirection.Out);
            pipe.Connect(1500);
            using var w = new StreamWriter(pipe, new System.Text.UTF8Encoding(false));
            w.WriteLine(target.Replace("\t", " ") + "\t" + (args ?? "").Replace("\t", " ") + "\t" + (dir ?? ""));
            w.Flush();
            return true;
        }
        catch { return false; }
    }

    /// <summary>Outside shell mode: a normal File Explorer window.</summary>
    /// <summary>A web page in the switcher's own browser, where the controller cursor works. In the PC's usual one if there's none.</summary>
    public static void Web(string url) { if (OpenWeb == null || !OpenWeb(url)) Launch(url); }
    public static Func<string, bool>? OpenWeb;

    public static void OpenFilesFallback(string? folder)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", folder == null ? "" : "\"" + folder + "\"") { UseShellExecute = false }); } catch { }
    }

    public static void LaunchApp(string appId)
    {
        if (Simulator.Blocks(appId)) return;
        if (OpenFiles != null && (appId.Equals("Microsoft.Windows.Explorer", StringComparison.OrdinalIgnoreCase) || appId.EndsWith("\\explorer.exe", StringComparison.OrdinalIgnoreCase)))
        { OpenFiles(null); return; }
        if (OpenSteam != null && (appId.EndsWith("\\steam.exe", StringComparison.OrdinalIgnoreCase) || appId.Equals("Valve.Steam.Client", StringComparison.OrdinalIgnoreCase))) { OpenSteam(); return; }
        // a program pinned by its own path that isn't in the Start menu: Windows' app list doesn't know it and opens Explorer instead
        if (Path.IsPathRooted(appId) && File.Exists(appId)) { Launch(appId, "", Path.GetDirectoryName(appId)); return; }
        Launch("shell:AppsFolder\\" + appId);
    }

    // ------------------------------------------------------------------ power

    public static void Sleep()
    {
        var next = SleepRule.After(Application.SetSuspendState(PowerState.Suspend, false, false), ModernStandby());
        if (next == SleepRule.Next.Nothing) return;
        Program.Trace("sleep: Windows refused: " + next);
        if (next == SleepRule.Next.Say) { SC2Switcher.UI.Osd.Show("Windows couldn't put this PC to sleep"); return; }
        // a moment later, so that letting go of the button (or key) that chose Sleep doesn't turn the screen on again
        var t = new System.Windows.Forms.Timer { Interval = 1000 };
        t.Tick += (_, _) =>
        {
            t.Dispose();
            var w = new NativeWindow(); w.CreateHandle(new CreateParams { Caption = "SC2Switcher.Sleep" });
            SendMessage(w.Handle, 0x0112 /* WM_SYSCOMMAND */, 0xF170 /* SC_MONITORPOWER */, 2 /* off */);
            w.DestroyHandle();
        };
        t.Start();
    }

    static bool ModernStandby()
    {
        try { var caps = new byte[256]; return GetPwrCapabilities(caps) && SleepRule.ModernStandby(caps); } catch { return false; }
    }
    public static void Restart() => End("Restart", "/r /t 0");
    public static void RestartAdvanced() => End("Restart", "/r /o /t 0");
    public static void ShutDown() => End("Shut down", "/s /hybrid /t 0");
    public static void SignOut() => End("Sign out", "/l");

    /// <summary>
    /// Set by the tray app: asks first if programs are still open, and returns true if it did. Windows' own warning can't be relied on:
    /// it only comes while its desktop is running, and never for "shutdown /l".
    /// </summary>
    public static Func<string, Action, bool>? AskFirst;

    static void End(string what, string args)
    {
        void Go() => Run("shutdown.exe", args);
        if (AskFirst?.Invoke(what, Go) != true) Go();
    }

    static void Run(string exe, string args)
    {
        try { Process.Start(new ProcessStartInfo(exe, args) { CreateNoWindow = true, UseShellExecute = false }); } catch { }
    }

    // ------------------------------------------------------------------ interop
    const int SW_HIDE = 0, SW_SHOWNA = 8;
    const uint ABM_GETSTATE = 4, ABM_SETSTATE = 10;
    const int ABS_AUTOHIDE = 1, ABS_ALWAYSONTOP = 2;

    [StructLayout(LayoutKind.Sequential)]
    struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint uCallbackMessage, uEdge; public RECT rc; public IntPtr lParam; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }

    [DllImport("powrprof.dll")] [return: MarshalAs(UnmanagedType.U1)] static extern bool GetPwrCapabilities([Out] byte[] capabilities);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? title);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
}


