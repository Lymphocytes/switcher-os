/// <summary>An app's own controller settings and its controller mode are two things: changing one leaves the other alone.</summary>
static class AppSettingsTests
{
    static Config Set() { var c = new Config(); c.Default.Mode = Mode.KeyboardMouse; c.FullscreenGameMode = Mode.Xbox; return c; }

    public static void Going_through_the_modes_keeps_the_settings()
    {
        var c = Set(); c.SetAppMode("game", "Game", Mode.Xbox); c.OwnProfile("game", "Game").VibrationStrength = 40;
        c.SetAppMode("game", "Game", null);
        Check.Is("settings: the app is back on the default mode", c.AppMode("game") == null);
        Check.Is("settings: its own settings are still there", c.ProfileFor("game").VibrationStrength == 40);
        c.SetAppMode("game", "Game", Mode.PlayStation);
        Check.Is("settings: they stay with the next mode", c.AppMode("game") == Mode.PlayStation && c.ProfileFor("game").VibrationStrength == 40);
    }

    public static void An_app_with_only_a_mode_leaves_nothing_behind()
    {
        var c = Set(); c.SetAppMode("game", "Game", Mode.PlayStation); c.SetAppMode("game", "Game", null);
        Check.Is("settings: no empty profile stays in the list", c.Profiles.Count == 1);
    }

    public static void Opening_an_apps_settings_does_not_change_its_mode()
    {
        var c = Set(); using var r = new Rig(c); r.Front("game", full: true);
        Check.Is("mode: a full-screen game uses the mode for those", r.E.Mode == Mode.Xbox);
        c.OwnProfile("game", "Game").VibrationStrength = 40; r.E.ProfilesEdited(); r.Front("game", full: true);
        Check.Is("mode: it still does with settings of its own", r.E.Mode == Mode.Xbox);
        Check.Is("mode: and those settings are used", r.E.ActiveProfile.VibrationStrength == 40);
        r.Front("game", full: false); Thread.Sleep(2100); r.E.CheckForeground();
        Check.Is("mode: in a window it follows the default", r.E.Mode == Mode.KeyboardMouse);
        c.Default.Mode = Mode.PlayStation;
        Check.Is("mode: also when the default changes", r.E.Mode == Mode.PlayStation);
    }

    public static void It_is_remembered()
    {
        var c = Set(); c.OwnProfile("game", "Game").VibrationStrength = 40;
        var p = c.ProfileFor("game").Clone(); // written and read back like the settings file
        Check.Is("saved: the app still follows the default mode", p.FollowsDefaultMode && p.VibrationStrength == 40);
    }

    public static void A_pick_in_the_pop_up_counts()
    {
        var c = Set(); c.OwnProfile("game", "Game").VibrationStrength = 40;
        using var r = new Rig(c); r.Front("game"); r.Pick(Mode.PlayStation);
        Check.Is("pick: an app with settings of its own gets the mode picked", r.E.Mode == Mode.PlayStation && r.E.ActiveProfile.VibrationStrength == 40);
    }

    public static void The_mode_shown_is_the_mode_used()
    {
        var c = Set();
        Check.Is("shown: a full-screen game", c.ModeFor("game", fullScreen: true) == Mode.Xbox);
        Check.Is("shown: another app", c.ModeFor("notes", fullScreen: false) == Mode.KeyboardMouse);
        c.SetAppMode("game", "Game", Mode.PlayStation);
        Check.Is("shown: a game with its own mode", c.ModeFor("game", fullScreen: true) == Mode.PlayStation);
        c.AutoSwitchProfiles = false;
        Check.Is("shown: with automatic switching off everything has the default", c.ModeFor("game", fullScreen: true) == Mode.KeyboardMouse);
    }
}
