using SC2Switcher.Controller;
using SC2Switcher.Mapping;
using SC2Switcher.Native;
using SC2Switcher.Output;

namespace SC2Switcher;

public enum NavKey { Up, Down, Left, Right, A, B, X, Y, LB, RB, Menu, View, QAM }

/// <summary>A full-screen or overlay UI that takes controller input while it's open.</summary>
public interface INavigable
{
    bool NavOpen { get; }
    void Nav(NavKey key);
    /// <summary>Text is being typed here now: holding X keeps deleting. (Elsewhere X removes things, once per press.)</summary>
    bool HoldX => false;
}

/// <summary>Controls for a window of another program (the browser): they get the buttons while that window is in front, not one of ours.</summary>
public interface IAppNav { bool AppInFront { get; } }
/// <summary>A controller UI that reads the sticks itself (analog cursor): the left stick then isn't turned into D-pad presses.</summary>
public interface IWantsSticks { }
/// <summary>A screen that can say beforehand whether a key does anything there: no sound for one that doesn't.</summary>
public interface IKnowsKeys { bool Does(NavKey key); }
/// <summary>The pop-up keyboard: what it types goes to the app in front.</summary>
public interface ITypesInApps { }
/// <summary>Pop-ups that float over everything (controller menu, keyboard, resize): a page that gets focus underneath doesn't take the controller from them.</summary>
public interface IOverlayNav { }
/// <summary>
/// A screen that asks you to press buttons to see if they work. It gets every controller state first and leaves in it only what may
/// still work the screen. TestingNow: Home then doesn't open the menu either.
/// </summary>
internal interface ITestsButtons { void Test(ref TritonState s); bool TestingNow { get; } }

/// <summary>Owns the controller connection, the active mode/profile, and routes input to outputs or UI.</summary>
internal sealed class Engine : IDisposable
{
    public Config Config { get; }
    public SteamCutoff Cutoff { get; }
    readonly SynchronizationContext _ui;
    readonly object _lock = new();
    readonly object _modeLock = new();
    readonly Dictionary<string, IPad> _devices = new(StringComparer.OrdinalIgnoreCase);
    readonly Processor _proc = new();
    readonly Thread _scanThread, _rumbleThread, _clockThread;
    volatile bool _stop;

    IPad? _active;
    XInputPads? _xinput;
    XusbPads? _xusb;
    long _xusbStartedAt;
    Profile? _desktopProfile, _sharedProfile;
    /// <summary>What the buttons do now: the app's own controls, or the ones every game has.</summary>
    Profile Controls
    {
        get
        {
            var p = ActiveProfile; var d = Config.ControlsOf(p); if (ReferenceEquals(d, p)) return p;
            // Made once, and again when the layout was changed: this is asked for every report of the controller.
            var s = _sharedProfile;
            if (s == null || s.Mode != p.Mode || !ReferenceEquals(s.Executables, p.Executables) || !ReferenceEquals(s.PadLayout, d.PadLayout) || !ReferenceEquals(s.KeysLayout, d.KeysLayout) || s.UsePadLayout != d.UsePadLayout || s.UseKeysLayout != d.UseKeysLayout) _sharedProfile = s = d.For(p);
            return s;
        }
    }
    IOutput? _output;
    bool _outputNeutral;
    Mode _appliedMode = (Mode)(-1);
    public string? OutputProblem { get; private set; }

    // Home button
    long _homeDownAt = -1;
    bool _homeOtherPressed, _guideHeld;

    // Navigation
    readonly List<INavigable> _navStack = new();
    NavKey? _repeatKey;
    long _repeatAt, _deleteAt;
    TritonButtons _prevButtons;
    NavKey? _prevStickDir;

    // Startup chime: once per run, and again after the controller has been gone for a while.
    long _lastStateAt = long.MinValue / 2;
    bool _chimeScheduled, _chimed;

    // Rumble
    byte _rumbleLow, _rumbleHigh;
    bool _rumbleSentZero = true;

    public Profile ActiveProfile { get; private set; }
    public string? ForegroundExe { get; private set; }
    /// <summary>The latest controller state (for UIs that read the sticks themselves).</summary>
    public TritonState LastState;
    public event Action? StatusChanged;
    public event Action? HomeTapped;
    /// <summary>••• tapped while no menu is open.</summary>
    public event Action? QamTapped;
    /// <summary>••• held in a game, with the capture button on: asks for a recording, or stops the one that runs.</summary>
    public event Action? QamHeld;

    public Engine(Config cfg, SynchronizationContext ui)
    {
        Config = cfg;
        _ui = ui;
        Cutoff = new SteamCutoff(cfg);
        ActiveProfile = cfg.Default;
        _scanThread = new Thread(ScanLoop) { IsBackground = true, Name = "SC2 scan" };
        _rumbleThread = new Thread(RumbleLoop) { IsBackground = true, Name = "SC2 rumble" };
        _clockThread = new Thread(ClockLoop) { IsBackground = true, Name = "SC2 layout clock" };
    }

    public void Start()
    {
        _scanThread.Start();
        _rumbleThread.Start();
        _clockThread.Start();
        // Xbox pads are read straight from Microsoft's Xbox driver; XInput's numbered slots are only a fallback.
        if (Config.OtherControllers) { if (Config.XboxThroughXInput) _xinput = new XInputPads(AddPad); else { _xusb = new XusbPads(AddPad); _xusbStartedAt = Environment.TickCount64; } GameInputShare.Start(); }
        SC2Switcher.Native.KeyboardNav.RealMouseMoved += OnRealMouse;
        GenericHidPad.MapFor = k => { var m = Config.PadMaps; return m.TryGetValue(k, out var v) ? v : null; };
        ApplyModeAsync();
    }

    // ------------------------------------------------------------------ status

    public bool Connected { get { if (Simulator.Running) return true; lock (_lock) return _active != null && _active.WirelessConnected && (DateTime.UtcNow - _active.LastStateUtc).TotalSeconds < 3; } }
    public string ConnectionText { get { lock (_lock) return _active == null ? "" : _active is TritonDevice ? _active.Connection : (_active.Kind + ", " + _active.Connection).TrimEnd(' ', ','); } }
    /// <summary>"Steam Controller", "DualSense", "Xbox controller", ...</summary>
    public string ControllerKind { get { lock (_lock) return _active?.Kind ?? ""; } }
    /// <summary>The controller in use is a real Xbox or PlayStation controller (not the Steam Controller or another kind).</summary>
    public bool ActiveIsXboxOrPlayStation { get { lock (_lock) return _active is XusbPad or XInputPad or SonyPad; } }
    /// <summary>Whether the controller in use would stop working without Bluetooth. An Xbox controller only says it's wireless, so that counts too.</summary>
    public bool ActiveNeedsBluetooth { get { lock (_lock) return _active is { } p && !(p is TritonDevice { IsPuck: true })
        && (p.Connection is "Bluetooth" or "Wireless" || p.Path.Contains("00001812", StringComparison.OrdinalIgnoreCase)); } }
    public int Battery { get { lock (_lock) return _active?.Battery ?? -1; } }
    public bool Charging { get { lock (_lock) return _active?.Charging ?? false; } }
    /// <summary>Set when a full-screen game without its own profile is in front.</summary>
    public bool FullscreenOverride { get; private set; }
    /// <summary>Set while the built-in browser is in front: the controller works as a mouse there.</summary>
    public bool BrowserOverride { get; private set; }
    public Mode Mode => BrowserOverride ? Mode.KeyboardMouse : FullscreenOverride ? Config.FullscreenGameMode : !Config.AutoSwitchProfiles || ActiveProfile.FollowsDefaultMode ? Config.Default.Mode : ActiveProfile.Mode;
    public string ProfileLabel => BrowserOverride ? "Browser" : FullscreenOverride ? "Full-screen game" : (Config.AutoSwitchProfiles ? ActiveProfile : Config.ControlsOf(ActiveProfile)).Name;

    static readonly Mode[] Cycle = { Mode.Xbox, Mode.PlayStation, Mode.KeyboardMouse, Mode.Off };
    public void CycleMode(int dir = 1)
    {
        int i = Array.IndexOf(Cycle, Mode);
        SetMode(Cycle[(i + dir + Cycle.Length) % Cycle.Length]);
    }

