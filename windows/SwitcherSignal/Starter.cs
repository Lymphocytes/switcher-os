using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

// "SwitcherSignal.exe shell": the small starter that stands in for the Windows desktop while game mode is on.
// It runs as you (never as administrator) and does four things:
//   1. at sign-in, covers the screen in black at once and starts the switcher, so its switches animation is the first thing you see;
//   2. starts your start-up apps, which the desktop would normally do (those that game mode turns off are held back until you leave it);
//   3. starts apps for the switcher as you, since the switcher itself runs as administrator;
//   4. watches the switcher: if it's gone and doesn't come back, the normal Windows desktop starts instead.
// With "--keep" (the switcher started it while you were already signed in) it only does 3 and 4.
static class Starter
{
    const string Task = "SC2 Switcher at logon", RestoreTask = "SC2 Switcher put Windows back";
    const string WinlogonKey = @"Software\Microsoft\Windows NT\CurrentVersion\Winlogon";
    static readonly string ConfigDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SC2Switcher");
    static readonly string LogFile = Path.Combine(ConfigDir, "starter.log");

    static void Log(string m)
    {
        try
        {
            Directory.CreateDirectory(ConfigDir);
            if (File.Exists(LogFile) && new FileInfo(LogFile).Length > 200_000) File.Delete(LogFile);
            File.AppendAllText(LogFile, $"{DateTime.Now:MM-dd HH:mm:ss.fff} {m}\r\n");
        }
        catch { }
    }

    public static int Run(bool keep)
    {
        using var one = new Mutex(true, @"Local\SC2Switcher.Starter", out bool first);
        if (!first) return 0;
        Log(keep ? "start (asked by the switcher)" : "start (sign-in)");
        var (gameMode, partsOff, keepOn) = ReadConfig();

        if (!keep)
        {
            if (!gameMode)
            {
                // Signed in with game mode off: this program shouldn't be the shell at all. Hand back to Windows.
                Log("game mode is off: starting the Windows desktop");
                StartDesktop();
                return 0;
            }
            Cover.Show();
            new Thread(() =>
            {
                // The sign-in task normally starts the switcher by itself; if it hasn't within 3 seconds, ask for it.
                for (int i = 0; i < 12 && !SwitcherRunning(); i++) Thread.Sleep(250);
                if (!SwitcherRunning()) RunTask();
                for (int i = 0; i < 100 && !SwitcherHasWindow(); i++) Thread.Sleep(250);
                Thread.Sleep(400);
                Cover.Hide();
                Thread.Sleep(6000); // let Home settle before anything else loads
                StartupApps(partsOff, keepOn);
            }) { IsBackground = true }.Start();
        }

        new Thread(LaunchService) { IsBackground = true }.Start();

        // Watch. All checks are cheap; this loop costs nothing measurable.
        int gone = 0; bool asked = false;
        while (true)
        {
            Thread.Sleep(2000);
            if (GetSystemMetrics(0x2000 /* SM_SHUTTINGDOWN */) != 0) continue; // Windows is closing: the switcher being gone is no crash
            if (TrayThere())
            {
                gone = 0; asked = false;
                // The desktop is back. Once game mode is off for good, there's nothing left for the starter to do.
                if (!ReadConfig().gameMode && !SwitcherWantsUs()) { Log("desktop is back and game mode is off: done"); return 0; }
                continue;
            }
            if (SwitcherRunning()) { gone = 0; asked = false; continue; }
            gone += 2;
            if (gone >= 6 && !asked) { asked = true; Log("the switcher is gone: starting it again"); RunTask(); }
            if (gone >= 26) { Log("the switcher didn't come back: starting the Windows desktop"); Cover.Hide(); PutWindowsBack(); StartDesktop(); gone = 0; asked = false; }
        }
    }

    // ------------------------------------------------------------------ pieces

