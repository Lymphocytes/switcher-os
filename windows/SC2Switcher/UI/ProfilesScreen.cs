using SC2Switcher.Shell;

namespace SC2Switcher.UI;

/// <summary>
/// Full-screen, Xbox-style profiles and settings screen. Fully drivable with the controller:
/// D-pad/stick moves, Left/Right changes a value, A selects, B goes back, LB/RB switch sections,
/// Y makes a profile for the last game you were in. The controller drawing shows which part a setting is about.
/// </summary>
internal sealed class ProfilesScreen : ScreenForm
{
    enum Kind { Slider, Choice, Toggle, Action, Info }

    sealed class Row
    {
        public Kind Kind;
        public string Label = "";
        public string Help = "";
        public string Group = "";              // small header shown above the first row of a group
        public Func<string> Value = () => "";
        public Func<float>? Fraction;           // slider fill 0..1
        public Func<bool>? On;                  // toggle state
        public Action<int>? Adjust;             // -1 / +1
        public Action? Activate;
        public string? Ctl;                     // control highlighted on the controller diagram
        public List<string>? Options;           // choice rows: names for the picker
        public Func<int>? Index;                // choice rows: current option index
        public Action<int>? SetIndex;           // choice rows: pick option by index
    }

    // Picker (Steam Input-style list of bindings for one input)
    Row? _pickerRow;
    int _pickerSel;

    static readonly (string Glyph, string Label)[] Tabs = { ("", "Profile"), ("", "Sticks"), ("", "Triggers"), ("", "Gyro"), ("", "Buttons"), ("", "Trackpads"), ("", "Keyboard & mouse"), ("", "App") };
    static readonly Hue[] TabHues = { Hue.Violet, Hue.Green, Hue.Amber, Hue.Teal, Hue.Blue, Hue.Pink, Hue.Violet, Hue.Grey };

    static readonly string[] KeyChoices = new[] { "None", "MouseLeft", "MouseRight", "MouseMiddle", "MouseBack", "MouseForward", "WheelUp", "WheelDown",
            "Space", "Enter", "Escape", "Tab", "Back", "LShiftKey", "LControlKey", "LMenu", "LWin", "Up", "Down", "Left", "Right",
            "PageUp", "PageDown", "Home", "End", "Insert", "Delete" }
        .Concat(Enumerable.Range('A', 26).Select(c => ((char)c).ToString()))
        .Concat(Enumerable.Range(0, 10).Select(i => "D" + i))
        .Concat(Enumerable.Range(1, 12).Select(i => "F" + i))
        .ToArray();

    Config Cfg => _engine.Config;
    int _profile, _tab, _row;
    List<Row> _rows = new();
    readonly System.Windows.Forms.Timer _save = new() { Interval = 600 };
    readonly OnScreenKeyboard _kb; Action<string>? _kbDone;
    long _deleteArmed;

    readonly ListMotion _list, _pick;
    readonly List<(RectangleF R, int I)> _hits = new(), _pickHits = new(); RectangleF[] _tabHits = Array.Empty<RectangleF>();

    public ProfilesScreen(Engine engine) : base(engine, "Controller settings")
    {
        _list = new ListMotion(M, "rows"); _pick = new ListMotion(M, "pick");
        _kb = new OnScreenKeyboard(Invalidate);
        _save.Tick += (_, _) => { _save.Stop(); _engine.ProfilesEdited(); };
        Updater.Changed += UpdateChanged;
        Disposed += (_, _) => Updater.Changed -= UpdateChanged;
    }

    Profile P => Cfg.Profiles[Math.Clamp(_profile, 0, Cfg.Profiles.Count - 1)];

    Action? _onClose;

    /// <summary>Opens on one profile (the controls screen uses this for the game you're about to play); onClose runs when you back out.</summary>
    public void Open(Profile p, Action? onClose)
    {
        Open();
        _profile = Math.Max(0, Cfg.Profiles.IndexOf(p));
        _onClose = onClose;
        Rebuild();
        Invalidate();
    }

    public void Open()
    {
        _onClose = null;
        _profile = Math.Max(0, Cfg.Profiles.IndexOf(_engine.ActiveProfile));
        _row = 0; _pickerRow = null; _list.Reset();
        Rebuild();
        OpenScreen();
    }

    public override void CloseScreen()
    {
        if (_save.Enabled) { _save.Stop(); _engine.ProfilesEdited(); }
        _pickerRow = null; _kb.Close(); _kbDone = null;
        base.CloseScreen();
        var after = _onClose; _onClose = null;
        after?.Invoke();
    }

    /// <summary>The update row's text changed, or there is a version to install now: the row for it appears without leaving the page.</summary>
    void UpdateChanged()
    {
        if (!IsHandleCreated || IsDisposed) return;
        try
        {
            BeginInvoke(() =>
            {
                if (!Visible || Tabs[_tab].Label != "App" || _pickerRow != null) return;
                var on = _row < _rows.Count ? _rows[_row].Label : null;
                Rebuild();
                int i = _rows.FindIndex(r => r.Label == on); if (i >= 0) _row = i;   // a row may have come in above
            });
        }
        catch (InvalidOperationException) { }   // closing
    }

    void Changed() { _save.Stop(); _save.Start(); Invalidate(); }

    // ------------------------------------------------------------------ row builders

