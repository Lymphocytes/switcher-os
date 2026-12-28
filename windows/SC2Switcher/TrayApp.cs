using SC2Switcher.Shell;
using SC2Switcher.UI;

namespace SC2Switcher;

/// <summary>Tray icon + wiring between the engine and the windows.</summary>
internal sealed class TrayApp : ApplicationContext
{
    readonly Engine _engine;
    SC2Switcher.Native.KeyboardNav? _keyNav;
    Updater? _updater;
    System.Threading.Timer? _mailboxTimer;
    SC2Switcher.Native.Signals? _signals;
    readonly SessionEnd.Listener _sessionEnd = new(); // tells the --watch helper that Windows is closing
    readonly NotifyIcon _tray;
    readonly OverlayMenu _menu;
    readonly LibraryForm _library;
    readonly TaskManagerScreen _tasks;
    readonly AutoKeyboard _keyboard;
    readonly HomeScreen _home;
    readonly AppsScreen _apps;
    readonly SettingsHub _hub;
    readonly SC2Switcher.Shell.ModePopup _modePopup;
    readonly FilesScreen _files;
    readonly BraveMode _brave;
    readonly System.Windows.Forms.Timer _fg = new() { Interval = 1000 };
    readonly System.Windows.Forms.Timer _front = new() { Interval = 250 }; // which app is in front, so it gets its controller mode soon after it opens

