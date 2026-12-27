using Microsoft.Win32;

namespace SwitcherOSSetup;

/// <summary>The pages of the setup program and what each choice does.</summary>
sealed class Flow
{
    readonly Pager _p;
    readonly List<string> _log = new();
    readonly Installer _inst;
    bool _drivers = true, _apps = true, _cursor, _gameMode = Installer.GameModeNow(), _sdi;
    WindowsFile? _iso; UsbDrive? _usb;
    public const string Version = "2.0.2";

    public Flow(Pager p) { _p = p; _inst = new Installer(Say); _p.Report = ReportPage; _p.Busy = () => _work != null; }

    void Say(string s) { lock (_log) { _log.Add(s); if (_log.Count > 200) _log.RemoveAt(0); } if (_work != null) { _work.Note = Tail(); _p.Redraw(); } }
    string Tail() { lock (_log) return string.Join("\n", _log.TakeLast(4)); }
    Screen? _work;

    // ------------------------------------------------------------------ pages

    public void Home()
    {
        var s = HomePage();
        if (Installer.Unfinished) s.Rows.Insert(0, new Row { Title = "Finish setting up this PC", Sub = "The first start didn't get to the end. This does it again; the PC restarts into Switcher OS afterwards", Run = () => FirstRun(again: true) });
        _p.Show(s);
    }

    Screen HomePage() => new()
    {
        Title = "Switcher OS " + Version,
        Sub = "A controller-first Home for a gaming PC. Your controller works everywhere, and Windows stays underneath.",
        Rows =
        {
            new Row { Title = InstallTitle, Sub = Installer.PreviousVersion != null ? $"Installs {Version} over the Switcher OS that is here. Your settings, files and apps stay as they are" : "Adds Switcher OS to the Windows you're using. Your files, apps and accounts stay as they are", Run = () => { if (Installer.OtherEditionInstalled) OtherEdition(); else BeforeInstall(); } },
            new Row { Title = "Make an install drive", Sub = "Turns a USB stick into a Windows 11 + Switcher OS installer for a fresh PC, set up with the controller", Run = PickWindows },
            new Row { Title = "Check for updates", Sub = "Looks for a newer Switcher OS on GitHub. Needs internet", Run = CheckUpdates },
            new Row { Title = "Close", Run = () => _p.Close() },
        },
    };

    /// <summary>Another edition is on this PC: say so and change nothing.</summary>
    void OtherEdition() => _p.Show(new Screen
    {
        Title = "A different edition is installed", Sub = Installer.EditionMessage + " Nothing was changed.", Back = Home,
        Rows = { new Row { Title = "Back", Run = Home }, new Row { Title = "Close", Run = () => _p.Close() } },
    });

    /// <summary>Installing again is also how a broken Switcher OS is repaired, so on a PC that has it the row says so.</summary>
    static string InstallTitle => Installer.PreviousVersion == null ? "Install on this PC" : "Repair or update this PC";

    /// <summary>Things worth knowing before anything is changed. Each is said once, and none of them blocks the way.</summary>
    void BeforeInstall()
    {
        var say = new Queue<(string Title, string Sub, string Go)>();
        if (Environment.OSVersion.Version.Build < 22000)
            say.Enqueue(("This PC doesn't have Windows 11", "Switcher OS is made for and tested on Windows 11. On this Windows, parts of it may not work.", "Install it anyway"));
        if (Installer.NewerInstalled)
            say.Enqueue(("A newer version is installed", $"This PC has Switcher OS {Installer.PreviousVersion}, and this setup has {Version}.", "Put the older version back"));
        if (Installer.OtherAccount() is { } o)
            say.Enqueue(("This would be set up for another account", $"You're signed in as {o.SignedIn}, but setup runs as {o.RunsAs}. Switcher OS would start for {o.RunsAs} and not for you. Sign in with an administrator account first, or make {o.SignedIn} one in Windows' settings.", $"Install it for {o.RunsAs}"));
        void Next()
        {
            if (!say.TryDequeue(out var w)) { Options(); return; }
            _p.Show(new Screen { Title = w.Title, Sub = w.Sub, Back = Home, Rows = { new Row { Title = "Back", Run = Home }, new Row { Title = w.Go, Run = Next } } });
        }
        Next();
    }

    // ---- the two optional things that use the internet

