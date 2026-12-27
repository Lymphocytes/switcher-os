static class ModePickTests
{
    public static void A_pick_is_only_for_the_game_in_front()
    {
        using var r = new Rig();
        r.Front("GameA", full: true); r.Pick(Mode.KeyboardMouse);
        Check.Is("mode pick: the game in front gets it", r.E.Mode == Mode.KeyboardMouse);
        r.Front("GameB", full: true);
        Check.Is("mode pick: another full-screen game keeps its own", r.E.Mode == Mode.Xbox);
        r.Front("GameA", full: true);
        Check.Is("mode pick: remembered for the first game", r.E.Mode == Mode.KeyboardMouse);
    }

    public static void A_pick_over_a_windowed_app_stays_with_that_app()
    {
        using var r = new Rig();
        r.Front("notepad"); r.Pick(Mode.KeyboardMouse); r.Front("spotify");
        Check.Is("mode pick: another app keeps its own", r.E.Mode == Mode.Xbox && r.E.Config.Default.Mode == Mode.Xbox);
    }

    public static void A_pick_on_our_own_screens_leaves_the_last_game_alone()
    {
        var c = new Config(); c.SetAppMode("Halo", "Halo", Mode.Xbox);
        using var r = new Rig(c);
        r.Front("Halo", full: true); r.Front("ours", full: true); r.Pick(Mode.KeyboardMouse);
        Check.Is("mode pick on Home: the last game keeps its mode", c.AppMode("Halo") == Mode.Xbox);
        Check.Is("mode pick on Home: it's for everything without its own mode", c.Default.Mode == Mode.KeyboardMouse && r.E.PickedMode == Mode.KeyboardMouse && r.E.ModeTarget == null);
    }

    public static void Picking_what_is_already_on_saves_nothing()
    {
        using var r = new Rig();
        r.Front("GameA", full: true); r.Pick(Mode.Xbox);
        Check.Is("mode pick: the mode that's on already makes no profile", r.E.Config.AppMode("GameA") == null);
    }

    public static void The_pick_keeps_the_name_it_was_shown_with()
    {
        using var r = new Rig();
        r.Front("halo", full: true); r.E.SetMode(Mode.PlayStation, "Halo Infinite"); Rig.Settle();
        Check.Is("mode pick: the profile has the game's name", r.E.Config.ProfileFor("halo").Name == "Halo Infinite");
    }

    public static void Without_automatic_switching_a_pick_is_for_everything()
    {
        using var r = new Rig(new Config { AutoSwitchProfiles = false });
        r.Front("GameA", full: true); r.Pick(Mode.KeyboardMouse); r.Front("GameB", full: true);
        Check.Is("mode pick, automatic switching off: for everything", r.E.Mode == Mode.KeyboardMouse && r.E.Config.Profiles.Count == 1);
    }

    public static void A_pick_right_after_switching_apps_is_for_the_new_one()
    {
        using var r = new Rig();
        r.Front("GameA", full: true); Win.Front = "GameB"; r.Pick(Mode.PlayStation);
        Check.Is("mode pick: for the app in front now, not the one a moment ago", r.E.Config.AppMode("GameB") == Mode.PlayStation && r.E.Config.AppMode("GameA") == null);
    }

    public static void The_pop_up_works_over_an_installer()
    {
        using var r = new Rig(); int opened = 0; r.E.QamTapped += () => opened++;
        r.Front("setup"); r.Press(TritonButtons.QAM);
        Check.Is("mode pop-up: opens over an installer", opened == 1);
        r.Pick(Mode.Xbox);
        Check.Is("mode pick: an installer takes it", r.E.Mode == Mode.Xbox && r.E.Config.Default.Mode == Mode.Xbox);
    }
}
