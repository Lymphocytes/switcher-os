using System.Security.AccessControl;
// Switcher OS Setup: puts Switcher OS (SC2 Switcher as a controller-first Home) on a normal
// Windows 11 that's already set up. Your files, apps, accounts and the switcher's own settings are kept.
//
//   SwitcherOS-Setup.exe                 window with what it does and an Install button (asks for admin rights)
//   SwitcherOS-Setup.exe --first-run     full screen, no questions: what a PC installed from a Switcher OS install drive runs at its first sign-in
//   SwitcherOS-Setup.exe --shot DIR      writes pictures of the pages into DIR (for checking the look)
//   SwitcherOS-Setup.exe --dry-run DIR   unpacks into DIR and writes the config it would use there; changes nothing else
//   SwitcherOS-Setup.exe --update        no window: what the switcher's updater runs. Keeps every setting (shell mode too),
//                                        installs nothing new, logs to C:\SwitcherOS\update.log and starts the switcher again
using System.Diagnostics;
using System.IO.Compression;
using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;
using SwitcherOS.Updating;

namespace SwitcherOSSetup;

static class Program
{
    public const string Dest = @"C:\SwitcherOS";
    public const string TaskName = "SC2 Switcher at logon";

    [STAThread]
    static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args.Length >= 2 && args[0] == "--dry-run") return DryRun(args[1]);
        if (args.Length >= 2 && args[0] == "--shot") return Shots.Make(args[1]);
        // --check-offline: exit code 0 only if this setup can install with no internet at all (used by the build script).
        if (args.Length >= 2 && args[0] == "--clean-test") { Console.Out.Write(Online.CleanForTest(File.ReadAllText(args[1]))); File.WriteAllText(args[1] + ".out", Online.CleanForTest(File.ReadAllText(args[1]))); return 0; }
        if (args.Contains("--check-offline")) return Installer.PayloadIsComplete() ? 0 : 3;
        if (args.Contains("--edition")) { Console.Out.WriteLine(Installer.Edition); try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "switcheros-setup-edition.txt"), Installer.Edition); } catch { } return 0; }  // for the build script: which edition this exe is
        bool update = args.Contains("--update");
        if (!IsAdmin())
        {
            try { Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas", Arguments = string.Join(' ', args.Select(a => "\"" + a + "\"")) }); }
            catch { MessageBox.Show("Switcher OS Setup needs administrator rights to install the controller drivers and start the switcher at sign-in.", "Switcher OS Setup"); }
            return 0;
        }
        if (update) return Update();
        bool first = args.Contains("--first-run");
        var pager = new Pager(fullScreen: first);
        var flow = new Flow(pager);
        pager.Shown += (_, _) => { if (first) flow.FirstRun(); else flow.Home(); };
        Application.Run(pager);
        return 0;
    }

    /// <summary>Quiet update over an existing install, started by the switcher when it's idle on Home.</summary>
    static int Update()
    {
        Directory.CreateDirectory(Dest);
        var logPath = Path.Combine(Dest, "update.log");
        void Log(string s) { try { File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {s}\r\n"); } catch { } }
        // Older versions can start many copies of this at once (their check of the download took longer than the time between two tries).
        // One copy does the work; the others leave, also those that arrive shortly after it has finished.
        Mutex? one = null; bool mine = false;
        try { one = new Mutex(false, @"Global\SwitcherOS.Setup.Update"); mine = one.WaitOne(0); }
        catch (AbandonedMutexException) { mine = true; }      // the copy that had it was ended half-way: this one does the work
        catch (UnauthorizedAccessException) { }               // held by a copy that runs under another account
        using var hold = one;
        if (!mine) { Log("Another update is already running: this copy leaves it to that one."); return 0; }
        var done = Path.Combine(Dest, "update.done");
        var me = typeof(Program).Assembly.GetName().Version?.ToString() ?? "";
        try
        {
            var age = DateTime.UtcNow - File.GetLastWriteTimeUtc(done);   // below zero: the clock was set back since, so it says nothing
            if (File.Exists(done) && File.ReadAllText(done).Trim() == me && age >= TimeSpan.Zero && age < TimeSpan.FromMinutes(15))
            { Log("This version was installed a few minutes ago: nothing to do."); return 0; }
        }
        catch { }
        try { File.Delete(done); } catch { }   // from here on nothing counts as installed until this copy has finished
        var inst = new Installer(Log) { Updating = true };
        if (Installer.OtherEditionInstalled) { Log("Stopped, nothing changed: " + Installer.EditionMessage); return 4; }
        Log("Updating to " + typeof(Program).Assembly.GetName().Version);
        if (inst.NoRoom() is { } full) { Log("Stopped: " + full); return 5; }   // before the switcher is closed for it
        int code = 0;
        try
        {
            inst.StopSwitcher();
            inst.Extract();
            // The new version is in place. One of these going wrong is no reason to leave out the others.
            void Then(string what, Action step) { try { step(); } catch (Exception e) { Log($"{what} didn't work: {e.Message}"); code = 2; } }
            Then("The drivers", () => inst.Drivers(quiet: true));
            Then("The settings", () => inst.MergeConfig(keepShellMode: true));
            Then("Starting at sign-in", inst.StartAtSignIn);
            Then("The Extras shortcut", inst.ExtrasShortcut);
            Then("The mode shortcuts", inst.ModeShortcuts);
            Then("The entry in Windows' app list", inst.RegisterUninstall);
            try { File.WriteAllText(done, me); } catch { }
            Log(code == 0 ? "Done." : "Done, except for what is said above.");
        }
        catch (Exception e) { Log("Stopped: " + e.Message); code = 1; }
        try { inst.StartNow(); inst.CheckRunning(); } catch { }
        return code;
    }

    static bool IsAdmin() => new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    static int DryRun(string dir)
    {
        var log = new List<string>();
        var inst = new Installer(s => log.Add(s)) { Root = Path.GetFullPath(dir), ConfigDir = Path.Combine(Path.GetFullPath(dir), "AppData-SC2Switcher") };
        inst.Extract();
        var existing = Path.Combine(Installer.RealConfigDir, "config.json");
        if (File.Exists(existing)) { Directory.CreateDirectory(inst.ConfigDir); File.Copy(existing, Path.Combine(inst.ConfigDir, "config.json"), true); }
        inst.MergeConfig(keepShellMode: false);
        File.WriteAllLines(Path.Combine(dir, "dry-run.log"), log);
        return 0;
    }
}

/// <summary>Does the work. Every step writes a line to the log.</summary>
sealed class Installer
{
    readonly Action<string> _say;
    public string Root = Program.Dest;
    public static string RealConfigDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SC2Switcher");
    public string ConfigDir = RealConfigDir;
    public Installer(Action<string> say) { _say = say; }
    public void Say(string s) { _say(s); ToFile(s); }
    void ToFile(string s) { try { Directory.CreateDirectory(Root); File.AppendAllText(Path.Combine(Root, "setup.log"), $"{DateTime.Now:s} {s}\r\n"); } catch { } }

    bool _wasRunning;
    /// <summary>Setup stopped half-way: the reason goes into setup.log, where the help page sends people, and a switcher that was running comes back.</summary>
    public void Stopped(Exception e)
    {
        ToFile("Stopped: " + e.Message);
        if (!_wasRunning) return;
        try { StartNow(); } catch { }
    }

    // A PC set up from the stick that didn't get through its first start: setup offers to finish it, with the choices that belong to such a PC.
    static string UnfinishedFile => Path.Combine(Program.Dest, "first-start-unfinished.txt");
    public static bool Unfinished
    {
        get { try { return File.Exists(UnfinishedFile); } catch { return false; } }
        set { try { if (value) { Directory.CreateDirectory(Program.Dest); File.WriteAllText(UnfinishedFile, "Open SwitcherOS-Setup.exe to finish setting up this PC."); } else File.Delete(UnfinishedFile); } catch { } }
    }


    /// <summary>What went wrong without stopping setup, in words for the last page. Everything is in the log too.</summary>
    public readonly List<string> Problems = new();
    /// <summary>Things that were left out as announced, such as downloads without internet.</summary>
    public readonly List<string> Skipped = new();
    public bool Running, RestartNeeded;
    /// <summary>An update that runs by itself: it brings the new version and leaves out what somebody took away. Running setup by hand puts everything back.</summary>
    public bool Updating;
    void Problem(string forThePage, string? forTheLog = null) { Say(forTheLog ?? forThePage); Problems.Add(forThePage); }
    public void NewRun() { Problems.Clear(); Skipped.Clear(); Running = RestartNeeded = false; }

    /// <summary>The last page says what really happened: "running now" only when it is, and what is missing.</summary>
    public (string Title, string Sub) Result()
    {
        var said = new List<string>();
        if (Running) said.Add("It's running now. Press Home on your controller for the menu, or use the Game mode shortcut on the desktop.");
        said.AddRange(Problems.Take(2));
        if (Problems.Count > 2) said.Add($"{Problems.Count - 2} more in {Path.Combine(Root, "setup.log")}.");
        said.AddRange(Skipped);
        if (RestartNeeded) said.Add("Restart the PC once to finish the controller drivers.");
        return (Problems.Count == 0 ? "Switcher OS is installed" : "Installed, but not everything worked", string.Join(" ", said));
    }

    // ---------------------------------------------------------------- files

    public void StopSwitcher()
    {
        try { var on = Process.GetProcessesByName("SC2Switcher"); _wasRunning = on.Length > 0; foreach (var p in on) p.Dispose(); } catch { }
        try { using var e = EventWaitHandle.OpenExisting(@"Global\SC2Switcher.WatcherStop"); e.Set(); } catch { }
        Thread.Sleep(800);
        // The starter (SwitcherSignal.exe shell) goes first: it would otherwise start the switcher again, or bring the desktop back, halfway through.
        foreach (var name in new[] { "SwitcherSignal", "SC2Switcher", "SwitcherBrowser", "LinkToSwitch" })
            foreach (var p in Process.GetProcessesByName(name)) { try { p.Kill(); p.WaitForExit(5000); } catch { } }
        StopShake();
        // Windows parts that game mode turned off come back before the files are replaced (the installed program does it itself; older versions only unhide the controller here).
        try
        {
            var old = Path.Combine(Root, "SC2Switcher", "SC2Switcher.exe");
            if (File.Exists(old))
            {
                using var r = Process.Start(new ProcessStartInfo(old, "--restore") { UseShellExecute = false, CreateNoWindow = true });
                if (r != null && !r.WaitForExit(60000)) { try { r.Kill(); } catch { } Say("Putting Windows parts back took too long; carrying on."); }
            }
        }
        catch (Exception e) { Say("Windows parts couldn't be put back first: " + e.Message); }
        foreach (var p in Process.GetProcessesByName("SC2Switcher")) { try { p.Kill(); p.WaitForExit(5000); } catch { } }
        Say("Stopped the switcher (if it was running).");
    }

    const string ShakeTask = "Shake cursor to find it";   // the name shake-startup.ps1 gives it
    bool _shakeWasRunning;
    /// <summary>The shake-to-find helper runs from the program folder, and a running program can't be replaced. StartNow starts it again.</summary>
    void StopShake()
    {
        var ours = Path.GetFullPath(Root).TrimEnd('\\') + "\\";
        foreach (var p in Process.GetProcessesByName("ShakeCursor"))
            using (p)
                try
                {
                    if (!(p.MainModule?.FileName ?? "").StartsWith(ours, StringComparison.OrdinalIgnoreCase)) continue;   // a copy from somewhere else isn't in the way
                    p.Kill(); p.WaitForExit(5000); _shakeWasRunning = true;
                }
                catch { }
        if (_shakeWasRunning) SystemParametersInfo(0x57, 0, IntPtr.Zero, 0);   // the pointer back to its normal size, in case it was stopped while it was large
    }

    /// <summary>The switcher starts from this folder with admin rights, so only administrators may change what's in it.
    /// Files already there (an older install) lose rights and owners of their own.</summary>
    public void LockFolder()
    {
        try
        {
            if (new DirectoryInfo(Root).Attributes.HasFlag(FileAttributes.ReparsePoint)) { Say("Couldn't protect the program folder: it is a link to another place"); return; }
            bool any = Directory.EnumerateFileSystemEntries(Root).Any(), links = any && HasLinks(Root);
            int own = Icacls($"\"{Root}\" /setowner *S-1-5-32-544 /C /Q");
            var only = new DirectorySecurity(); only.SetAccessRuleProtection(true, false); // the whole list at once: icacls /grant:r leaves other accounts' own rights, and /reset would open the folder for a moment
            foreach (var (sid, rights) in new[] { ("S-1-5-32-544", FileSystemRights.FullControl), ("S-1-5-18", FileSystemRights.FullControl), ("S-1-5-32-545", FileSystemRights.ReadAndExecute) })
                only.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid), rights, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            new DirectoryInfo(Root).SetAccessControl(only);
            int inside = 0;
            if (any && !links) { inside = Icacls($"\"{Root}\\*\" /setowner *S-1-5-32-544 /T /C /Q"); if (inside == 0) inside = Icacls($"\"{Root}\\*\" /reset /T /C /Q"); }
            if (own != 0) Say($"Program folder: only administrators can change it, but its owner couldn't be changed ({own})");
            else if (links) Say("Program folder: only administrators can change it, but files already there kept their own rights (there is a link among them)");
            else Say(inside == 0 ? "Program folder: only administrators can change it" : $"Program folder: only administrators can change it, but some files already there kept their own rights ({inside})");
        }
        catch (Exception e) { Say("Couldn't protect the program folder: " + e.Message); }
    }

    static int Icacls(string args)
    {
        using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "icacls.exe"), args) { CreateNoWindow = true, UseShellExecute = false })!;
        if (p.WaitForExit(60000)) return p.ExitCode;
        try { p.Kill(); } catch { }
        return -1;
    }

    /// <summary>A folder link inside could lead icacls out of the program folder. Links are noticed, never followed.</summary>
    static bool HasLinks(string dir)
    {
        foreach (var e in new DirectoryInfo(dir).EnumerateFileSystemInfos())
        {
            if (e.Attributes.HasFlag(FileAttributes.ReparsePoint)) return true;
            if (e is DirectoryInfo && HasLinks(e.FullName)) return true;
        }
        return false;
    }

    /// <summary>Puts the program files in place: all of them, or it throws and the ones that were there are back.</summary>
    public void Extract()
    {
        Directory.CreateDirectory(Root);
        if (string.Equals(Path.GetFullPath(Root).TrimEnd('\\'), Program.Dest, StringComparison.OrdinalIgnoreCase)) LockFolder();
        using var zip = Payload();
        if (NoRoom(zip) is { } full) throw new IOException(full);
        var swap = new FileSwap(Root, Say);
        int n = swap.Put(zip);
        Say($"Copied {n} program files to {Root}");
        KeepPrevious(swap);
        RemoveBundledMagpie(Path.Combine(Root, "SC2Switcher"));
    }

    static ZipArchive Payload() => new(typeof(Installer).Assembly.GetManifestResourceStream("payload.zip") ?? throw new InvalidOperationException("payload missing"), ZipArchiveMode.Read);

    /// <summary>Why the new files don't fit on the disk, or null when they do.</summary>
    public string? NoRoom() { using var zip = Payload(); return NoRoom(zip); }
    string? NoRoom(ZipArchive zip) => new FileSwap(Root, Say).NoRoom(zip.Entries.Sum(e => e.Length));

    /// <summary>The switcher that was replaced stays as SC2Switcher.previous, without Link to Switch: that is 155 MB and comes whole with every setup.</summary>
    void KeepPrevious(FileSwap swap)
    {
        var was = Path.Combine(swap.Replaced, "SC2Switcher"); var prev = Path.Combine(Root, "SC2Switcher.previous");
        try
        {
            if (!Directory.Exists(was)) return;
            var link = Path.Combine(was, "Link to Switch");
            if (Directory.Exists(link)) Directory.Delete(link, true);
            if (Directory.Exists(prev)) Directory.Delete(prev, true);
            Directory.Move(was, prev);
            Say("Kept the previous switcher in " + prev);
        }
        catch (Exception ex) { Say("Couldn't keep a copy of the previous switcher: " + ex.Message); }
        finally { swap.Forget(); }
    }

    /// <summary>
    /// 1.3 no longer scales windows, so the Magpie that came with 1.2 and earlier (SC2Switcher\magpie) is closed and
    /// removed. A Magpie you installed yourself, anywhere else, is left alone.
    /// </summary>
    void RemoveBundledMagpie(string sw)
    {
        var dir = Path.Combine(sw, "magpie");
        if (!Directory.Exists(dir)) return;
        var ours = Path.GetFullPath(dir) + Path.DirectorySeparatorChar;
        foreach (var p in Process.GetProcessesByName("Magpie"))
            try { if ((p.MainModule?.FileName ?? "").StartsWith(ours, StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(5000); } }
            catch { }
            finally { p.Dispose(); }
        try { Directory.Delete(dir, true); Say("Removed the old window scaler (Magpie) that came with earlier versions."); }
        catch (Exception ex) { Say("Couldn't remove the old Magpie folder: " + ex.Message); }
    }

    // ---------------------------------------------------------------- settings

    /// <summary>
    /// Keeps your switcher settings. A backup is made first; then shell mode is turned on. A new PC gets the default settings.
    /// </summary>
    public void MergeConfig(bool keepShellMode, bool? gameMode = null, bool freshPc = false)
    {
        Directory.CreateDirectory(ConfigDir);
        var path = Path.Combine(ConfigDir, "config.json");
        JsonObject? cfg = null;
        if (File.Exists(path))
        {
            var backup = path + ".before-setup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            File.Copy(path, backup, true);
            try { cfg = JsonNode.Parse(File.ReadAllText(path)) as JsonObject; } catch (JsonException) { }
            if (cfg != null) { Say("Your switcher settings are kept. Backup: " + backup); TidyBackups(path); }
            else Problem("Your settings file was damaged, so Switcher OS starts with the normal settings.", "The settings file couldn't be read: starting from the defaults. The damaged file is kept as " + backup);
        }
        bool fresh = cfg == null;
        if (cfg == null)
        {
            cfg = JsonNode.Parse(File.ReadAllText(Path.Combine(Root, "setup", "default-config.json"))) as JsonObject ?? new JsonObject();
            cfg["PinnedApps"] = new JsonArray();
            if (!File.Exists(path)) Say("No switcher settings yet: starting from the defaults.");
        }
        // Switcher OS starts on the Windows desktop; the Game mode shortcut switches to Home. 1.1 and 1.1.1 turned
        // game mode on at every install, so whether you chose it can't be told: an install over them goes back to the
        // desktop once. Later installs and updates keep what you chose.
        if (cfg["ShellMode"] == null) cfg["ShellMode"] = false;
        else if (InstalledBefore12 && !ShellLauncherOn()) cfg["ShellMode"] = false;
        // A Switcher OS PC installed from the kit before 1.2 has no Windows desktop behind the switcher (Shell Launcher):
        // there, game mode has to stay on, or there'd be no taskbar and no Home.
        if (gameMode is bool gm) cfg["ShellMode"] = gm;
        if (ShellLauncherOn()) cfg["ShellMode"] = true;
        // A PC set up from the install drive is a console from the first start: game mode on, and the Windows parts it replaces off while it's on.
        if (freshPc) cfg["WindowsPartsOff"] = true;
        // Only for new settings: whoever took every pin off Home wants it that way.
        if (cfg["PinnedApps"] is not JsonArray pa) { pa = new JsonArray(); cfg["PinnedApps"] = pa; fresh = true; }
        if (pa.Count == 0 && fresh) pa.Add(new JsonObject { ["Name"] = "File Explorer", ["Id"] = "Microsoft.Windows.Explorer" });

        // Written beside it first: a PC that loses power here keeps the old settings instead of half a file.
        File.WriteAllText(path + ".tmp", cfg.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.Move(path + ".tmp", path, true);
        Say(cfg["ShellMode"] is JsonValue on && on.TryGetValue(out bool game) && game ? "Game mode is on: Home replaces the taskbar." : "The switcher starts on the Windows desktop. The Game mode shortcut switches to Home.");
    }

    /// <summary>Every update makes a backup of the settings. The five newest stay.</summary>
    static void TidyBackups(string path)
    {
        try { foreach (var old in Directory.GetFiles(Path.GetDirectoryName(path)!, Path.GetFileName(path) + ".before-setup-*").OrderByDescending(f => f, StringComparer.Ordinal).Skip(5)) File.Delete(old); }
        catch { }
    }

    /// <summary>What "Start in game mode" shows before you touch it: how this PC starts now.</summary>
    public static bool GameModeNow()
    {
        if (InstalledBefore12) return false;   // those versions always turned it on, so it says nothing about what you want
        try { return JsonNode.Parse(File.ReadAllText(Path.Combine(RealConfigDir, "config.json")))?["ShellMode"] is JsonValue v && v.TryGetValue(out bool on) && on; }
        catch { return false; }
    }

    static string? Reg(RegistryKey root, string key, string? value) { try { using var k = root.OpenSubKey(key); return (k?.GetValue(value) as string)?.Trim('"').Replace('/', '\\'); } catch { return null; } }

    /// <summary>Steam keeps its own note of where it is, also when it isn't in Program Files.</summary>
    public static bool HasSteam() => new[]
    {
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam", "steam.exe"),
        Reg(Registry.CurrentUser, @"Software\Valve\Steam", "SteamExe"),
        Reg(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath") is { Length: > 0 } dir ? Path.Combine(dir, "steam.exe") : null,
    }.Any(File.Exists);

    /// <summary>Brave, for everyone on this PC or for this account only.</summary>
    public static bool HasBrave() => new[]
    {
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"BraveSoftware\Brave-Browser\Application\brave.exe"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"BraveSoftware\Brave-Browser\Application\brave.exe"),
        Reg(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\brave.exe", null),
        Reg(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\brave.exe", null),
    }.Any(File.Exists);

    // ---------------------------------------------------------------- Windows pieces

    public void Drivers(bool quiet = false)
    {
        if (Updating)
        {
            var gone = new[] { "ViGEmBus", "HidHide" }.Where(d => !ServiceExists(d)).ToList();
            if (gone.Count > 0) Say($"{string.Join(" and ", gone)} {(gone.Count == 1 ? "isn't" : "aren't")} installed, and an update leaves that as it is. Run SwitcherOS-Setup.exe by hand to add the controller drivers.");
            return;
        }
        // HidHide's installer needs Microsoft's Visual C++ runtime and would try to download it; ours comes in the payload so no internet is needed.
        try
        {
            var vc = Path.Combine(Root, "payload", "drivers", "VC_redist.x64.exe");
            if (File.Exists(vc) && !VcRuntimePresent())
            {
                Say("Installing the Visual C++ runtime the controller drivers need...");
                int rc = Run(vc, "/install /quiet /norestart");
                Say(rc is 0 or 3010 or 1638 ? "Visual C++ runtime ready." : $"Visual C++ runtime setup returned {rc}.");
            }
        }
        catch (Exception e) { Say("Visual C++ runtime: " + e.Message); }
        foreach (var (svc, pattern) in new[] { ("ViGEmBus", "ViGEmBus_*.exe"), ("HidHide", "HidHide_*.exe") })
        {
            if (ServiceExists(svc)) { Say($"{svc} is already installed."); continue; }
            var exe = Directory.GetFiles(Path.Combine(Root, "payload", "drivers"), pattern).FirstOrDefault();
            if (exe == null) { Problem($"The controller driver {svc} is missing from this setup.", $"{svc}: installer missing."); continue; }
            Say($"Installing {svc}...");
            int code = Run(exe, "/exenoui /qn /norestart");
            if (code == 3010) RestartNeeded = true;
            if (code is not (0 or 3010) && quiet) Problem($"The controller driver {svc} couldn't be installed.", $"{svc}: the quiet install returned {code}. Run SwitcherOS-Setup.exe by hand to install it.");
            else if (code is not (0 or 3010))
            {
                Say($"{svc}: the quiet install returned {code}; opening its normal installer."); code = Run(exe, "");
                if (code is 3010 or 1641) RestartNeeded = true;
                if (!ServiceExists(svc)) Problem($"The controller driver {svc} isn't installed.", $"{svc}: its normal installer returned {code} and the driver isn't there.");
            }
            else Say($"{svc} installed{(code == 3010 ? " (a restart finishes it)" : "")}.");
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "FindWindowW", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern IntPtr FindWindow(string cls, string? title);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "PostMessageW")]
    static extern bool PostMessage(IntPtr window, uint msg, IntPtr w, IntPtr l);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    static extern bool SystemParametersInfo(uint action, uint a, IntPtr b, uint flags);

    /// <summary>Asks Explorer to leave and waits until it has. It is never killed: Windows takes that for a crash and starts it again.
    /// False, and nothing ended, if there is no taskbar or it doesn't go.</summary>
    public static bool CloseDesktop()
    {
        var tray = FindWindow("Shell_TrayWnd", null);
        if (tray == IntPtr.Zero) return false;
        PostMessage(tray, 0x5B4, IntPtr.Zero, IntPtr.Zero);
        for (int i = 0; i < 50 && FindWindow("Shell_TrayWnd", null) != IntPtr.Zero; i++) Thread.Sleep(100);
        if (FindWindow("Shell_TrayWnd", null) != IntPtr.Zero) return false;
        int session = Process.GetCurrentProcess().SessionId;
        for (int i = 0; i < 50 && Process.GetProcessesByName("explorer").Any(p => p.SessionId == session); i++) Thread.Sleep(100);
        foreach (var name in new[] { "StartMenuExperienceHost", "SearchHost" })
            foreach (var p in Process.GetProcessesByName(name)) { try { if (p.SessionId == session) { p.Kill(); p.WaitForExit(3000); } } catch { } }
        return true;
    }
    public static void OpenDesktop() { try { if (Process.GetProcessesByName("explorer").Length == 0) Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = false }); } catch { } }

    static bool VcRuntimePresent()
    {
        try { using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64"); return k?.GetValue("Installed") is int i && i == 1; }
        catch { return false; }
    }

    static bool ServiceExists(string name)
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + name);
        return k != null;
    }

    /// <summary>Game mode from the very first sign-in: the starter (SwitcherSignal.exe shell) stands in for the Windows desktop for this account.
    /// The switcher takes this out again whenever you leave game mode, and the uninstaller does too.</summary>
    public void StartStraightIntoSwitcher()
    {
        var stub = Path.Combine(Root, "SC2Switcher", "SwitcherSignal.exe");
        if (!File.Exists(stub)) return;
        using var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows NT\CurrentVersion\Winlogon");
        k.SetValue("Shell", "\"" + stub + "\" shell", RegistryValueKind.String);
        Say("The PC starts straight into Switcher OS.");
    }

    /// <summary>The switcher brings its own .NET when the payload was built that way. Otherwise .NET 8 is installed: from the payload if it's there, else downloaded from Microsoft.</summary>
    public void Runtime()
    {
        if (File.Exists(Path.Combine(Root, "SC2Switcher", "coreclr.dll")) || DotNetPresent()) return;
        var local = Directory.Exists(Path.Combine(Root, "payload", "runtime")) ? Directory.GetFiles(Path.Combine(Root, "payload", "runtime"), "windowsdesktop-runtime-8*.exe").FirstOrDefault() : null;
        if (local == null)
        {
            try
            {
                Say("Downloading .NET 8 from Microsoft...");
                local = Path.Combine(Path.GetTempPath(), "windowsdesktop-runtime-8-win-x64.exe");
                using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
                using var s = http.GetStreamAsync("https://aka.ms/dotnet/8.0/windowsdesktop-runtime-win-x64.exe").GetAwaiter().GetResult();
                using var f = File.Create(local); s.CopyTo(f);
            }
            catch (Exception e)
            {
                // Without .NET the switcher can't start, so setup must not go on to make it the Home of this PC.
                var why = ".NET 8 couldn't be downloaded (" + e.Message + "). Connect to the internet and run this setup again.";
                Say(why); throw new InvalidOperationException(why);
            }
        }
        int code = Run(local, "/install /quiet /norestart");
        Say(code is 0 or 3010 ? ".NET 8 installed." : $".NET 8 setup returned {code}.");
        if (code is not (0 or 3010) && !DotNetPresent()) throw new InvalidOperationException($".NET 8 couldn't be installed (its setup returned {code}), so Switcher OS can't start yet. Nothing else was changed after this step.");
    }

    public static bool Online()
    {
        try { return System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable() && System.Net.Dns.GetHostAddresses("www.msftconnecttest.com").Length > 0; } catch { return false; }
    }

    /// <summary>True when the payload inside this setup program brings its own .NET, so nothing has to be downloaded. Checked when the setup is built.</summary>
    public static bool PayloadIsComplete()
    {
        using var s = typeof(Installer).Assembly.GetManifestResourceStream("payload.zip");
        if (s == null) return false;
        using var zip = new ZipArchive(s, ZipArchiveMode.Read);
        // The controller driver (HidHide) needs Microsoft's Visual C++ runtime; without it in the payload its installer goes looking on the internet.
        if (!zip.Entries.Any(e => e.FullName.Equals("payload/drivers/VC_redist.x64.exe", StringComparison.OrdinalIgnoreCase))) return false;
        if (!zip.Entries.Any(e => e.FullName.Equals("SC2Switcher/Link to Switch/LinkToSwitch.exe", StringComparison.OrdinalIgnoreCase))) return false;
        return zip.Entries.Any(e => e.FullName.Equals("SC2Switcher/coreclr.dll", StringComparison.OrdinalIgnoreCase)) || zip.Entries.Any(e => e.FullName.StartsWith("payload/runtime/windowsdesktop-runtime-8", StringComparison.OrdinalIgnoreCase));
    }

    public bool DotNetPresent()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "shared", "Microsoft.WindowsDesktop.App");
        return Directory.Exists(dir) && Directory.GetDirectories(dir, "8.*").Length > 0;
    }

    public void Winget(string id, string what)
    {
        var wg = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe");
        if (!File.Exists(wg)) { Problem($"{what} wasn't installed: get it from its website.", $"{what}: winget isn't available, so it wasn't installed. Get it from its website."); return; }
        Say($"Installing {what} with winget...");
        int code = Run(wg, $"install --id {id} --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity");
        // The last two: it's there already, and there is nothing newer.
        if (code is 0 or unchecked((int)0x8A150061) or unchecked((int)0x8A15002B)) Say($"{what}: winget finished ({code}).");
        else Problem($"{what} couldn't be installed: get it from its website.", $"{what}: winget failed ({code}).");
    }

    public void Cursor()
    {
        var bc = Path.Combine(Root, "payload", "breeze-cursor");
        if (!File.Exists(Path.Combine(bc, "install-breeze.ps1"))) return;
        Say("Installing the Breeze cursor with shake-to-find (undo: payload\\breeze-cursor\\restore-original-cursors.ps1)...");
        RunPs(Path.Combine(bc, "install-breeze.ps1"));
        RunPs(Path.Combine(bc, "shake-startup.ps1"), "-Enable");
    }

    public void StartAtSignIn()
    {
        var exe = Path.Combine(Root, "SC2Switcher", "SC2Switcher.exe");
        var user = WindowsIdentity.GetCurrent().Name;
        var name = System.Text.RegularExpressions.Regex.Replace(user, "['\u2018-\u201b]", "$0$0");   // O'Brien, inside PowerShell's quotes; it takes curly ones for quotes too
        var ps = $@"
$a = New-ScheduledTaskAction -Execute '{exe}' -Argument '--tray' -WorkingDirectory '{Path.GetDirectoryName(exe)}'
$t = New-ScheduledTaskTrigger -AtLogOn -User '{name}'
$p = New-ScheduledTaskPrincipal -UserId '{name}' -LogonType Interactive -RunLevel Highest
$s = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit 0
$old = Get-ScheduledTask -TaskName '{Program.TaskName}' -ErrorAction SilentlyContinue
if ($old -and ($old.Actions[0].Execute -notlike '{Root}\*')) {{ Export-ScheduledTask -TaskName '{Program.TaskName}' | Set-Content '{Root}\previous-logon-task.xml' -Encoding Unicode }}
if ($old -and ($old.Actions[0].Execute -like '{Root}\*') -and -not ($old.Triggers | Where-Object {{ $_.Enabled }})) {{ $t.Enabled = $false }}   # 'Start with Windows' was turned off: it stays off
Register-ScheduledTask -TaskName '{Program.TaskName}' -Action $a -Trigger $t -Principal $p -Settings $s -Force | Out-Null
# The switcher's own 'Start with Windows' option makes a second task; it would race this one with an older copy.
$own = Get-ScheduledTask -TaskName 'SC2Switcher' -ErrorAction SilentlyContinue
if ($own -and ($own.Actions[0].Execute -notlike '{Root}\*')) {{ Export-ScheduledTask -TaskName 'SC2Switcher' | Set-Content '{Root}\previous-startwithwindows-task.xml' -Encoding Unicode }}
if ($own) {{ Unregister-ScheduledTask -TaskName 'SC2Switcher' -Confirm:$false }}
if (Get-ScheduledTask -TaskName '{Program.TaskName}' -ErrorAction SilentlyContinue) {{ exit 0 }} else {{ exit 1 }}";
        int code = Run("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"" + ps.Replace("\"", "\\\"") + "\"");
        if (code == 0) Say($"The switcher starts at sign-in for {user} (task '{Program.TaskName}').");
        else Problem("Switcher OS won't start by itself at sign-in: Windows refused the sign-in task.", $"Couldn't set the sign-in task ({code}).");
    }

    public const string SdiPage = "https://www.glenn.delahoy.com/snappy-driver-installer-origin/";
    /// <summary>Opens a web page as the signed-in user, not as admin (Explorer hands it to the default browser).</summary>
    public static void OpenAsUser(string url) { try { Process.Start(new ProcessStartInfo("explorer.exe", "\"" + url + "\"") { UseShellExecute = false }); } catch { } }

    /// <summary>Start menu entry for Switcher OS Extras (the optional-drivers page), so it shows in the switcher's Apps.</summary>
    public void ExtrasShortcut()
    {
        var target = Path.Combine(Root, "extras", "Extras.cmd");
        if (!File.Exists(target)) return;
        var lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "Switcher OS Extras.lnk");
        if (TakenAway(lnk)) return;
        string ps = $"$l = (New-Object -ComObject WScript.Shell).CreateShortcut('{lnk}'); $l.TargetPath = '{target}'; $l.IconLocation = 'shell32.dll,162'; $l.WindowStyle = 7; $l.Save()";
        Run("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"" + ps + "\"");
        Say("Added Switcher OS Extras (optional drivers) to Apps.");
    }

    [System.Runtime.InteropServices.DllImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern bool WTSQuerySessionInformation(IntPtr server, int session, int what, out IntPtr text, out int bytes);
    [System.Runtime.InteropServices.DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr p);

    /// <summary>Who is signed in on this screen, when that isn't the account setup runs as: a standard account that typed an administrator's password. Otherwise null.</summary>
    public static (string SignedIn, string RunsAs)? OtherAccount()
    {
        static string Ask(int what)
        {
            if (!WTSQuerySessionInformation(IntPtr.Zero, Process.GetCurrentProcess().SessionId, what, out var p, out _)) return "";
            try { return System.Runtime.InteropServices.Marshal.PtrToStringUni(p) ?? ""; } finally { WTSFreeMemory(p); }
        }
        try
        {
            string user = Ask(5), domain = Ask(7), me = WindowsIdentity.GetCurrent().Name;
            return user.Length == 0 || me.Equals(domain + "\\" + user, StringComparison.OrdinalIgnoreCase) ? null : (user, me[(me.LastIndexOf('\\') + 1)..]);
        }
        catch { return null; }
    }

    /// <summary>A newer version than this setup's is installed.</summary>
    public static bool NewerInstalled => Version.TryParse(PreviousVersion, out var have) && Version.TryParse(Flow.Version, out var mine) && have > mine;

    /// <summary>The version installed before this one ("1.1", "1.1.1", ...), or null on a new PC. Read before it's replaced.</summary>
    public static readonly string? PreviousVersion = ReadPreviousVersion();
    /// <summary>Installed over 1.0 or 1.1.x (including 1.1-preview), the versions that always turned game mode on.</summary>
    static bool InstalledBefore12 => PreviousVersion is { } v && (v.StartsWith("1.0") || v.StartsWith("1.1"));
    // ---- editions: a setup only installs over its own edition, so one edition never replaces another
    public const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\SwitcherOS";
    public const string EditionMessage = "This PC has a different edition of Switcher OS. Uninstall it first to use this one.";
    /// <summary>This setup's edition: the csproj's Edition property ("standard" unless the build sets another).</summary>
    public static readonly string Edition = typeof(Installer).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
        .Cast<System.Reflection.AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "Edition")?.Value is { Length: > 0 } e ? e.Trim().ToLowerInvariant() : "standard";
    /// <summary>The edition installed on this PC, or null when Switcher OS isn't installed. An install from before editions existed counts as "standard".</summary>
    public static string? InstalledEdition()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(UninstallKey);
            if (k == null) return null;
            return k.GetValue("Edition") is string s && s.Trim().Length > 0 ? s.Trim().ToLowerInvariant() : "standard";
        }
        catch { return null; }
    }
    /// <summary>True when this PC has another edition: this setup must then change nothing.</summary>
    public static bool OtherEditionInstalled => InstalledEdition() is { } have && have != Edition;

    static string? ReadPreviousVersion()
    {
        try { using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\SwitcherOS"); return k?.GetValue("DisplayVersion") as string; }
        catch { return null; }
    }

    /// <summary>Windows' Shell Launcher runs the switcher instead of Explorer for this account (a kit install before 1.2).</summary>
    bool ShellLauncherOn()
    {
        if (_shellLauncher is { } known) return known;
        var sid = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value ?? "";
        var f = Path.Combine(Root, "setup", "shell-user.txt");
        try { if (File.Exists(f)) sid = File.ReadAllText(f).Trim(); } catch { }
        string ps = "try { $w = [wmiclass]'\\\\localhost\\root\\standardcimv2\\embedded:WESL_UserSetting'; " +
                    "if ($w.IsEnabled().Enabled -and $w.GetCustomShell('" + sid + "').Shell) { exit 7 } } catch { }; exit 0";
        _shellLauncher = Run("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"" + ps + "\"") == 7;
        if (_shellLauncher == true) Say("Shell Launcher runs the switcher instead of the desktop here, so game mode stays on.");
        return _shellLauncher == true;
    }
    bool? _shellLauncher;

    /// <summary>A shortcut that isn't there during an update was deleted, if the version before this one made it: all of them since 2.0.2.</summary>
    bool TakenAway(string shortcut) => Updating && !File.Exists(shortcut) && Version.TryParse(PreviousVersion, out var v) && v >= new Version(2, 0, 2);

    /// <summary>"Game mode" and "Controller menu" on the desktop and in Start, "Fix controller" and "Report a controller problem" in Start, for everyone on this PC.</summary>
    public void ModeShortcuts()
    {
        var sig = Path.Combine(Root, "SC2Switcher", "SwitcherSignal.exe");
        if (!File.Exists(sig)) return;
        var icon = Path.Combine(Root, "SC2Switcher", "SC2Switcher.exe");
        var lines = new List<string> { "$ws = New-Object -ComObject WScript.Shell" };
        foreach (var place in new[] { Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms) })
            foreach (var (name, arg) in new[] { ("Game mode", "game-mode"), ("Controller menu", "menu"), ("Fix controller", "fix"), ("Report a controller problem", "report") })
                if ((arg is "game-mode" or "menu" || place == Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)) && !TakenAway(Path.Combine(place, name + ".lnk")))
                    lines.Add($"$l = $ws.CreateShortcut('{Path.Combine(place, name + ".lnk")}'); $l.TargetPath = '{sig}'; $l.Arguments = '{arg}'; $l.IconLocation = '{icon},0'; $l.Save()");
        if (lines.Count == 1) return;
        Run("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"" + string.Join("; ", lines) + "\"");
        if (Updating) Say($"Refreshed {lines.Count - 1} shortcuts; ones that were deleted stay away.");
        else Say("Added Game mode and Controller menu shortcuts to the desktop and Start, and Fix controller and Report a controller problem to Start.");
    }

    public void RegisterUninstall()
    {
        var un = Path.Combine(Root, "setup", "Uninstall-SwitcherOS.ps1");
        using var k = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\SwitcherOS");
        k.SetValue("DisplayName", "Switcher OS");
        k.SetValue("DisplayVersion", Flow.Version);
        k.SetValue("Edition", Edition);
        k.SetValue("Publisher", "Switcher OS");
        k.SetValue("InstallLocation", Root);
        k.SetValue("DisplayIcon", Path.Combine(Root, "SC2Switcher", "SC2Switcher.exe"));
        k.SetValue("UninstallString", $"powershell.exe -NoProfile -ExecutionPolicy Bypass -File \"{un}\"");
        k.SetValue("NoModify", 1, RegistryValueKind.DWord);
        k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        Say("Added Switcher OS to Settings > Apps, where it can be uninstalled.");
    }

    public void StartNow()
    {
        Run("schtasks.exe", $"/run /tn \"{Program.TaskName}\"");
        Say("Started the switcher.");
        // Its own sign-in task starts it without administrator rights, as at every sign-in.
        if (_shakeWasRunning) Say(Run("schtasks.exe", $"/run /tn \"{ShakeTask}\"") == 0 ? "Started the shake-to-find helper again." : "The shake-to-find helper starts again at the next sign-in.");
    }

    /// <summary>After StartNow: is the switcher really there, and still there a moment later? Windows says "started" as soon as it has the order.</summary>
    public void CheckRunning()
    {
        bool There() { var all = Process.GetProcessesByName("SC2Switcher"); foreach (var p in all) p.Dispose(); return all.Length > 0; }
        for (int i = 0; i < 80 && !There(); i++) Thread.Sleep(250);   // up to 20 seconds, for a slow disk
        if (There()) { Thread.Sleep(2000); Running = There(); }
        if (Running) Say("The switcher is running.");
        else Problem("Switcher OS didn't start. Restart the PC; if it still doesn't start, choose Report this problem.", "The switcher isn't running after it was started.");
    }

    // ---------------------------------------------------------------- helpers

    int Run(string exe, string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true });
            p!.WaitForExit();
            return p.ExitCode;
        }
        catch (Exception ex) { Say($"Couldn't run {Path.GetFileName(exe)}: {ex.Message}"); return -1; }
    }

    void RunPs(string file, string args = "") => Run("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{file}\" {args}".TrimEnd());
}

