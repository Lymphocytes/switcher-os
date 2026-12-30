using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SC2Switcher;

public enum Mode { Xbox, PlayStation, KeyboardMouse, Desktop, Off }

/// <summary>Logical controls on the Steam Controller that can be remapped.</summary>
public enum Control
{
    A, B, X, Y, LB, RB, LT, RT, L3, R3, View, Menu, Steam, QAM,
    DpadUp, DpadDown, DpadLeft, DpadRight, L4, R4, L5, R5,
    LeftPadClick, RightPadClick, LeftPadTouch, RightPadTouch,
    LeftStickUp, LeftStickDown, LeftStickLeft, LeftStickRight,
}

/// <summary>What a gamepad-mode button outputs. Names follow Xbox; PlayStation mode maps them to Cross/Circle/etc.</summary>
public enum PadButton
{
    None, A, B, X, Y, LB, RB, LT, RT, L3, R3, Back, Start, Guide,
    DpadUp, DpadDown, DpadLeft, DpadRight, Touchpad,
}

public enum StickCurve { Linear, Smooth, Aggressive, Precise }
public enum GyroTarget { Off, RightStick, LeftStick, Mouse }
public enum GyroActivation { Always, WhileHeld, Toggle }
public enum TrackpadRole { None, Mouse, Scroll, RightStick, LeftStick, Dpad }

[TypeConverter(typeof(ExpandableObjectConverter))]
public sealed class StickSettings
{
    public double InnerDeadzone { get; set; } = 8;     // percent
    public double OuterDeadzone { get; set; } = 2;     // percent trimmed off the outer edge
    public double AntiDeadzone { get; set; } = 0;      // percent, for games with big built-in deadzones
    public StickCurve Curve { get; set; } = StickCurve.Linear;
    public double Sensitivity { get; set; } = 100;     // percent multiplier
    public bool InvertX { get; set; }
    public bool InvertY { get; set; }
    public override string ToString() => $"Deadzone {InnerDeadzone}% · {Curve} · {Sensitivity}%";
    [Browsable(false)] public StickSettings Clone() => (StickSettings)MemberwiseClone();
}

[TypeConverter(typeof(ExpandableObjectConverter))]
public sealed class TriggerSettings
{
    public double InnerDeadzone { get; set; } = 3;
    public double OuterDeadzone { get; set; } = 3;
    public bool HairTrigger { get; set; }              // any press = full pull
    public override string ToString() => HairTrigger ? "Hair trigger" : $"Deadzone {InnerDeadzone}% / {OuterDeadzone}%";
    [Browsable(false)] public TriggerSettings Clone() => (TriggerSettings)MemberwiseClone();
}

[TypeConverter(typeof(ExpandableObjectConverter))]
public sealed class GyroSettings
{
    public GyroTarget Target { get; set; } = GyroTarget.Off;
    public GyroActivation Activation { get; set; } = GyroActivation.WhileHeld;
    public Control ActivationButton { get; set; } = Control.RightPadTouch;
    public double SensitivityX { get; set; } = 100;
    public double SensitivityY { get; set; } = 100;
    public bool InvertX { get; set; }
    public bool InvertY { get; set; }
    public bool UseRoll { get; set; }                   // yaw from roll ("lean") instead of turning
    public double Deadzone { get; set; } = 1.5;         // deg/s
    public override string ToString() => Target == GyroTarget.Off ? "Off" : $"{Target} · {Activation}";
    [Browsable(false)] public GyroSettings Clone() => (GyroSettings)MemberwiseClone();
}

