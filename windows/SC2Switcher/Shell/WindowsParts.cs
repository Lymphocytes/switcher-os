using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace SC2Switcher.Shell;

/// <summary>
/// Game mode turns off the parts of Windows that Switcher OS replaces or that only cost memory behind a game, and
/// leaving game mode puts every one of them back. Nothing here is permanent: services are stopped, never disabled,
/// so a plain restart of the PC brings them all back even if Switcher OS is gone. See <see cref="PartsJournal"/>.
/// </summary>
internal static class WindowsParts
{
    const string Replaced = "Replaced by Switcher OS", Extras = "Running in the background";

    /// <summary>Everything game mode may turn off. Nothing else is ever touched.</summary>
    public static readonly Part[] All =
    {
        new("explorer", "explorer", "", "Windows desktop, taskbar and Start menu", "Home, the controller menu and Files do this job in game mode", Replaced),
        new("start", "process", "StartMenuExperienceHost", "Start menu", "Kept in memory by Windows even while the taskbar is hidden", Replaced),
        new("searchui", "process", "SearchHost;SearchApp", "Windows search box", "Search on Home does this job", Replaced),
        new("widgets", "process", "Widgets;WidgetService", "Widgets and news feed", "Weather and news are on Home", Replaced),
        new("index", "service", "WSearch", "File indexing", "Reads your disks in the background to speed up Windows' own search", Replaced),
        new("settings", "process", "SystemSettings", "Windows Settings left in memory", "Windows keeps its Settings app asleep in memory after you close it", Replaced),
        new("phone", "process", "PhoneExperienceHost;CrossDeviceService;YourPhoneAppProxy", "Phone Link", "Waits in the background for your phone. Afterwards it starts again when you open it or sign in", Extras),
        new("android", "process", "WsaClient;WsaService;vmmemWSA", "Android system", "The Android subsystem, when it was left running", Extras, Back: "\"%LOCALAPPDATA%\\Microsoft\\WindowsApps\\WsaClient.exe\" /launch wsa://system", Default: false),
        new("onedrive", "process", "OneDrive", "OneDrive sync", "Uploads and downloads files while you play", Extras, Back: "\"%LOCALAPPDATA%\\Microsoft\\OneDrive\\OneDrive.exe\" /background"),
        new("teams", "process", "ms-teams;msteams", "Microsoft Teams", "Waits in the background for calls and chats", Extras),
        new("copilot", "process", "Copilot;M365Copilot", "Copilot", "Stays in memory after sign-in", Extras),
        new("telemetry", "service", "DiagTrack", "Usage reports to Microsoft", "Collects and sends diagnostic data in the background", Extras),
        new("compat", "service", "PcaSvc", "Program Compatibility Assistant", "Watches every program you start for old-software problems", Extras),
        new("maps", "service", "MapsBroker", "Offline maps updates", "Downloads map data in the background", Extras),
        new("print", "service", "Spooler", "Printing", "Printers aren't used from game mode", Extras),
        new("fax", "service", "Fax", "Fax", "", Extras),
    };

    /// <summary>Never stopped, whatever a settings file says: games, anti-cheat, the Store and Xbox apps, sound, network,
    /// security, drivers and the controller need them.</summary>
    static readonly HashSet<string> Keep = new(StringComparer.OrdinalIgnoreCase)
    {
        "Audiosrv", "AudioEndpointBuilder", "BFE", "mpssvc", "WinDefend", "wscsvc", "SecurityHealthService", "Sense", "WdNisSvc", "Dhcp", "Dnscache", "NlaSvc", "nsi", "netprofm",
        "WlanSvc", "Wcmsvc", "bthserv", "BTAGService", "BthAvctpSvc", "XblAuthManager", "XblGameSave", "XboxNetApiSvc", "XboxGipSvc", "GamingServices", "GamingServicesNet", "GameInputSvc",
        "InstallService", "ClipSVC", "AppXSvc", "wuauserv", "UsoSvc", "BITS", "DoSvc", "LicenseManager", "TokenBroker", "wlidsvc", "StateRepository", "camsvc",
        "vgc", "vgk", "EasyAntiCheat", "EasyAntiCheat_EOS", "BEService", "BEDaisy", "FACEIT", "ESEADriver2", "PnkBstrA", "Steam Client Service", "HidHide", "ViGEmBus",
        "EventLog", "Schedule", "RpcSs", "RpcEptMapper", "DcomLaunch", "LSM", "Power", "PlugPlay", "DeviceInstall", "DsmSvc", "ProfSvc", "UserManager", "CoreMessagingRegistrar",
        "SystemEventsBroker", "BrokerInfrastructure", "TimeBrokerSvc", "CryptSvc", "KeyIso", "SamSs", "VaultSvc", "gpsvc", "Winmgmt", "WpnService", "TextInputManagementService", "TabletInputService",
        "hidserv", "DisplayEnhancementService", "NVDisplay.ContainerLocalSystem", "AMD External Events Utility", "W32Time", "Themes", "FontCache", "ShellHWDetection", "StorSvc", "SysMain",
    };