    public IEnumerable<string> Problems
    {
        get
        {
            if (Cutoff.Problem != null && Config.CutOffSteam) yield return Cutoff.Problem;
            if (OutputProblem != null) yield return OutputProblem;
        }
    }

    void RaiseStatus() => _ui.Post(_ => StatusChanged?.Invoke(), null);

    // ------------------------------------------------------------------ navigation routing

    /// <summary>
    /// The PC is locked or shows another user: our screens, the Home button and the pop-ups don't listen, or anyone could use
    /// them without the password. The controller itself still works, so it can be used to sign in.
    /// </summary>
    public volatile bool Away;

    public void PushNav(INavigable n)
    {
        lock (_lock)
        {
            _navStack.Remove(n);
            if (n is IOverlayNav) { _navStack.Add(n); return; }
            int at = _navStack.FindIndex(x => x is IOverlayNav && x.NavOpen);
            if (at < 0) _navStack.Add(n); else _navStack.Insert(at, n);
        }
    }
    public void PopNav(INavigable n) { lock (_lock) _navStack.Remove(n); }
    INavigable? TopNav()
    {
        if (Away) return null;
        bool? ours = null;
        for (int i = _navStack.Count - 1; i >= 0; i--)
        {
            var n = _navStack[i];
            if (!n.NavOpen) continue;
            if (n is IAppNav a) { if (a.AppInFront) return n; continue; }
            if (n is IOverlayNav) return n; // the menu, keyboard and pop-ups sit on top of whatever is in front
            // A full-screen screen of ours only gets the buttons while one of our windows is in front. If you opened
            // something from it (a file, an app) and that is in front now, the buttons go to that app instead.
            ours ??= ForegroundIsOurs();
            if (ours.Value) return n;
        }
        return null;
    }

    static bool ForegroundIsOurs()
    {
        var fg = SC2Switcher.Native.Win.GetForegroundWindow();
        if (fg == IntPtr.Zero) return true;
        SC2Switcher.Native.Win.GetWindowThreadProcessId(fg, out uint pid);
        return pid == Environment.ProcessId;
    }

    public void Haptic() { lock (_lock) _active?.Tick(); }

    // ------------------------------------------------------------------ mode & profiles

    /// <summary>
    /// The program a mode pick is for: the one in front. Null on our own screens, and while profiles aren't switched
    /// automatically: a pick is then for everything that doesn't have its own mode.
    /// </summary>
    public string? ModeTarget => Config.AutoSwitchProfiles && Win.ForegroundProcessName() is { } exe && !IsOwn(exe) ? exe : null;
    /// <summary>The mode that's on for <see cref="ModeTarget"/>.</summary>
    public Mode PickedMode => ModeTarget == null ? Config.Default.Mode : Mode;
    static bool IsOwn(string exe) => string.Equals(exe, Path.GetFileNameWithoutExtension(Environment.ProcessPath), StringComparison.OrdinalIgnoreCase);

    /// <summary>Set the mode for the program in front only (remembered for it) and apply it. The name is for its new profile.</summary>
    public void SetMode(Mode m, string? name = null)
    {
        CheckForeground(); // it may have come to the front a moment ago
        if (ModeTarget is not { } exe) Config.Default.Mode = m;
        else if (m != Mode)
        {
            Config.SetAppMode(exe, name ?? exe, m);
            ActiveProfile = Config.ProfileFor(exe);
            FullscreenOverride = BrowserOverride = false; // it has its own mode now
        }
        Config.Save();
        // picked with A: switch once the button is let go, so the new mode (or Steam's own mouse mode) doesn't get the press
        ThreadPool.QueueUserWorkItem(_ =>
        {
            const TritonButtons face = TritonButtons.A | TritonButtons.B | TritonButtons.X | TritonButtons.Y | TritonButtons.Start | TritonButtons.Back | TritonButtons.QAM;
            long until = Environment.TickCount64 + 3000;
            while ((LastState.Buttons & face) != 0 && Environment.TickCount64 < until) Thread.Sleep(15);
            ApplyMode();
        });
    }

    public void SetCutOffSteam(bool on)
    {
        Config.CutOffSteam = on;
        Config.Save();
        _appliedMode = (Mode)(-1);
        ApplyModeAsync();
    }

    /// <summary>Called by the UI timer: switches profile when the foreground game changes.</summary>
    public void CheckForeground()
    {
        var exe = Win.ForegroundProcessName();
        bool ownExe = exe != null && IsOwn(exe);
        bool browser = false;
        // Installers, setup dialogs and consoles are made for a mouse: use keyboard & mouse for them
        // unless you gave that app its own mode.
        if (!browser && !ownExe && exe != null && Config.AutoSwitchProfiles && Config.AppMode(exe) == null && IsSetupApp(exe)) browser = true;
        if (browser != BrowserOverride) { BrowserOverride = browser; ApplyModeAsync(); }
        if (exe == null || ownExe) return; // our own menu/library doesn't count
        ForegroundExe = exe;
        var p = Config.ProfileFor(exe); // also while modes aren't switched: whether its layout is its own is up to the profile
        bool fs = Config.AutoSwitchProfiles && Config.UseFullscreenGameMode && Config.AppMode(exe) == null && Win.ForegroundIsFullscreen();
        // Games leave full screen for a moment while they load or change resolution. That's no reason to swap the controller.
        if (fs || !FullscreenOverride || exe != _fsExe) { _fsLostAt = 0; _fsExe = exe; }
        else if (Config.UseFullscreenGameMode && Config.AutoSwitchProfiles && ReferenceEquals(p, ActiveProfile) && Config.AppMode(exe) == null)
        {
            if (_fsLostAt == 0) _fsLostAt = Environment.TickCount64;
            fs = Environment.TickCount64 - _fsLostAt < 2000;
        }
        if (!ReferenceEquals(p, ActiveProfile) || fs != FullscreenOverride) { FullscreenOverride = fs; SetProfile(p); }
    }

    string? _fsExe; long _fsLostAt;

    static readonly string[] SetupApps = { "powershell", "pwsh", "cmd", "conhost", "WindowsTerminal", "OpenConsole", "WsaSettings", "msiexec", "mmc", "regedit", "rundll32", "DriverStoreExplorer", "SystemSettings", "SecHealthUI", "cleanmgr", "magnify" };
    static readonly string[] SetupWords = { "setup", "install", "uninst", "updater", "amd-software", "radeonsoftware-setup" };
    static string? _setupExeCache; static bool _setupCache;

