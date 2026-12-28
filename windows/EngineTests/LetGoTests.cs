using Nefarius.ViGEm.Client.Targets;

/// <summary>Nothing may stay pressed or rumbling once its controller, app or mode is gone.</summary>
static class LetGoTests
{
    static Config With(Mode mode, params (string Exe, Mode Mode)[] apps)
    {
        var c = new Config(); c.Default.Mode = mode;
        foreach (var (exe, m) in apps) c.SetAppMode(exe, exe, m);
        return c;
    }
    static int Held() { lock (Input.Held) return Input.Held.Count; }

    public static void A_controller_that_goes_quiet_lets_go()
    {
        using var r = new Rig(With(Mode.KeyboardMouse)); r.Front("notes");
        r.Pad.Send(new() { Buttons = TritonButtons.A });
        Check.Is("wireless: a key is down while the button is", Held() > 0);
        r.Pad.WirelessConnected = false; Rig.Settle();
        Check.Is("wireless: turned off with a button held, the key goes up", Held() == 0);
        r.Pad.WirelessConnected = true; r.Pad.Send(new() { Buttons = TritonButtons.A });
        Check.Is("wireless: it works again when it's back", Held() > 0);
    }

    public static void Home_held_while_the_controller_goes_does_not_open_the_menu_later()
    {
        using var r = new Rig(); int n = 0; r.E.HomeTapped += () => n++;
        r.Pad.Send(new() { Buttons = TritonButtons.Steam }); r.Pad.WirelessConnected = false; Rig.Settle();
        r.Pad.WirelessConnected = true; r.Pad.Send(default);
        Check.Is("wireless: Home held as it went isn't a press when it's back", n == 0);
    }

    public static void An_unplugged_controller_lets_go_of_the_mouse()
    {
        var c = With(Mode.Xbox); c.Default.TrackpadMouseInXbox = true;
        using var r = new Rig(c); r.Front("game", full: true);
        r.Pad.Send(new() { Buttons = TritonButtons.RightPadTouch }); r.Pad.Send(new() { Buttons = TritonButtons.RightPadTouch | TritonButtons.RightPadClick });
        Check.Is("unplugged: the trackpad click holds the mouse button", Held() > 0);
        r.Pad.Unplug();
        Check.Is("unplugged: the mouse button goes up", Held() == 0);
    }

    public static void Turning_the_controller_mode_off_lets_go_of_the_mouse()
    {
        using var r = new Rig(With(Mode.Xbox, ("steam", Mode.Off))); r.Front("game", full: true);
        r.Pad.Send(new() { Buttons = TritonButtons.RightPadTouch }); r.Pad.Send(new() { Buttons = TritonButtons.RightPadTouch | TritonButtons.RightPadClick });
        r.Front("steam");
        Check.Is("mode off: the mouse button goes up", Held() == 0);
    }

    public static void Another_key_layout_lets_go_of_the_old_keys()
    {
        var c = With(Mode.KeyboardMouse, ("paint", Mode.KeyboardMouse));
        c.Default.KeyMap[Control.A] = "Z"; c.OwnProfile("paint", "Paint").KeyMap[Control.A] = "None";
        using var r = new Rig(c); r.Front("notes");
        r.Pad.Send(new() { Buttons = TritonButtons.A });
        Check.Is("layouts: the first app's key is down", Input.Held.Contains("Z"));
        r.Front("paint"); r.Pad.Send(new() { Buttons = TritonButtons.A }); r.Pad.Send(default);
        Check.Is("layouts: it goes up in an app that doesn't use it", Held() == 0);
    }

    public static void Rumble_ends_with_the_mode()
    {
        using var r = new Rig(With(Mode.Xbox, ("notes", Mode.KeyboardMouse))); r.Front("game");
        var x = FakeXbox.Last; x.Rumble(200); Rig.Settle();
        Check.Is("rumble: the controller rumbles", r.Pad.Rumbling > 0);
        r.Front("notes"); x.Rumble(200); Rig.Settle();
        Check.Is("rumble: it stops when the game's mode ends", r.Pad.Rumbling == 0);
    }

    public static void Rumble_does_not_stay_on_the_controller_put_down()
    {
        using var r = new Rig(With(Mode.Xbox)); r.Front("game"); var other = new FakePad { Path = "pad2" }; r.Plug(other);
        FakeXbox.Last.Rumble(200); Rig.Settle();
        other.Send(default); other.Send(new() { Buttons = TritonButtons.B }); Rig.Settle();
        Check.Is("rumble: moves to the controller picked up", other.Rumbling > 0 && r.Pad.Rumbling == 0);
    }

    public static void A_held_button_stays_with_the_app_it_was_pressed_in()
    {
        using var r = new Rig(With(Mode.KeyboardMouse, ("game", Mode.Xbox))); r.Front("notes");
        r.Pad.Send(new() { Buttons = TritonButtons.A }); r.Front("game"); r.Pad.Send(new() { Buttons = TritonButtons.A });
        Check.Is("switching: a button held from the last app doesn't press in the game", FakeXbox.Last.Down.Count == 0);
        r.Pad.Send(default); r.Pad.Send(new() { Buttons = TritonButtons.A });
        Check.Is("switching: the next press does", FakeXbox.Last.Down.Count == 1);
    }
}