    static Row Slider(string label, string help, Func<double> get, Action<double> set, double min, double max, double step, string unit, Action changed) => new()
    {
        Kind = Kind.Slider, Label = label, Help = help,
        Value = () => $"{get():0.#}{unit}",
        Fraction = () => (float)((get() - min) / (max - min)),
        Adjust = d => { set(Math.Round(Math.Clamp(get() + d * step, min, max), 2)); changed(); },
    };

    static Row Choice<T>(string label, string help, Func<T> get, Action<T> set, IReadOnlyList<T> options, Func<T, string> name, Action changed) => new()
    {
        Kind = Kind.Choice, Label = label, Help = help,
        Value = () => name(get()),
        Adjust = d =>
        {
            int i = Math.Max(0, options.ToList().IndexOf(get()));
            set(options[(i + d + options.Count) % options.Count]);
            changed();
        },
        Options = options.Select(name).ToList(),
        Index = () => Math.Max(0, options.ToList().IndexOf(get())),
        SetIndex = i => { set(options[i]); changed(); },
    };

    static Row Toggle(string label, string help, Func<bool> get, Action<bool> set, Action changed) => new()
    {
        Kind = Kind.Toggle, Label = label, Help = help, On = get,
        Value = () => get() ? "On" : "Off",
        Adjust = _ => { set(!get()); changed(); },
        Activate = () => { set(!get()); changed(); },
    };

    static Row Act(string label, string help, Func<string> value, Action a) => new() { Kind = Kind.Action, Label = label, Help = help, Value = value, Activate = a };

    static Row Tagged(Row r, string ctl) { r.Ctl = ctl; return r; }

    static string Pretty(string s) => System.Text.RegularExpressions.Regex.Replace(s, "(?<=[a-z])(?=[A-Z])", " ");

    static string ModeName(Mode m) => m switch
    {
        Mode.Xbox => "Xbox controller", Mode.PlayStation => "PlayStation controller", Mode.KeyboardMouse => "Keyboard & mouse", Mode.Desktop => "Desktop", _ => "Steam Controller (nothing hidden)",
    };

    static string CtlName(Control c) => c switch
    {
        Control.View => "View button", Control.Menu => "Menu button", Control.QAM => "… button", Control.Steam => "Home button",
        Control.L4 => "L4 paddle (upper left)", Control.L5 => "L5 paddle (lower left)",
        Control.R4 => "R4 paddle (upper right)", Control.R5 => "R5 paddle (lower right)",
        Control.LeftPadClick => "Left trackpad click", Control.RightPadClick => "Right trackpad click",
        Control.LeftPadTouch => "Left trackpad touch", Control.RightPadTouch => "Right trackpad touch",
        Control.DpadUp => "D-pad up", Control.DpadDown => "D-pad down", Control.DpadLeft => "D-pad left", Control.DpadRight => "D-pad right",
        Control.LeftStickUp => "Left stick up", Control.LeftStickDown => "Left stick down",
        Control.LeftStickLeft => "Left stick left", Control.LeftStickRight => "Left stick right",
        _ => c.ToString(),
    };

    static string KeyName(string k) => k switch
    {
        "LShiftKey" => "Shift", "LControlKey" => "Ctrl", "LMenu" => "Alt", "LWin" => "Windows key", "Back" => "Backspace",
        "MouseLeft" => "Left click", "MouseRight" => "Right click", "MouseMiddle" => "Middle click",
        "MouseBack" => "Mouse back", "MouseForward" => "Mouse forward", "WheelUp" => "Scroll up", "WheelDown" => "Scroll down",
        _ when k.Length == 2 && k[0] == 'D' && char.IsDigit(k[1]) => k[1].ToString(),
        _ => Pretty(k),
    };

    /// <summary>A layout page that was opened from here is closed again.</summary>
    void Back() { Rebuild(); Invalidate(); }