    void CheckUpdates()
    {
        if (!Installer.Online()) { Message("No internet connection", "Setup works without one. Connect and try again to look for a newer version.", Home); return; }
        Work(new[] { "Looking for a newer version", "Downloading", "Checking the download" }, s =>
        {
            var n = Online.Newer();
            if (n == null) throw new UpToDate();
            s.Step = 1; s.Percent = 0; _p.Redraw();
            var file = Online.Download(n.Value, pct => { if (pct != s.Percent) { s.Percent = pct; _p.Redraw(); } });
            s.Step = 2; s.Percent = -1; _p.Redraw();
            Say("Starting Switcher OS Setup " + n.Value.v);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file) { UseShellExecute = true });
            _p.BeginInvoke(() => _p.Leave());
        }, "The newer setup is starting", "This window closes by itself.");
    }
    sealed class UpToDate : Exception { }

    void Message(string title, string sub, Action back) => _p.Show(new Screen { Title = title, Sub = sub, Back = back, Rows = { new Row { Title = "OK", Run = back } } });

    /// <summary>The page to go back to from Report a problem. Null when that isn't open. Only used on the window's thread.</summary>
    Screen? _before;

    /// <summary>Report a problem, from any page. Nothing leaves the PC until "Send" is chosen, and everything in it can be read first.</summary>
    void ReportPage()
    {
        if (_p.Now.NoReport) return;
        _before = _p.Now;
        // Work that ends while this is open shows its result page when you go back, instead of taking this page away.
        _p.Instead = s => { if (_before == null || s.NoReport) return false; _before = s; return true; };
        void Back() { var b = _before!; _before = null; _p.Show(b); }
        string report; lock (_log) report = Online.Compose(_before.Title, _log);
        void Send(string text, string? saved)
        {
            _p.Show(new Screen { Title = "Sending", Sub = "One moment.", NoReport = true });
            Task.Run(() => { var said = Online.Send(text, saved); _p.Show(new Screen { Title = "Report a problem", Sub = said, NoReport = true, Back = Back, Rows = { new Row { Title = "Back", Run = Back } } }); });
        }
        bool online = Installer.Online();
        var page = new Screen
        {
            Title = "Report a problem", NoReport = true, Back = Back,
            Sub = "Sends the project what setup did on this PC: its log, the page you were on and the Windows version. Names, serial numbers and addresses are taken out. It's read with help from an AI and deleted from the project's mailbox within 90 days.",
        };
        page.Rows.Add(new Row { Title = online ? "Send the report" : "Save the report", Sub = online ? "Goes to the Switcher OS project. A copy stays on this PC" : "There's no internet right now. You can send it from this page later", Run = () => Send(report, null) });
        page.Rows.Add(new Row { Title = "Read it first", Sub = "Everything that's sent, apart from a random number that limits reports to three a day", Run = () => _p.Show(new Screen { Title = "Everything in the report", NoReport = true, Read = report, Back = () => _p.Show(page) }) });
        if (online && Online.Unsent() is { } old)
            page.Rows.Add(new Row { Title = "Send the report you saved", Sub = "From " + old.When.ToString("g") + ", when it couldn't be sent", Run = () => Send(old.Text, old.File) });
        page.Rows.Add(new Row { Title = "Back without sending", Run = Back });
        _p.Show(page);
    }

    void Options() => _p.Show(new Screen
    {
        Title = InstallTitle, Lit = 1, Back = Home,
        Sub = "Installs to " + Program.Dest + ". Remove it any time in Settings > Apps; everything it changed is put back.",
        Rows =
        {
            new Row { Title = "Install", Sub = "Takes a minute or two", Run = () => Work(InstallSteps, InstallHere, "", "", _inst.Result) },
            new Row { Title = "Controller drivers", Sub = "ViGEmBus and HidHide, skipped if they're already there", Get = () => _drivers, Set = v => _drivers = v },
            new Row { Title = "Steam and Brave", Sub = "Only the ones that are missing. The one step that needs internet; skipped without it", Get = () => _apps, Set = v => _apps = v },
            new Row { Title = "Start in game mode", Sub = "Home instead of the Windows desktop, now and at every sign-in. Off: a Game mode shortcut switches", Get = () => _gameMode, Set = v => _gameMode = v },
            new Row { Title = "Breeze cursor with shake-to-find", Get = () => _cursor, Set = v => _cursor = v },
            new Row { Title = "Open the driver finder page afterwards", Sub = "Snappy Driver Installer Origin, for graphics, Wi-Fi and other drivers", Get = () => _sdi, Set = v => _sdi = v },
        },
    });

    static readonly string[] InstallSteps = { "Copying Switcher OS", "Controller drivers", "Apps", "Start-up and shortcuts", "Starting" };

    void InstallHere(Screen s)
    {
        try { InstallAll(s); }
        catch (Exception e) { _inst.Stopped(e); throw; }
    }

    void InstallAll(Screen s)
    {
        void Step(int i) { s.Step = i; s.Lit = Math.Min(4, i + 1); _p.Redraw(); }
        _inst.NewRun();
        Step(0); _inst.StopSwitcher(); _inst.Extract();
        Step(1); if (_drivers) _inst.Drivers();
        Step(2); _inst.Runtime();
        if (_apps && !Installer.Online()) { Say("No internet connection: Steam and Brave were skipped. Everything else is installed; get them later from Home."); _inst.Skipped.Add("Steam and Brave were skipped: no internet."); }
        else if (_apps)
        {
            if (!Installer.HasSteam()) _inst.Winget("Valve.Steam", "Steam");
            if (!Installer.HasBrave()) _inst.Winget("Brave.Brave", "Brave");
        }
        if (_cursor) _inst.Cursor();
        Step(3); _inst.MergeConfig(keepShellMode: false, gameMode: _gameMode);
        _inst.ExtrasShortcut(); _inst.ModeShortcuts(); _inst.StartAtSignIn(); _inst.RegisterUninstall();
        Step(4); _inst.StartNow(); _inst.CheckRunning();
        if (_sdi) Installer.OpenAsUser(Installer.SdiPage);
    }

    // ---- install drive

    void PickWindows()
    {
        var files = DriveMaker.FindWindowsFiles();
        var s = new Screen
        {
            Title = "Which Windows file?", Lit = 1, Back = Home,
            Sub = files.Count > 0 ? "The stick is made from the Windows file (ISO) you downloaded from Microsoft. Windows 11 and Windows 11 IoT Enterprise LTSC both work."
                                  : "No Windows file found in Downloads, Desktop or Documents. Download the Windows 11 ISO from Microsoft, then look again.",
        };
        foreach (var f in files.Take(8)) s.Rows.Add(new Row { Title = f.Name, Sub = f.Where, Run = () => { _iso = f; PickStick(); } });
        s.Rows.Add(new Row { Title = "Get Windows 11 from Microsoft", Sub = "Opens Microsoft's download page: choose \"Download Windows 11 Disk Image (ISO)\"", Run = () => Installer.OpenAsUser(DriveMaker.MicrosoftPage) });
        s.Rows.Add(new Row { Title = "Look again", Run = PickWindows });
        s.Rows.Add(new Row { Title = "Choose the file myself", Sub = "Opens a file window (mouse or keyboard)", Run = Browse });
        _p.Show(s);
    }

    void Browse()
    {
        using var d = new OpenFileDialog { Filter = "Windows disc image (*.iso)|*.iso", Title = "Choose the Windows file" };
        if (d.ShowDialog(_p) == DialogResult.OK) { _iso = new WindowsFile(d.FileName, new FileInfo(d.FileName).Length); PickStick(); }
    }

    void PickStick()
    {
        var drives = DriveMaker.UsbDrives().OrderBy(d => d.HardDrive).ToList();
        long need = DriveMaker.Needs(_iso!.Bytes);
        string gb = DriveMaker.Gb(need);
        var s = new Screen
        {
            Title = "Which USB stick?", Lit = 2, Back = PickWindows,
            Sub = drives.Count > 0 ? $"Everything on the stick you pick will be erased. It needs room for {gb}." : $"No USB stick found. Plug one in with room for {gb}, then look again.",
        };
        foreach (var d in drives)
        {
            // Shown all the same, so nobody wonders where the stick is; the page behind it says why it can't be used.
            string? no = d.Holds(_iso.Path) ? "Your Windows file is on it. Copy the file to this PC first." : need > DriveMaker.Holds(d.Bytes) ? $"Too small: {gb} is needed." : null;
            var what = d.Size + (d.HardDrive ? "  ·  external hard drive" : "  ·  USB stick") + (d.On.Length > 0 ? "  ·  " + d.On : "");
            s.Rows.Add(new Row { Title = d.Name, Sub = no != null ? what + "  ·  " + no : what, Run = () => { if (no != null) Message("This one can't be used", d.Name + ": " + no, PickStick); else { _usb = d; ConfirmStick(); } } });
        }
        s.Rows.Add(new Row { Title = "Look again", Run = PickStick });
        _p.Show(s);
    }

    void ConfirmStick() => _p.Show(new Screen
    {
        Title = _usb!.HardDrive ? "Erase this hard drive?" : "Erase this stick?", Lit = 3, Back = PickStick,
        Sub = $"{_usb.Name} ({_usb.Size}{(_usb.On.Length > 0 ? ", " + _usb.On : "")}) is erased completely and becomes the install drive, made from {_iso!.Name}. This takes 10 to 30 minutes.",
        Rows =
        {
            new Row { Title = "Hold to erase the stick and make the drive", Hold = true, Run = () => Work(DriveMaker.Steps, s =>
            {
                var m = new DriveMaker(Say) { Progress = (step, pct) => { if (step >= 0) { s.Step = step; s.Percent = -1; s.Lit = Math.Min(4, step); } else s.Percent = pct; _p.Redraw(); } };
                m.Make(_iso!, _usb!);
            }, "The install drive is ready", "Plug it into the PC you want to set up and start that PC from the stick (usually F12, F11 or Esc right after switching on). Controller pages take it from there. The new Windows gets the time zone, keyboard and date format of this PC. Everything on the disk you choose there will be erased.") },
            new Row { Title = "Cancel", Run = PickStick },
        },
    });

    // ---- work in progress, then a result page

    /// <summary>result: for work that can finish with something missing. It is asked afterwards and replaces doneTitle and doneSub.</summary>
    void Work(string[] steps, Action<Screen> job, string doneTitle, string doneSub, Func<(string Title, string Sub)>? result = null)
    {
        var s = new Screen { Title = "Working", Sub = "Leave this open until it's finished.", Steps = steps };
        _work = s; _p.Show(s);
        Task.Run(() =>
        {
            try
            {
                job(s);
                _work = null;
                if (result != null) (doneTitle, doneSub) = result();
                var end = new Screen { Title = doneTitle, Sub = doneSub, Lit = 4, Rows = { new Row { Title = "Finish", Run = () => _p.Close() }, new Row { Title = "Back to the start", Run = Home } } };
                if (result != null && _inst.Problems.Count > 0) end.Rows.Insert(1, new Row { Title = "Report this problem", Sub = "Sends the log to the project so it can be fixed", Run = ReportPage });
                _p.Show(end);
            }
            catch (UpToDate) { _work = null; Message("You have the newest version", "Switcher OS " + Version + " is the newest one published.", Home); }
            catch (Exception e)
            {
                _work = null; Say("Stopped: " + e.Message);
                _p.Show(new Screen { Title = "That didn't work", Sub = e.Message, Note = Tail(), Rows = { new Row { Title = "Report this problem", Sub = "Sends the log to the project so it can be fixed", Run = ReportPage }, new Row { Title = "Back to the start", Run = Home }, new Row { Title = "Close", Run = () => _p.Close() } } });
            }
        });
    }

    // ------------------------------------------------------------------ first start after installing from the stick

    static readonly string[] FirstSteps = { "Copying Switcher OS", "Controller drivers", "Start-up", "Restarting" };

    /// <summary>Runs once, full screen, the first time the new Windows signs in. No questions: it ends with a restart into Switcher OS.</summary>
    public void FirstRun(bool again = false)
    {
        var s = new Screen { Title = "Setting up Switcher OS", Sub = "Almost there. This takes about a minute, then the PC restarts into Switcher OS.", Steps = FirstSteps, Lit = 1 };
        _work = s; _p.Show(s);
        bool desktopClosed = false;
        Installer.Unfinished = true;
        Task.Run(() =>
        {
            try
            {
                void Step(int i) { s.Step = i; s.Lit = i + 1; _p.Redraw(); }
                desktopClosed = Installer.CloseDesktop();
                _inst.Say(desktopClosed ? "Closed the Windows desktop for setup" : "The Windows desktop stayed open");
                Step(0); if (again) _inst.StopSwitcher(); _inst.Extract();
                Step(1); _inst.Drivers(quiet: true); _inst.Runtime();
                Step(2); _inst.MergeConfig(keepShellMode: false, gameMode: true, freshPc: true);
                _inst.ExtrasShortcut(); _inst.ModeShortcuts(); _inst.StartAtSignIn(); _inst.RegisterUninstall(); _inst.StartStraightIntoSwitcher();
                Installer.Unfinished = false;
                Step(3); Thread.Sleep(1500);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("shutdown.exe", "/r /t 0") { CreateNoWindow = true, UseShellExecute = false });
            }
            catch (Exception e)
            {
                _work = null; _inst.Say("Stopped: " + e.Message);
                if (desktopClosed) Installer.OpenDesktop();
                _p.Show(new Screen { Title = "Setup stopped", Sub = e.Message + "  Windows itself is installed and works. You can also try again later: open C:\\SwitcherOS\\SwitcherOS-Setup.exe and choose Finish setting up this PC.", Note = Tail(), Rows = { new Row { Title = "Try again", Run = () => FirstRun(again: true) }, new Row { Title = "Report this problem", Sub = "Sends the log to the project so it can be fixed", Run = ReportPage }, new Row { Title = "Go to the Windows desktop", Run = () => _p.Close() } } });
            }
        });
    }
}
