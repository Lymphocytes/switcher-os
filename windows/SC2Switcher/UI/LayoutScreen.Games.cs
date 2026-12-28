using SC2Switcher.Mapping;
using SC2Switcher.Shell;

namespace SC2Switcher.UI;

/// <summary>Whose layout is open: the one every game has, or one game's own. And the settings that go with it, the games' list and the app's own settings.</summary>
internal sealed partial class LayoutScreen
{
    Config Cfg => _engine.Config;
    /// <summary>The game or app this was opened for (exe name without .exe), or null: the layout of every game.</summary>
    string? _exe; string _name = "";
    /// <summary>Its profile, or null while there's nothing of its own.</summary>
    Profile? App => _exe != null && Cfg.ProfileFor(_exe) is var p && !ReferenceEquals(p, Cfg.Default) ? p : null;
    bool Only => App is { SharesControls: false };
    Profile Target => App is { } a ? Cfg.ControlsOf(a) : Cfg.Default;

    /// <summary>The controller layout, for a game or app, or without one for every game. keys: open on keyboard and mouse; left out, on the mode that's used.</summary>
    public void OpenFor(string? exe, string? name, bool? keys = null, Action? onClose = null)
    {
        exe = exe == null ? null : Path.GetFileNameWithoutExtension(exe);
        Aim(exe, name); Open(Target, keys ?? ModeNow == Mode.KeyboardMouse ? For.Keys : For.Pad, onClose, exe, _name);
    }
    void Aim(string? exe, string? name) { _exe = exe; _name = App?.Name ?? name ?? exe ?? ""; }
    /// <summary>The mode that's used for what this was opened for.</summary>
    Mode ModeNow => _exe == null ? Cfg.Default.Mode : Cfg.ModeFor(_exe, true);
    static bool Fits(Mode m, For f) => f == For.Keys ? m == Mode.KeyboardMouse : m is Mode.Xbox or Mode.PlayStation;

    /// <summary>Another game's layout, on the first page.</summary>
    void Go(string? exe, string? name)
    {
        if (_save.Enabled) Commit();
        Aim(exe, name); Use(Target, ModeNow == Mode.KeyboardMouse ? For.Keys : For.Pad); First();
    }
    void First() { _pages.Clear(); _over = -1; Push("view", "Controller layout", () => new()); }
    /// <summary>After something about the game changed that isn't in the layout: the profile may have come or gone.</summary>
    void Refresh() { _engine.ProfilesEdited(); if (!ReferenceEquals(_p, Target)) Use(Target, _for); Rebuild(); Invalidate(); }

    // ------------------------------------------------------------------ for this game only

    void OnlyHere(bool on)
    {
        if (_exe == null) { PushGames(); return; }
        if (on == Only) return;
        if (_save.Enabled) Commit();
        if (on)
        {
            Cfg.OwnProfile(_exe, _name); Settled();
            Toast("This layout is now for " + _name + " only", 4000);
            return;
        }
        var a = App!;
        void Share() { Cfg.ShareControls(a); Settled(); Toast(_name + " has the layout of every game again", 3500); }
        if (a.SameControls(Cfg.Default)) { Share(); return; }
        // They differ, so it matters which of the two stays.
        Side("Which layout?", new()
        {
            ("The one for every game", "\uE72B", Share),
            ("This one, in every game", "\uE73E", () => Ask("Use this layout in every game?", "It takes the place of the one every game has now. Games with a layout of their own keep it.", "Use it", () => { Cfg.Default.TakeControls(a); Share(); })),
        }, -1, i => i == 0 ? _name + "'s own layout is kept, and it's back when you turn this on again." : "What you see here becomes the layout of every game that has none of its own.");
    }
    void Settled() { _engine.ProfilesEdited(); int over = _over; Use(Target, _for); Rebuild(); _over = over; Invalidate(); }