    void Rebuild()
    {
        var p = P;
        Action ch = Changed;
        var rows = new List<Row>();
        void G(string g) { if (rows.Count > 0 || true) _pendingGroup = g; }
        void Add(Row r)
        {
            if (_pendingGroup != null) { r.Group = _pendingGroup; _pendingGroup = null; }
            if (r.Ctl == null && _tagNext != null) r.Ctl = _tagNext;
            rows.Add(r);
        }
        _tagNext = null;
        // The simple settings wait while a layout does the work.
        if (_tab is >= 1 and <= 5 && p.UsePadLayout && p.PadLayout != null || _tab == 6 && p.UseKeysLayout && p.KeysLayout != null)
            Add(new Row { Kind = Kind.Info, Label = "A controller layout is on", Help = (_tab == 6 ? "The keys below wait" : "These settings wait") + " while this profile uses a layout. Turn it off, or change it, under Buttons.", Value = () => (_tab == 6 ? p.KeysLayout : p.PadLayout)?.Name ?? "" });

        switch (_tab)
        {
            case 0: // Profile
                G("This profile");
                Add(Choice("Profile", "Each game's profile turns on by itself while that game is in front. This one is being changed now.", () => _profile, v => { _profile = v; _list.Reset(); }, Enumerable.Range(0, Cfg.Profiles.Count).ToArray(), i => Cfg.Profiles[i].Name, () => Rebuild()));
                Add(Choice("Controller mode", p.FollowsDefaultMode ? "Follows the default mode, or the one for full-screen games, until you pick one here." : "What games see while this profile is active.", () => p.FollowsDefaultMode ? Cfg.Default.Mode : p.Mode, v => p.Mode = v, Enum.GetValues<Mode>().Where(m => m != Mode.Desktop).ToArray(), ModeName, ch));
                Add(Act("Name", "Rename this profile, with the controller keyboard.", () => p.Name, Rename));
                Add(new Row { Kind = Kind.Info, Label = "Applies to", Help = "This profile turns on automatically while one of these programs is in front.",
                    Value = () => _profile == 0 ? "Everything without its own profile" : string.Join(", ", p.Executables.Select(e => e + ".exe")) });
                if (_profile > 0)
                {
                    Add(Act("Add another program", "Pick an .exe that should also use this profile.", () => "", AddExeToProfile));
                    Add(Act("Delete this profile", "Removes the profile. The game falls back to the default profile.", () => "", DeleteProfile));
                }
                Add(Toggle("Multiple players", "Each extra controller becomes its own Xbox controller in this game, for local multiplayer. Only in Xbox mode" + (_profile > 0 && !Cfg.AutoSwitchProfiles ? ", and only with Switch profiles automatically on (App tab)." : "."),
                    () => p.MultiplePlayers, v => p.MultiplePlayers = v, ch));
                G("Feel");
                Add(Slider("Vibration strength", "Rumble strength. 0 turns rumble off.", () => p.VibrationStrength, v => p.VibrationStrength = v, 0, 150, 10, "%", ch));
                Add(Slider("Home hold time", "Hold Home longer than this to press Guide/PS instead of opening the menu.", () => p.HomeHoldMs, v => p.HomeHoldMs = (int)v, 200, 1500, 50, " ms", ch));
                G("New profiles");
                Add(Act("New profile for " + (_engine.ForegroundExe ?? "the last game"), "Copies this profile for the game you were last playing.", () => "Y", NewForLastGame));
                Add(Act("New profile from an .exe…", "Pick any game's .exe file.", () => "", NewFromExe));
                break;

            case 1: // Sticks
                foreach (var (name, st) in new[] { ("Left stick", p.LeftStick), ("Right stick", p.RightStick) })
                {
                    var s = st;
                    G(name);
                    _tagNext = name == "Left stick" ? "L3" : "R3";
                    Add(Slider("Inner deadzone", "Ignore small movements near the center (drift).", () => s.InnerDeadzone, v => s.InnerDeadzone = v, 0, 40, 1, "%", ch));
                    Add(Slider("Outer deadzone", "Reach full tilt before the stick hits the edge.", () => s.OuterDeadzone, v => s.OuterDeadzone = v, 0, 30, 1, "%", ch));
                    Add(Slider("Anti-deadzone", "Cancels a game's own deadzone so small movements register.", () => s.AntiDeadzone, v => s.AntiDeadzone = v, 0, 40, 1, "%", ch));
                    Add(Choice("Response curve", "Linear is 1:1. Precise is slow near the center, Aggressive is fast.", () => s.Curve, v => s.Curve = v, Enum.GetValues<StickCurve>(), x => x.ToString(), ch));
                    Add(Slider("Sensitivity", "Overall multiplier.", () => s.Sensitivity, v => s.Sensitivity = v, 25, 200, 5, "%", ch));
                    Add(Toggle("Invert horizontal", "", () => s.InvertX, v => s.InvertX = v, ch));
                    Add(Toggle("Invert vertical", "", () => s.InvertY, v => s.InvertY = v, ch));
                }
                break;

            case 2: // Triggers
                foreach (var (name, tt) in new[] { ("Left trigger", p.LeftTrigger), ("Right trigger", p.RightTrigger) })
                {
                    var t = tt;
                    G(name);
                    _tagNext = name == "Left trigger" ? "LT" : "RT";
                    Add(Slider("Inner deadzone", "How far you pull before anything registers. In keyboard & mouse mode, only with Hair trigger on.", () => t.InnerDeadzone, v => t.InnerDeadzone = v, 0, 50, 1, "%", ch));
                    Add(Slider("Outer deadzone", "Reach full pull before the trigger bottoms out. Not used in keyboard & mouse mode, where a trigger is a key.", () => t.OuterDeadzone, v => t.OuterDeadzone = v, 0, 50, 1, "%", ch));
                    Add(Toggle("Hair trigger", "Any pull counts as a full pull. Great for shooters.", () => t.HairTrigger, v => t.HairTrigger = v, ch));
                }
                break;

            case 3: // Gyro
            {
                var g = p.Gyro;
                G("Motion controls");
                _tagNext = "Gyro";
                Add(Choice("Gyro controls", "Aim by moving the controller. In keyboard & mouse mode only Mouse works.", () => g.Target, v => g.Target = v, Enum.GetValues<GyroTarget>(), x => x switch
                    { GyroTarget.Off => "Off", GyroTarget.RightStick => "Right stick", GyroTarget.LeftStick => "Left stick", _ => "Mouse" }, ch));
                Add(Choice("Turn gyro on", "Always, only while holding a button, or toggle with a button.", () => g.Activation, v => g.Activation = v, Enum.GetValues<GyroActivation>(), x => x switch
                    { GyroActivation.Always => "Always", GyroActivation.WhileHeld => "While holding", _ => "Toggle" }, ch));
                var acts = new[] { Control.RightPadTouch, Control.LeftPadTouch, Control.RightPadClick, Control.LT, Control.RT, Control.LB, Control.RB,
                    Control.L4, Control.L5, Control.R4, Control.R5, Control.QAM, Control.A, Control.B, Control.X, Control.Y };
                Add(Choice("Gyro button", "The button used with 'While holding' or 'Toggle'.", () => g.ActivationButton, v => g.ActivationButton = v, acts, CtlName, ch));
                G("Tuning");
                Add(Slider("Horizontal sensitivity", "", () => g.SensitivityX, v => g.SensitivityX = v, 10, 400, 10, "%", ch));
                Add(Slider("Vertical sensitivity", "", () => g.SensitivityY, v => g.SensitivityY = v, 10, 400, 10, "%", ch));
                Add(Slider("Deadzone", "Ignore tiny hand shake.", () => g.Deadzone, v => g.Deadzone = v, 0, 10, 0.5, "°/s", ch));
                Add(Toggle("Invert horizontal", "", () => g.InvertX, v => g.InvertX = v, ch));
                Add(Toggle("Invert vertical", "", () => g.InvertY, v => g.InvertY = v, ch));
                Add(Toggle("Turn by leaning (roll)", "Steer by tilting the controller sideways instead of turning it.", () => g.UseRoll, v => g.UseRoll = v, ch));
                break;
            }

            case 4: // Buttons
                G("Controller menu");
                Add(Act("Menu button", "Which button opens the controller menu. Any button, or two together, for each kind of controller.", () => LayoutScreen.MenuButtonText(_engine), () => LayoutScreen.Instance?.OpenMenuButton(Back)));
                Add(Act("This controller", "Dead zones, gyro, vibration, light and more, for the controller itself.", () => _engine.ControllerKind, () => LayoutScreen.Instance?.OpenController(Back)));
                G("Controller layouts");
                string On(bool on, Mapping.PadLayout? l) => on && l != null ? l.Name : "Off";
                Add(Act("Layout for the Xbox and PlayStation modes", "Any command on any button, stick, trackpad or the gyro, with long and double presses, action sets, layers and menus on the screen. Off: the simple settings on these pages.", () => On(p.UsePadLayout, p.PadLayout), () => LayoutScreen.Instance?.Open(p, LayoutScreen.For.Pad, Back)));
                Add(Act("Layout for the keyboard & mouse mode", "The same, for games played with a keyboard and mouse.", () => On(p.UseKeysLayout, p.KeysLayout), () => LayoutScreen.Instance?.Open(p, LayoutScreen.For.Keys, Back)));
                Add(Act("Layout for the desktop", "What the controller does on the Windows desktop, for every profile.", () => On(Cfg.UseDesktopLayout, Cfg.DesktopLayout), () => LayoutScreen.Instance?.Open(p, LayoutScreen.For.Desktop, Back)));
                Add(Act("While Home is held", "Shortcuts that work in every game while you hold Home, for every profile.", () => On(Cfg.UseHomeLayout, Cfg.HomeLayout), () => LayoutScreen.Instance?.Open(p, LayoutScreen.For.Home, Back)));
                G("Simple settings");
                Add(Toggle("Swap A/B and X/Y", "Nintendo-style layout, in the Xbox and PlayStation modes. For keyboard & mouse mode, change the keys under Keyboard & mouse.", () => p.SwapABXY, v => p.SwapABXY = v, ch));
                Add(Act("Reset buttons to default", "", () => "", () => { p.ButtonMap = Profile.DefaultButtonMap(); Changed(); Toast("Buttons reset"); }));
                G("Remap for the Xbox and PlayStation modes");
                foreach (var c in Profile.DefaultButtonMap().Keys)
                {
                    var cc = c;
                    Add(Tagged(Choice(CtlName(c), "", () => p.ButtonMap.TryGetValue(cc, out var b) ? b : PadButton.None,
                        v => p.ButtonMap[cc] = v, Enum.GetValues<PadButton>(), PadName, ch), cc.ToString()));
                }
                break;

            case 5: // Trackpads
            {
                var roles = Enum.GetValues<TrackpadRole>();
                string RoleName(TrackpadRole r) => r switch { TrackpadRole.RightStick => "Right stick", TrackpadRole.LeftStick => "Left stick", TrackpadRole.Dpad => "D-pad", _ => r.ToString() };
                const string TrackpadHelp = "In keyboard & mouse mode only Mouse and Scroll work.";
                G("Trackpads");
                Add(Tagged(Choice("Left trackpad", TrackpadHelp, () => p.LeftTrackpad, v => p.LeftTrackpad = v, roles, RoleName, ch), "LeftPad"));
                Add(Tagged(Choice("Right trackpad", TrackpadHelp, () => p.RightTrackpad, v => p.RightTrackpad = v, roles, RoleName, ch), "RightPad"));
                Add(Slider("Mouse speed", "Trackpad mouse speed.", () => p.TrackpadSensitivity, v => p.TrackpadSensitivity = v, 20, 400, 10, "%", ch));
                Add(Slider("Scroll speed", "", () => p.ScrollSensitivity, v => p.ScrollSensitivity = v, 20, 400, 10, "%", ch));
                Add(Toggle("Mouse in Xbox mode", "Whether the right trackpad set to Mouse also moves the mouse in Xbox mode. Some games then switch between controller and mouse prompts.", () => p.TrackpadMouseInXbox, v => p.TrackpadMouseInXbox = v, ch));
                break;
            }

            case 6: // KBM
                G("Keyboard & mouse mode");
                Add(Slider("Right stick mouse speed", "", () => p.StickMouseSpeed, v => p.StickMouseSpeed = v, 20, 400, 10, "%", ch));
                Add(Act("Reset bindings to default", "", () => "", () => { p.KeyMap = Profile.DefaultKeyMap(); Changed(); Toast("Bindings reset"); }));
                G("Bindings");
                foreach (var c in Profile.DefaultKeyMap().Keys)
                {
                    var cc = c;
                    Add(Tagged(Choice(CtlName(c), "", () => p.KeyMap.TryGetValue(cc, out var k) && KeyChoices.Contains(k) ? k : "None",
                        v => p.KeyMap[cc] = v, KeyChoices, KeyName, ch), cc.ToString()));
                }
                break;

            case 7: // App
            {
                var c = Cfg;
                Action save = () => c.Save();
                G("Shell");
                Add(Toggle("Game mode", "The Home screen replaces the taskbar and Start menu. Home goes to the Home screen; tap it again there for this menu. The taskbar comes back when you turn this off or exit.",
                    () => c.ShellMode, v => SC2Switcher.Shell.ShellMode.SetEnabled?.Invoke(v), () => Invalidate()));
                G("Steam");
                Add(Toggle("Cut Steam off from the controller", "Hides the controller from Steam with HidHide while a mode other than Off is on.", () => c.CutOffSteam, v => _engine.SetCutOffSteam(v), () => Invalidate()));
                Add(Toggle("Other controllers", "Also use Xbox, PlayStation, Switch Pro and other controllers, not just the Steam Controller. Takes effect after the app restarts.", () => c.OtherControllers, v => { c.OtherControllers = v; c.Save(); }, () => Invalidate()));
                G("Controller problems");
                Add(Act("Fix controller", "Quick fixes to try one at a time: find the controller again, read it another way, stop hiding it, set up its buttons. Each one can be undone. Also in the Start menu.", () => "", () => ControllerHelp.OpenFix(_engine)));
                Add(Act("Report a problem", "Say what's wrong. You see the whole report first, and nothing in it identifies you or this PC. In the Start menu it's called Report a controller problem.", () => "", () => ControllerHelp.OpenReport(_engine)));
                if (c.OtherControllers)
                {
                    G("Controller setup");
                    var generic = _engine.GenericPads();
                    if (generic.Count == 0)
                        Add(new Row { Kind = Kind.Info, Label = "Other controllers", Help = "Xbox, PlayStation and Switch Pro controllers work as they are. Other controllers show up here to be set up when they're connected.", Value = () => "None connected" });
                    foreach (var gp in generic)
                    {
                        var pad = gp;
                        bool saved = c.PadMaps.ContainsKey(pad.ModelKey);
                        Add(Act("Set up " + pad.Name, "Press each button when asked, so the switcher knows this controller. Keyboard: Enter skips, Esc cancels. B or Home on another controller cancels too.",
                            () => saved ? "Set up" : "Standard layout", () => new ControllerSetupScreen(_engine, pad).Begin()));
                        if (saved)
                            Add(Act("Forget setup for " + pad.Name, "Back to the standard layout for this model.", () => "", () =>
                            {
                                var m = new Dictionary<string, Dictionary<string, string>>(c.PadMaps); m.Remove(pad.ModelKey);
                                c.PadMaps = m; c.Save(); Toast("Setup forgotten"); Invalidate();
                            }));
                    }
                }
                Add(Toggle("Switch profiles automatically", "Use a game's profile while that game is in front.", () => c.AutoSwitchProfiles, v => c.AutoSwitchProfiles = v, save));
                Add(Toggle("Full-screen games use their own mode", "A full-screen game without a profile uses the mode below instead of the default profile's.", () => c.UseFullscreenGameMode, v => { c.UseFullscreenGameMode = v; c.Save(); }, () => Invalidate()));
                Add(Choice("Mode for full-screen games", "Used for full-screen games that don't have their own profile.", () => c.FullscreenGameMode, v => { c.FullscreenGameMode = v; c.Save(); _engine.ProfilesEdited(); }, Enum.GetValues<Mode>().Where(m => m != Mode.Desktop).ToArray(), ModeName, () => Invalidate()));
                G("Keyboard");
                Add(Toggle("Keyboard pops up by itself", "On: it opens when you click, tap or select a text box, never when a program or page puts you in one, and B closes it. Off: it never pops up; open it from the controller menu, Keyboard.",
                    () => c.AutoKeyboard, v => { c.AutoKeyboard = v; c.Save(); }, () => Invalidate()));
                Add(Choice("Which keyboard", "The touch keyboard looks nicer. The classic on-screen keyboard works everywhere.", () => c.KeyboardKind, v => { c.KeyboardKind = v; c.Save(); },
                    Enum.GetValues<KeyboardKind>(), k => k == KeyboardKind.TouchKeyboard ? "Touch keyboard" : k == KeyboardKind.Controller ? "Controller keyboard" : "Classic on-screen keyboard", () => Invalidate()));
                G("Xbox Game Bar");
                Add(Toggle("Hold Home for Guide / PS button", "Off stops the virtual Guide button, which is what triggers the ms-gamebar popups.", () => c.SendGuideButton, v => { c.SendGuideButton = v; c.Save(); }, () => Invalidate()));
                Add(Toggle("Guide button opens Game Bar (Windows)", "Windows setting. Turn it off to stop 'get an app to open this ms-gamebar link'.", GameBar.ControllerOpensGameBar, GameBar.SetControllerOpensGameBar, () => Invalidate()));
                if (Updater.Supported)
                {
                    G("Updates");
                    Add(Toggle("Automatic updates", "Downloads new Switcher OS versions from its GitHub releases, checks each file against GitHub's checksum, and installs it when you're on Home and not playing. Your settings stay.",
                        () => c.AutoUpdate, v => { c.AutoUpdate = v; c.Save(); }, () => Invalidate()));
                    Add(Act("Check for updates now", "Version " + Updater.Installed.ToString(3), () => Updater.Current?.Status ?? "", () => { _ = Task.Run(() => Updater.Current?.CheckAsync()); Toast("Checking for updates"); }));
                    if (Updater.Current?.PendingVersion is { } pv)
                        Add(Act("Install " + pv.ToString(3) + " now", "The switcher closes for a moment and comes back.", () => "", () => { Toast("Starting the update"); Task.Run(() => Updater.Current?.TryApply(true)); }));   // it reads the whole file first
                }
                G("Startup");
                Add(Toggle("Home button reopens the app", "After you exit, a tiny helper waits in the background and starts the app again when you press Home.",
                    () => c.HomeReopensApp, v => { c.HomeReopensApp = v; c.Save(); if (v) Watcher.Ensure(); else if (!c.ShellMode) Watcher.StopRunning(); }, () => Invalidate()));
                Add(Toggle("Show the menu when the app starts", "", () => c.ShowMenuOnStart, v => c.ShowMenuOnStart = v, save));
                Add(Toggle("Start with Windows", "Starts in the tray at sign-in, without the admin prompt. In game mode it always starts.", Startup.IsEnabled, Startup.Set, () => Invalidate()));
                Add(Toggle("Startup chime", "Spin-up, chunk, beep beep beep, then the voice clip.", () => c.StartupChime, v => c.StartupChime = v, save));
                Add(Act("Voice clip", "Pick a WAV file to play after the beeps.", () => Path.GetFileName(c.ResolveVoiceClip() ?? "none"), PickClip));
                Add(Act("Use the built-in voice clip", "", () => "", () => { c.StartupVoiceClip = null; c.Save(); Toast("Using the built-in clip"); }));
                G("Library");
                Add(Toggle("Show Steam games", "", () => c.ScanSteamLibrary, v => c.ScanSteamLibrary = v, save));
                Add(Toggle("Show Epic games", "", () => c.ScanEpicLibrary, v => c.ScanEpicLibrary = v, save));
                Add(Act("Open config folder", "", () => "", () => System.Diagnostics.Process.Start("explorer.exe", Config.Dir)));
                break;
            }
        }
        _rows = rows;
        _row = Math.Clamp(_row, 0, Math.Max(0, _rows.Count - 1));
        Invalidate();
    }
    string? _pendingGroup, _tagNext;