public sealed class Profile
{
    [Category("1. Profile"), Description("Profile name. The first profile is the default for anything without its own profile.")]
    public string Name { get; set; } = "Default";
    /// <summary>Executable names (without .exe) this profile applies to. Empty for the default profile.</summary>
    [Browsable(false)]
    public List<string> Executables { get; set; } = new();
    [Category("1. Profile"), Description("Controller mode used while this game is in front.")]
    public Mode Mode { get => _mode; set { _mode = value; FollowsDefaultMode = false; } }
    Mode _mode = Mode.Xbox;
    /// <summary>These are an app's own settings, but it has no mode of its own: the default one is used until <see cref="Mode"/> is set.
    /// Stays below Mode: settings are read in this order, and setting Mode clears it.</summary>
    [Browsable(false)] public bool FollowsDefaultMode { get; set; }
    /// <summary>The controls are the ones every game has (the default profile's), and only the mode and the players are this app's own.</summary>
    [Browsable(false)] public bool SharesControls { get; set; }
    /// <summary>Shared for now: the controls in here are its own from before, for when they're wanted again.</summary>
    [Browsable(false)] public bool KeepsControls { get; set; }
    /// <summary>Every connected controller is its own player (one virtual Xbox pad each) while this profile is active.</summary>
    [Browsable(false)]
    public bool MultiplePlayers { get; set; }

    [Category("2. Sticks"), Description("Left stick deadzones, curve and sensitivity.")]

    public StickSettings LeftStick { get; set; } = new();
    [Category("2. Sticks"), Description("Right stick deadzones, curve and sensitivity.")]
    public StickSettings RightStick { get; set; } = new();
    [Category("3. Triggers"), Description("Left trigger deadzones and hair trigger.")]
    public TriggerSettings LeftTrigger { get; set; } = new();
    [Category("3. Triggers"), Description("Right trigger deadzones and hair trigger.")]
    public TriggerSettings RightTrigger { get; set; } = new();
    [Category("4. Gyro"), Description("Motion controls: aim with the gyro as a stick or as a mouse.")]
    public GyroSettings Gyro { get; set; } = new();

    /// <summary>Gamepad-mode remap: physical control → virtual button. Missing entries use the default layout.</summary>
    [Browsable(false)]
    public Dictionary<Control, PadButton> ButtonMap { get; set; } = DefaultButtonMap();
    [Category("5. Buttons"), Description("Nintendo-style layout: swaps A/B and X/Y.")]
    public bool SwapABXY { get; set; }                  // Nintendo-style layout

    [Category("6. Trackpads"), Description("What the left trackpad does.")]

    public TrackpadRole LeftTrackpad { get; set; } = TrackpadRole.Scroll;
    [Category("6. Trackpads"), Description("What the right trackpad does.")]
    public TrackpadRole RightTrackpad { get; set; } = TrackpadRole.Mouse;
    /// <summary>Whether the right trackpad set to Mouse is one in Xbox mode too: many games flip between controller and mouse prompts then.
    /// True here so that a settings file from before this choice keeps it; a new setup starts with false.</summary>
    [Browsable(false)]
    public bool TrackpadMouseInXbox { get; set; } = true;
    [Category("6. Trackpads"), Description("Trackpad mouse speed in percent.")]
    public double TrackpadSensitivity { get; set; } = 100;
    [Category("6. Trackpads"), Description("Trackpad scroll speed in percent.")]
    public double ScrollSensitivity { get; set; } = 100;

    [Category("7. Vibration & Home"), Description("Rumble strength in percent (0 turns it off).")]

    public double VibrationStrength { get; set; } = 100; // percent
    [Category("7. Vibration & Home"), Description("Hold Home longer than this (ms) to press Guide/PS instead of opening the menu.")]
    public int HomeHoldMs { get; set; } = 500;           // hold Home longer than this = Guide/PS button

    /// <summary>Keyboard &amp; mouse mode bindings: control → key name (Windows Keys enum name) or Mouse*/Wheel*.</summary>
    [Browsable(false)]
    public Dictionary<Control, string> KeyMap { get; set; } = DefaultKeyMap();
    [Category("8. Keyboard & mouse"), Description("Right stick mouse speed in keyboard & mouse mode, percent.")]
    public double StickMouseSpeed { get; set; } = 100;   // right stick as mouse in KBM mode