    static (bool gameMode, bool partsOff, HashSet<string> keepOn) ReadConfig()
    {
        var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(ConfigDir, "config.json")));
            var r = doc.RootElement;
            bool B(string n) => r.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.True;
            if (r.TryGetProperty("WindowsPartsKeep", out var k) && k.ValueKind == JsonValueKind.Array) foreach (var e in k.EnumerateArray()) keep.Add(e.GetString() ?? "");
            return (B("ShellMode"), B("WindowsPartsOff"), keep);
        }
        catch { return (false, false, keep); }
    }

    /// <summary>The switcher noted parts it turned off: it still counts on the launch service.</summary>
    static bool SwitcherWantsUs() => File.Exists(Path.Combine(ConfigDir, "windows-parts.json")) || File.Exists(Path.Combine(ConfigDir, "windows-parts.json.bak"));

    static readonly int Session = MySession();
    static int MySession() { using var me = Process.GetCurrentProcess(); return me.SessionId; }

    /// <summary>The switcher at this sign-in. Another account's switcher does nothing for this one, which would otherwise stay black.</summary>
    static bool SwitcherRunning() => CountSwitchers(mine: true) > 0;

    static int CountSwitchers(bool mine)
    {
        int n = 0;
        foreach (var p in Process.GetProcessesByName("SC2Switcher")) using (p) try { if (p.SessionId == Session == mine) n++; } catch { } // it ended just now
        return n;
    }

    static bool SwitcherHasWindow()
    {
        bool found = false;
        var ids = new HashSet<uint>();
        foreach (var p in Process.GetProcessesByName("SC2Switcher")) { ids.Add((uint)p.Id); p.Dispose(); }
        if (ids.Count == 0) return false;
        EnumWindows((h, _) => { GetWindowThreadProcessId(h, out uint pid); if (ids.Contains(pid) && IsWindowVisible(h)) { found = true; return false; } return true; }, IntPtr.Zero);
        return found;
    }

    static void RunTask()
    {
        try { using var p = Process.Start(new ProcessStartInfo("schtasks.exe", $"/run /tn \"{Task}\"") { CreateNoWindow = true, UseShellExecute = false }); p?.WaitForExit(10000); }
        catch (Exception e) { Log("task: " + e.Message); }
    }

    /// <summary>Services need administrator rights to start again, so a task made by the switcher does it (it brings the desktop back too).
    /// Waits a moment for that desktop, so it isn't started twice.</summary>
    static void PutWindowsBack()
    {
        if (CountSwitchers(mine: false) > 0) { Log("another account is using the switcher: its Windows parts stay as they are"); return; }
        try
        {
            using var p = Process.Start(new ProcessStartInfo("schtasks.exe", $"/run /tn \"{RestoreTask}\"") { CreateNoWindow = true, UseShellExecute = false });
            bool ok = p!.WaitForExit(10000) && p.ExitCode == 0;
            Log(ok ? "asked Windows to put everything back" : "the put-back task didn't run" + (p.HasExited ? " (" + p.ExitCode + ")" : ""));
            for (int i = 0; ok && i < 32 && !TrayThere(); i++) Thread.Sleep(250);
        }
        catch (Exception e) { Log("put back: " + e.Message); }
    }

    static bool TrayThere() => FindWindow("Shell_TrayWnd", null) != IntPtr.Zero;

    /// <summary>Explorer only becomes the desktop when Windows' "Shell" setting doesn't name another program, so ours is taken out first.
    /// The switcher puts it back the next time game mode turns the desktop off.</summary>
    static void StartDesktop()
    {
        if (GetSystemMetrics(0x2000) != 0) return; // Windows is closing: the "Shell" setting stays for the next sign-in
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(WinlogonKey, true);
            if ((k?.GetValue("Shell") as string ?? "").Contains("SwitcherSignal", StringComparison.OrdinalIgnoreCase)) k!.DeleteValue("Shell", false);
        }
        catch (Exception e) { Log("shell setting: " + e.Message); }
        if (TrayThere()) return;
        try { Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { UseShellExecute = false })?.Dispose(); }
        catch (Exception e) { Log("explorer: " + e.Message); }
    }

    // What game mode turns off, by the words that show up in a start-up command. Held back here, started when you leave game mode.
    static readonly (string part, string[] words)[] PartWords =
    {
        ("onedrive", new[] { "onedrive" }), ("teams", new[] { "ms-teams", "msteams", "teams.exe" }), ("copilot", new[] { "copilot" }), ("phone", new[] { "phoneexperiencehost", "yourphone" }),
    };

    static void StartupApps(bool partsOff, HashSet<string> keepOn)
    {
        var held = new List<string>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool Hold(string cmd) => partsOff && PartWords.Any(w => !keepOn.Contains(w.part) && w.words.Any(x => cmd.Contains(x, StringComparison.OrdinalIgnoreCase)));
        void Go(string what, string cmd, bool shell)
        {
            var (file, args) = shell ? (cmd, "") : StartupCommand.Split(cmd, File.Exists);
            if (file.Length == 0 || !seen.Add(file + " " + args)) return;
            if (Hold(cmd)) { held.Add("\"" + file + "\" " + args); Log("held back: " + what); return; }
            Log("start-up: " + what);
            try { Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true })?.Dispose(); }
            catch (Exception e) { Log("start-up: " + what + ": " + e.Message); }
        }
        if (!OursToRun()) return;
        foreach (var (root, path, approved) in new[]
        {
            (Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", @"Run"),
            (Registry.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Run", @"Run"),
            (Registry.LocalMachine, @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", @"Run32"),
        })
        {
            try
            {
                using var k = root.OpenSubKey(path);
                if (k == null) continue;
                foreach (var name in k.GetValueNames())
                    if (!TurnedOffByYou(root, approved, name) && k.GetValue(name) is string cmd) Go(name, Environment.ExpandEnvironmentVariables(cmd), false);
            }
            catch { }
        }
        foreach (var (dir, root) in new[] { (Environment.GetFolderPath(Environment.SpecialFolder.Startup), Registry.CurrentUser), (Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), Registry.LocalMachine) })
        {
            try
            {
                foreach (var f in Directory.GetFiles(dir))
                    if (Path.GetExtension(f).ToLowerInvariant() is ".lnk" or ".exe" or ".bat" or ".cmd" or ".url" && !TurnedOffByYou(root, "StartupFolder", Path.GetFileName(f))) Go(Path.GetFileName(f), f, true);
            }
            catch { }
        }
        try { var hf = Path.Combine(ConfigDir, "startup-held.txt"); if (held.Count > 0) File.WriteAllLines(hf, held); else File.Delete(hf); } catch { }
    }

    /// <summary>The desktop runs the start-up apps the first time it starts after a sign-in, and notes in the registry that they ran (the notes
    /// are gone after signing out). Noted here before we run them, so the desktop doesn't open them all again when it comes back.
    /// False when the desktop was first.</summary>
    static bool OursToRun()
    {
        try
        {
            using var me = Process.GetCurrentProcess();
            string session = @"Software\Microsoft\Windows\CurrentVersion\Explorer\SessionInfo\" + me.SessionId;
            string[] notes = { "RunStuffHasBeenRun", "StartupHasBeenRun" }; // the Run lists, the Startup folders
            foreach (var n in notes)
                using (var k = Registry.CurrentUser.OpenSubKey(session + "\\" + n)) if (k != null) { Log("start-up apps: the desktop already ran them"); return false; }
            // Installers leave steps for the next sign-in that need administrator rights. Only the desktop runs those, so then it gets its turn.
            foreach (var list in new[] { "RunOnce", "RunOnceEx" })
                using (var k = Registry.LocalMachine.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\" + list))
                    if (k != null && (k.ValueCount > 0 || k.SubKeyCount > 0)) { Log("start-up apps: " + list + " waits for the desktop"); return true; }
            using (var once = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\RunOnce"))
                if (once != null && once.ValueCount > 0) { Log("start-up apps: your RunOnce waits for the desktop"); return true; }
            foreach (var n in notes) Registry.CurrentUser.CreateSubKey(session + "\\" + n, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryOptions.Volatile).Dispose();
        }
        catch (Exception e) { Log("start-up notes: " + e.Message); }
        return true;
    }

    /// <summary>Start-up apps you switched off in Task Manager or Settings stay off (that list is what Windows itself keeps).</summary>
    static bool TurnedOffByYou(RegistryKey root, string list, string name)
    {
        try
        {
            using var k = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\" + list);
            return k?.GetValue(name) is byte[] b && b.Length > 0 && (b[0] & 1) == 1;
        }
        catch { return false; }
    }

    /// <summary>The switcher sends "target TAB arguments TAB folder"; each is started as you.</summary>
    static void LaunchService()
    {
        string said = "";
        while (true)
        {
            try
            {
                string? line;
                using (var pipe = new NamedPipeServerStream("SC2SwitcherLaunch", PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly))
                {
                    pipe.WaitForConnection();
                    using var reader = new StreamReader(pipe);
                    line = reader.ReadLine();
                }
                // On its own thread: Windows can hang for most of a minute on one link, and the next request mustn't wait for that.
                if (!string.IsNullOrEmpty(line)) ThreadPool.QueueUserWorkItem(_ => StartOne(line));
            }
            catch (Exception e)
            {
                // Another account's starter has the name: that lasts until it signs out, so it's said once and tried again now and then.
                if (e.Message != said) { said = e.Message; Log("launch: " + e.Message); }
                Thread.Sleep(e is UnauthorizedAccessException or IOException ? 5000 : 300);
            }
        }
    }

    static void StartOne(string line)
    {
        try
        {
            var a = line.Split('\t', 3);
            Log("launch: " + a[0] + (a.Length > 1 && a[1].Length > 0 ? " " + a[1] : ""));
            var si = new ProcessStartInfo(a[0]) { UseShellExecute = true };
            if (a.Length > 1) si.Arguments = a[1];
            if (a.Length > 2 && Directory.Exists(a[2])) si.WorkingDirectory = a[2];
            // Explorer asked for while our Shell setting is in place would only open a folder window: take the setting out first.
            if (Path.GetFileName(a[0]).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase) && (a.Length < 2 || a[1].Length == 0) && !TrayThere()) { StartDesktop(); return; }
            Process.Start(si)?.Dispose();
        }
        catch (Exception e) { Log("launch: " + e.Message); }
    }

    /// <summary>A plain black window over everything from the first moment of sign-in until the switcher draws.</summary>
    static class Cover
    {
        static IntPtr _h; static uint _thread; static WndProc? _proc;
        public static void Show()
        {
            var ready = new ManualResetEventSlim();
            new Thread(() =>
            {
                _thread = GetCurrentThreadId();
                _proc = (h, m, w, l) => m == 0x0020 /* WM_SETCURSOR */ ? Hidden() : DefWindowProcW(h, m, w, l);
                var wc = new WNDCLASS { lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_proc), lpszClassName = "SwitcherStarterCover", hbrBackground = GetStockObject(4), hInstance = GetModuleHandleW(null) };
                RegisterClassW(ref wc);
                _h = CreateWindowExW(0x00000008 | 0x00000080, wc.lpszClassName, "", unchecked((int)0x80000000), GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79), IntPtr.Zero, IntPtr.Zero, wc.hInstance, IntPtr.Zero);
                ShowWindow(_h, 4);
                ready.Set();
                while (GetMessageW(out var msg, IntPtr.Zero, 0, 0) > 0) { TranslateMessage(ref msg); DispatchMessageW(ref msg); }
                DestroyWindow(_h); _h = IntPtr.Zero;
            }) { IsBackground = true }.Start();
            ready.Wait(2000);
        }
        static IntPtr Hidden() { SetCursor(IntPtr.Zero); return (IntPtr)1; }
        public static void Hide() { if (_thread != 0) PostThreadMessageW(_thread, 0x0012, IntPtr.Zero, IntPtr.Zero); _thread = 0; }
    }

    delegate IntPtr WndProc(IntPtr h, uint m, IntPtr w, IntPtr l);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WNDCLASS { public uint style; public IntPtr lpfnWndProc; public int cbClsExtra, cbWndExtra; public IntPtr hInstance, hIcon, hCursor, hbrBackground; public string? lpszMenuName; public string lpszClassName; }
    [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern ushort RegisterClassW(ref WNDCLASS wc);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowExW(int ex, string cls, string title, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32.dll")] static extern IntPtr DefWindowProcW(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32.dll")] static extern int GetMessageW(out MSG msg, IntPtr h, uint min, uint max);
    [DllImport("user32.dll")] static extern bool TranslateMessage(ref MSG msg);
    [DllImport("user32.dll")] static extern IntPtr DispatchMessageW(ref MSG msg);
    [DllImport("user32.dll")] static extern bool PostThreadMessageW(uint thread, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] static extern IntPtr SetCursor(IntPtr c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string? title);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("gdi32.dll")] static extern IntPtr GetStockObject(int i);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandleW(string? name);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
}
