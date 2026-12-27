using Nefarius.ViGEm.Client.Targets;

/// <summary>A game keeps its virtual controller while something else is in front for a moment.</summary>
static class KeepPadTests
{
    static Config Set() { var c = new Config(); c.Default.Mode = Mode.KeyboardMouse; c.FullscreenGameMode = Mode.Xbox; return c; }

    public static void Looking_at_another_app_keeps_it_plugged_in()
    {
        using var r = new Rig(Set()); r.Front("game", full: true); var pad = FakeXbox.Last; int made = FakeXbox.Made;
        r.Pad.Send(new() { Buttons = TritonButtons.B }); r.Front("notes");
        Check.Is("another app: the game's controller stays plugged in, with nothing pressed", pad.On && pad.Down.Count == 0);
        r.Pad.Send(default); r.Pad.Send(new() { Buttons = TritonButtons.B });
        Check.Is("another app: it doesn't get what you press there", pad.Down.Count == 0 && Input.Held.Count > 0);
        r.Pad.Send(default); r.Front("game", full: true); r.Pad.Send(new() { Buttons = TritonButtons.B });
        Check.Is("back in the game: it's the same controller, and it works", FakeXbox.Made == made && pad.Down.Count == 1);
        pad.Rumble(200); Rig.Settle();
        Check.Is("back in the game: it rumbles", r.Pad.Rumbling > 0);
    }

    public static void Another_kind_of_controller_unplugs_it()
    {
        var c = Set(); c.SetAppMode("steam", "Steam", Mode.Off);
        using var r = new Rig(c); r.Front("game", full: true); var pad = FakeXbox.Last; r.Front("notes"); r.Front("steam");
        Check.Is("Steam Controller mode: no virtual controller stays behind", !pad.On);
    }

    public static void Closing_the_switcher_unplugs_it()
    {
        FakeXbox pad;
        using (var r = new Rig(Set())) { r.Front("game", full: true); pad = FakeXbox.Last; r.Front("notes"); }
        Check.Is("closing: no virtual controller stays behind", !pad.On);
    }

    public static void Losing_full_screen_for_a_moment_changes_nothing()
    {
        using var r = new Rig(Set()); r.Front("game", full: true); r.Front("game", full: false);
        Check.Is("full screen: lost for a moment, the mode stays", r.E.Mode == Mode.Xbox);
        r.Front("game", full: true); r.Front("game", full: false); Thread.Sleep(2100); r.E.CheckForeground();
        Check.Is("full screen: gone for good, the mode follows", r.E.Mode == Mode.KeyboardMouse);
        r.Front("game", full: true); r.Front("notes", full: false);
        Check.Is("full screen: another app gets its mode at once", r.E.Mode == Mode.KeyboardMouse);
    }
}