    static string PadName(PadButton b) => b switch
    {
        PadButton.None => "Nothing", PadButton.A => "A / Cross", PadButton.B => "B / Circle", PadButton.X => "X / Square", PadButton.Y => "Y / Triangle",
        PadButton.Back => "View / Share", PadButton.Start => "Menu / Options", PadButton.Guide => "Guide / PS", PadButton.L3 => "Left stick click",
        PadButton.R3 => "Right stick click", PadButton.DpadUp => "D-pad up", PadButton.DpadDown => "D-pad down",
        PadButton.DpadLeft => "D-pad left", PadButton.DpadRight => "D-pad right", PadButton.Touchpad => "Touchpad click (PS)",
        _ => b.ToString(),
    };

    // ------------------------------------------------------------------ actions

    void AddProfileFor(string exe)
    {
        var name = Path.GetFileNameWithoutExtension(exe);
        var existing = Cfg.Profiles.FindIndex(x => x.Executables.Contains(name, StringComparer.OrdinalIgnoreCase));
        if (existing > 0) { _profile = existing; Toast(name + " already has a profile"); Rebuild(); return; }
        var p = P.Clone();
        p.Name = name;
        p.Executables = new List<string> { name };
        Cfg.Profiles.Add(p);
        _profile = Cfg.Profiles.Count - 1;
        _engine.ProfilesEdited();
        Toast("Made a profile for " + name);
        Rebuild();
    }