    string WhoseText => _for is not (For.Pad or For.Keys) ? "" : _exe == null || !Only ? "Every game" : _name + " only";

    RectangleF _onlyHit;
    void DrawOnly(Graphics g, float u, float y)
    {
        var r = new RectangleF(96 * u, y, Width - 192 * u, 78 * u); float f = M.To("only", _over == -4 ? 1 : 0, 170); var L = Theme.L; _onlyHit = r;
        Theme.Fill(g, r, 20 * u * Math.Min(1.4f, L.Corner * 1.2f), Theme.Fade(L.Tile, .75f)); if (f > 0.01f) Kit.Plate(g, r, u, Hue.Green, f, 0, 16);
        var it = _exe == null
            ? new RowLook { Title = "This is the layout for every game", Sub = "Open this menu in a game, or pick one here, to give it a layout of its own", Glyph = "\uE7FC", Hue = Hue.Green, Key = "only", End = "\uE76C", Value = "Pick a game" }
            : new RowLook { Title = "Keep this layout for " + _name + " only", Glyph = "\uE7FC", Hue = Hue.Green, Key = "only", On = Only,
                Sub = !Only ? "Off: what you change here changes in every game without a layout of its own" : "On: what you change here only changes " + _name };
        Kit.Row(g, r, u, it, f, M, 50, 30, 23); _navHits.Add((r, -4));
    }

    // ------------------------------------------------------------------ settings

    static string ModeName(Mode m) => m switch { Mode.Xbox => "Xbox controller", Mode.PlayStation => "PlayStation controller", Mode.KeyboardMouse => "Keyboard & mouse", _ => "Steam Controller (nothing hidden)" };
    static readonly Mode[] Modes = { Mode.Xbox, Mode.PlayStation, Mode.KeyboardMouse, Mode.Off };