    /// <summary>Installers and the like: known tools, names with setup/install in them, or anything run from a temp or AMD extraction folder.</summary>
    static bool IsSetupApp(string exe)
    {
        if (SC2Switcher.Shell.BraveMode.IsBrowser(exe)) return false; // ours is installed in C:\SwitcherOS too, and has controls of its own
        if (exe == _setupExeCache) return _setupCache;
        bool r = SetupApps.Contains(exe, StringComparer.OrdinalIgnoreCase) || SetupWords.Any(w => exe.Contains(w, StringComparison.OrdinalIgnoreCase));
        if (!r)
        {
            try
            {
                Win.GetWindowThreadProcessId(Win.GetForegroundWindow(), out uint pid);
                using var p = System.Diagnostics.Process.GetProcessById((int)pid);
                var path = p.MainModule?.FileName ?? "";
                var temp = Path.GetTempPath();
                r = path.StartsWith(temp, StringComparison.OrdinalIgnoreCase) || path.StartsWith(@"C:\AMD\", StringComparison.OrdinalIgnoreCase) || path.StartsWith(@"C:\SwitcherOS\", StringComparison.OrdinalIgnoreCase)
                    || path.Contains(@"\AMD\CIM\", StringComparison.OrdinalIgnoreCase);
            }
            catch { }
        }
        _setupExeCache = exe; _setupCache = r;
        return r;
    }

    public void SetProfile(Profile p)
    {
        ActiveProfile = p; _desktopProfile = _sharedProfile = null;
        ApplyModeAsync();
    }

    /// <summary>Re-applies after the settings window changed something.</summary>
    public void ProfilesEdited()
    {
        if (!Config.Profiles.Contains(ActiveProfile)) ActiveProfile = Config.Default;
        _desktopProfile = _sharedProfile = null;
        Config.Save();
        ApplyModeAsync();
    }

    /// <summary>The pointer only shows in keyboard &amp; mouse mode (if that option is on).</summary>
    /// <summary>Turns the controller off (Home + Y, or the power menu).</summary>
    public bool PowerOffController(IPad? d = null)
    {
        lock (_lock) d ??= _active;
        if (d == null) return false;
        try { d.Tick(1, 4000); Thread.Sleep(120); } catch { }
        bool ok = d.PowerOff();
        Program.Trace("power off controller: " + ok);
        return ok;
    }

    /// <summary>Game mode is on, but you asked for the normal desktop until the next Home press (the "Windows desktop" tile).</summary>
    public volatile bool DesktopBreak;
    /// <summary>Game mode is on and in use: what only belongs in game mode asks this, not Config.ShellMode.</summary>
    public bool InGameMode => Config.ShellMode && !DesktopBreak;

    public void UpdatePointer() => UpdatePointer(Mode);
    volatile bool _realMouse;
    void OnRealMouse() { KeysUsed(true); if (_realMouse) return; _realMouse = true; Program.Trace("pointer: a real mouse moved; showing it"); UpdatePointer(); }
    void UpdatePointer(Mode mode)
    {
        // Game mode only: on the normal Windows desktop the pointer always shows.
        bool hide = Config.HidePointer && InGameMode && mode != Mode.KeyboardMouse && mode != Mode.Off // Steam's own layout may use the mouse
                    && !_realMouse;   // a real mouse is being used: show the pointer until the controller is used again
        try { if (hide) PointerHider.Hide(); else PointerHider.Show(); } catch { }
    }

    IOutput? _parked; Mode _parkedMode; // the virtual controller of the game behind, plugged in with nothing pressed

    void ApplyModeAsync() => ThreadPool.QueueUserWorkItem(_ => ApplyMode());

    void ApplyMode()
    {
        lock (_modeLock)
        {
            var mode = Mode;
            bool hide = mode != Mode.Off && Config.CutOffSteam;
            UpdatePointer(mode);
            if (mode == _appliedMode && OutputProblem == null && (hide == Cutoff.IsHiding || !Cutoff.Available)) { RaiseStatus(); return; }

            IOutput? old;
            // Buttons held now were pressed in the app before, so the next one doesn't get them.
            lock (_lock) { old = _output; _output = null; if (old != null) _swallow |= _prevButtons; _proc.ReleaseClicks(); StopLayout(); }
            if (old != null) old.Rumble -= OnRumble;
            _rumbleLow = _rumbleHigh = 0;
            try { old?.Neutral(); } catch { }
            // While you type in another app, the game behind it keeps its controller: many pause or stop listening when it's unplugged.
            if (old is XboxOutput or PlayStationOutput && mode is Mode.KeyboardMouse or Mode.Desktop) { _parked = old; _parkedMode = _appliedMode; old = null; }
            else if (_parked != null && mode != _parkedMode && mode is not (Mode.KeyboardMouse or Mode.Desktop)) { try { _parked.Dispose(); } catch { } _parked = null; }
            try { old?.Dispose(); } catch { }

            var ids = AllInstanceIds();
            if (hide)
            {
                lock (_lock) foreach (var d in _devices.Values) d.LizardSuppressed = true;
                if (Cutoff.Hide(ids) is { Count: > 0 } fresh) SteamCutoff.RestartDevices(fresh);
            }
            else
            {
                bool wasHiding = Cutoff.IsHiding;
                Cutoff.Unhide();
                if (mode == Mode.Off) lock (_lock) foreach (var d in _devices.Values) d.RestoreLizard();
                else lock (_lock) foreach (var d in _devices.Values) d.LizardSuppressed = true;
                if (wasHiding) SteamCutoff.RestartDevices(ids); // so Steam notices it again
            }

            IOutput? created = null;
            OutputProblem = null;
            try
            {
                if (_parked != null && mode == _parkedMode) { created = _parked; _parked = null; }
                else created = mode switch
                {
                    Mode.Xbox => new XboxOutput(),
                    Mode.PlayStation => new PlayStationOutput(),
                    Mode.KeyboardMouse => new KeyboardMouseOutput(),
                    Mode.Desktop => new KeyboardMouseOutput(desktop: true),
                    _ => null,
                };
            }
            catch (Exception e)
            {
                OutputProblem = e.GetType().Name.Contains("BusNotFound")
                    ? "ViGEmBus isn't installed, so Xbox and PlayStation modes can't create a virtual controller."
                    : "Couldn't start " + mode + " mode: " + e.Message;
            }
            if (created != null) created.Rumble += OnRumble;
            lock (_lock) { _output = created; _outputNeutral = false; _desktopProfile = null; }
            _appliedMode = mode;
            RaiseStatus();
        }
    }

    List<string> AllInstanceIds()
    {
        var ids = new List<string>();
        foreach (var i in Hid.Enumerate(TritonDevice.IsSteamController))
            if (SteamCutoff.InstanceIdFromPath(i.Path) is { } id && !ids.Contains(id, StringComparer.OrdinalIgnoreCase)) ids.Add(id);
        if (Config.OtherControllers)
            foreach (var id in Pads.HideIds()) if (!ids.Contains(id, StringComparer.OrdinalIgnoreCase)) ids.Add(id);
        return ids;
    }

    // ------------------------------------------------------------------ device discovery

    readonly AutoResetEvent _look = new(false);

    /// <summary>Looks for controllers when Windows says a device came or went, and every few seconds in case it didn't say so.</summary>
    void ScanLoop()
    {
        using var news = DeviceNews.Watch(() => _look.Set());
        while (!_stop)
        {
            bool again = false;
            try { again = Scan(); } catch { }
            // Something was restarted or opened: look again soon. Without news from Windows, look as often as before.
            if (_look.WaitOne(again || news == null ? 1500 : 5000)) Thread.Sleep(250); // a controller arrives in several pieces
        }
    }

    /// <summary>True when it's worth looking again soon.</summary>
    bool Scan()
    {
        var infos = Hid.Enumerate(TritonDevice.IsSteamController);
        bool changed = false;
        // A newly plugged-in controller is hidden before Steam grabs it. That restarts it, and only it, so it's opened on the next look.
        if (Mode != Mode.Off && Config.CutOffSteam && Cutoff.Available && Cutoff.Hide(AllInstanceIds()) is { Count: > 0 } fresh)
        {
            SteamCutoff.RestartDevices(fresh);
            return true;
        }
        foreach (var info in infos.Where(TritonDevice.IsCandidate))
        {
            lock (_lock) if (_devices.ContainsKey(info.Path)) continue;
            try
            {
                var dev = new TritonDevice(info) { LizardSuppressed = Mode != Mode.Off };
                dev.StateReceived += OnState;
                dev.Lost += OnLost;
                lock (_lock) _devices[info.Path] = dev;
                dev.Start();
                changed = true;
            }
            catch { }
        }
        if (Config.OtherControllers)
        {
            List<IPad> found;
            lock (_lock) found = Pads.OpenNew(p => _devices.ContainsKey(p));
            foreach (var pad in found) { AddPad(pad); changed = true; }
        }
        CheckXInputHiding();
        CheckXusbFallback();
        if (changed) RaiseStatus();
        return changed || _xinMissingSince != 0;
    }

    /// <summary>If Xbox devices are there but can't be read directly for 10 s, also read XInput's slots.</summary>
    void CheckXusbFallback()
    {
        if (_xusb == null || _xinput != null || Environment.TickCount64 - _xusbStartedAt < 10000) return;
        if (XusbPads.Unreadable > 0 && XusbPads.Readable == 0)
        {
            Program.Trace($"xbox: driver device not readable directly ({XusbPads.LastError}); reading XInput slots too");
            _xusb.Dispose(); _xusb = null;
            _xinput = new XInputPads(AddPad);
        }
    }

    long _xinMissingSince;
    /// <summary>
    /// If hiding an Xbox pad at its USB node also hid it from this app's XInput (no XInput pad for 8 s while one is plugged in),
    /// go back to hiding only its HID node. Games using XInput may then see it next to the virtual pad, but the switcher works.
    /// </summary>
    void CheckXInputHiding()
    {
        if (!Pads.HideXInputUsbNode || !Cutoff.IsHiding || Pads.LastXInputUsbIds.Count == 0) { _xinMissingSince = 0; return; }
        bool any;
        lock (_lock) any = _devices.Values.Any(p => p is XusbPad || p is XInputPad);
        long now = Environment.TickCount64;
        if (any) { _xinMissingSince = 0; return; }
        if (_xinMissingSince == 0) { _xinMissingSince = now; return; }
        if (now - _xinMissingSince < 8000) return;
        Pads.HideXInputUsbNode = false;
        var usb = Pads.LastXInputUsbIds.ToList();
        Program.Trace($"xbox: pad plugged in ({usb.Count} USB node(s)) but not in XInput while hidden; hiding only its HID node now");
        Cutoff.UnhideSome(usb);
        SteamCutoff.RestartDevices(usb);
        _xinMissingSince = 0;
    }

    void AddPad(IPad pad)
    {
        pad.StateReceived += OnState;
        pad.Lost += OnLost;
        lock (_lock) _devices[pad.Path] = pad;
        Program.Trace("controller connected: " + pad.Kind + " (" + pad.Connection + ")");
        pad.Start();
        RaiseStatus();
    }

    /// <summary>A controller is gone: nothing it held stays pressed.</summary>
    void LetGo(IPad d)
    {
        _last.Remove(d);
        if (_active != d) return;
        _active = null;
        try { _output?.Neutral(); _proc.ReleaseClicks(); StopLayout(); } catch { }
        _menuTrigger.Reset();
        _homeDownAt = _qamDownAt = -1; _guideHeld = false; _homeEaten = _swallow = _prevRaw = _prevButtons = 0;
        LastState = default;
    }

    /// <summary>A wireless controller that turned off or went out of reach just stops reporting: its receiver is still there, so it isn't lost.</summary>
    void LetGoOfQuiet()
    {
        bool any = false;
        lock (_lock)
            foreach (var d in _devices.Values)
            {
                if (d.WirelessConnected) continue;
                if (_active == d) { LetGo(d); any = true; }
                if (_extra.TryGetValue(d, out var x)) try { x.Direct(default); } catch { }
            }
        if (any) RaiseStatus();
    }

    void OnLost(IPad d)
    {
        lock (_lock)
        {
            _devices.Remove(d.Path);
            LetGo(d);
            if (_extra.Remove(d, out var xo)) { try { xo.Dispose(); } catch { } Program.Trace("multiple controllers: a player left"); }
        }
        d.Dispose();
        _look.Set();
        RaiseStatus();
    }

    // ------------------------------------------------------------------ input

    public SynchronizationContext Ui => _ui;
    /// <summary>This one gets the buttons now, not the controller menu, a pop-up or an app.</summary>
    public bool HasButtons(INavigable n) { lock (_lock) return ReferenceEquals(TopNav(), n); }
    public string TopNavName { get { lock (_lock) return TopNav()?.GetType().Name ?? "(none)"; } }
    /// <summary>Simulated input from <see cref="Simulator"/>.</summary>
    public void SimState(TritonState s) => OnStateCore(_active, s);

    /// <summary>The button setup screen is reading a controller raw: no input goes anywhere else meanwhile.</summary>
    public volatile bool InputPaused;
    /// <summary>Controller input while <see cref="InputPaused"/> (the controller setup screen listens for a cancel).</summary>
    public event Action<IPad, TritonState>? PausedInput;
    /// <summary>
    /// Fix controller > Find my controller again: lets go of every controller, restarts their connection (like unplugging
    /// and plugging them back in) and opens them again. Returns how many there were.
    /// </summary>
    public int Refind()
    {
        List<IPad> all;
        lock (_lock) all = _devices.Values.ToList();
        var xu = _xusb; var xi = _xinput;
        _xusb = null; _xinput = null;
        xu?.Dispose(); xi?.Dispose();
        Thread.Sleep(150);
        foreach (var d in all) { try { OnLost(d); } catch { } }
        try { var ids = AllInstanceIds(); if (ids.Count > 0) SteamCutoff.RestartDevices(ids); } catch { }
        if (Config.OtherControllers)
        {
            if (Config.XboxThroughXInput) _xinput = new XInputPads(AddPad);
            else { _xusb = new XusbPads(AddPad); _xusbStartedAt = Environment.TickCount64; }
        }
        Program.Trace($"fix controller: let go of {all.Count} controller(s) and opened them again");
        return all.Count;
    }

    /// <summary>Fix controller > use other controllers too, from now on and without a restart.</summary>
    public void UseOtherControllers()
    {
        if (Config.OtherControllers) return;
        Config.OtherControllers = true;
        Config.Save();
        Program.Trace("fix controller: other controllers turned on");
        GameInputShare.Start();
        Refind();
    }

    /// <summary>Fix controller > read Xbox controllers through Windows' XInput instead of the Xbox driver, or back.</summary>
    public void SetXboxThroughXInput(bool on)
    {
        Config.XboxThroughXInput = on;
        Config.Save();
        Program.Trace("fix controller: Xbox controllers read through " + (on ? "XInput" : "the Xbox driver"));
        Refind();
    }

    /// <summary>The controllers the switcher has open, for Report a problem: kind and connection as the report names them, and the model (VVVV:PPPP) when it's known.</summary>
    public List<(IPad Pad, string Kind, string Connection, string Model)> ConnectedPads()
    {
        List<IPad> all;
        lock (_lock) all = _devices.Values.ToList();
        // A puck has four places for controllers and each is a device. Only the ones with a controller count; with none, the puck counts once.
        var empty = all.Where(p => p is TritonDevice { WirelessConnected: false }).ToList();
        all.RemoveAll(empty.Contains);
        if (empty.Count > 0 && !all.Any(p => p is TritonDevice)) all.Add(empty[0]);
        var rx = new System.Text.RegularExpressions.Regex(@"(?i)vid[_&](?:000[12])?([0-9a-f]{4})[&_]pid[_&]([0-9a-f]{4})");
        return all.Select(p =>
        {
            string kind = p switch { TritonDevice => "steam", SonyPad => "playstation", SwitchProPad => "switch_pro", XusbPad or XInputPad => "xbox", GenericHidPad => "generic", _ => "generic" };
            string path = p.Path ?? "";
            bool bt = path.Contains("00001124", StringComparison.OrdinalIgnoreCase) || path.Contains("00001812", StringComparison.OrdinalIgnoreCase) || p.Connection.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase);
            string model = p is GenericHidPad g ? g.ModelKey : rx.Match(path) is { Success: true } m ? (m.Groups[1].Value + ":" + m.Groups[2].Value).ToUpperInvariant() : "";
            return (p, kind, bt ? "bluetooth" : "usb_or_other", model);
        }).ToList();
    }

    public List<GenericHidPad> GenericPads() { lock (_lock) return _devices.Values.OfType<GenericHidPad>().ToList(); }

    // ---- multiple controllers: each controller apart from the one in charge gets its own virtual Xbox pad
    readonly Dictionary<IPad, XboxOutput> _extra = new();
    bool MultiOn => (Config.AutoSwitchProfiles ? ActiveProfile : Config.Default).MultiplePlayers && _appliedMode == Mode.Xbox;
    public int ExtraPlayers { get { lock (_lock) return _extra.Count; } }

    /// <summary>Feeds a second (third, fourth) controller straight into its own virtual pad. False: not an extra player.</summary>
    bool FeedExtra(IPad dev, in TritonState s)
    {
        XboxOutput? o;
        lock (_lock)
        {
            if (!MultiOn)
            {
                if (_extra.Count > 0) { foreach (var x in _extra.Values) try { x.Dispose(); } catch { } _extra.Clear(); Program.Trace("multiple controllers: off"); }
                return false;
            }
            // Player 1 is the controller in charge. A controller that became player 2, 3 or 4 stays that player while
            // multiple players is on, even when player 1 sits idle for a while (in a game, players wait their turn).
            if (_active == null && _extra.Remove(dev, out var was))
            {
                // Player 1 left: this player takes over as player 1, so its own extra pad goes away.
                try { was.Dispose(); } catch { }
                Program.Trace($"multiple controllers: {dev.Kind} is player 1 now");
                return false;
            }
            if (_active == null || dev == _active) return false;
            if (!_extra.TryGetValue(dev, out o))
            {
                if (Idle(s) || _extra.Count >= 3) return true;   // a pad that's only lying there doesn't become a player
                try
                {
                    o = new XboxOutput();
                    var d = dev;
                    o.Rumble += (l, h) => { try { d.Rumble((ushort)(l << 8), (ushort)(h << 8)); } catch { } };
                    _extra[dev] = o;
                    Program.Trace($"multiple controllers: {dev.Kind} is player {_extra.Count + 1}");
                }
                catch (Exception e) { Program.Trace("multiple controllers: " + e.Message); return true; }
            }
        }
        try { o.Direct(s); } catch { }
        return true;
    }

    void OnState(IPad dev, TritonState s)
    {
        if (Simulator.Running) return; // the simulator has the controller
        if (InputPaused) { try { PausedInput?.Invoke(dev, s); } catch { } return; }
        if (FeedExtra(dev, s)) return;
        // With more than one controller connected, the one in use drives everything (see PadChoice).
        lock (_lock)
        {
            bool seen = _last.TryGetValue(dev, out var was);
            _last[dev] = s;
            if (_active != null && dev != _active)
            {
                bool idle = Idle(s), pressed = !idle && seen && (Idle(was) || (s.Buttons & ~was.Buttons & ~Touch) != 0);
                bool activeIdle = !_last.TryGetValue(_active, out var held) || Idle(held);
                if (!PadChoice.TakesOver(idle, pressed, activeIdle, (DateTime.UtcNow - _active.LastStateUtc).TotalMilliseconds)) return;
            }
        }
        OnStateCore(dev, s);
    }

    readonly Dictionary<IPad, TritonState> _last = new(); // what each controller reported last
    const TritonButtons Touch = TritonButtons.LeftStickTouch | TritonButtons.RightStickTouch | TritonButtons.LeftGripTouch |
                                TritonButtons.RightGripTouch | TritonButtons.LeftPadTouch | TritonButtons.RightPadTouch;

    const int Drift = 12000; // a worn stick can rest a third of the way
    static bool Idle(in TritonState s)
    {
        return (s.Buttons & ~Touch) == 0 && Math.Abs((int)s.LeftX) < Drift && Math.Abs((int)s.LeftY) < Drift
            && Math.Abs((int)s.RightX) < Drift && Math.Abs((int)s.RightY) < Drift && s.LeftTrigger < 4000 && s.RightTrigger < 4000;
    }

    /// <summary>Same as tapping Home on the controller (keyboard shortcut Ctrl+Alt+Home).</summary>
    public void HomeTapFromKeyboard() { if (Away) return; LastActivityAt = Environment.TickCount64; _ui.Post(_ => HomeTapped?.Invoke(), null); }

    /// <summary>Report a problem listens here to what's pressed while it makes a report (reader thread).</summary>
    public event Action<IPad?, TritonState>? StateSeen;

    void OnStateCore(IPad? dev, TritonState s)
    {
        try { StateSeen?.Invoke(dev, s); } catch { }
        bool homeTap = false;
        lock (_lock)
        {
            if (_active != dev && dev != null) { _active = dev; RaiseStatus(); }
            var needs = NeedsOf(dev ?? _active);
            if ((dev ?? _active) is { } lit && (needs != _litFor || lit != _litPad)) { if (needs.Light != null || lit == _litPad && _litFor?.Light != null) ShowLight(lit, needs.Light); _litFor = needs; _litPad = lit; }
            MeasureGyro(dev ?? _active, needs, s);
            needs.Apply(ref s);
            long now = Environment.TickCount64;
            if (now - _lastStateAt > 10000) _chimed = false;
            if (!_chimed && !_chimeScheduled) ScheduleChime();
            _lastStateAt = now;
            double dt = _proc.Tick();
            _lastReport = s; _lastReportAt = Ms;

            // --- Home/Steam button: tap = menu, hold = Guide/PS button
            bool home = s.Has(TritonButtons.Steam);
            var others = s.Buttons & ~(TritonButtons.Steam | TritonButtons.LeftStickTouch | TritonButtons.RightStickTouch |
                                       TritonButtons.LeftGripTouch | TritonButtons.RightGripTouch |
                                       TritonButtons.LeftPadTouch | TritonButtons.RightPadTouch);
            if (home && _homeDownAt < 0) { _homeDownAt = now; _homeOtherPressed = false; }
            // A button pressed while Home is down makes it something else than a tap. One that was down before doesn't,
            // and neither do the grips and triggers: a hand that reaches for Home squeezes them.
            if (home && (others & ~_prevRaw & ~Squeezed) != 0) _homeOtherPressed = true;
            if (home && !_guideHeld && !_homeOtherPressed && Config.SendGuideButton && TopNav() == null && now - _homeDownAt >= Controls.HomeHoldMs) _guideHeld = true;
            // Home + Y: turn the controller off.
            TritonButtons used = 0;
            if (home && s.Has(TritonButtons.Y) && (_prevRaw & TritonButtons.Y) == 0) { _homeOtherPressed = true; used = TritonButtons.Y; var dd = dev; ThreadPool.QueueUserWorkItem(_ => PowerOffController(dd)); }
            // That Y is the shortcut's: it must reach neither a menu nor the app in front (a video would act on it), until it's let go.
            _homeEaten = HomeShortcut.Eaten(_homeEaten, s.Buttons, used);
            var raw = s; _prevRaw = raw.Buttons;
            if (_homeEaten != 0) s.Buttons &= ~_homeEaten;
            // --- the button picked to open the menu, when it isn't (only) Home. A screen that tests the buttons sees all of them.
            var menu = MenuButtonFor(dev ?? _active);
            if (!menu.IsHome && menu.Works)
            {
                if (TopNav() is ITestsButtons { TestingNow: true }) _menuTrigger.Reset();
                else { if (_menuTrigger.Step(menu, s.Buttons, now, out var eaten)) homeTap = true; s.Buttons &= ~eaten; }
            }
            else _menuTrigger.Reset();
            // Home is only a button like the others once it doesn't open the menu any more.
            _homeForLayout = !menu.HomeOpens;
            if (!home && _homeDownAt >= 0)
            {
                // A slow press counts too when holding Home does nothing here, but not one of seconds: that turns some controllers off.
                if (menu.HomeOpens && !_guideHeld && !_homeOtherPressed && now - _homeDownAt < (Config.SendGuideButton && TopNav() == null ? Controls.HomeHoldMs : SlowPressMs)) homeTap = true;
                _homeDownAt = -1;
                _guideHeld = false;
            }

            var before = LastState;
            LastState = raw;
            var nav = TopNav();
            if (nav == null) CaptureButton(s, now);
            if (nav != null)
            {
                if (nav is ITestsButtons { TestingNow: true }) homeTap = false;
                if (!_outputNeutral) { _output?.Neutral(); _proc.ReleaseClicks(); StopLayout(); _outputNeutral = true; }
                HandleNav(nav, s, before, now);
                _qamDownAt = -1;
                _swallow = s.Buttons; // buttons a menu used stay ours until they're let go
            }
            else if (_output != null)
            {
                _navWas = null;
                _outputNeutral = false;
                // e.g. A picks a mode in the ••• pop-up and the pop-up closes: that same press must not reach the app (or click)
                var outState = s;
                if (_swallow != 0) { _swallow &= s.Buttons; outState.Buttons &= ~_swallow; }
                // Installers and consoles get keys for Windows: Enter, Tab and the arrows, not a game's.
                if (home && Config.UseHomeLayout && Config.HomeLayout is { } chords) PlayHome(chords, ref outState, dt); else StopHome();
                bool windows = _appliedMode == Mode.Desktop || BrowserOverride && _appliedMode == Mode.KeyboardMouse;
                if (_output is KeyboardMouseOutput keys) keys.Desktop = windows;
                var prof = windows ? (_desktopProfile ??= Controls.DesktopVariant()) : Controls;
                var layout = windows ? Config.UseDesktopLayout ? Config.DesktopLayout : null : Controls.LayoutFor(_appliedMode);
                if ((layout != null) != _layoutOn) { _output.Neutral(); _proc.ReleaseClicks(); StopLayout(); _layoutOn = layout != null; }
                try { if (layout != null) PlayLayout(layout, outState, dt); else _output.Update(outState, prof, _proc, dt, _guideHeld); } catch { }
            }
            if (s.Buttons != _prevButtons || (s.Buttons & (TritonButtons.LeftPadTouch | TritonButtons.RightPadTouch)) != 0 || Math.Abs((int)s.LeftX) > 12000 || Math.Abs((int)s.LeftY) > 12000 || Math.Abs((int)s.RightX) > 12000 || Math.Abs((int)s.RightY) > 12000)
            {
                LastActivityAt = now; PadUsed(now); _padUsedAt = now; _idledOff = false;
                if (_realMouse) { _realMouse = false; ThreadPool.QueueUserWorkItem(_ => UpdatePointer()); }
            }
            if (((s.Buttons & ~_prevButtons) & (TritonButtons.A | TritonButtons.RightPadClick | TritonButtons.RightTriggerClick)) != 0)
            {
                // A press in the switcher's own menu or keyboard isn't a pick in the app behind it
                // (the menu doesn't take the focus, so that app is still "in front").
                LastSelectWindow = TopNavType == null ? Win.GetForegroundWindow() : IntPtr.Zero;
                LastSelectAt = now;
            }
            _swallow &= s.Buttons;
            _prevButtons = s.Buttons;
        }
        if (homeTap && !Away) _ui.Post(_ => HomeTapped?.Invoke(), null);
    }

    // ------------------------------------------------------------------ the menu button and controller layouts

    readonly MenuTrigger _menuTrigger = new();
    static readonly MenuButton JustHome = new();
    bool _homeForLayout;

    /// <summary>The name a kind of controller's menu button is kept under: every generic model has its own.</summary>
    public static string MenuKey(IPad? p) => p is GenericHidPad g ? "Controller " + g.ModelKey : p?.Kind ?? "";
    MenuButton MenuButtonFor(IPad? p) => Config.MenuButtons is { Count: > 0 } m && m.TryGetValue(MenuKey(p), out var b) ? b : JustHome;
    /// <summary>The controller in use: the name for its settings, and what opens the menu on it.</summary>
    public (string Key, MenuButton Button) MenuButtonNow { get { lock (_lock) return (MenuKey(_active), MenuButtonFor(_active)); } }
    /// <summary>Sets what opens the menu on one kind of controller. Null: Home, as it always was.</summary>
    public void SetMenuButton(string key, MenuButton? b)
    {
        lock (_lock)
        {
            // Read for every report, so it's replaced, never changed.
            var m = new Dictionary<string, MenuButton>(Config.MenuButtons);
            if (b == null || b.IsHome) m.Remove(key); else m[key] = b;
            Config.MenuButtons = m; _menuTrigger.Reset();
        }
        Config.Save();
    }

    readonly LayoutRun _layoutRun = new();
    readonly KeysOut _layoutKeys = new();
    bool _layoutOn;
    MenuLook? _menuLook;
    TritonState _lastReport; long _lastReportAt;
    static long Ms => System.Diagnostics.Stopwatch.GetTimestamp() * 1000 / System.Diagnostics.Stopwatch.Frequency;

    /// <summary>One of the switcher's own commands was pressed in a layout ("Menu", "Keyboard", "Screenshot"...).</summary>
    public event Action<string>? LayoutCommand;
    /// <summary>A layout's on-screen menu opened, changed or closed (null).</summary>
    public event Action<MenuLook?>? LayoutMenu;

    /// <summary>A layout has something to say: the name of the set that came on, or a beep.</summary>
    public event Action<string?, bool>? LayoutNote;

    /// <summary>The layout that was played last, for the names in its menus.</summary>
    public PadLayout? PlayingLayout { get; private set; }

    void PlayLayout(PadLayout l, TritonState s, double dt)
    {
        PlayingLayout = l;
        if (!_homeForLayout) s.Buttons &= ~TritonButtons.Steam;
        PadNeeds.Upright(_active, ref s);
        bool? pointer = null;
        if (l.PointerShown != null || l.PointerHidden != null) { if (Ms - _pointerAt > 100) { _pointerAt = Ms; _pointerShows = Input.PointerShows(); } pointer = _pointerShows; }
        var o = _layoutRun.Step(s, l, dt, Ms, pointer, NeedsOf(_active));
        if (_guideHeld) o.Pad.Buttons.Add(PadButton.Guide);
        _output!.Send(o.Pad);
        Give(o, _layoutKeys);
        ShowLayoutMenu(o.Menu);
    }
    long _pointerAt; bool _pointerShows; (double X, double Y)? _point;

    /// <summary>Sends what a layout worked out, except for the virtual controller.</summary>
    void Give(LayoutFrame o, KeysOut keys)
    {
        keys.Apply(o.Keys);
        if (o.BackPoint && _point is { } was) { Input.MouseTo(was.X, was.Y); _point = null; }
        if (o.SavePoint) _point = Input.MouseAt();
        if (o.Point is { } p) Input.MouseTo(p.X, p.Y);
        Pointer.Send(o.Dx, o.Dy, o.Scroll);
        if (o.Haptic != HapticLevel.Off && NeedsOf(_active).Ticks) _active?.Tick(o.Side, (ushort)(o.Haptic switch { HapticLevel.Low => 700, HapticLevel.Medium => 1500, _ => 3500 }));
        if (o.Say != null || o.Beep) { string? say = o.Say; bool beep = o.Beep; _ui.Post(_ => { if (!Away) LayoutNote?.Invoke(say, beep); }, null); }
        foreach (var d in o.Do)
            if (d == "PadOff") { var pad = _active; ThreadPool.QueueUserWorkItem(_ => PowerOffController(pad)); }
            else if (d.StartsWith("Light:")) ShowLight(_active, d[6..]);
            else _ui.Post(_ => { if (!Away) LayoutCommand?.Invoke(d); }, null);
    }

    void ShowLayoutMenu(MenuLook? m)
    {
        if (m == null && _menuLook == null || m != null && _menuLook != null && m.Source == _menuLook.Source && m.Picked == _menuLook.Picked && ReferenceEquals(m.Menu, _menuLook.Menu)) return;
        _menuLook = m;
        _ui.Post(_ => LayoutMenu?.Invoke(m), null);
    }

    /// <summary>Lets go of everything a layout holds down.</summary>
    void StopLayout()
    {
        _layoutRun.Release(); _layoutKeys.Release(); ShowLayoutMenu(null); StopHome();
        if (_point is { } was) { Input.MouseTo(was.X, was.Y); _point = null; }
    }

    // ------------------------------------------------------------------ what the buttons do while Home is held

    readonly LayoutRun _homeRun = new();
    readonly KeysOut _homeKeys = new();
    bool _homeOn; TritonButtons _homeSkip;

    /// <summary>Plays it, and takes what it uses away from the game. What was held before Home stays the game's.</summary>
    void PlayHome(PadLayout l, ref TritonState s, double dt)
    {
        if (!_homeOn) { _homeOn = true; _homeSkip = s.Buttons & ~Touch; }
        _homeSkip &= s.Buttons;
        var mine = s; mine.Buttons &= ~(_homeSkip | TritonButtons.Steam); PadNeeds.Upright(_active, ref mine);
        var o = _homeRun.Step(mine, l, dt, Ms, null, NeedsOf(_active));
        // Used: it's no longer a tap of Home, which would open the menu.
        if (o.Keys.Count > 0 || o.Do.Count > 0 || o.Dx != 0 || o.Dy != 0 || o.Scroll != 0 || o.Point != null) _homeOtherPressed = true;
        Give(o, _homeKeys);
        var set = l.Sets[0]; bool Has(string src) => set.Sources.TryGetValue(src, out var x) && x.Behavior != Behavior.None;
        foreach (var (slot, c) in set.Inputs) if (c.Count > 0) _swallow |= mine.Buttons & Slots.Bit(slot);
        if (Has("Dpad")) _swallow |= mine.Buttons & (TritonButtons.DpadUp | TritonButtons.DpadDown | TritonButtons.DpadLeft | TritonButtons.DpadRight);
        s.Buttons &= ~_swallow;
        if (Has("LStick")) s.LeftX = s.LeftY = 0; if (Has("RStick")) s.RightX = s.RightY = 0;
        if (Has("LT")) { s.LeftTrigger = 0; s.Buttons &= ~TritonButtons.LeftTriggerClick; } if (Has("RT")) { s.RightTrigger = 0; s.Buttons &= ~TritonButtons.RightTriggerClick; }
        if (Has("LPad")) s.Buttons &= ~(TritonButtons.LeftPadTouch | TritonButtons.LeftPadClick); if (Has("RPad")) s.Buttons &= ~(TritonButtons.RightPadTouch | TritonButtons.RightPadClick);
        if (Has("Gyro")) s.HasImu = false;
    }
    void StopHome() { if (!_homeOn) return; _homeOn = false; _homeRun.Release(); _homeKeys.Release(); }

    // ------------------------------------------------------------------ what each kind of controller needs

    static readonly PadNeeds AsItComes = new();
    PadNeeds? _litFor; IPad? _litPad; long _padUsedAt = Environment.TickCount64; bool _idledOff;
    PadNeeds NeedsOf(IPad? p) => Config.PadNeeds is { Count: > 0 } m && m.TryGetValue(MenuKey(p), out var n) ? n : AsItComes;
    /// <summary>The controller in use and a copy of its settings, to change and give back to SetPadNeeds.</summary>
    public (string Key, PadNeeds Needs) PadNeedsNow { get { lock (_lock) return (MenuKey(_active), PadLayout.Copy(NeedsOf(_active))); } }
    public void SetPadNeeds(string key, PadNeeds? n)
    {
        lock (_lock)
        {
            // Read for every report, so it's replaced, never changed.
            var m = new Dictionary<string, PadNeeds>(Config.PadNeeds);
            if (n == null) m.Remove(key); else m[key] = n;
            Config.PadNeeds = m;
        }
        Config.Save();
    }
    /// <summary>Whether the controller in use has a light that can change colour.</summary>
    public bool HasLight { get { lock (_lock) return _active is SonyPad; } }
    static void ShowLight(IPad? p, string? rgb)
    {
        if (p is not SonyPad sony) return;
        if (rgb == null) rgb = "00285A";
        if (rgb.Length == 6 && int.TryParse(rgb, System.Globalization.NumberStyles.HexNumber, null, out int c)) ThreadPool.QueueUserWorkItem(_ => { try { sony.SetLight((byte)(c >> 16), (byte)(c >> 8), (byte)c); } catch { } });
    }
    /// <summary>Two short buzzes, to find out which controller this is.</summary>
    public void Identify()
    {
        IPad? d; lock (_lock) d = _active;
        if (d != null) Task.Run(async () => { try { for (int i = 0; i < 2; i++) { d.Rumble(40000, 40000); d.Tick(1, 4000); await Task.Delay(180); d.Rumble(0, 0); await Task.Delay(160); } } catch { } });
    }

    readonly GyroRest _rest = new(); bool _measuring; Action<double, bool>? _measured; double _told;
    /// <summary>Measures what the gyro says at rest. told gets how far it is (0 to 1) and whether it's finished, on the UI thread.</summary>
    public void CalibrateGyro(Action<double, bool>? told) { lock (_lock) { _rest.Reset(); _told = -1; _measured = told; _measuring = told != null; } }
    void MeasureGyro(IPad? pad, PadNeeds n, in TritonState raw)
    {
        if (!_measuring && !n.GyroByItself) return;
        bool done = _rest.Step(raw, out var r); var told = _measuring ? _measured : null;
        if (told != null && !done && Math.Abs(_rest.Done - _told) >= 0.04) { double d = _told = _rest.Done; _ui.Post(_ => told(d, false), null); }
        if (!done) return;
        bool asked = _measuring; _measuring = false; _measured = null;
        // By itself: only when it's worth it, and without writing the settings to disk each time.
        if (!asked && Math.Abs(r.X - n.GyroX) + Math.Abs(r.Y - n.GyroY) + Math.Abs(r.Z - n.GyroZ) < 6) return;
        var m = PadLayout.Copy(n); m.GyroX = r.X; m.GyroY = r.Y; m.GyroZ = r.Z;
        Config.PadNeeds = new Dictionary<string, PadNeeds>(Config.PadNeeds) { [MenuKey(pad)] = m };
        if (told != null) _ui.Post(_ => { Config.Save(); told(1, true); }, null);
    }

    /// <summary>Left alone for as long as was set: off, if it's one that can be.</summary>
    void IdleOff()
    {
        int min = NeedsOf(_active).IdleMinutes;
        if (min <= 0 || _idledOff || _active is not { WirelessConnected: true } pad || Environment.TickCount64 - _padUsedAt < min * 60000L) return;
        _idledOff = true; ThreadPool.QueueUserWorkItem(_ => PowerOffController(pad));
    }

    /// <summary>
    /// Some controllers only report when something changes, but a long press, turbo or a rolling ball goes on by itself: the last report
    /// is played again while one of those is waiting.
    /// </summary>
    void ClockLoop()
    {
        while (!_stop)
        {
            bool busy;
            lock (_lock)
            {
                busy = _active != null && !InputPaused && !Simulator.Running && (_menuTrigger.Waiting || _layoutOn && !_outputNeutral && _layoutRun.Busy || _homeOn && _homeRun.Busy);
                IdleOff();
                if (busy && Ms - _lastReportAt >= 12) OnStateCore(_active, _lastReport);
            }
            Thread.Sleep(busy ? 8 : 25);
        }
    }

    TritonButtons _swallow, _homeEaten, _prevRaw;
    const TritonButtons Squeezed = TritonButtons.L4 | TritonButtons.L5 | TritonButtons.R4 | TritonButtons.R5 |
                                   TritonButtons.LeftTriggerClick | TritonButtons.RightTriggerClick;
    const int SlowPressMs = 3000;
    long _qamDownAt = -1;
    bool _qamHeldFired;

    /// <summary>••• outside menus: tap opens the controller-mode pop-up; hold is for recording (QamHeld) when capture is on.</summary>
    void CaptureButton(TritonState s, long now)
    {
        bool qam = s.Has(TritonButtons.QAM) && (_swallow & TritonButtons.QAM) == 0; // not a press that a menu used
        if (qam && _qamDownAt < 0) { _qamDownAt = now; _qamHeldFired = false; }
        if (qam && !_qamHeldFired && Config.CaptureButton && now - _qamDownAt >= 700)
        {
            _qamHeldFired = true;
            _active?.Tick();
            _ui.Post(_ => { if (!Away) QamHeld?.Invoke(); }, null);
        }
        if (!qam && _qamDownAt >= 0)
        {
            if (!_qamHeldFired && now - _qamDownAt < (Config.CaptureButton ? 700 : SlowPressMs))
            {
                _ui.Post(_ => { if (!Away) QamTapped?.Invoke(); }, null);
            }
            _qamDownAt = -1;
        }
    }

    /// <summary>A key from the real keyboard (arrows, Enter). True if a switcher screen has the controller and took it.</summary>
    public bool KeyNav(NavKey k)
    {
        INavigable? nav;
        lock (_lock) nav = TopNav();
        // The pop-up keyboard types into the app in front, and so does the real one: its Enter, arrows and Delete are for that app. Esc closes the pop-up.
        if (nav is ITypesInApps && k != NavKey.B) { KeysUsed(); return false; }
        if (nav == null || nav is SC2Switcher.UI.IRawKeys) return false;
        lock (_lock)
        {
            if (TypesItself)
            {
                if (Holds(LastState, k) || Environment.TickCount64 - _padNavAt[(int)k] < 150) return true; // the button did it already
                _keyNavAt[(int)k] = Environment.TickCount64;
            }
        }
        LastActivityAt = Environment.TickCount64; KeysUsed();
        KeySound(nav, k);
        _ui.Post(_ => { if (!nav.NavOpen) return; SC2Switcher.UI.ListStep.FromKeys = true; try { nav.Nav(k); } finally { SC2Switcher.UI.ListStep.FromKeys = false; } }, null);
        return true;
    }

    /// <summary>In Steam Controller mode the controller also sends keys of its own (arrows, Enter, Esc) for the same press, just before or after it.</summary>
    bool TypesItself => _appliedMode == Mode.Off && _active is TritonDevice;
    readonly long[] _padNavAt = new long[Enum.GetValues<NavKey>().Length], _keyNavAt = new long[Enum.GetValues<NavKey>().Length];

    static bool Holds(in TritonState s, NavKey k) => k switch
    {
        NavKey.A => s.Has(TritonButtons.A), NavKey.B => s.Has(TritonButtons.B), NavKey.X => s.Has(TritonButtons.X), NavKey.Y => s.Has(TritonButtons.Y),
        NavKey.LB => s.Has(TritonButtons.LB), NavKey.RB => s.Has(TritonButtons.RB),
        NavKey.Menu => s.Has(TritonButtons.Start), NavKey.View => s.Has(TritonButtons.Back), NavKey.QAM => s.Has(TritonButtons.QAM),
        _ => Direction(s, true, null) == k,
    };

    long _padAt, _keysAt;
    /// <summary>
    /// The keyboard or a real mouse is what's being used, so the guide at the bottom left names keys instead of controller buttons.
    /// Never while the controller is in use, its touchpads included: a touchpad moves the pointer like a mouse does, so anything
    /// from the keyboard or mouse within two seconds of the controller doesn't count.
    /// </summary>
    public bool KeysInUse { get; private set; }
    void PadUsed(long now)
    {
        Interlocked.Exchange(ref _padAt, now);
        if (KeysInUse) { KeysInUse = false; SC2Switcher.UI.Kit.Keys = false; RaiseStatus(); }
    }
    /// <summary>A key or the real mouse was used (any thread).</summary>
    public void KeysUsed(bool mouse = false)
    {
        long now = Environment.TickCount64;
        _keysAt = now;
        if (now - Interlocked.Read(ref _padAt) < 2000) return;
        if (KeysInUse && SC2Switcher.UI.Kit.Mouse == mouse) return;
        KeysInUse = true; SC2Switcher.UI.Kit.Mouse = mouse; SC2Switcher.UI.Kit.Keys = true; RaiseStatus();
    }

    /// <summary>Home (whichever layout's) has the controller.</summary>
    public bool OnHome { get { lock (_lock) return TopNav() is SC2Switcher.UI.IHome; } }
    /// <summary>Name of the screen that has the controller now ("HomeScreen", ...), or null.</summary>
    public string? TopNavType { get { lock (_lock) return TopNav()?.GetType().Name; } }
    /// <summary>When a button was last pressed or a stick moved (TickCount64).</summary>
    public long LastActivityAt { get; private set; } = Environment.TickCount64;
    /// <summary>When A (or the trigger/pad click used as select) was last pressed (TickCount64): the on-screen keyboard only opens right after one.</summary>
    public long LastSelectAt { get; private set; }
    /// <summary>The window in front when that select was pressed.</summary>
    public IntPtr LastSelectWindow { get; private set; }

    void KeySound(INavigable nav, NavKey k) { if (Config.UiSounds && (nav is not IKnowsKeys s || s.Does(k))) SC2Switcher.UI.UiSound.ForKey(k); }

    /// <summary>The direction pressed on the D-pad or left stick. <paramref name="held"/> is the one pressed until now: a stick keeps it until it's
    /// well on its way back, so a stick that trembles near the edge doesn't press it again and again.</summary>
    static NavKey? Direction(in TritonState s, bool stick, NavKey? held)
    {
        if (s.Has(TritonButtons.DpadUp)) return NavKey.Up;
        if (s.Has(TritonButtons.DpadDown)) return NavKey.Down;
        if (s.Has(TritonButtons.DpadLeft)) return NavKey.Left;
        if (s.Has(TritonButtons.DpadRight)) return NavKey.Right;
        if (!stick) return null;
        int pushed = held switch { NavKey.Up => s.LeftY, NavKey.Down => -s.LeftY, NavKey.Left => -s.LeftX, NavKey.Right => s.LeftX, _ => 0 };
        if (pushed > 15000) return held;
        return s.LeftY > 20000 ? NavKey.Up : s.LeftY < -20000 ? NavKey.Down : s.LeftX < -20000 ? NavKey.Left : s.LeftX > 20000 ? NavKey.Right : null;
    }

    INavigable? _navWas;

    void HandleNav(INavigable nav, TritonState s, TritonState before, long now)
    {
        void Fire(NavKey k, bool held = false)
        {
            if (TypesItself)
            {
                if (now - _keyNavAt[(int)k] < 80) return; // its own key did it already
                _padNavAt[(int)k] = now;
            }
            if (!(held && SC2Switcher.UI.ListStep.AtEnd)) KeySound(nav, k); _ui.Post(_ => { if (!nav.NavOpen) return; SC2Switcher.UI.ListStep.Repeating = held; try { nav.Nav(k); } finally { SC2Switcher.UI.ListStep.Repeating = false; } }, null);
        }
        bool Edge(TritonButtons b) => s.Has(b) && (_prevButtons & b) == 0;

        (nav as ITestsButtons)?.Test(ref s);
        if (Edge(TritonButtons.A)) Fire(NavKey.A);
        if (Edge(TritonButtons.B)) Fire(NavKey.B);
        if (Edge(TritonButtons.X)) { Fire(NavKey.X); _deleteAt = now + 450; }
        else if (s.Has(TritonButtons.X) && now >= _deleteAt && nav.HoldX) { Fire(NavKey.X, true); _deleteAt = now + 70; }
        if (Edge(TritonButtons.Y)) Fire(NavKey.Y);
        if (Edge(TritonButtons.LB)) Fire(NavKey.LB);
        if (Edge(TritonButtons.RB)) Fire(NavKey.RB);
        if (Edge(TritonButtons.Start)) Fire(NavKey.Menu);
        if (Edge(TritonButtons.Back)) Fire(NavKey.View);
        if (Edge(TritonButtons.QAM)) Fire(NavKey.QAM);

        // Directions from D-pad or left stick, with key repeat.
        bool stick = nav is not IWantsSticks;
        // What was held before this menu opened isn't meant for it.
        if (nav != _navWas) { _navWas = nav; _prevStickDir = Direction(before, stick, null); _repeatKey = null; }
        var dir = Direction(s, stick, _prevStickDir);

        if (dir != _prevStickDir)
        {
            _prevStickDir = dir; SC2Switcher.UI.ListStep.AtEnd = false;
            if (dir is { } d) { Fire(d); _repeatKey = d; _repeatAt = now + 380; }
            else _repeatKey = null;
        }
        else if (_repeatKey is { } rk && now >= _repeatAt)
        {
            Fire(rk, true);
            _repeatAt = now + 110;
        }
    }

    void ScheduleChime()
    {
        _chimeScheduled = true;
        // Wait until the connection has settled (hiding from Steam restarts the device once at startup).
        ThreadPool.QueueUserWorkItem(async _ =>
        {
            await Task.Delay(1200);
            IPad? d;
            lock (_lock) d = Environment.TickCount64 - _lastStateAt < 500 ? _active : null;
            if (d != null)
            {
                _chimed = true;
                if (Config.StartupChime && !Updater.JustUpdated) await d.PlayStartupChimeAsync(Config.ResolveVoiceClip());
            }
            _chimeScheduled = false;
        });
    }

    // ------------------------------------------------------------------ rumble

    void OnRumble(byte low, byte high)
    {
        double k = Controls.VibrationStrength / 100.0 * NeedsOf(_active).Rumble / 100;
        _rumbleLow = (byte)Math.Clamp(low * k, 0, 255);
        _rumbleHigh = (byte)Math.Clamp(high * k, 0, 255);
    }

    void RumbleLoop()
    {
        // The Steam Controller stops rumbling after ~50 ms on its own, so keep resending while active. Others go on until told to stop.
        IPad? rumbling = null;
        while (!_stop)
        {
            Thread.Sleep(40);
            LetGoOfQuiet();
            byte l = _rumbleLow, h = _rumbleHigh;
            IPad? d;
            lock (_lock) d = _active;
            if (d != rumbling) { if (!_rumbleSentZero) try { rumbling?.Rumble(0, 0); } catch { } rumbling = d; }
            if (d == null) continue;
            if (l == 0 && h == 0)
            {
                if (_rumbleSentZero) continue;
                _rumbleSentZero = true;
            }
            else _rumbleSentZero = false;
            d.Rumble((ushort)(l * 257), (ushort)(h * 257));
        }
    }

    // ------------------------------------------------------------------ shutdown

    /// <summary>Gives the controller back: removes virtual pads, unhides it from Steam, restores lizard mode.</summary>
    public void Dispose()
    {
        _stop = true;
        _xinput?.Dispose();
        _xusb?.Dispose(); GameInputShare.Stop();
        lock (_lock) { foreach (var x in _extra.Values) try { x.Dispose(); } catch { } _extra.Clear(); }
        lock (_lock)
        {
            try { StopLayout(); _output?.Neutral(); _output?.Dispose(); } catch { }
            try { _parked?.Dispose(); } catch { }
            _output = _parked = null;
            foreach (var d in _devices.Values) { d.RestoreLizard(); d.Dispose(); }
            _devices.Clear();
        }
        bool wasHiding = Cutoff.IsHiding;
        var ids = wasHiding ? AllInstanceIds() : new List<string>();
        Cutoff.Unhide();
        if (wasHiding) SteamCutoff.RestartDevices(ids);
    }
}