/// <summary>Pictures of the pages, for checking the look without installing anything.</summary>
static class Shots
{
    public static int Make(string dir)
    {
        Directory.CreateDirectory(dir);
        var screens = new (string name, Screen s)[]
        {
            ("1-home", new Screen { Title = "Switcher OS " + Flow.Version, Sub = "A controller-first Home for a gaming PC. Your controller works everywhere, and Windows stays underneath.", Rows = { new Row { Title = "Install on this PC", Sub = "Adds Switcher OS to the Windows you're using. Your files, apps and accounts stay as they are" }, new Row { Title = "Make an install drive", Sub = "Turns a USB stick into a Windows 11 + Switcher OS installer for a fresh PC, set up with the controller" }, new Row { Title = "Check for updates", Sub = "Looks for a newer Switcher OS on GitHub. Needs internet; nothing else here does" }, new Row { Title = "Close" } } }),
            ("2-options", new Screen { Title = "Install on this PC", Lit = 1, Back = () => { }, Sub = "Installs to C:\\SwitcherOS. Remove it any time in Settings > Apps; everything it changed is put back.", Rows = { new Row { Title = "Install", Sub = "Takes a minute or two" }, new Row { Title = "Controller drivers", Sub = "ViGEmBus and HidHide, skipped if they're already there", Get = () => true, Set = _ => { } }, new Row { Title = "Steam and Brave", Sub = "Only the ones that are missing", Get = () => true, Set = _ => { } }, new Row { Title = "Start in game mode", Sub = "Home instead of the Windows desktop, now and at every sign-in. Off: a Game mode shortcut switches", Get = () => false, Set = _ => { } } } }),
            ("6-report", new Screen { Title = "Report a problem", NoReport = true, Back = () => { }, Sub = "Sends the project what setup did on this PC: its log, the page you were on and the Windows version. Your name, your PC's name, serial numbers and your files are not included.", Rows = { new Row { Title = "Send the report", Sub = "Goes to the Switcher OS project. A copy stays on this PC" }, new Row { Title = "Back without sending" } } }),
            ("3-stick", new Screen { Title = "Erase this stick?", Lit = 3, Back = () => { }, Sub = "Kingston DataTraveler (62 GB) is erased completely and becomes the install drive, made from Win11_25H2_English_x64.iso. This takes 10 to 30 minutes.", Rows = { new Row { Title = "Hold to erase the stick and make the drive", Hold = true }, new Row { Title = "Cancel" } } }),
            ("4-working", new Screen { Title = "Working", Sub = "Leave this open until it's finished.", Steps = DriveMaker.Steps, Step = 3, Percent = 41, Lit = 3, Note = "Windows file: Win11_25H2_English_x64.iso\nStick erased: Kingston DataTraveler is now U:" }),
            ("5-first-start", new Screen { Title = "Setting up Switcher OS", Sub = "Almost there. This takes about a minute, then the PC restarts into Switcher OS.", Steps = new[] { "Copying Switcher OS", "Controller drivers", "Start-up", "Restarting" }, Step = 1, Lit = 2 }),
        };
        using var p = new Pager(false) { Report = () => { }, ClientSize = new Size(1920, 1080), StartPosition = FormStartPosition.Manual, Location = new Point(0, 0), FormBorderStyle = FormBorderStyle.None };
        p.Show();
        foreach (var (name, s) in screens)
        {
            p.Show(s); p.Refresh();
            using var bmp = new Bitmap(1920, 1080); p.DrawToBitmap(bmp, new Rectangle(0, 0, 1920, 1080));
            bmp.Save(Path.Combine(dir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        return 0;
    }
}