    void PushSettings() => Push("settings", "Settings", () =>
    {
        var rows = new List<Row>(); string whose = _exe == null ? "Every game" : _name;
        if (_exe is { } exe)
        {
            string usual = "The usual one (" + ModeName(Cfg.ProfileFor(exe).FollowsDefaultMode || App == null ? Cfg.ModeFor(exe, true) : Cfg.UseFullscreenGameMode ? Cfg.FullscreenGameMode : Cfg.Default.Mode) + ")";
            rows.Add(Pick("Controller mode", "What " + _name + " sees. This is always its own." + (Cfg.AutoSwitchProfiles ? "" : " Not used now: games' own modes are switched off below."), () => Cfg.AppMode(exe), m => Cfg.SetAppMode(exe, _name, m), new Mode?[] { null }.Concat(Modes.Select(m => (Mode?)m)).ToArray(), m => m is { } x ? ModeName(x) : usual, Refresh));
            rows.Add(Flip("Multiple players", "Each extra controller is its own player, with its own Xbox controller. Turning it on sets the Xbox mode.", () => App?.MultiplePlayers == true, v => { if (v && Cfg.AppMode(exe) != Mode.Xbox || App == null) Cfg.SetAppMode(exe, _name, Mode.Xbox); App!.MultiplePlayers = v; }, Refresh));
        }
        else
        {
            rows.Add(Pick("Controller mode", "What games see that have no mode of their own.", () => Cfg.Default.Mode, m => Cfg.Default.Mode = m, Modes, ModeName, Refresh));
            rows.Add(Flip("Multiple players", "Each extra controller is its own player, with its own Xbox controller. Only in the Xbox mode.", () => Cfg.Default.MultiplePlayers, v => Cfg.Default.MultiplePlayers = v, Refresh));
        }
        rows[0].Group = whose;
        rows.Add(Tag(Slide("Vibration strength", "0 turns it off.", () => _p.VibrationStrength, v => _p.VibrationStrength = v, 0, 150, 10, "%", Soon), "With this layout: " + (Only ? _name + " only" : "every game")));
        rows.Add(Slide("Home hold time", "Hold Home longer than this for the game's Guide or PS button, when that's on under Switcher OS settings.", () => _p.HomeHoldMs, v => _p.HomeHoldMs = (int)v, 200, 1500, 50, " ms", Soon)); rows[^1].Part = "Steam";

        rows.Add(Tag(Line("Games with their own layout", "See them, change them, add one or delete one.", () => Cfg.Profiles.Skip(1).Count(p => !p.SharesControls) is var n && n == 0 ? "None yet" : n.ToString(), PushGames), "Games"));
        rows.Add(Flip("Games use their own controller mode", "Off: every game gets the controller mode for every game. Layouts don't change: the switch at the top of Controller layout decides about those.", () => Cfg.AutoSwitchProfiles, v => Cfg.AutoSwitchProfiles = v, Refresh));
        rows.Add(Flip("Full-screen games have a mode of their own", "A full-screen game without its own mode uses the one below, instead of the one for every game.", () => Cfg.UseFullscreenGameMode, v => Cfg.UseFullscreenGameMode = v, Refresh));
        rows.Add(Pick("Mode for full-screen games", "For full-screen games without a mode of their own.", () => Cfg.FullscreenGameMode, m => Cfg.FullscreenGameMode = m, Modes, ModeName, Refresh));

        rows.Add(Tag(Line("Menu button", "What opens the controller menu. It's the same in every game.", MenuButtonText, PushMenuButton), "The controller")); rows[^1].Part = "Steam";
        rows.Add(Line("This controller", "Dead zones, gyro, vibration, light and more, for the controller itself.", () => _engine.ControllerKind, PushController));
        string On(bool on, PadLayout? l) => on && l != null ? l.Name : "Off";
        rows.Add(Line("While Home is held", "Shortcuts that work in every game while you hold Home.", () => On(Cfg.UseHomeLayout, Cfg.HomeLayout), () => Visit(For.Home)));
        rows.Add(Line("Layout for the desktop", "What the controller does on the Windows desktop.", () => On(Cfg.UseDesktopLayout, Cfg.DesktopLayout), () => Visit(For.Desktop)));

        rows.Add(Tag(Line("Switcher OS settings", "Other controllers, controller problems, the keyboard, updates, startup and your library.", () => "", PushApp), "More"));
        return rows;
    });
    /// <summary>Saved a moment after the last change, like the layout.</summary>
    void Soon() { _save.Stop(); _save.Start(); Rebuild(); Invalidate(); }

    /// <summary>The desktop's layout or the one for Home, and back to the settings afterwards.</summary>
    Action? _leave;
    void Visit(For f)
    {
        if (_save.Enabled) Commit(); var was = _for;
        Use(_p, f); First(); _pages[0].Title = f == For.Home ? "While Home is held" : "Layout for the desktop";
        _leave = () => { if (_save.Enabled) Commit(); Use(Target, was); First(); PushSettings(); Top.Sel = Math.Max(0, Top.Rows.FindIndex(r => r.Label == (f == For.Home ? "While Home is held" : "Layout for the desktop"))); };
    }

    // ------------------------------------------------------------------ the games