    void NewForLastGame()
    {
        if (_engine.ForegroundExe is { } exe && exe != "explorer") AddProfileFor(exe);
        else Toast("Start a game first, then come back here");
    }

    static readonly string Programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

    void NewFromExe() => SC2Switcher.Shell.ShellMode.PickFile?.Invoke("Pick the game's program", new[] { ".exe" }, Programs, f => { AddProfileFor(f); Invalidate(); });

    void AddExeToProfile() => SC2Switcher.Shell.ShellMode.PickFile?.Invoke("Pick another program", new[] { ".exe" }, Programs, f =>
    {
        var n = Path.GetFileNameWithoutExtension(f);
        if (!P.Executables.Contains(n, StringComparer.OrdinalIgnoreCase)) P.Executables.Add(n);
        Changed();
    });

    void DeleteProfile()
    {
        if (_profile == 0) { Toast("The default profile can't be deleted"); return; }
        if (Environment.TickCount64 > _deleteArmed) { _deleteArmed = Environment.TickCount64 + 3000; Toast($"Press {Kit.Say("A")} again to delete {P.Name}"); return; }
        _deleteArmed = 0;
        var name = P.Name;
        Cfg.Profiles.RemoveAt(_profile);
        _profile--;
        _engine.ProfilesEdited();
        Toast("Deleted " + name);
        Rebuild();
    }