    public static Dictionary<Control, PadButton> DefaultButtonMap() => new()
    {
        [Control.A] = PadButton.A, [Control.B] = PadButton.B, [Control.X] = PadButton.X, [Control.Y] = PadButton.Y,
        [Control.LB] = PadButton.LB, [Control.RB] = PadButton.RB, [Control.L3] = PadButton.L3, [Control.R3] = PadButton.R3,
        [Control.View] = PadButton.Back, [Control.Menu] = PadButton.Start,
        [Control.DpadUp] = PadButton.DpadUp, [Control.DpadDown] = PadButton.DpadDown,
        [Control.DpadLeft] = PadButton.DpadLeft, [Control.DpadRight] = PadButton.DpadRight,
        [Control.QAM] = PadButton.None,
        [Control.L4] = PadButton.None, [Control.R4] = PadButton.None, [Control.L5] = PadButton.None, [Control.R5] = PadButton.None,
        [Control.LeftPadClick] = PadButton.None, [Control.RightPadClick] = PadButton.None,
    };

    public static Dictionary<Control, string> DefaultKeyMap() => new()
    {
        [Control.LeftStickUp] = "W", [Control.LeftStickDown] = "S", [Control.LeftStickLeft] = "A", [Control.LeftStickRight] = "D",
        [Control.A] = "Space", [Control.B] = "Escape", [Control.X] = "R", [Control.Y] = "E",
        [Control.LB] = "Q", [Control.RB] = "F", [Control.LT] = "MouseRight", [Control.RT] = "MouseLeft",
        [Control.L3] = "LShiftKey", [Control.R3] = "MouseMiddle",
        [Control.View] = "Tab", [Control.Menu] = "Escape", [Control.QAM] = "None",
        [Control.DpadUp] = "Up", [Control.DpadDown] = "Down", [Control.DpadLeft] = "Left", [Control.DpadRight] = "Right",
        [Control.L4] = "C", [Control.R4] = "LControlKey", [Control.L5] = "G", [Control.R5] = "T",
        [Control.LeftPadClick] = "Enter", [Control.RightPadClick] = "MouseLeft",
    };

    /// <summary>The profile's own controller layout for the Xbox and PlayStation modes, made in the layout editor. Off or null: the simple settings above.</summary>
    [Browsable(false)] public Mapping.PadLayout? PadLayout { get; set; }
    [Browsable(false)] public bool UsePadLayout { get; set; }
    /// <summary>The same for keyboard &amp; mouse mode.</summary>
    [Browsable(false)] public Mapping.PadLayout? KeysLayout { get; set; }
    [Browsable(false)] public bool UseKeysLayout { get; set; }

    /// <summary>The layout that's on for a mode, or null when the simple settings are.</summary>
    public Mapping.PadLayout? LayoutFor(Mode m) => m switch
    {
        Mode.Xbox or Mode.PlayStation => UsePadLayout ? PadLayout : null, Mode.KeyboardMouse => UseKeysLayout ? KeysLayout : null, _ => null,
    };

    // What belongs to the app and isn't part of its controls.
    static readonly string[] _notControls = { nameof(Name), nameof(Executables), nameof(Mode), nameof(FollowsDefaultMode), nameof(MultiplePlayers), nameof(SharesControls), nameof(KeepsControls) };
    /// <summary>Takes over a copy of another profile's controls. The name, programs, mode and players stay.</summary>
    public void TakeControls(Profile from)
    {
        var copy = from.Clone();
        foreach (var p in typeof(Profile).GetProperties()) if (p.CanWrite && !_notControls.Contains(p.Name)) p.SetValue(this, p.GetValue(copy));
    }
    /// <summary>Whether everything the buttons, sticks, pads and gyro do is the same.</summary>
    public bool SameControls(Profile other)
    {
        static string Text(Profile p) { p = p.Clone(); p.Name = ""; p.Executables = new(); p.Mode = default; p.FollowsDefaultMode = p.MultiplePlayers = p.SharesControls = p.KeepsControls = false; return JsonSerializer.Serialize(p, Config.JsonOpts); }
        return Text(this) == Text(other);
    }
    /// <summary>These controls, for an app that shares them: the mode and the players are the app's.</summary>
    internal Profile For(Profile app)
    {
        var p = (Profile)MemberwiseClone();
        p.Name = app.Name; p.Executables = app.Executables; p.Mode = app.Mode; p.FollowsDefaultMode = app.FollowsDefaultMode; p.MultiplePlayers = app.MultiplePlayers; p.SharesControls = true;
        return p;
    }

