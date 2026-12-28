using SC2Switcher.Mapping;

/// <summary>"Keep this layout for this game only": on, a game has controls of its own; off, it plays with the ones every game has.</summary>
static class SharedLayoutTests
{
    static Config Set() { var c = new Config(); c.Default.Mode = Mode.KeyboardMouse; c.UseFullscreenGameMode = false; return c; }
    static bool Down(string k) { lock (Input.Held) return Input.Held.Contains(k); }
    static bool Sends(Rig r, TritonButtons b, string key) { r.Pad.Send(new() { Buttons = b }); bool on = Down(key); r.Pad.Send(default); return on && !Down(key); }

    public static void A_game_with_only_a_mode_plays_with_every_games_controls()
    {
        var c = Set(); c.SetAppMode("game", "Game", Mode.KeyboardMouse); c.Default.KeyMap[Control.A] = "Z"; c.Default.VibrationStrength = 30;
        using var r = new Rig(c); r.Front("game");
        Check.Is("shared: a change for every game counts in it", Sends(r, TritonButtons.A, "Z"));
        var l = Templates.FromProfile(c.Default, true); l.Sets[0].Inputs["A"] = new() { Command.Of("Key:Q") }; c.Default.KeysLayout = l; c.Default.UseKeysLayout = true; r.E.ProfilesEdited();
        Check.Is("shared: so does a layout", Sends(r, TritonButtons.A, "Q"));
        l = l.Clone(); l.Sets[0].Inputs["A"] = new() { Command.Of("Key:P") }; c.Default.KeysLayout = l;
        Check.Is("shared: and a change in it at once, before it's saved", Sends(r, TritonButtons.A, "P"));
    }

    public static void On_and_off()
    {
        var c = Set(); c.Default.KeyMap[Control.A] = "Z"; using var r = new Rig(c); r.Front("game");
        var p = c.OwnProfile("game", "Game"); r.E.ProfilesEdited(); r.Front("game");
        Check.Is("on: it starts as a copy", Sends(r, TritonButtons.A, "Z"));
        p.KeyMap[Control.A] = "X"; r.E.ProfilesEdited();
        Check.Is("on: a change counts in the game", Sends(r, TritonButtons.A, "X"));
        r.Front("other"); Check.Is("on: and nowhere else", Sends(r, TritonButtons.A, "Z"));
        c.ShareControls(p); r.E.ProfilesEdited(); r.Front("game");
        Check.Is("off: the game has the controls of every game", Sends(r, TritonButtons.A, "Z"));
        c.Default.KeyMap[Control.A] = "V"; r.E.ProfilesEdited();
        Check.Is("off: also when those change", Sends(r, TritonButtons.A, "V"));
        c = System.Text.Json.JsonSerializer.Deserialize<Config>(System.Text.Json.JsonSerializer.Serialize(c, Config.JsonOpts), Config.JsonOpts); p = c.ProfileFor("game");
        c.KeepOwnControls(p); Check.Is("on again, after a restart: its own controls are back", p.KeyMap[Control.A] == "X" && !p.SharesControls);
    }

    public static void Turning_it_on_later_copies_what_every_game_has_then()
    {
        var c = Set(); c.SetAppMode("game", "Game", Mode.Xbox); c.Default.KeyMap[Control.A] = "V"; c.Default.Gyro.SensitivityX = 250;
        var p = c.OwnProfile("game", "Game");
        Check.Is("on: a copy of now, not of when its mode was picked", p.KeyMap[Control.A] == "V" && p.Gyro.SensitivityX == 250);
        Check.Is("on: its mode, name and program stay", c.AppMode("game") == Mode.Xbox && p.Name == "Game" && p.Executables.SequenceEqual(new[] { "game" }));
        p.Gyro.SensitivityX = 50; Check.Is("on: nothing is shared with the default any more", c.Default.Gyro.SensitivityX == 250);
    }