    static string JournalPath => Path.Combine(Config.Dir, "windows-parts.json");
    static PartsJournal? _journal;
    static readonly object Gate = new();
    static System.Threading.Timer? _again;
    static DateTime _stamp;
    static DateTime FileTime => File.Exists(JournalPath) ? File.GetLastWriteTimeUtc(JournalPath) : DateTime.MinValue;

    /// <summary>The notes as they are on disk now: the switcher and its --watch helper both change them, so a copy in memory can be out of date.</summary>
    static PartsJournal Journal
    {
        get
        {
            lock (Gate)
            {
                var now = FileTime;
                if (_journal == null || now != _stamp) { _journal = new PartsJournal(JournalPath, new Os(), Program.Trace); _stamp = now; }
                return _journal;
            }
        }
    }

    static readonly object Ops = new();
    static int _round;

    /// <summary>Changes the notes: one change at a time, and the copy that made the change is the one kept. (While it runs, Settings may
    /// read the half-written file through <see cref="Journal"/>; that copy must never be the one that is saved next.)</summary>
    static void Change(Action<PartsJournal> what)
    {
        lock (Ops)
        {
            var j = Journal;
            try { what(j); }
            finally { lock (Gate) { _journal = j; _stamp = FileTime; } }
        }
    }

    /// <summary>True while something is turned off (also after a crash, read from the notes on disk).</summary>
    public static bool Pending => (File.Exists(JournalPath) || File.Exists(JournalPath + ".bak")) && Journal.Pending;
    public static bool IsOff(string id) => Journal.IsOff(id);

    /// <summary>Parts with Default false are only turned off when you switch them on yourself (kept as "+id").</summary>
    public static bool Chosen(Config cfg, Part p) => p.Default ? !Config.Has(cfg.WindowsPartsKeep, p.Id) : Config.Has(cfg.WindowsPartsKeep, "+" + p.Id);
    static IEnumerable<Part> Chosen(Config cfg) => All.Where(p => Chosen(cfg, p));

    /// <summary>Game mode is on: turn the chosen parts off, in the background, and keep them off.</summary>
    public static void GameModeOn(Config cfg, int delayMs = 4000)
    {
        if (!cfg.WindowsPartsOff || Simulator.Running) return;
        Watcher.Ensure(); // the helper that brings Windows back if the switcher dies
        _again?.Dispose();
        bool first = true; int round = ++_round, pass = 0;
        _again = new System.Threading.Timer(_ =>
        {
            try
            {
                if (first) EnsureRestoreTask(); // before anything goes off; here and not in the caller, so Home doesn't wait for it
                Change(j =>
                {
                    if (round != _round || !cfg.ShellMode || !cfg.WindowsPartsOff) return;
                    // Later rounds only stop services that came back, and the desktop once Home is in front again. Programs you opened stay open.
                    bool all = first, home = HomeInFront(); first = false;
                    // Some of Windows' background programs (Phone Link above all) only start a while after sign-in, after the first pass.
                    // The second pass, a minute in, takes those too, but only while Home is in front and no Store app is open, so nothing you opened goes.
                    bool late = ++pass == 2 && home && !StoreAppOpen();
                    if (late) Program.Trace("parts: second look for programs that started late");
                    j.TurnOff(Chosen(cfg).Where(p => all || p.Kind == "service" || (home && p.Kind == "explorer") || (late && p.Kind == "process")).Where(p => !KeptOn(p) && !(p.Kind == "explorer" && StoreAppOpen())).ToList());
                });
            }
            catch (Exception e) { Program.Trace("parts: " + e.Message); }
            finally { if (pass == 1) try { _again?.Change(60_000, 120_000); } catch { } }
        }, null, delayMs, 120_000);
    }