    /// <summary>Fixed layout for getting around Windows. Keeps this profile's speeds.</summary>
    public Profile DesktopVariant()
    {
        var d = (Profile)MemberwiseClone();
        d.Gyro = new GyroSettings();
        d.LeftTrackpad = TrackpadRole.Scroll;
        d.RightTrackpad = TrackpadRole.Mouse;
        d.KeyMap = new()
        {
            [Control.A] = "Enter", [Control.B] = "Escape", [Control.X] = "Combo:LControlKey+LWin+O", [Control.Y] = "Combo:LWin+Tab",
            [Control.LB] = "Combo:LMenu+Left", [Control.RB] = "Combo:LMenu+Right",
            [Control.LT] = "MouseRight", [Control.RT] = "MouseLeft", [Control.R3] = "MouseMiddle",
            [Control.View] = "Tab", [Control.Menu] = "LWin",
            [Control.DpadUp] = "Up", [Control.DpadDown] = "Down", [Control.DpadLeft] = "Left", [Control.DpadRight] = "Right",
            [Control.L4] = "Combo:LControlKey+C", [Control.R4] = "Combo:LControlKey+V",
            [Control.L5] = "Combo:LControlKey+Z", [Control.R5] = "Back",
            [Control.LeftPadClick] = "MouseRight", [Control.RightPadClick] = "MouseLeft",
        };
        return d;
    }

    public Profile Clone()
    {
        var json = JsonSerializer.Serialize(this, Config.JsonOpts);
        return JsonSerializer.Deserialize<Profile>(json, Config.JsonOpts)!;
    }
}

public sealed class CustomGame
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public string Arguments { get; set; } = "";
    public string? Image { get; set; }
    /// <summary>When it was added (unix time), so it shows up among the newest on Home.</summary>
    public long Added { get; set; }
}

public sealed class PinnedApp
{
    public string Name { get; set; } = "";
    public string Id { get; set; } = "";
}