    public static void Nothing_of_its_own_leaves_nothing_behind()
    {
        var c = Set(); c.ShareControls(c.OwnProfile("game", "Game")); Check.Is("off without a change: no profile stays", c.Profiles.Count == 1);
        c.SetAppMode("game", "Game", Mode.Off); c.ShareControls(c.OwnProfile("game", "Game")); Check.Is("off: a mode of its own stays", c.Profiles.Count == 2 && c.AppMode("game") == Mode.Off);
        c.ShareControls(c.Default); Check.Is("the one for every game is never shared", !c.Default.SharesControls);
    }

    public static void Profiles_from_before()
    {
        // As a settings file of 2.1.0 has them: a copy with only another mode, one with a change, and one with players.
        var c = Set(); var same = c.Default.Clone(); same.Name = "Same"; same.Executables = new() { "same" }; same.Mode = Mode.Xbox; var own = c.Default.Clone(); own.Name = "Own"; own.Executables = new() { "own" }; own.KeyMap[Control.B] = "J"; own.Mode = Mode.KeyboardMouse;
        var two = same.Clone(); two.Executables = new() { "two" }; two.MultiplePlayers = true; c.Profiles.AddRange(new[] { same, own, two }); c.SetSharing();
        Check.Is("before: one that only had a mode shares, and keeps the mode", same.SharesControls && c.AppMode("same") == Mode.Xbox);
        Check.Is("before: one with changes is for that game only", !own.SharesControls && own.KeyMap[Control.B] == "J");
        Check.Is("before: the players stay", two.SharesControls && two.MultiplePlayers);
        using var r = new Rig(c); r.Front("own"); Check.Is("before: the changes still work", Sends(r, TritonButtons.B, "J"));
        c.OwnProfile("same", "Same"); c.SetSharing(); Check.Is("before: it's looked at only once", !same.SharesControls);
    }

    public static void The_switch_decides_while_games_own_modes_are_off()
    {
        var c = Set(); c.AutoSwitchProfiles = false; c.Default.KeyMap[Control.A] = "Z"; using var r = new Rig(c); r.Front("game");
        var p = c.OwnProfile("game", "Game"); p.KeyMap[Control.A] = "X"; p.Mode = Mode.Off; p.FollowsDefaultMode = false; p.MultiplePlayers = true; r.E.ProfilesEdited(); r.Front("game");
        Check.Is("modes off, on: the game has its own layout", Sends(r, TritonButtons.A, "X"));
        Check.Is("modes off: its mode is still the one for every game", r.E.Mode == Mode.KeyboardMouse && c.ModeFor("game", true) == Mode.KeyboardMouse);
        r.Front("other"); Check.Is("modes off: other games have the one for every game", Sends(r, TritonButtons.A, "Z"));
        c.ShareControls(p); r.E.ProfilesEdited(); r.Front("game"); Check.Is("modes off, off: the one for every game", Sends(r, TritonButtons.A, "Z"));
    }

    public static void An_update_with_games_own_modes_off_changes_nothing()
    {
        // As installer 8 left it: sharing is set already, and a game has a layout of its own that wasn't used.
        var c = Set(); c.AutoSwitchProfiles = false; c.SharingSet = true; c.Default.KeyMap[Control.A] = "Z"; var p = c.OwnProfile("game", "Game"); p.KeyMap[Control.A] = "X"; c.SetSharing();
        using var r = new Rig(c); r.Front("game"); Check.Is("update: the game plays as it did", Sends(r, TritonButtons.A, "Z") && p.SharesControls);
        c.KeepOwnControls(p); r.E.ProfilesEdited(); Check.Is("update: turning the switch on brings its own layout back", Sends(r, TritonButtons.A, "X"));
        c.SetSharing(); Check.Is("update: that happens only once", !p.SharesControls);
        var d = Set(); d.SharingSet = true; var q = d.OwnProfile("game", "Game"); q.KeyMap[Control.A] = "X"; d.SetSharing(); Check.Is("update: with modes on, own layouts stay on", !q.SharesControls);
    }
}