    /// <summary>Game mode is off (or the app is closing): everything comes back.</summary>
    public static void PutBack()
    {
        _again?.Dispose(); _again = null; _round++;
        if (SessionEnd.Now) { Program.Trace("parts: Windows is closing, nothing is put back"); return; }
        try { if (Pending) Change(j => j.PutBack(null, () => SessionEnd.Now)); } catch (Exception e) { Program.Trace("parts: " + e.Message); }
        // Start-up apps the starter held back at sign-in because game mode turns them off: they start now.
        try
        {
            var held = Path.Combine(Config.Dir, "startup-held.txt");
            if (!File.Exists(held)) return;
            foreach (var cmd in File.ReadAllLines(held).Where(l => l.Trim().Length > 0)) Unelevated.Start(cmd);
            File.Delete(held);
        }
        catch (Exception e) { Program.Trace("parts: " + e.Message); }
    }

    /// <summary>The Windows desktop for a moment (the "Windows desktop" tile): only the desktop comes back, the rest stays off.</summary>
    public static void DesktopBack()
    {
        _again?.Dispose(); _again = null; _round++;
        try { if (Pending) Change(j => j.PutBack(p => p.Kind is "explorer")); } catch (Exception e) { Program.Trace("parts: " + e.Message); }
    }

    /// <summary>Store and Xbox apps and Windows' own pages only open while the desktop runs. It comes back for them (hidden, like always
    /// in game mode) and goes away again once Home has been in front for a while. True when the desktop is there.</summary>
    public static bool DesktopFor(string target)
    {
        if (Explorer.TrayThere) return true;
        Program.Trace("parts: the desktop comes back for " + target);
        try { if (Pending) Change(j => j.PutBack(p => p.Kind is "explorer")); } catch (Exception e) { Program.Trace("parts: " + e.Message); }
        if (!Explorer.TrayThere) Explorer.Start(Explorer.ShellValue);
        ShellMode.LastLaunch = Environment.TickCount64;
        return Explorer.TrayThere;
    }