    public TrayApp(bool startInTray)
    {
        var cfg = Config.Load(); Layouts.Starting?.Invoke(cfg);
        _engine = new Engine(cfg, SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext());

        Theme.Changed += Theme.Share; // Switcher Browser follows the look
        Theme.Apply(cfg.Theme, ""); Theme.Share();
        Backdrop.Prepare(Screen.PrimaryScreen!.Bounds.Size, cfg.HomeWallpaper);
        _engine.StatusChanged += () => { if (ThemePicker.Instance is not { Visible: true }) Theme.Apply(_engine.Config.Theme, _engine.Connected ? _engine.ControllerKind : ""); }; // the look and the button names follow the controller
        new ThemePicker(_engine);

        _menu = new OverlayMenu(_engine, ShowHome, ExitApp, () => _tasks!.Open());
        _library = new LibraryForm(_engine, AddGameFromFile);
        _tasks = new TaskManagerScreen(_engine);
        SC2Switcher.Shell.ControllerKeyboard.Instance = new SC2Switcher.Shell.ControllerKeyboard(_engine);
        if (!cfg.ControllerKeyboardSet) { cfg.KeyboardKind = KeyboardKind.Controller; cfg.AutoKeyboard = true; cfg.ControllerKeyboardSet = true; cfg.Save(); }
        _keyboard = new AutoKeyboard(_engine);
        _apps = new AppsScreen(_engine, () => Home.PinsChanged());
        _hub = new SettingsHub(_engine, OpenSettings);
        _modePopup = new SC2Switcher.Shell.ModePopup(_engine);
        _engine.QamTapped += () => _modePopup.ShowPopup();
        _engine.QamHeld += () => ReplayMenu.Record(_engine);
        LayoutScreen.Instance = new LayoutScreen(_engine);
        _menu.OpenWinSettings = sec => _hub.OpenSection(sec);
        SC2Switcher.Shell.Hub.Hub.Start(_engine);
        _brave = new BraveMode(_engine);
        new SC2Switcher.Shell.AppReaper(_engine);
        new SC2Switcher.Shell.ExplorerGuard(_engine);
        var steam = new SC2Switcher.Shell.SteamScreen(_engine);
        ShellMode.OpenSteam = () => steam.Open();
        ShellMode.AskFirst = new StillOpenScreen(_engine).Ask;
        ShellMode.SteamPanel = steam;
        var controls = new SC2Switcher.Shell.ControlsScreen(_engine, (exe, name, keys, back) => LayoutScreen.Instance!.OpenFor(exe, name, keys, back));
        GameLaunch.ShowControls = g => controls.Open(g);
        Simulator.Dump = () =>
        {
            var fg = SC2Switcher.Native.Win.GetForegroundWindow();
            SC2Switcher.Native.Win.GetWindowThreadProcessId(fg, out uint pid);
            string proc = "?"; try { proc = System.Diagnostics.Process.GetProcessById((int)pid).ProcessName; } catch { }
            var sb = new System.Text.StringBuilder(256);
            GetWindowTextW(fg, sb, 256);
            return $"  fg: {proc} \"{sb}\" {fg}\n  nav: {_engine.TopNavName}  mode: {_engine.Mode}\n  menu: {_menu.DebugState}\n  home: front={Home.IsInFront}{(Home is HomeScreen ? "" : " " + Home + " | " + Guide)}\n  brave: {_brave.DebugState}\n  kb: {(SC2Switcher.Shell.ControllerKeyboard.Instance?.Visible == true ? "open" : "closed")}\n  tasks: {_tasks.DebugState}\n  apps: {_apps.DebugState}";
        };
#if TEST_HOOK
        new Simulator(_engine);
#endif
        _menu.PipOpen = () => _brave.PipOpen;
        _menu.OpenPip = () => _brave.ControlPip();
        _menu.ClosePip = () => _brave.ClosePip();
        _menu.PipBigger = () => _brave.PipBigger();
        _menu.PipSmaller = () => _brave.PipSmaller();
        _menu.PipMove = () => _brave.PipMove();
        _menu.PipTogglePin = () => _brave.PipTogglePin();
        _menu.PipToggleMax = () => _brave.PipToggleMax();
        _menu.PipToggleMin = () => _brave.PipToggleMin();
        _menu.PipAdjust = () => _brave.PipStartAdjust();
        _menu.PipStick = r => _brave.PipStick(r);
        _menu.PipPinned = () => _brave.PipPinned;
        _menu.PipMaxed = () => _brave.PipMaxed;
        _menu.PipMinned = () => _brave.PipMinned;
        _menu.PipCorner = () => _brave.PipCornerName;
        _menu.MenuShown = () => _brave.OnMenuShown();
        _menu.MenuHidden = () => _brave.OnMenuHidden();
        _files = new FilesScreen(_engine, (name, path) => AddCustomGame(name, path, null));
        var wallpaper = new SC2Switcher.Shell.WallpaperScreen(_engine, (exts, done) => _files.OpenPicker("Choose a picture", exts, Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), done));
        ShellMode.OpenWallpaper = () => wallpaper.Open();
        ShellMode.PickFile = _files.OpenPicker;
        var search = new SC2Switcher.Shell.SearchScreen(_engine, sec => _hub.OpenSection(sec), q => { if (_brave.BrowserPath() != null) _brave.Launch(q); else OpenBrowser(); });
        ShellMode.OpenWeb = url => { if (_brave.BrowserPath() == null) return false; _brave.Launch(url); return true; };
        ShellMode.OpenSearch = () => search.Open(); ShellMode.SearchFor = q => search.OpenWith(q);
        ShellMode.OpenFiles = folder => { if (Home.Visible || ShellOn) _files.Open(folder); else ShellMode.OpenFilesFallback(folder); };
        _home = new HomeScreen(_engine, OpenLibrary, () => _tasks.Open(), OpenSettings, () => _menu.ShowMenu(), () => _apps.Open(), ShowDesktop,
            () => _hub.Open(), OpenBrowser, AddGameFromApps, AddGameFromFile);
        _parts = new LayoutParts
        {
            Engine = _engine, ShowHome = ShowHome, OpenLibrary = OpenLibrary, OpenTasks = () => _tasks.Open(), OpenControllerSettings = OpenSettings, OpenMenu = () => _menu.ShowMenu(),
            OpenApps = () => _apps.Open(), Desktop = ShowDesktop, OpenSettings = () => _hub.Open(), OpenSection = sec => _hub.OpenSection(sec), OpenBrowser = OpenBrowser,
            SearchWeb = q => { if (_brave.BrowserPath() != null) _brave.Launch(q); else OpenBrowser(); }, AddFromApps = AddGameFromApps, AddFromFile = AddGameFromFile,
            MenuShown = () => _brave.OnMenuShown(), MenuHidden = () => _brave.OnMenuHidden(), GameMode = () => ShellOn,
        };
        PickLayout();
        // A theme with its own Home takes over once it's chosen, not while it's only being looked at in the picker.
        Theme.Changed += () => { if (ThemePicker.Instance is not { Visible: true }) PickLayout(); };
        ThemePicker.Instance!.VisibleChanged += (_, _) => { if (!ThemePicker.Instance.Visible) PickLayout(); };
        UiSound.Enabled = cfg.UiSounds;
        _engine.HomeTapped += OnHomeTapped;
        _menu.IsGameMode = () => ShellOn;
        _menu.SetGameMode = on => { SetShellMode(on); _engine.UpdatePointer(); };
        _menu.OpenKeyboard = () => { var t = new System.Windows.Forms.Timer { Interval = 350 }; t.Tick += (_, _) => { t.Dispose(); _keyboard.OpenNow(); }; t.Start(); }; // after the menu has given the app back its focus
        new LayoutOnScreen(_engine) { ShowMenu = () => { if (!MenuOpen) Guide.ShowMenu(); }, ShowHome = ShowHome, ShowModes = () => _modePopup.ShowPopup(), ShowKeyboard = () => _keyboard.OpenNow() };
        ShellMode.SetEnabled = SetShellMode;