public sealed class Config
{
    public List<CustomGame> CustomGames { get; set; } = new();
    /// <summary>When a game was last started from here (unix time), by "launcher|its key". Most launchers don't say it themselves.</summary>
    public Dictionary<string, long> GamePlays { get; set; } = new();
    public bool ScanSteamLibrary { get; set; } = true;
    public bool ScanEpicLibrary { get; set; } = true;
    public bool ShowMenuOnStart { get; set; } = true;
    public bool AutoSwitchProfiles { get; set; } = true;
    public bool CutOffSteam { get; set; } = true;
    /// <summary>Also use Xbox, PlayStation, Switch Pro and other controllers, not just the Steam Controller.</summary>
    public bool OtherControllers { get; set; } = true;
    /// <summary>Public build: download and install new Switcher OS releases by itself (only when idle on Home).</summary>
    public bool AutoUpdate { get; set; } = true;
    /// <summary>Button setups for generic controllers, by "VVVV:PPPP": Steam Controller control → the pad's own input ("b3", "h2", "a48+", "a50+@-1.00").</summary>
    public Dictionary<string, Dictionary<string, string>> PadMaps { get; set; } = new();
    /// <summary>What opens the controller menu, per kind of controller (see Engine.MenuKey). Not in here: Home.</summary>
    public Dictionary<string, Mapping.MenuButton> MenuButtons { get; set; } = new();
    /// <summary>What each kind of controller itself needs: dead zones, gyro, light... Not in here: as they come.</summary>
    public Dictionary<string, Mapping.PadNeeds> PadNeeds { get; set; } = new();
    /// <summary>A layout of your own for Windows itself, for when no game or app with one of its own is in front. Off: the fixed one.</summary>
    public Mapping.PadLayout? DesktopLayout { get; set; }
    public bool UseDesktopLayout { get; set; }
    /// <summary>What the buttons do while Home is held.</summary>
    public Mapping.PadLayout? HomeLayout { get; set; }
    public bool UseHomeLayout { get; set; }
    /// <summary>Controller layouts you saved to use again.</summary>
    public List<Mapping.PadLayout> SavedLayouts { get; set; } = new();
    /// <summary>Read Xbox controllers through XInput's numbered slots instead of the Xbox driver (Fix controller can turn it on).</summary>
    public bool XboxThroughXInput { get; set; }
    public bool StartupChime { get; set; } = true;
    /// <summary>Mode used for full-screen games that don't have their own profile (everything else uses the default profile, e.g. Desktop).</summary>
    public Mode FullscreenGameMode { get; set; } = Mode.Xbox;
    public bool UseFullscreenGameMode { get; set; } = true;
    /// <summary>Holding Home presses the virtual Guide/PS button. Off by default: Windows turns Guide into ms-gamebar popups.</summary>
    public bool SendGuideButton { get; set; } = false;
    public bool GameBarFixApplied { get; set; }
    /// <summary>After you exit the app, a tiny helper keeps running and reopens it when you press Home.</summary>
    public bool HomeReopensApp { get; set; } = true;
    /// <summary>Xbox/PlayStation modes: show the Windows keyboard when a text cursor appears.</summary>
    public bool AutoKeyboard { get; set; } = true;
    /// <summary>App windows open full screen with no border the first time they come to the front.</summary>
    public bool AppsFullScreen { get; set; } = true;
    /// <summary>Per app (exe name without .exe): exceptions to the switch-wide behaviour, set from the controller menu.</summary>
    public List<string> AppsNoFullScreen { get; set; } = new();
    public List<string> AppsNoKeyboard { get; set; } = new();
    public List<string> AppsKeepRunning { get; set; } = new();
    public static bool Has(List<string> l, string exe) => l.Any(e => string.Equals(e, exe, StringComparison.OrdinalIgnoreCase));
    public static void SetIn(List<string> l, string exe, bool on) { l.RemoveAll(e => string.Equals(e, exe, StringComparison.OrdinalIgnoreCase)); if (on) l.Add(exe); }
    public SC2Switcher.UI.KeyboardKind KeyboardKind { get; set; } = SC2Switcher.UI.KeyboardKind.TouchKeyboard;
    /// <summary>WAV played through the haptics after the startup beeps. Default: startup.wav next to the app or in the config folder.</summary>
    public string? StartupVoiceClip { get; set; }

    /// <summary>Shell mode: the Home screen replaces the taskbar and Start menu (the taskbar is hidden while it's on).</summary>
    public bool ShellMode { get; set; } = false;
    /// <summary>Game mode turns off the parts of Windows it replaces (and puts them all back when you leave). Off until you turn it on.</summary>
    public bool WindowsPartsOff { get; set; } = false;
    /// <summary>Parts (ids from WindowsParts.All) that stay on in game mode.</summary>
    public List<string> WindowsPartsKeep { get; set; } = new();
    /// <summary>Apps pinned to the Home screen (AppsFolder ids).</summary>
    public List<PinnedApp> PinnedApps { get; set; } = new();
    public bool PinsInitialized { get; set; }
    /// <summary>Soft navigation sounds in the menus.</summary>
    public bool UiSounds { get; set; } = true;
    /// <summary>In games, the ••• button captures through AMD Software: holding it twice starts recording, once stops it (a tap opens the pop-up, where Y is the replay menu).</summary>
    public bool CaptureButton { get; set; } = true;
    /// <summary>A level or corner picked for Steam's performance monitor that Steam doesn't have yet; gone once it does.</summary>
    public int? SteamDisplayLevel { get; set; }
    public int? SteamDisplayPlace { get; set; }
    /// <summary>The switcher's own performance overlay, for games outside Steam: 0 off, 1 frame rate, 2 standard, 3 detailed, 4 full.</summary>
    public int OwnOverlay { get; set; }
    /// <summary>Its corner: 0 top right, 1 top left, 2 bottom left, 3 bottom right.</summary>
    public int OwnOverlayPlace { get; set; }
    public string CaptureRecordKeys { get; set; } = "Ctrl+Shift+E";
    public string CaptureReplayKeys { get; set; } = "Ctrl+Shift+S";
    public string CaptureScreenshotKeys { get; set; } = "Ctrl+Shift+I";