    void Rename()
    {
        _kb.Open("Name this profile", P.Name);
        _kbDone = t => { if (!string.IsNullOrWhiteSpace(t)) { P.Name = t.Trim(); Changed(); } };
        Invalidate();
    }

    void PickClip() => SC2Switcher.Shell.ShellMode.PickFile?.Invoke("Pick a sound", new[] { ".wav" }, Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), f => { Cfg.StartupVoiceClip = f; Cfg.Save(); Invalidate(); });

    // ------------------------------------------------------------------ navigation

    Row? Cur => _row >= 0 && _row < _rows.Count ? _rows[_row] : null;

    protected override OnScreenKeyboard? Typing => _kb;

    public override void Nav(NavKey k)
    {
        if (_kb.IsOpen)
        {
            var t = _kb.Nav(k);
            if (t != null) { var d = _kbDone; _kbDone = null; _kb.Close(); d?.Invoke(t); Rebuild(); }
            Invalidate(); return;
        }
        if (_pickerRow != null) { PickerNav(k); Invalidate(); return; }
        var r = Cur;
        switch (k)
        {
            case NavKey.LB: SetTab(_tab - 1); return;
            case NavKey.RB: SetTab(_tab + 1); return;
            case NavKey.Y: NewForLastGame(); break;
            case NavKey.Up: MoveRow(-1); break;
            case NavKey.Down: MoveRow(1); break;
            case NavKey.Left: case NavKey.Right:
                if (r?.Adjust == null) break;
                Tick();
                if (r.Kind == Kind.Toggle && r.On != null) { if (r.On() != (k == NavKey.Right)) r.Adjust(1); } // left is off, right is on
                else r.Adjust(k == NavKey.Right ? 1 : -1);
                break;
            case NavKey.A:
                if (r == null) break;
                Tick();
                if (r.Options is { Count: > 2 }) OpenPicker(r);
                else if (r.Activate != null) r.Activate();
                else r.Adjust?.Invoke(1);
                break;
            case NavKey.B: CloseScreen(); return;
        }
        Invalidate();
    }

    void MoveRow(int d)
    {
        int n = Kit.Step(_row, d, _rows.Count);
        if (n != _row) { _row = n; Tick(); }
    }

    void SetTab(int t)
    {
        _tab = (t + Tabs.Length) % Tabs.Length; _row = 0; _list.Reset();
        Rebuild(); Tick();
    }

    void Tick() => _engine.Haptic();

    void OpenPicker(Row r) { _pickerRow = r; _pickerSel = r.Index?.Invoke() ?? 0; _pick.Reset(); M.Forget("pick"); }

    void PickerNav(NavKey k)
    {
        var o = _pickerRow!.Options!; int was = _pickerSel;
        switch (k)
        {
            case NavKey.Up: _pickerSel = Kit.Step(_pickerSel, -1, o.Count); break;
            case NavKey.Down: _pickerSel = Kit.Step(_pickerSel, 1, o.Count); break;
            case NavKey.LB: _pickerSel = Math.Max(0, _pickerSel - 8); break;
            case NavKey.RB: _pickerSel = Math.Min(o.Count - 1, _pickerSel + 8); break;
            case NavKey.A: { var r = _pickerRow; _pickerRow = null; Tick(); r.SetIndex?.Invoke(_pickerSel); return; }
            case NavKey.B: _pickerRow = null; return;
        }
        if (was != _pickerSel) Tick();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (_kb.IsOpen)
        {
            if (_kb.Click(e.Location) && !_kb.IsOpen) { var d = _kbDone; _kbDone = null; d?.Invoke(_kb.Text); Rebuild(); } // Enter, like in Nav
            Invalidate(); return;
        }
        if (_pickerRow != null)
        {
            foreach (var (r, i) in _pickHits) if (r.Contains(e.Location)) { _pickerSel = i; PickerNav(NavKey.A); Invalidate(); return; }
            if (e.X < Width - 590 * U) { _pickerRow = null; Invalidate(); }
            return;
        }
        for (int i = 0; i < _tabHits.Length; i++) if (_tabHits[i].Contains(e.Location)) { SetTab(i); return; }
        foreach (var (r, i) in _hits) if (r.Contains(e.Location) && _map[i] >= 0) { _row = _map[i]; Nav(NavKey.A); return; }
    }

    protected override void OnMouseWheel(MouseEventArgs e) => Nav(e.Delta > 0 ? NavKey.Up : NavKey.Down);

    // ------------------------------------------------------------------ paint

    readonly List<int> _map = new(); // which setting each drawn row is; -1 for a group's name

    static string PartOf(string ctl) => ctl switch
    {
        "LeftPadClick" or "LeftPadTouch" or "LeftPad" => "LP", "RightPadClick" or "RightPadTouch" or "RightPad" => "RP",
        "LeftStickUp" or "LeftStickDown" or "LeftStickLeft" or "LeftStickRight" => "L3",
        "DpadUp" => "Up", "DpadDown" => "Down", "DpadLeft" => "Left", "DpadRight" => "Right", _ => ctl,
    };

    protected override void Draw(Graphics g, float u)
    {
        Kit.Header(g, u, Width, "Controller settings", _engine);
        _tabHits = Kit.Tabs(g, u, 96 * u, 164 * u, Tabs, _tab, M, "ptab");

        bool wide = _tab == 7; // the app's own settings aren't about a part of the controller
        var rows = new List<RowLook>(); _map.Clear(); int sel = 0;
        for (int i = 0; i < _rows.Count; i++)
        {
            var r = _rows[i];
            if (r.Group != "") { rows.Add(new RowLook { Header = r.Group }); _map.Add(-1); }
            if (i == _row) sel = rows.Count;
            string v = ""; try { v = r.Value(); } catch { }
            rows.Add(new RowLook
            {
                Title = r.Label, Hue = TabHues[_tab], Key = i + r.Label, On = r.Kind == Kind.Toggle ? r.On?.Invoke() : null, Level = r.Kind == Kind.Slider ? r.Fraction?.Invoke() : null,
                Value = r.Kind == Kind.Toggle ? "" : v, End = r.Options is { Count: > 2 } ? "\uE70D" : r.Kind == Kind.Action && v.Length == 0 ? "\uE76C" : null,
            });
            _map.Add(i);
        }
        Kit.List(g, u, _list, M, new RectangleF(74 * u, 262 * u, 960 * u, Height - 388 * u), rows, sel, _hits, 74, 16, true, 50, 29, 23);

        var cur = Cur;
        float px = 1130 * u, pw = Width - px - 96 * u, ty = 380 * u;
        if (!wide)
        {
            string? part = cur?.Ctl != null ? PartOf(cur.Ctl) : null;
            foreach (var k in PadArt.Parts.Keys) M.To("part " + k, part == k || part == "Gyro" ? 1 : 0, 220);
            PadArt.Draw(g, PadArt.Box(px, 300 * u, pw), k => M.To("part " + k, part == k || part == "Gyro" ? 1 : 0, 220), Theme.Knob(TabHues[_tab]).GetBrightness() < .4f ? Theme.L.Go : Theme.Knob(TabHues[_tab]));
            ty = 300 * u + pw / 1.7f + 34 * u;
        }
        if (cur != null)
        {
            string name = cur.Ctl is { } c && c != "Gyro" && _tab is 1 or 2 ? $"{PadArt.NameOf(PartOf(cur.Ctl!))}: {cur.Label.ToLowerInvariant()}" : cur.Label;
            var hf = Theme.H(42 * u);
            Theme.Line(g, name, hf, Theme.L.Text, new RectangleF(px, ty, pw, 56 * u), wide ? -1 : 0);
            if (cur.Help.Length > 0)
            {
                // centred under the drawing when it's one line, set as a paragraph when it's longer
                var tf = Theme.T(27 * u);
                if (!wide && Theme.Width(g, cur.Help, tf) < pw) Theme.Line(g, cur.Help, tf, Theme.L.Mist, new RectangleF(px, ty + 62 * u, pw, 40 * u), 0);
                else Theme.Para(g, cur.Help, tf, Theme.L.Mist, new RectangleF(px, ty + 64 * u, pw, 320 * u));
            }
        }
        if (_tab != 7 && _tab != 0) Theme.Line(g, _profile == 0 ? "For every game without its own profile" : $"For {P.Name}", Theme.T(27 * u, true), Theme.L.Text, new RectangleF(px, 232 * u, pw, 44 * u), 0);

        if (!_kb.IsOpen)
            Kit.Prompts(g, u, 96 * u, Height - 66 * u, ("A", cur == null || cur.Kind == Kind.Info ? null : cur.Kind == Kind.Action ? "Open" : cur.Options is { Count: > 2 } ? "Choose" : cur.Kind == Kind.Slider ? null : "Change"),
                ("Left Right", cur?.Adjust != null && cur.Kind != Kind.Toggle ? "Change" : null), ("LB RB", "Section"), ("Y", "New profile for the last game"), ("B", _onClose != null ? "Back to the game" : "Back"));

        DrawPicker(g, u);
        if (_kb.IsOpen)
        {
            using (var db = new SolidBrush(Color.FromArgb(150, Theme.L.Ink))) g.FillRectangle(db, ClientRectangle);
            _kb.Paint(g, ClientRectangle, u);
        }
    }

    Row? _lastPick; // still drawn while the panel slides away

    void DrawPicker(Graphics g, float u)
    {
        if (_pickerRow != null) _lastPick = _pickerRow;
        float v = M.To("panel", _pickerRow != null ? 1 : 0, 220);
        if (v < 0.01f || _lastPick == null) { _lastPick = null; _pickHits.Clear(); return; }
        using (var dim = new SolidBrush(Color.FromArgb((int)(140 * v), Theme.L.Ink))) g.FillRectangle(dim, ClientRectangle);
        float x = Width - 590 * u * v;
        using (var b = new SolidBrush(Theme.L.Panel)) g.FillRectangle(b, x, 0, 590 * u + 2, Height);
        Theme.Line(g, _lastPick.Label, Theme.H(44 * u), Theme.L.Text, new RectangleF(x + 60 * u, 120 * u, 490 * u, 58 * u));
        int now = _lastPick.Index?.Invoke() ?? -1;
        var rows = _lastPick.Options!.Select((o, i) => new RowLook { Title = o, Hue = TabHues[_tab], Key = o, End = i == now ? "\uE73E" : null }).ToList();
        Kit.List(g, u, _pick, M, new RectangleF(x + 40 * u, 206 * u, 494 * u, Height - 330 * u), rows, _pickerSel, _pickHits, 70, 16, true, 50, 29, 23);
        Kit.Prompts(g, u, x + 60 * u, Height - 66 * u, ("A", "Pick"), ("B", "Close"));
    }

    /// <summary>For checking the look: every section, with one setting picked, and a list to pick from.</summary>
    public void Render(string folder)
    {
        for (int t = 0; t < Tabs.Length; t++)
        {
            SetTab(t); _row = Math.Min(t is 4 or 6 ? 5 : 1, _rows.Count - 1);
            Shot(Path.Combine(folder, $"controller-{t}.png"));
        }
        SetTab(4); _row = _rows.FindIndex(r => r.Options != null); OpenPicker(_rows[_row]); Shot(Path.Combine(folder, "controller-pick.png")); _pickerRow = null;
    }
}