        // The desktop says when its taskbar starts, and the icon is added again then. Windows keeps that message from programs that run as
        // administrator unless they ask for it, so the icon stayed away when the desktop only started after the switcher.
        ChangeWindowMessageFilter(RegisterWindowMessage("TaskbarCreated"), 1 /*MSGFLT_ADD*/);
        _tray = new NotifyIcon { Icon = Theme.AppIcon(), Text = "Steam Controller mode switcher", Visible = true };
        _tray.ContextMenuStrip = BuildTrayMenu();
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ToggleMenu(); };
        _engine.StatusChanged += UpdateTray;

        SC2Switcher.Shell.WindowFit.Start(_engine);
        // closed the last app and only the bare desktop is left: back to Home
        void FromDesktop()
        {
            if (!ShellOn || Home.IsInFront || MenuOpen) return;
            // A screen of ours may still be showing while the hidden desktop gets the keys: Windows gives them to it when a game closes or Explorer starts.
            if (!ScreenForm.BringFront()) ShowHome();
        }
        SC2Switcher.Shell.WindowFit.DesktopInFront += FromDesktop;
        // Windows only tells when the front window changes. When the desktop had the keyboard already as the switcher started, nobody says so.
        int stuck = 0;
        _fg.Tick += (_, _) =>
        {
            stuck = ShellOn && !_engine.Away && !MenuOpen && WindowFit.DesktopHasKeys ? stuck + 1 : 0;
            if (!HiddenDesktopRule.GoBack(stuck, Environment.TickCount64 - ShellMode.LastLaunch)) return;
            Program.Trace("the hidden desktop has the keyboard: back to our screen"); stuck = 0;
            FromDesktop();
        };
        _front.Tick += (_, _) => _engine.CheckForeground();
        _fg.Tick += (_, _) => { Quiet.Check(MenuOpen); SC2Switcher.Shell.Perf.PerfOverlay.Tick(MenuOpen); SC2Switcher.Shell.Perf.SteamDisplay.Tick(); if (ShellOn) ShellMode.HideTaskbar(); };
        SC2Switcher.Shell.Perf.PerfOverlay.Start(cfg);
        SC2Switcher.Shell.Perf.SteamDisplay.Start(cfg);
        _fg.Start(); _front.Start();
        Quiet.Slim += () =>
        {
            Covers.Slim(40); if (!_files.Visible) IconCache.ForgetFiles();
            Task.Run(() => { GC.Collect(2, GCCollectionMode.Aggressive, true, true); GC.WaitForPendingFinalizers(); });
        };

        int back = 0; // seconds left to look whether the window you were in has the keyboard again
        _fg.Tick += (_, _) =>
        {
            bool away = SessionLock.Now;
            if (_engine.Away && !away) back = 5;
            _engine.Away = away;
            if (away || back == 0) return;
            back--;
            // Without the Windows desktop, nothing gives the keyboard back after the lock screen: no window is in front at all.
            if (back < 4 && ShellOn && WindowFit.NobodyInFront && !WindowFit.GiveBack() && !ScreenForm.BringFront()) ShowHome();
        };
        // Windows says so the moment it locks; the check above follows a full second later, and is the one that notices the unlocking.
        var here = SynchronizationContext.Current;
        Microsoft.Win32.SystemEvents.SessionSwitch += (_, e) =>
        {
            if (e.Reason is not (Microsoft.Win32.SessionSwitchReason.SessionLock or Microsoft.Win32.SessionSwitchReason.ConsoleDisconnect or Microsoft.Win32.SessionSwitchReason.RemoteDisconnect)) return;
            _engine.Away = true;
            here?.Post(_ => { _fg.Stop(); _fg.Start(); }, null);
        };

        // First run after this fix: stop Windows from turning the controller's Guide button into ms-gamebar popups.
        if (!cfg.GameBarFixApplied)
        {
            GameBar.SetControllerOpensGameBar(false);
            cfg.GameBarFixApplied = true;
            cfg.Save();
        }
        Program.Trace("ctor: windows built");
        _sessionEnd.Asked = () => WindowsParts.SkipDesktopNextTime(cfg);
        _sessionEnd.GoesOn = WindowsParts.KeepDesktopNextTime;
        if (!cfg.ShellMode || !cfg.WindowsPartsOff) WindowsParts.PutBack(); // a previous run that died in game mode: Windows parts back
        // A previous run that died may have left the taskbar hidden. In game mode it stays hidden, and so does the note of how you had it:
        // the taskbar may not be running yet, and reading it again would lose your choice.
        if (!cfg.ShellMode) ShellMode.RestoreIfLeftHidden();
        Program.Trace("engine start");
        _engine.Start();
        try { SC2Switcher.Controller.ControllerFix.EndLeftTrial(_engine); } catch { }
        try { _keyNav = new SC2Switcher.Native.KeyboardNav(_engine.KeyNav, _engine.HomeTapFromKeyboard); } catch (Exception e) { Program.Trace("keyboard nav: " + e.Message); }
        ThreadPool.QueueUserWorkItem(_ => SC2Switcher.Shell.WindowFit.StopBundledMagpie());   // the scaler bundled up to 1.2
        _updater = new Updater(_engine);
        // Answers to sent controller reports (nothing happens while the mailbox is switched off).
        _mailboxTimer = new System.Threading.Timer(_ => { try { SC2Switcher.Controller.Mailbox.CheckDue(); } catch { } }, null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
        // The "Game mode" and "Controller menu" shortcuts on the desktop and in Start.
        var ui = SynchronizationContext.Current;
        _signals = new SC2Switcher.Native.Signals(
            () => ui?.Post(_ => { Program.Trace("shortcut: game mode"); if (!_engine.Config.ShellMode) { SetShellMode(true); _engine.UpdatePointer(); } else ShowHome(); }, null),
            () => ui?.Post(_ => { Program.Trace("shortcut: controller menu"); if (!MenuOpen) Guide.ShowMenu(); }, null),
            () => ui?.Post(_ => { Program.Trace("shortcut: fix controller"); SC2Switcher.UI.ControllerHelp.OpenFix(_engine); }, null),
            () => ui?.Post(_ => { Program.Trace("shortcut: report a problem"); SC2Switcher.UI.ControllerHelp.OpenReport(_engine); }, null));
        Program.Trace("engine started");
        Task.Run(() => WindowsParts.StartSkippedDesktop(cfg));
        if (cfg.HomeReopensApp) Watcher.Ensure();
        Program.Trace("shell mode = " + cfg.ShellMode + ", profiles = " + cfg.Profiles.Count + ", pins = " + cfg.PinnedApps.Count);
        if (cfg.ShellMode) EnterShell();
        else if (cfg.ShowMenuOnStart && !startInTray) Guide.ShowMenu();
        SC2Switcher.Shell.Hub.LinkMenu.StartQuietly();
    }

    LayoutParts _parts = new();
    (IHome Home, IGuide Guide)? _own;    // the current theme's own Home and menu, if it has them
    IHome Home => _own?.Home ?? _home;
    IGuide Guide => _own?.Guide ?? _menu;

    void PickLayout()
    {
        if (_ending) return;
        var next = Layouts.For(Theme.L, _parts);
        if (ReferenceEquals(next?.Home, _own?.Home)) return;
        var old = Home; bool on = old.Visible;
        Guide.HideMenu();
        _own = next;
        if (!on) return;
        Home.ShowHome();
        old.CloseHome();
        Task.Run(() => { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }); // the other layout's pictures go now, not some day
    }
    bool _ending;

    bool ShellOn => _engine.InGameMode;

    // ------------------------------------------------------------------ shell mode

    public void SetShellMode(bool on)
    {
        _engine.Config.ShellMode = on;
        _engine.Config.Save();
        if (on) EnterShell(); else LeaveShell();
    }

    void EnterShell()
    {
        _engine.DesktopBreak = false;
        SeedPins();
        Watcher.Ensure(); // brings the taskbar back if the switcher dies
        Program.Trace("hide taskbar");
        ShellMode.HideTaskbar();
        Program.Trace("show home");
        Home.ShowHome();
        Program.Trace("home shown");
        BootSplash.HomeReady();
        WindowsParts.GameModeOn(_engine.Config);
        _engine.UpdatePointer();
    }

    void LeaveShell()
    {
        ScreenForm.CloseAll(); // Settings, Files and the rest would stay over the desktop
        Home.CloseHome();
        WindowsParts.PutBack();
        ShellMode.RestoreTaskbar();
        _engine.UpdatePointer();
    }

    /// <summary>"Windows desktop" tile: normal taskbar and desktop until Home is pressed again.</summary>
    void ShowDesktop()
    {
        _engine.DesktopBreak = true;
        ScreenForm.CloseAll();
        Home.CloseHome();
        WindowsParts.DesktopBack();
        ShellMode.RestoreTaskbar();
        _engine.UpdatePointer();
    }

    void ShowHome()
    {
        if (!_engine.Config.ShellMode) { OpenLibrary(); return; } // without shell mode, "Home" in the menu is the library
        if (_engine.DesktopBreak) { EnterShell(); return; }
        ScreenForm.CloseAll();
        Home.ShowHome();
    }

    /// <summary>Opens the web browser.</summary>
    void OpenBrowser()
    {
        if (_brave.BrowserPath() != null) { _brave.Launch(); return; } // Switcher Browser (or Brave), driven with the Xbox-style cursor
        ShellMode.Launch("https://www.google.com/"); // neither is there: whatever browser Windows uses
    }

    void AddGameFromApps() => _apps.OpenPicker(a =>
    {
        AddCustomGame(a.Name, "shell:AppsFolder\\" + a.Id, null);
    });

    void AddGameFromFile() => _files.OpenPicker("Add a game", new[] { ".exe", ".lnk", ".url", ".bat", ".cmd" }, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        f => AddCustomGame(Path.GetFileNameWithoutExtension(f), f, null));

    void AddCustomGame(string name, string path, string? image)
    {
        var list = _engine.Config.CustomGames;
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var had = list.FirstOrDefault(g => string.Equals(g.Path, path, StringComparison.OrdinalIgnoreCase));
        if (had != null) had.Added = now; // back among the newest on Home
        else list.Add(new CustomGame { Name = name, Path = path, Image = image, Added = now });
        _engine.Config.Save();
        Home.GamesChanged();
        var said = had != null ? $"{had.Name} is already in Games" : $"Added {name} to Games";
        if (_library.Visible) { _library.Reload(); _library.Say(said); } else Home.ShowToast(said);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, System.Text.StringBuilder sb, int max);

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ChangeWindowMessageFilter(uint msg, uint action);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);

    static bool AppInFront()
    {
        var fg = SC2Switcher.Native.Win.GetForegroundWindow();
        if (fg == IntPtr.Zero) return false;
        SC2Switcher.Native.Win.GetWindowThreadProcessId(fg, out uint pid);
        if (pid == Environment.ProcessId) return false;
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById((int)pid);
            return p.ProcessName is not ("explorer" or "ShellExperienceHost" or "StartMenuExperienceHost" or "SearchHost" or "TextInputHost" or "LockApp");
        }
        catch { return false; }
    }

    bool MenuOpen => _menu.Visible || Guide.Visible || ReplayMenu.IsOpen;
    void CloseMenus() { if (_menu.Visible) _menu.HideMenu(); if (Guide.Visible) Guide.HideMenu(); ReplayMenu.Shut(); }
    void ToggleMenu() { if (MenuOpen) CloseMenus(); else Guide.ShowMenu(); }

    void OnHomeTapped()
    {
        if (!_engine.Config.ShellMode) { ToggleMenu(); return; }
        // Console-style: Home takes you home; tapping it again on the Home screen opens the guide menu.
        if (MenuOpen) { CloseMenus(); return; }
        // Home in front (or still in charge while a notification pop-up holds the focus): open the menu
        if ((Home.IsInFront || (Home.NavOpen && !AppInFront())) && !_engine.DesktopBreak) { Guide.ShowMenu(); return; }
        // An app is in front (a game, Brave, anything that isn't ours or the desktop): Home opens the controller menu over it.
        if (AppInFront()) { Guide.ShowMenu(); return; }
        ShowHome();
    }

    /// <summary>First time in shell mode: pin a few apps the user has, so Home isn't empty.</summary>
    void SeedPins()
    {
        var cfg = _engine.Config;
        if (cfg.PinsInitialized) return;
        string[] wanted = { "Steam", "File Explorer", "Brave", "Firefox", "Microsoft Edge", "Settings" };
        var ui = SynchronizationContext.Current;
        var t = new Thread(() =>
        {
            var apps = AppCatalog.LoadApps();
            // Home may be drawing the pins right now, so they're added on its own thread.
            void Pin(object? _)
            {
                foreach (var w in wanted)
                {
                    var a = apps.FirstOrDefault(x => string.Equals(x.Name, w, StringComparison.OrdinalIgnoreCase));
                    if (a != null && !cfg.PinnedApps.Any(p => p.Id == a.Id)) cfg.PinnedApps.Add(new PinnedApp { Name = a.Name, Id = a.Id });
                }
                cfg.PinsInitialized = true;
                cfg.Save();
                try { Home.PinsChanged(); } catch { }
            }
            if (ui != null) ui.Post(Pin, null); else Pin(null);
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    // ------------------------------------------------------------------ tray

    ContextMenuStrip BuildTrayMenu()
    {
        var m = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()), BackColor = Color.FromArgb(32, 32, 32), ForeColor = Color.White };
        m.ItemAdded += (_, e) => { e.Item.ForeColor = Color.White; if (e.Item is ToolStripMenuItem mi) mi.DropDown.BackColor = Color.FromArgb(32, 32, 32); };
        m.Items.Add("Show menu", null, (_, _) => Guide.ShowMenu());
        m.Items.Add("Home screen", null, (_, _) => ShowHome());
        m.Items.Add("Recent Apps", null, (_, _) => _tasks.Open());
        m.Items.Add("Game library", null, (_, _) => OpenLibrary());
        var shell = new ToolStripMenuItem("Game mode (Home replaces taskbar && Start)", null, (_, _) => SetShellMode(!_engine.Config.ShellMode));
        m.Items.Add(shell);
        m.Items.Add(new ToolStripSeparator());
        foreach (var mode in new[] { Mode.Xbox, Mode.PlayStation, Mode.KeyboardMouse, Mode.Off })
        {
            var mm = mode;
            var item = new ToolStripMenuItem(ModeName(mode), null, (_, _) => _engine.SetMode(mm)) { Tag = mode };
            m.Items.Add(item);
        }
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("Controller layout…", null, (_, _) => OpenSettings());
        m.Items.Add("Exit (give controller back to Steam)", null, (_, _) => ExitApp());
        m.Items.Add("Exit completely (Home won't reopen it)", null, (_, _) => { Watcher.StopRunning(); ExitApp(); });
        m.Opening += (_, _) =>
        {
            shell.Checked = _engine.Config.ShellMode;
            foreach (ToolStripItem i in m.Items)
                if (i is ToolStripMenuItem t && t.Tag is Mode md) t.Checked = md == _engine.PickedMode;
        };
        return m;
    }

    public static string ModeName(Mode m) => m switch
    {
        Mode.Xbox => "Xbox controller", Mode.PlayStation => "PlayStation controller",
        Mode.KeyboardMouse => "Keyboard && mouse (games)", Mode.Desktop => "Desktop", _ => "Steam Controller (nothing hidden)",
    };

    void UpdateTray()
    {
        var t = $"Steam Controller · {ModeName(_engine.Mode).Replace("&&", "&")}" + (_engine.Connected ? "" : " · not connected");
        _tray.Text = t.Length > 63 ? t[..63] : t;
    }

    void OpenLibrary() => _library.Open();

    void OpenSettings() => LayoutScreen.Instance!.OpenFor(null, null);

    void ExitApp()
    {
        Watcher.MainCloses();
        _fg.Stop(); _front.Stop();
        SC2Switcher.Shell.Perf.FrameTrace.StopNow();
        _tray.Visible = false;
        _ending = true;
        CloseMenus();
        Home.CloseHome();
        _apps.CloseScreen();
        WindowsParts.PutBack();     // everything game mode turned off in Windows comes back
        ShellMode.RestoreTaskbar(); // never leave Windows without a taskbar
        SC2Switcher.Native.PointerHider.Restore();
        _library.CloseLibrary();
        LayoutScreen.Instance?.CloseScreen();
        _tasks.CloseScreen();
        _keyboard.Dispose();
        _engine.Dispose();
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        _keyNav?.Dispose();
        _updater?.Dispose(); _signals?.Dispose(); _mailboxTimer?.Dispose();
        if (disposing) { _tray.Dispose(); _menu.Dispose(); _library.Dispose(); LayoutScreen.Instance?.Dispose(); _home.Dispose(); _apps.Dispose(); }
        base.Dispose(disposing);
    }
}
/// <summary>Dark colours for the tray menu (it's a classic WinForms menu, which doesn't follow Windows dark mode by itself).</summary>
internal sealed class DarkMenuColors : ProfessionalColorTable
{
    static readonly Color Bg = Color.FromArgb(32, 32, 32), Hover = Color.FromArgb(60, 60, 60), Line = Color.FromArgb(70, 70, 70);
    public override Color ToolStripDropDownBackground => Bg;
    public override Color ImageMarginGradientBegin => Bg;
    public override Color ImageMarginGradientMiddle => Bg;
    public override Color ImageMarginGradientEnd => Bg;
    public override Color MenuBorder => Line;
    public override Color MenuItemBorder => Hover;
    public override Color MenuItemSelected => Hover;
    public override Color MenuItemSelectedGradientBegin => Hover;
    public override Color MenuItemSelectedGradientEnd => Hover;
    public override Color SeparatorDark => Line;
    public override Color SeparatorLight => Bg;
    public override Color CheckBackground => Hover;
    public override Color CheckSelectedBackground => Hover;
}