    static string LayoutState(Profile p) => !p.SharesControls ? "Own layout" : p.KeepsControls ? "Own layout saved, off" : "Only its mode";
    void PushGames() => Push("games", "Games and their layouts", () =>
    {
        var rows = new List<Row> { new() { Kind = Kind.Line, Label = "Every game", Glyph = "\uE7FC", Value = () => _exe == null ? "Open now" : "", Help = "The layout for every game and app without one of its own.", Run = () => Go(null, null) } };
        rows[0].Group = "For every game";
        int first = rows.Count;
        foreach (var x in Cfg.Profiles.Skip(1).OrderBy(p => p.SharesControls ? p.KeepsControls ? 1 : 2 : 0))
        {
            var p = x; var exe = p.Executables.FirstOrDefault();
            string apps = p.Executables.Count == 0 ? "It has no program, so it's never used." : "Used in " + string.Join(", ", p.Executables.Select(e => Path.GetFileNameWithoutExtension(e) + ".exe")) + ".";
            rows.Add(new Row
            {
                Kind = Kind.Line, Label = p.Name, Glyph = Theme.GlyphGame, Dim = p.SharesControls, Value = () => LayoutState(p) + (App == p ? ", open now" : ""),
                Help = apps + " " + (p.FollowsDefaultMode ? "It has the usual controller mode." : ModeName(p.Mode) + ".") + (!p.SharesControls ? "" : p.KeepsControls ? " It uses the layout for every game. Its own is saved: open it and turn on the switch at the top to use it." : " Its layout is the one for every game."),
                Run = () => { if (exe != null) Go(exe, p.Name); else AddProgram(p); }, Gear = () => GearForGame(p),
            });
        }
        if (rows.Count > first) rows[first].Group = "Games and apps"; first = rows.Count;
        if (_engine.ForegroundExe is { } last && last != "explorer" && ReferenceEquals(Cfg.ProfileFor(last), Cfg.Default)) rows.Add(new Row { Kind = Kind.Line, Label = "Add " + last, Glyph = "\uE710", Dim = true, Help = "The game or app you were in last. It starts with a copy of the layout for every game.", Run = () => AddGame(last, last) });
        rows.Add(new Row { Kind = Kind.Line, Label = "Add another game", Glyph = "\uE710", Dim = true, Help = "Pick the game's program (.exe). It starts with a copy of the layout for every game.", Run = () => ShellMode.PickFile?.Invoke("Pick the game's program", new[] { ".exe" }, Programs, f => { AddGame(f, Path.GetFileNameWithoutExtension(f)); Invalidate(); }) });
        rows[first].Group = "Add";
        return rows;
    });
    static readonly string Programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

    void AddGame(string exe, string name)
    {
        exe = Path.GetFileNameWithoutExtension(exe); bool had = Cfg.ProfileFor(exe) is { SharesControls: false } p && !ReferenceEquals(p, Cfg.Default);
        Cfg.OwnProfile(exe, name); _engine.ProfilesEdited(); Go(exe, name); Toast(had ? _name + " already has its own layout" : _name + " has its own layout now");
    }
    void AddProgram(Profile p) => ShellMode.PickFile?.Invoke("Pick another program", new[] { ".exe" }, Programs, f =>
    {
        var n = Path.GetFileNameWithoutExtension(f);
        if (Cfg.ProfileFor(n) is var other && !ReferenceEquals(other, Cfg.Default) && !ReferenceEquals(other, p)) { Toast(n + " already belongs to " + other.Name); return; }
        if (!p.Executables.Contains(n, StringComparer.OrdinalIgnoreCase)) p.Executables.Add(n);
        Refresh(); Toast(n + " uses it too now");
    });
    void GearForGame(Profile p)
    {
        var l = new List<(string, string, Action)>();
        if (p.Executables.FirstOrDefault() is { } exe) l.Add(("Open its layout", "\uE7B3", () => Go(exe, p.Name)));
        l.Add(("Rename", "\uE8AC", () => Name("Name this game", p.Name, t => { p.Name = t; if (App == p) _name = t; Refresh(); })));
        l.Add(("Use it for another program too", "\uE710", () => AddProgram(p)));
        l.Add(("Delete", "\uE74D", () => Ask($"Delete what's kept for {p.Name}?", "Its layout and its controller mode go. It gets the ones for every game.", "Delete", () => { if (_save.Enabled) Commit(); Cfg.Profiles.Remove(p); Refresh(); Toast("Deleted " + p.Name); })));
        Side(p.Name, l);
    }

    // ------------------------------------------------------------------ Switcher OS itself