    /// <summary>Can this only be opened with the desktop running? Store apps, ms-...: pages, and links that belong to a Store app.</summary>
    public static bool NeedsDesktop(string target)
    {
        if (target.Contains('!')) return true;
        if (target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)) return false;
        if (target.Length > 2 && target[1] == ':' && (target[2] == '\\' || target[2] == '/')) return false;
        if (target.StartsWith("\\\\")) return false;
        int colon = target.IndexOf(':');
        if (colon < 2) return false;
        var scheme = target[..colon];
        if (scheme.StartsWith("ms-", StringComparison.OrdinalIgnoreCase)) return true;
        try
        {
            string? progId = null;
            using (var uc = Registry.CurrentUser.OpenSubKey($@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\{scheme}\UserChoice")) progId = uc?.GetValue("ProgId") as string;
            foreach (var id in new[] { progId, scheme })
            {
                if (string.IsNullOrEmpty(id)) continue;
                using var cmd = Registry.ClassesRoot.OpenSubKey(id + @"\shell\open\command");
                if (cmd?.GetValue("") is string c && c.Length > 0) return false;
            }
        }
        catch { }
        return true;
    }

    /// <summary>Home (or another switcher screen) is in front and nothing was opened in the last minute and a half.</summary>
    static bool HomeInFront()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out uint pid);
        return pid == (uint)Environment.ProcessId && Environment.TickCount64 - ShellMode.LastLaunch > 90_000;
    }

    /// <summary>A Store app, Store game or Windows Settings has a window open, also behind Home or minimized. Those only live while the desktop
    /// runs: Windows ends them with it, so the desktop stays until they're closed. (Ones Windows keeps asleep out of sight are "cloaked".)</summary>
    static bool StoreAppOpen()
    {
        bool open = false;
        var name = new System.Text.StringBuilder(64);
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h)) return true;
            name.Clear(); GetClassName(h, name, name.Capacity);
            if (name.ToString() != "ApplicationFrameWindow" || (DwmGetWindowAttribute(h, 14, out int cloaked, 4) == 0 && cloaked != 0)) return true;
            open = true; return false;
        }, IntPtr.Zero);
        return open;
    }

    const string RestoreTask = "SC2 Switcher put Windows back";

    /// <summary>A task that runs "--restore" as administrator. It has no schedule: the starter, which has no admin rights, runs it when
    /// the switcher is gone for good, so services come back too. Made from XML, since schtasks' own dates depend on the PC's language.</summary>
    static void EnsureRestoreTask()
    {
        try
        {
            var marker = Path.Combine(Config.Dir, "restore-task.txt"); var exe = Environment.ProcessPath!;
            if (File.Exists(marker) && File.ReadAllText(marker) == exe) return;
            var sid = System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
            var xml = Path.Combine(Config.Dir, "restore-task.xml");
            File.WriteAllText(xml, $"""
                <?xml version="1.0" encoding="UTF-16"?>
                <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
                  <RegistrationInfo><Description>Switcher OS runs this when it stopped working in game mode: it puts every part of Windows back.</Description></RegistrationInfo>
                  <Principals><Principal id="Author"><UserId>{sid}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
                  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><AllowStartOnDemand>true</AllowStartOnDemand><ExecutionTimeLimit>PT10M</ExecutionTimeLimit></Settings>
                  <Actions Context="Author"><Exec><Command>{System.Security.SecurityElement.Escape(exe)}</Command><Arguments>--restore</Arguments></Exec></Actions>
                </Task>
                """, System.Text.Encoding.Unicode);
            using var p = Process.Start(new ProcessStartInfo("schtasks.exe", $"/create /f /tn \"{RestoreTask}\" /xml \"{xml}\"") { CreateNoWindow = true, UseShellExecute = false });
            bool made = p!.WaitForExit(15000) && p.ExitCode == 0;
            File.Delete(xml);
            if (made) File.WriteAllText(marker, exe); else Program.Trace("parts: the put-back task couldn't be made" + (p.HasExited ? " (" + p.ExitCode + ")" : ""));
        }
        catch (Exception e) { Program.Trace("parts: " + e.Message); }
    }

    /// <summary>One part switched in Settings.</summary>
    public static void Set(Config cfg, Part p, bool off)
    {
        if (p.Default) Config.SetIn(cfg.WindowsPartsKeep, p.Id, !off); else Config.SetIn(cfg.WindowsPartsKeep, "+" + p.Id, off);
        cfg.Save();
        if (!cfg.ShellMode || !cfg.WindowsPartsOff) return;
        Task.Run(() => Change(j => { if (off) { if (!KeptOn(p)) j.TurnOff(new[] { p }); } else j.PutBack(x => x.Id == p.Id); })).ContinueWith(_ => StartSkippedDesktop(cfg));
    }

    static bool _skipSet;
    /// <summary>The restart was cancelled: the setting goes back to nothing, as it was, while the desktop runs.</summary>
    public static void KeepDesktopNextTime()
    {
        if (!_skipSet) return;
        _skipSet = false;
        if (Explorer.TrayThere) Explorer.NoStandIn();
    }

    /// <summary>Windows is closing: the next sign-in goes straight to Home, also if the desktop happens to be back for a Store app.</summary>
    public static void SkipDesktopNextTime(Config cfg)
    {
        if (NextSignInRule.SkipDesktop(cfg.ShellMode, cfg.WindowsPartsOff, Chosen(cfg, All.First(p => p.Kind == "explorer")), Explorer.ShellValue)) { _skipSet = true; Explorer.StandIn(); Program.Trace("parts: the next sign-in goes straight to Home"); }
    }

    public static void SetAll(Config cfg, bool off)
    {
        cfg.WindowsPartsOff = off; cfg.Save();
        if (off && cfg.ShellMode) GameModeOn(cfg, 200); else Task.Run(() => { PutBack(); StartSkippedDesktop(cfg); });
    }

    /// <summary>Starts the Windows desktop if this sign-in skipped it although game mode shouldn't turn it off (see <see cref="DesktopRule"/>).</summary>
    public static void StartSkippedDesktop(Config cfg)
    {
        try
        {
            bool Missing() => DesktopRule.BringBack(cfg.ShellMode, Explorer.ShellValue?.Contains("SwitcherSignal", StringComparison.OrdinalIgnoreCase) == true, cfg.WindowsPartsOff, Chosen(cfg, All.First(p => p.Kind == "explorer")));
            if (Missing()) Change(_ => { if (Missing()) Program.Trace("parts: this sign-in started without the desktop, starting it: " + Explorer.Start(null)); });
        }
        catch (Exception e) { Program.Trace("parts: " + e.Message); }
    }

    static readonly HashSet<string> Told = new();

    /// <summary>A service that Windows won't stop is left on: never noted as turned off, and said once in the log. It's looked at again
    /// each round without a word, since one that was only just starting can be stopped a moment later.</summary>
    static bool KeptOn(Part p)
    {
        if (p.Kind != "service" || !Services.Refuses(p.Target)) return false;
        lock (Told) if (Told.Add(p.Id)) Program.Trace($"parts: {p.Id} left on, Windows won't stop it");
        return true;
    }

    /// <summary>How a part is right now, for Settings.</summary>
    public static string State(Part p)
    {
        if (IsOff(p.Id)) return "Off in game mode";
        if (p.Kind == "service" && Services.Refuses(p.Target)) return "Windows keeps this on";
        return new Os().Read(p) == null ? "Not running" : "Running";
    }

    // ------------------------------------------------------------------ Windows

    sealed class Os : IPartsOs
    {
        public string? Read(Part p) => p.Kind switch
        {
            "service" => Keep.Contains(p.Target) ? null : Services.Running(p.Target) ? "running" : null,
            "process" => Procs(p).Count > 0 ? "running" : null,
            "explorer" => Explorer.TrayThere ? "shell;" + (Explorer.ShellValue ?? "") : null,
            "reg" => RegPart.Read(p),
            _ => null,
        };

        public bool Off(Part p, string was) => p.Kind switch
        {
            "service" => !Keep.Contains(p.Target) && Services.Stop(p.Target),
            "process" => Close(p),
            "explorer" => Explorer.Stop(),
            "reg" => RegPart.Set(p),
            _ => false,
        };

        public bool Back(Part p, string was) => p.Kind switch
        {
            "service" => Services.Start(p.Target),
            "process" => Relaunch(p),
            "explorer" => Explorer.Start(was.Length > 6 ? was[6..] : null),
            "reg" => RegPart.Restore(p, was),
            _ => true,
        };

        static List<Process> Procs(Part p)
        {
            int session = Process.GetCurrentProcess().SessionId;
            var l = new List<Process>();
            foreach (var name in p.Target.Split(';'))
                foreach (var pr in Process.GetProcessesByName(name))
                    if (pr.SessionId == session) l.Add(pr); else pr.Dispose();
            return l;
        }

        static bool Close(Part p)
        {
            // Windows Settings that you have open stays open; only the copy Windows keeps asleep in memory goes. (Its window belongs to another program, so asleep or not is the only sign.)
            if (p.Id == "settings" && Procs(p).Any(x => { try { return !x.Threads.Cast<ProcessThread>().All(t => t.ThreadState == System.Diagnostics.ThreadState.Wait && t.WaitReason == ThreadWaitReason.Suspended); } catch { return true; } })) return false;
            if (p.Id == "android")
            {
                var wsa = Environment.ExpandEnvironmentVariables(@"%LOCALAPPDATA%\Microsoft\WindowsApps\WsaClient.exe");
                if (File.Exists(wsa) && Unelevated.Start("\"" + wsa + "\" /shutdown"))
                {
                    for (int i = 0; i < 80 && Procs(p).Count > 0; i++) Thread.Sleep(250);
                    return true; // asked: it can take longer than this, and must stay noted so it comes back later
                }
                return Procs(p).Count == 0;
            }
            foreach (var pr in Procs(p))
                try { if (!pr.CloseMainWindow() || !pr.WaitForExit(1500)) { pr.Kill(); pr.WaitForExit(3000); } }
                catch { }
                finally { pr.Dispose(); }
            return Procs(p).Count == 0;
        }

        /// <summary>Programs with a start command are started again as you. The others belong to the desktop and return with it.</summary>
        static bool Relaunch(Part p)
        {
            if (Procs(p).Count > 0) return true;
            if (string.IsNullOrEmpty(p.Back)) { Program.Trace($"parts: {p.Id} starts again by itself when it's opened or at the next sign-in"); return true; }
            var cmd = Environment.ExpandEnvironmentVariables(p.Back);
            return !File.Exists(Unelevated.ExeOf(cmd)) || Unelevated.Start(cmd);
        }
    }

    static class RegPart
    {
        // Target: HKCU\path|name|dword|1   Was: "absent", "dword:5" or "sz:text"
        static (RegistryKey root, string path, string name, string kind, string value) Parse(Part p)
        {
            var a = p.Target.Split('|');
            var root = a[0].StartsWith("HKLM") ? Registry.LocalMachine : Registry.CurrentUser;
            return (root, a[0][(a[0].IndexOf('\\') + 1)..], a[1], a[2], a[3]);
        }
        static string Now(RegistryKey root, string path, string name)
        {
            using var k = root.OpenSubKey(path);
            var v = k?.GetValue(name);
            return v == null ? "absent" : v is int i ? "dword:" + i : "sz:" + v;
        }
        public static string? Read(Part p) { var (r, path, name, kind, value) = Parse(p); var now = Now(r, path, name); return now == kind + ":" + value ? null : now; }
        public static bool Set(Part p) { var (r, path, name, kind, value) = Parse(p); using var k = r.CreateSubKey(path); Write(k, name, kind + ":" + value); return true; }
        public static bool Restore(Part p, string was)
        {
            var (r, path, name, _, _) = Parse(p);
            using var k = r.CreateSubKey(path);
            if (was == "absent") k.DeleteValue(name, false); else Write(k, name, was);
            return true;
        }
        static void Write(RegistryKey k, string name, string v)
        {
            if (v.StartsWith("dword:")) k.SetValue(name, int.Parse(v[6..]), RegistryValueKind.DWord); else k.SetValue(name, v[(v.IndexOf(':') + 1)..], RegistryValueKind.String);
        }
    }

    /// <summary>The Windows desktop itself. It is asked to close the polite way (the same message its own hidden "Exit Explorer" uses),
    /// so Windows doesn't restart it, and it's started again as you, never as administrator.</summary>
    internal static class Explorer
    {
        const string WinlogonKey = @"Software\Microsoft\Windows NT\CurrentVersion\Winlogon";
        public static bool TrayThere => FindWindow("Shell_TrayWnd", null) != IntPtr.Zero;
        public static string? ShellValue { get { using var k = Registry.CurrentUser.OpenSubKey(WinlogonKey); return k?.GetValue("Shell") as string; } }
        static string Stub => Path.Combine(AppContext.BaseDirectory, "SwitcherSignal.exe");
        public static string StubCommand => "\"" + Stub + "\" shell";

        static void SetShellValue(string? v)
        {
            using var k = Registry.CurrentUser.CreateSubKey(WinlogonKey);
            if (string.IsNullOrEmpty(v)) k.DeleteValue("Shell", false); else k.SetValue("Shell", v, RegistryValueKind.String);
        }

        /// <summary>The next sign-in starts our starter instead of the desktop. Nothing changes now.</summary>
        public static void StandIn() { if (File.Exists(Stub)) SetShellValue(StubCommand); }
        public static void NoStandIn() => SetShellValue(null);
        /// <summary>The desktop is back to stay: the next sign-in starts it as usual. Not while Windows is closing, and never another program's setting.</summary>
        public static void ForgetStandIn()
        {
            try { if (!SessionEnd.Now && ShellValue?.Contains("SwitcherSignal", StringComparison.OrdinalIgnoreCase) == true) NoStandIn(); }
            catch (Exception e) { Program.Trace("parts: " + e.Message); }
        }

        public static bool Stop()
        {
            if (!File.Exists(Stub)) { Program.Trace("parts: no SwitcherSignal.exe, the desktop stays"); return false; }
            // The starter must be running first: it starts apps as you while the desktop is away, and brings the desktop back if the switcher dies.
            if (!StubRunning()) { ShellMode.LaunchAs(Stub, "shell --keep"); for (int i = 0; i < 40 && !StubRunning(); i++) Thread.Sleep(150); }
            if (!StubRunning()) { Program.Trace("parts: the starter didn't start, the desktop stays"); return false; }
            var before = ShellValue;
            SetShellValue(StubCommand); // next sign-in goes straight to the switches, not the desktop
            var tray = FindWindow("Shell_TrayWnd", null);
            if (tray != IntPtr.Zero) PostMessage(tray, 0x5B4, IntPtr.Zero, IntPtr.Zero);
            for (int i = 0; i < 50 && TrayThere; i++) Thread.Sleep(100);
            if (TrayThere) { SetShellValue(before); return false; }
            // File Explorer windows and helpers left behind in memory go too; Files in Switcher OS does that job.
            int session = Process.GetCurrentProcess().SessionId;
            foreach (var p in Process.GetProcessesByName("explorer"))
                try { if (p.SessionId == session) p.Kill(); } catch { } finally { p.Dispose(); }
            return true;
        }

        public static bool Start(string? shellValueBefore)
        {
            if (SessionEnd.Now) return false; // the "Shell" setting must survive a restart
            // Explorer only becomes the desktop when Windows' "Shell" setting doesn't name another program at that moment.
            SetShellValue(string.IsNullOrEmpty(shellValueBefore) || shellValueBefore.Contains("SwitcherSignal", StringComparison.OrdinalIgnoreCase) ? null : shellValueBefore);
            if (TrayThere) return true;
            Unelevated.Start("\"" + Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe") + "\"");
            for (int i = 0; i < 100 && !TrayThere; i++) Thread.Sleep(100);
            return TrayThere;
        }

        static bool StubRunning() { try { return Directory.GetFiles(@"\\.\pipe\", "SC2SwitcherLaunch").Length > 0; } catch { return false; } }
    }

    static class Services
    {
        public static bool Running(string name) => Query(name) is 4 or 2; // a service that is still starting counts too

        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> SaidNo = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>On, and Windows doesn't let it be stopped (or refused when asked, because something else needs it).</summary>
        public static bool Refuses(string name) => Status(name) is { dwCurrentState: 4 or 2 } st && (SaidNo.ContainsKey(name) || (st.dwControlsAccepted & 1) == 0);

        static int Query(string name) => Status(name).dwCurrentState;

        static SERVICE_STATUS Status(string name)
        {
            var scm = OpenSCManager(null, null, 0x0001);
            if (scm == IntPtr.Zero) return default;
            var s = OpenService(scm, name, 0x0004);
            try { return s != IntPtr.Zero && QueryServiceStatus(s, out var st) ? st : default; }
            finally { if (s != IntPtr.Zero) CloseServiceHandle(s); CloseServiceHandle(scm); }
        }

        public static bool Stop(string name)
        {
            var scm = OpenSCManager(null, null, 0x0001);
            if (scm == IntPtr.Zero) return false;
            var s = OpenService(scm, name, 0x0004 | 0x0020);
            try
            {
                if (s == IntPtr.Zero) return false;
                // Refused when other running services depend on it: then it stays on.
                if (!ControlService(s, 1, out _)) { SaidNo[name] = true; return false; }
                for (int i = 0; i < 60; i++) { if (QueryServiceStatus(s, out var st) && st.dwCurrentState == 1) return true; Thread.Sleep(100); }
                return false;
            }
            finally { if (s != IntPtr.Zero) CloseServiceHandle(s); CloseServiceHandle(scm); }
        }

        public static bool Start(string name)
        {
            var scm = OpenSCManager(null, null, 0x0001);
            if (scm == IntPtr.Zero) return false;
            var s = OpenService(scm, name, 0x0004 | 0x0010);
            try
            {
                if (s == IntPtr.Zero) return true;                   // uninstalled meanwhile: nothing to put back
                if (QueryServiceStatus(s, out var st) && st.dwCurrentState is 4 or 2) return true;
                if (StartService(s, 0, IntPtr.Zero)) return true;
                int err = Marshal.GetLastWin32Error();
                return err is 1056 or 1058;                          // already running, or you disabled it meanwhile
            }
            finally { if (s != IntPtr.Zero) CloseServiceHandle(s); CloseServiceHandle(scm); }
        }

        [StructLayout(LayoutKind.Sequential)] struct SERVICE_STATUS { public int dwServiceType, dwCurrentState, dwControlsAccepted, dwWin32ExitCode, dwServiceSpecificExitCode, dwCheckPoint, dwWaitHint; }
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenSCManager(string? machine, string? db, int access);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenService(IntPtr scm, string name, int access);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool QueryServiceStatus(IntPtr s, out SERVICE_STATUS st);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool ControlService(IntPtr s, int control, out SERVICE_STATUS st);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool StartService(IntPtr s, int argc, IntPtr argv);
        [DllImport("advapi32.dll")] static extern bool CloseServiceHandle(IntPtr h);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string? title);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int max);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
}

/// <summary>
/// Starts a program as you, not as administrator, without needing the Windows desktop: through the starter's launch
/// service when it's there, otherwise with the sign-in session's own normal token (borrowed from sihost.exe).
/// </summary>
internal static class Unelevated
{
    public static string ExeOf(string cmd) => cmd.StartsWith('"') ? cmd[1..Math.Max(1, cmd.IndexOf('"', 1))] : cmd.Split(' ')[0];

    /// <summary>A program, file or link with its arguments. Quotes can't be part of a path or link, so they can't end the quoted part early.</summary>
    public static bool Start(string target, string args, string? dir) => Start("\"" + target.Replace("\"", "") + "\"" + (string.IsNullOrEmpty(args) ? "" : " " + args), dir);

    public static bool Start(string commandLine, string? dir = null)
    {
        try
        {
            if (Directory.GetFiles(@"\\.\pipe\", "SC2SwitcherLaunch").Length > 0)
            {
                using var pipe = new System.IO.Pipes.NamedPipeClientStream(".", "SC2SwitcherLaunch", System.IO.Pipes.PipeDirection.Out);
                pipe.Connect(300);
                using var w = new StreamWriter(pipe, new System.Text.UTF8Encoding(false));
                var exe = ExeOf(commandLine);
                var args = commandLine.Length > exe.Length + 2 ? commandLine[(commandLine.StartsWith('"') ? exe.Length + 2 : exe.Length)..].Trim() : "";
                w.WriteLine(exe + "\t" + args + "\t" + (dir ?? ""));
                w.Flush();
                return true;
            }
        }
        catch { }
        // Files and links aren't programs: "start" opens them with whatever program they belong to.
        var what = ExeOf(commandLine);
        bool program = !what.Contains("://") && (what.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || what.EndsWith(".com", StringComparison.OrdinalIgnoreCase));
        if (!program) commandLine = "\"" + Path.Combine(Environment.SystemDirectory, "cmd.exe") + "\" /c start \"\" " + commandLine;
        return WithSessionToken(commandLine, dir);
    }

    static bool WithSessionToken(string commandLine, string? dir)
    {
        int session = Process.GetCurrentProcess().SessionId;
        foreach (var name in new[] { "sihost", "explorer", "ctfmon", "RuntimeBroker" })
            foreach (var p in Process.GetProcessesByName(name))
            {
                IntPtr proc = IntPtr.Zero, tok = IntPtr.Zero, dup = IntPtr.Zero, env = IntPtr.Zero;
                try
                {
                    if (p.SessionId != session) continue;
                    proc = OpenProcess(0x1000, false, p.Id);
                    if (proc == IntPtr.Zero || !OpenProcessToken(proc, 0x0002 | 0x0008 | 0x0001, out tok)) continue;
                    if (!DuplicateTokenEx(tok, 0xF01FF, IntPtr.Zero, 2, 1, out dup)) continue;
                    CreateEnvironmentBlock(out env, dup, false);
                    var si = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFO>(), lpDesktop = @"winsta0\default" };
                    var sb = new System.Text.StringBuilder(commandLine, commandLine.Length + 2);
                    if (!CreateProcessWithTokenW(dup, 1, null, sb, 0x400 | 0x08000000 /* no console window */, env, string.IsNullOrEmpty(dir) ? null : dir, ref si, out var pi)) continue;
                    CloseHandle(pi.hThread); CloseHandle(pi.hProcess);
                    return true;
                }
                catch { }
                finally
                {
                    if (env != IntPtr.Zero) DestroyEnvironmentBlock(env);
                    foreach (var h in new[] { dup, tok, proc }) if (h != IntPtr.Zero) CloseHandle(h);
                    p.Dispose();
                }
            }
        return false;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct STARTUPINFO { public int cb; public string? lpReserved, lpDesktop, lpTitle; public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags; public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError; }
    [StructLayout(LayoutKind.Sequential)] struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr proc, int access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool DuplicateTokenEx(IntPtr tok, int access, IntPtr attrs, int level, int type, out IntPtr dup);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcessWithTokenW(IntPtr tok, int logonFlags, string? app, System.Text.StringBuilder cmd, int flags, IntPtr env, string? dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
    [DllImport("userenv.dll", SetLastError = true)] static extern bool CreateEnvironmentBlock(out IntPtr env, IntPtr token, bool inherit);
    [DllImport("userenv.dll")] static extern bool DestroyEnvironmentBlock(IntPtr env);
}
