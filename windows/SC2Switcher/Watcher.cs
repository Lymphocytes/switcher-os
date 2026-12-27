using System.Diagnostics;
using SC2Switcher.Controller;
using SC2Switcher.Native;

namespace SC2Switcher;

/// <summary>
/// "SC2Switcher.exe --watch": a tiny headless process with no window and no UI framework loaded.
/// While the main app is closed it watches the controller, and a press of the Home button starts the app again.
/// It is started (elevated) by the app itself, so the app it launches is elevated too, with no UAC prompt.
/// </summary>
internal static class Watcher
{
    public const string MainMutex = @"Global\SC2Switcher.SingleInstance";
    const string WatcherMutex = @"Global\SC2Switcher.Watcher";
    const string StopEvent = @"Global\SC2Switcher.WatcherStop";

    public static int Run()
    {
        using var mutex = new Mutex(true, WatcherMutex, out bool first);
        if (!first) return 0;
        using var stop = new EventWaitHandle(false, EventResetMode.ManualReset, StopEvent);
        stop.Reset();
        SC2Switcher.Shell.SessionEnd.Hold();
        long goneSince = -1, endingAt = -1, restartedAt = -1;
        Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal;

        while (!stop.WaitOne(0))
        {
            if (MainRunning()) { goneSince = endingAt = -1; FollowMain(); stop.WaitOne(1000); continue; }
            // Gone. Windows closing it for a restart, shutdown or sign-out is no crash: then everything stays as it is for the next sign-in.
            if (goneSince < 0) goneSince = Environment.TickCount64;
            long now = Environment.TickCount64; bool flag = SC2Switcher.Shell.SessionEnd.Flag, noted = SC2Switcher.Shell.SessionEnd.IsNoted;
            if (flag) endingAt = now;
            if (SC2Switcher.Shell.GoneRule.StartAgain(flag, noted, endingAt < 0 ? -1 : now - endingAt, now - goneSince))
            {
                Program.Trace("helper: the shutdown was cancelled after the switcher was closed: starting it again");
                SC2Switcher.Shell.SessionEnd.Note(false); endingAt = -1;
                try { Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--tray") { UseShellExecute = false }); } catch { }
                for (int i = 0; i < 20 && !MainRunning(); i++) stop.WaitOne(500);
                continue; // if it didn't start, the next round puts Windows back
            }
            if (!SC2Switcher.Shell.GoneRule.PutBack(false, flag, noted, now - goneSince, endingAt < 0 ? -1 : now - endingAt)) { stop.WaitOne(250); continue; }
            SC2Switcher.Shell.SessionEnd.Note(false); // a shutdown that was cancelled
            if (SC2Switcher.Shell.WindowsParts.Pending) Program.Trace("helper: the switcher is gone and Windows isn't closing: putting Windows back");
            // The app is gone (exited, crashed or was killed). If it had hidden the taskbar for shell mode, bring it back.
            try { SC2Switcher.Shell.WindowsParts.PutBack(); } catch { }
            try { SC2Switcher.Shell.ShellMode.RestoreIfLeftHidden(); SC2Switcher.Native.PointerHider.RestoreIfLeftHidden(); } catch { }
            // It crashed in game mode: back to game mode, instead of the desktop until you press Home.
            bool crashed = MainCrashed();
            if (crashed) Program.Trace("helper: the switcher crashed");
            if (SC2Switcher.Shell.GoneRule.AfterCrash(crashed, Config.Load().ShellMode, SetupRuns(), restartedAt < 0 ? -1 : Environment.TickCount64 - restartedAt))
            {
                Program.Trace("helper: starting it again");
                restartedAt = Environment.TickCount64;
                try { Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--tray") { UseShellExecute = false }); } catch { }
                for (int i = 0; i < 20 && !MainRunning(); i++) stop.WaitOne(500);
                continue;
            }
            // With "Home button reopens the app" off, the helper is only there for game mode: Windows is back, so it's done.
            if (!Config.Load().HomeReopensApp) return 0;

            var devices = new List<Hid.Device>();
            try
            {
                foreach (var info in Hid.Enumerate(TritonDevice.IsSteamController).Where(TritonDevice.IsCandidate))
                    try { devices.Add(new Hid.Device(info)); } catch { }
                if (devices.Count == 0)
                {
                    // No Steam Controller: watch the other controllers (Xbox Guide, PS button, Home) for a few seconds at a time.
                    if (OtherControllersOn() && WaitOtherHome(stop))
                    {
                        try { Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false }); } catch { }
                        for (int i = 0; i < 20 && !MainRunning(); i++) stop.WaitOne(500);
                    }
                    else stop.WaitOne(2000);
                    continue;
                }

                // A Steam Controller's puck is there also when the controller is off, so the other controllers are watched as well.
                if (WaitForHomeRelease(devices, stop, OtherControllersOn()))
                {
                    try { Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false }); } catch { }
                    // Give the app time to start before watching again.
                    for (int i = 0; i < 20 && !MainRunning(); i++) stop.WaitOne(500);
                }
            }
            finally { foreach (var d in devices) d.Dispose(); }
        }
        return 0;
    }

    /// <summary>Reads controller reports until Home is pressed and released. False if stopped, the app started, or the device went away.</summary>
    static bool WaitForHomeRelease(List<Hid.Device> devices, WaitHandle stop, bool others)
    {
        using var done = new ManualResetEvent(false);
        var other = others ? Task.Run(() => WatchOthers(stop, done)) : Task.FromResult(false);
        try { return WaitForSteamHome(devices, stop, other); }
        finally { done.Set(); try { other.Wait(); } catch { } }
    }

    /// <summary>True once Home was pressed on a controller that isn't a Steam Controller.</summary>
    static bool WatchOthers(WaitHandle stop, WaitHandle done)
    {
        while (!done.WaitOne(0) && !stop.WaitOne(0))
        {
            try { if (WaitOtherHome(stop, done)) return true; } catch { }
            done.WaitOne(500);
        }
        return false;
    }

    static bool WaitForSteamHome(List<Hid.Device> devices, WaitHandle stop, Task<bool> other)
    {
        var buf = new byte[128];
        bool homeDown = false;
        long lastAppCheck = Environment.TickCount64;
        while (!stop.WaitOne(0))
        {
            if (other is { IsCompletedSuccessfully: true, Result: true }) return true;
            foreach (var d in devices.ToList())
            {
                int n;
                try { n = d.Read(buf, devices.Count == 1 ? 250 : 40); }
                catch { return false; } // unplugged or restarted: rescan
                if (n > 0 && TritonState.TryParse(buf.AsSpan(0, n), out var s))
                {
                    bool home = s.Has(TritonButtons.Steam);
                    if (home) homeDown = true;
                    else if (homeDown) return true; // launch on release, so the new app doesn't see the press as a tap
                }
            }
            if (Environment.TickCount64 - lastAppCheck > 1500)
            {
                lastAppCheck = Environment.TickCount64;
                if (MainRunning()) return false;
            }
        }
        return false;
    }

    static bool OtherControllersOn() { try { return Config.Load().OtherControllers; } catch { return true; } }

    static bool WaitOtherHome(WaitHandle stop, WaitHandle? done = null)
    {
        var hid = Pads.OpenNew(_ => false);
        var xin = Enumerable.Range(0, 4).Where(i => XInputPad.Present((uint)i)).Select(i => new XInputPad(i)).ToList();
        var all = hid.Concat<IPad>(xin).ToList();
        if (all.Count == 0) { foreach (var p in all) p.Dispose(); return false; }
        bool down = false, fire = false;
        void On(IPad p, TritonState s) { if (s.Has(TritonButtons.Steam)) down = true; else if (down) fire = true; }
        try
        {
            foreach (var p in all) { p.StateReceived += On; p.Start(); }
            long end = Environment.TickCount64 + 4000;
            while (!fire && Environment.TickCount64 < end && !stop.WaitOne(8) && done?.WaitOne(0) != true)
                foreach (var p in xin) p.Poll();
        }
        finally { foreach (var p in all) p.Dispose(); }
        return fire && !MainRunning();
    }

    // ---- how the switcher ended: it leaves its process number, and the helper keeps hold of that process to read its exit code afterwards
    static string PidFile => Path.Combine(Config.Dir, "running.txt");
    public static void MainStarts() { try { Directory.CreateDirectory(Config.Dir); File.WriteAllText(PidFile, Environment.ProcessId.ToString()); } catch { } }
    /// <summary>It's closing because you asked: whatever goes wrong from here on is no reason to start it again.</summary>
    public static void MainCloses() { try { File.Delete(PidFile); } catch { } }

    static IntPtr _main;
    static void FollowMain()
    {
        if (_main != IntPtr.Zero && WaitForSingleObject(_main, 0) != 0) return; // still the one we follow
        LetGo();
        try { if (int.TryParse(File.ReadAllText(PidFile), out int pid)) _main = OpenProcess(0x00101000 /* SYNCHRONIZE, QUERY_LIMITED_INFORMATION */, false, pid); } catch { }
    }
    static void LetGo() { if (_main != IntPtr.Zero) CloseHandle(_main); _main = IntPtr.Zero; }

    /// <summary>Did the switcher that is gone now break down? Answers once.</summary>
    static bool MainCrashed()
    {
        if (_main == IntPtr.Zero) return false;
        bool crashed = File.Exists(PidFile) && GetExitCodeProcess(_main, out uint code) && SC2Switcher.Shell.GoneRule.IsCrash(code);
        LetGo();
        return crashed;
    }

    static bool SetupRuns()
    {
        bool any = false;
        foreach (var p in Process.GetProcesses()) using (p) try { any |= p.ProcessName.StartsWith("SwitcherOS-Setup", StringComparison.OrdinalIgnoreCase); } catch { }
        return any;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr h, out uint code);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    public static bool MainRunning() => Mutex.TryOpenExisting(MainMutex, out var m) && Dispose(m);
    static bool Dispose(Mutex m) { m.Dispose(); return true; }

    /// <summary>Starts the watcher if it isn't running yet.</summary>
    public static void Ensure()
    {
        if (Mutex.TryOpenExisting(WatcherMutex, out var m)) { m.Dispose(); return; }
        try { Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--watch") { UseShellExecute = false, CreateNoWindow = true }); } catch { }
    }

    /// <summary>Tells a running watcher to exit.</summary>
    public static void StopRunning()
    {
        if (EventWaitHandle.TryOpenExisting(StopEvent, out var e)) { e.Set(); e.Dispose(); }
    }
}