    public string? ResolveVoiceClip()
    {
        if (!string.IsNullOrWhiteSpace(StartupVoiceClip) && File.Exists(StartupVoiceClip)) return StartupVoiceClip;
        foreach (var dir in new[] { AppContext.BaseDirectory, Dir })
        {
            var p = System.IO.Path.Combine(dir, "startup.wav");
            if (File.Exists(p)) return p;
        }
        return null;
    }
    public List<Profile> Profiles { get; set; } = new() { new Profile { Mode = Mode.Xbox, TrackpadMouseInXbox = false } };

    /// <summary>The mode set for one app (exe name without .exe), or null when it follows the default.</summary>
    public Mode? AppMode(string exe)
    {
        var p = ProfileFor(exe);
        return ReferenceEquals(p, Default) || p.FollowsDefaultMode ? null : p.Mode;
    }

    /// <summary>Gives an app its own controller mode (a profile copied from the default), or null to follow the default again.
    /// Settings that were changed for the app stay either way.</summary>
    public void SetAppMode(string exe, string displayName, Mode? mode)
    {
        exe = Path.GetFileNameWithoutExtension(exe);
        var p = ProfileFor(exe);
        if (mode == null)
        {
            if (ReferenceEquals(p, Default)) return;
            bool nothingOwn = p.MultiplePlayers == Default.MultiplePlayers && (p.SharesControls ? !p.KeepsControls : p.SameControls(Default));
            if (p.Executables.Count == 1 && !nothingOwn) { p.FollowsDefaultMode = true; return; }
            p.Executables.RemoveAll(e => string.Equals(Path.GetFileNameWithoutExtension(e), exe, StringComparison.OrdinalIgnoreCase));
            if (p.Executables.Count == 0 && p.Name == displayName) Profiles.Remove(p); // only remove profiles made here
            return;
        }
        if (ReferenceEquals(p, Default))
        {
            p = Default.Clone();
            p.Name = displayName;
            p.Executables = new() { exe };
            p.SharesControls = true; // only its mode is its own
            Profiles.Add(p);
        }
        p.Mode = mode.Value;
    }

    /// <summary>The profile whose controls an app plays with: its own, or the default one's while it shares them.</summary>
    public Profile ControlsOf(Profile p) => p.SharesControls && !ReferenceEquals(p, Default) ? Default : p;

    /// <summary>Gives a profile controls of its own: the ones it had before, or else a copy of the ones every game has.</summary>
    public void KeepOwnControls(Profile p)
    {
        if (ReferenceEquals(p, Default) || !p.SharesControls) return;
        if (!p.KeepsControls) p.TakeControls(Default);
        p.SharesControls = p.KeepsControls = false;
    }

    /// <summary>Back to the controls every game has. Its own are kept, unless they're the same. A profile with nothing left of its own goes.</summary>
    public void ShareControls(Profile p)
    {
        if (ReferenceEquals(p, Default) || p.SharesControls) return;
        p.SharesControls = true; p.KeepsControls = !p.SameControls(Default);
        if (!p.KeepsControls && p.FollowsDefaultMode && !p.MultiplePlayers && p.Executables.Count <= 1) Profiles.Remove(p);
    }