    void PushApp() => Push("app", "Switcher OS settings", () =>
    {
        var c = Cfg; var rows = new List<Row>(); void Again() { Rebuild(); Invalidate(); } void Saved() { c.Save(); Again(); }
        void F(string label, string help, Func<bool> get, Action<bool> set, bool save = true) => rows.Add(Flip(label, help, get, set, save ? Saved : Again));
        void A(string label, string help, Func<string> value, Action run) => rows.Add(Line(label, help, value, run));
        void G(string name, int at) => rows[at].Group = name;

        int n = rows.Count;
        F("Cut Steam off from the controller", "Hides the controller from Steam with HidHide while a mode other than Off is on.", () => c.CutOffSteam, v => _engine.SetCutOffSteam(v), false);
        F("Other controllers", "Also use Xbox, PlayStation, Switch Pro and other controllers, not just the Steam Controller. Takes effect after the app restarts.", () => c.OtherControllers, v => c.OtherControllers = v);
        G("Controllers", n);
        if (c.OtherControllers)
        {
            var generic = _engine.GenericPads();
            if (generic.Count == 0) rows.Add(new Row { Kind = Kind.Info, Label = "Controllers to set up", Help = "Xbox, PlayStation and Switch Pro controllers work as they are. Other controllers show up here to be set up when they're connected.", Value = () => "None connected" });
            foreach (var pad in generic)
            {
                bool saved = c.PadMaps.ContainsKey(pad.ModelKey);
                A("Set up " + pad.Name, "Press each button when asked, so the switcher knows this controller. Keyboard: Enter skips, Esc cancels. B or Home on another controller cancels too.", () => saved ? "Set up" : "Standard buttons", () => new ControllerSetupScreen(_engine, pad).Begin());
                if (saved) A("Forget setup for " + pad.Name, "Back to the standard buttons for this model.", () => "", () => { var m = new Dictionary<string, Dictionary<string, string>>(c.PadMaps); m.Remove(pad.ModelKey); c.PadMaps = m; Toast("Setup forgotten"); Saved(); });
            }
        }
        n = rows.Count;
        A("Fix controller", "Quick fixes to try one at a time: find the controller again, read it another way, stop hiding it, set up its buttons. Each one can be undone. Also in the Start menu.", () => "", () => ControllerHelp.OpenFix(_engine));
        A("Report a problem", "Say what's wrong. You see the whole report first, and nothing in it identifies you or this PC. In the Start menu it's called Report a controller problem.", () => "", () => ControllerHelp.OpenReport(_engine));
        G("Controller problems", n); n = rows.Count;
        F("Hold Home for Guide / PS button", "Off stops the virtual Guide button, which is what triggers the ms-gamebar popups.", () => c.SendGuideButton, v => c.SendGuideButton = v);
        F("Guide button opens Game Bar (Windows)", "Windows setting. Turn it off to stop 'get an app to open this ms-gamebar link'.", GameBar.ControllerOpensGameBar, GameBar.SetControllerOpensGameBar, false);
        G("Xbox Game Bar", n); n = rows.Count;
        F("Keyboard pops up by itself", "On: it opens when you click, tap or select a text box, never when a program or page puts you in one, and B closes it. Off: open it from the controller menu, Keyboard.", () => c.AutoKeyboard, v => c.AutoKeyboard = v);
        rows.Add(Pick("Which keyboard", "The touch keyboard looks nicer. The classic on-screen keyboard works everywhere.", () => c.KeyboardKind, v => c.KeyboardKind = v, Enum.GetValues<KeyboardKind>(), k => k == KeyboardKind.TouchKeyboard ? "Touch keyboard" : k == KeyboardKind.Controller ? "Controller keyboard" : "Classic on-screen keyboard", Saved));
        G("Keyboard", n); n = rows.Count;
        F("Game mode", "The Home screen replaces the taskbar and Start menu. Home goes to the Home screen; tap it again there for the menu. The taskbar comes back when you turn this off or exit.", () => c.ShellMode, v => ShellMode.SetEnabled?.Invoke(v), false);
        F("Home button reopens the app", "After you exit, a tiny helper waits in the background and starts the app again when you press Home.", () => c.HomeReopensApp, v => { c.HomeReopensApp = v; c.Save(); if (v) Watcher.Ensure(); else if (!c.ShellMode) Watcher.StopRunning(); }, false);
        F("Show the menu when the app starts", "", () => c.ShowMenuOnStart, v => c.ShowMenuOnStart = v);
        F("Start with Windows", "Starts in the tray at sign-in, without the admin prompt. In game mode it always starts.", Startup.IsEnabled, Startup.Set, false);
        F("Startup chime", "Spin-up, chunk, beep beep beep, then the voice clip.", () => c.StartupChime, v => c.StartupChime = v);
        A("Voice clip", "Pick a WAV file to play after the beeps.", () => Path.GetFileName(c.ResolveVoiceClip() ?? "none"), () => ShellMode.PickFile?.Invoke("Pick a sound", new[] { ".wav" }, Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), f => { c.StartupVoiceClip = f; Saved(); }));
        A("Use the built-in voice clip", "", () => "", () => { c.StartupVoiceClip = null; Toast("Using the built-in clip"); Saved(); });
        G("Startup", n);
        if (Updater.Supported)
        {
            n = rows.Count;
            F("Automatic updates", "Downloads new Switcher OS versions from its GitHub releases, checks each file against GitHub's checksum, and installs it when you're on Home and not playing. Your settings stay.", () => c.AutoUpdate, v => c.AutoUpdate = v);
            A("Check for updates now", "Version " + Updater.Installed.ToString(3), () => Updater.Current?.Status ?? "", () => { _ = Task.Run(() => Updater.Current?.CheckAsync()); Toast("Checking for updates"); });
            if (Updater.Current?.PendingVersion is { } pv) A("Install " + pv.ToString(3) + " now", "The switcher closes for a moment and comes back.", () => "", () => { Toast("Starting the update"); Task.Run(() => Updater.Current?.TryApply(true)); }); // it reads the whole file first
            G("Updates", n);
        }
        n = rows.Count;
        F("Show Steam games", "", () => c.ScanSteamLibrary, v => c.ScanSteamLibrary = v);
        F("Show Epic games", "", () => c.ScanEpicLibrary, v => c.ScanEpicLibrary = v);
        A("Open config folder", "", () => "", () => System.Diagnostics.Process.Start("explorer.exe", Config.Dir));
        G("Library", n);
        return rows;
    });

    /// <summary>The update row's text changed, or there is a version to install now: the row for it appears without leaving the page.</summary>
    void UpdateChanged()
    {
        if (!IsHandleCreated || IsDisposed) return;
        try
        {
            BeginInvoke(() =>
            {
                if (!Visible || _pages.Count == 0 || Top.Id != "app") return;
                var on = Top.Sel < Top.Rows.Count ? Top.Rows[Top.Sel].Label : null; Rebuild();
                int i = Top.Rows.FindIndex(r => r.Label == on); if (i >= 0) Top.Sel = i; // a row may have come in above
                Invalidate();
            });
        }
        catch (InvalidOperationException) { } // closing
    }

    /// <summary>A and B change places in what the game gets, and X and Y: for games that expect a Nintendo controller.</summary>
    void SwapFaces()
    {
        static string To(string d) => d switch { "Pad:A" => "Pad:B", "Pad:B" => "Pad:A", "Pad:X" => "Pad:Y", "Pad:Y" => "Pad:X", _ => d };
        foreach (var c in _l.Sets.Concat(_l.Layers).SelectMany(s => s.Inputs.Values).Concat(_l.Menus.SelectMany(m => m.Items.Append(m.Center))).SelectMany(x => x)) for (int i = 0; i < c.Do.Count; i++) c.Do[i] = To(c.Do[i]);
        Changed(); Toast("A and B, and X and Y, have changed places");
    }
}