    /// <summary>The app's own controls, made now (a copy of the default ones) if it has none. Its mode stays what it was.</summary>
    public Profile OwnProfile(string exe, string displayName)
    {
        if (ReferenceEquals(ProfileFor(exe), Default)) { SetAppMode(exe, displayName, Default.Mode); ProfileFor(exe).FollowsDefaultMode = true; }
        KeepOwnControls(ProfileFor(exe));
        return ProfileFor(exe);
    }

    /// <summary>The mode an app really gets while it's in front.</summary>
    public Mode ModeFor(string? exe, bool fullScreen)
    {
        if (!AutoSwitchProfiles) return Default.Mode;
        return (exe == null ? null : AppMode(exe)) ?? (fullScreen && UseFullscreenGameMode ? FullscreenGameMode : Default.Mode);
    }

    /// <summary>One-time step: profiles from before "for this game only" that do just what the default one does share its controls.</summary>
    public bool SharingSet { get; set; }
    /// <summary>One-time step: "for this game only" decides about a game's layout by itself now. It used to need AutoSwitchProfiles too.</summary>
    public bool OwnLayoutsSet { get; set; }
    /// <summary>Hide the mouse pointer unless the controller is in keyboard &amp; mouse mode.</summary>
    public bool HidePointer { get; set; } = true;
    /// <summary>Drive Brave with an Xbox-style cursor when it's in front.</summary>
    public bool BraveCursor { get; set; } = true;
    /// <summary>Which browser the Web browser tile opens: "Switcher" (our own) or "Brave".</summary>
    public string Browser { get; set; } = "Switcher";
    public string MusicFolder { get; set; } = "";
    public bool MusicShuffle { get; set; } = true;
    /// <summary>What was already off ("WiFi", "Bluetooth") when Airplane mode was turned on from the menu: it stays off afterwards.</summary>
    public List<string> OffBeforeAirplane { get; set; } = new();
    public bool HomeWeather { get; set; } = true;
    public bool WeatherFahrenheit { get; set; } = true;
    public string WeatherPlace { get; set; } = "";
    /// <summary>Weather from where this PC is: true or false once the user chose; null while they never have, and then it's used
    /// only if Windows already allows it (PCs where it worked before keep it). Only on true may Windows be asked for the location.</summary>
    public bool? WeatherUseLocation { get; set; }
    public bool BannerNews { get; set; } = true;
    public bool BannerFacts { get; set; } = true;
    /// <summary>One-time switch of the pop-up keyboard to the controller keyboard.</summary>
    public bool ControllerKeyboardSet { get; set; }
    /// <summary>Leaving an app (backing out with B, closing its window) ends it instead of leaving it running in the background.</summary>
    public bool CloseAppsFully { get; set; } = true;
    /// <summary>Home background when no game is selected: "builtin:Name", "color:#RRGGBB" or a picture's path.</summary>
    public string HomeWallpaper { get; set; } = SC2Switcher.Shell.Wallpaper.FromTheme;
    /// <summary>"Switcher" (the original), "Xbox", "PlayStation", "Steam", "Nintendo", or "Match" to follow the controller in use.</summary>
    public string Theme { get; set; } = "Switcher";
    /// <summary>One-time step: the old default background becomes the one that goes with the theme.</summary>
    public bool ThemeWallSet { get; set; }
    /// <summary>Play the lever start-up scene when the switcher starts in game mode.</summary>
    public bool BootAnimation { get; set; } = true;
    public bool BootSound { get; set; } = true;
    public bool BootVerbose { get; set; } = true;
    /// <summary>HidHide entries this app added, so they can be cleaned up even after a crash.</summary>
    public List<string> HiddenInstanceIds { get; set; } = new();

    [JsonIgnore] public Profile Default => Profiles[0];

    public Profile ProfileFor(string? exe)
    {
        if (exe != null)
            foreach (var p in Profiles.Skip(1))
                if (p.Executables.Any(e => string.Equals(Path.GetFileNameWithoutExtension(e), exe, StringComparison.OrdinalIgnoreCase)))
                    return p;
        return Default;
    }

    internal static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    internal void SetSharing()
    {
        if (!SharingSet) foreach (var p in Profiles.Skip(1)) if (!p.SharesControls && p.SameControls(Default)) p.SharesControls = true;
        // With AutoSwitchProfiles off, no game's own layout was used. They stay unused, and are kept for when the switch is turned on.
        if (!OwnLayoutsSet && !AutoSwitchProfiles) foreach (var p in Profiles.Skip(1)) if (!p.SharesControls) p.SharesControls = p.KeepsControls = true;
        SharingSet = OwnLayoutsSet = true;
    }

    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SC2Switcher");
    static string FilePath => Path.Combine(Dir, "config.json");
    static readonly object _ioLock = new();

    public static Config Load()
    {
        // Retry a few times: right after the file is written, antivirus or another process can hold it briefly,
        // and falling back to defaults then would lose every profile on the next save.
        for (int attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                if (!File.Exists(FilePath)) break;
                var c = JsonSerializer.Deserialize<Config>(File.ReadAllText(FilePath), JsonOpts);
                if (c != null)
                {
                    if (c.Profiles.Count == 0) c.Profiles.Add(new Profile { TrackpadMouseInXbox = false });
                    // Desktop mode was removed: the default becomes Xbox (Home and the menus drive themselves),
                    // anything else that used it becomes keyboard & mouse.
                    for (int i = 0; i < c.Profiles.Count; i++)
                        if (c.Profiles[i].Mode == Mode.Desktop) c.Profiles[i].Mode = i == 0 ? Mode.Xbox : Mode.KeyboardMouse;
                    if (!c.ThemeWallSet) { if (c.HomeWallpaper == "builtin:Aurora") c.HomeWallpaper = SC2Switcher.Shell.Wallpaper.FromTheme; c.ThemeWallSet = true; }
                    if (c.FullscreenGameMode == Mode.Desktop) c.FullscreenGameMode = Mode.Xbox;
                    foreach (var p in c.Profiles)
                    {
                        foreach (var kv in Profile.DefaultButtonMap()) p.ButtonMap.TryAdd(kv.Key, kv.Value);
                        foreach (var kv in Profile.DefaultKeyMap()) p.KeyMap.TryAdd(kv.Key, kv.Value);
                        // A layout that can't be used (a file changed by hand) is as good as none.
                        if (p.PadLayout?.Tidy() == false) p.PadLayout = null;
                        if (p.KeysLayout?.Tidy() == false) p.KeysLayout = null;
                    }
                    c.SetSharing();
                    c.SavedLayouts = (c.SavedLayouts ?? new()).Where(l => l != null && l.Tidy()).ToList();
                    if (c.DesktopLayout?.Tidy() == false) c.DesktopLayout = null;
                    if (c.HomeLayout?.Tidy() == false) c.HomeLayout = null;
                    c.PadNeeds = (c.PadNeeds ?? new()).Where(n => n.Value != null).ToDictionary(n => n.Key, n => n.Value);
                    c.MenuButtons = (c.MenuButtons ?? new()).Where(m => m.Value?.Buttons != null).ToDictionary(m => m.Key, m => m.Value);
                    return c;
                }
            }
            catch (IOException) { Thread.Sleep(300); continue; }
            catch (Exception e)
            {
                // Really corrupt: keep a copy before starting fresh.
                try { File.Copy(FilePath, FilePath + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), true); } catch { }
                Program.Trace("config unreadable: " + e.Message);
                break;
            }
        }
        return new Config { SharingSet = true, OwnLayoutsSet = true };
    }
    /// <summary>Set while drawing pictures for checking: nothing is written.</summary>
    internal static bool ReadOnly;
    public void Save()
    {
        if (ReadOnly) return;
        lock (_ioLock)
        {
            Directory.CreateDirectory(Dir);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOpts));
            File.Move(tmp, FilePath, true);
        }
    }
}

