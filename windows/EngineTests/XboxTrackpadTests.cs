using System.Text.Json;

/// <summary>A new setup doesn't move the mouse with the right trackpad in Xbox mode. A saved one keeps doing what it did.</summary>
static class XboxTrackpadTests
{
    /// <summary>Slides over the right trackpad and clicks it: what the mouse did.</summary>
    static (bool moved, bool clicked) Slide(Config c, Mode m)
    {
        c.Default.Mode = m;
        using var r = new Rig(c); r.Front("game"); Input.Moves = 0; Input.Log.Clear();
        for (short x = 0; x < 20000; x += 2000) r.Pad.Send(new() { Buttons = TritonButtons.RightPadTouch, RightPadX = x });
        r.Pad.Send(new() { Buttons = TritonButtons.RightPadTouch | TritonButtons.RightPadClick, RightPadX = 20000 }); r.Pad.Send(default);
        return (Input.Moves > 0, Input.Log.Contains("mouse0 down"));
    }

    static Config Saved()
    {
        // A settings file from before this choice existed.
        var old = JsonSerializer.SerializeToNode(new Config(), Config.JsonOpts)!;
        foreach (var p in old["Profiles"]!.AsArray()) p!.AsObject().Remove("TrackpadMouseInXbox");
        return JsonSerializer.Deserialize<Config>(old.ToJsonString(), Config.JsonOpts)!;
    }

    public static void A_new_setup_leaves_the_mouse_alone_in_Xbox_mode() => Check.Is("trackpad: new, Xbox: no mouse", Slide(new Config(), Mode.Xbox) == (false, false));
    public static void The_other_modes_still_use_it()
    {
        Check.Is("trackpad: new, keyboard and mouse: mouse", Slide(new Config(), Mode.KeyboardMouse) == (true, true));
        Check.Is("trackpad: new, PlayStation: mouse", Slide(new Config(), Mode.PlayStation) == (true, true));
    }
    public static void A_saved_setup_stays_the_same() => Check.Is("trackpad: saved, Xbox: still the mouse", Slide(Saved(), Mode.Xbox) == (true, true));
    public static void It_can_be_on_for_one_game()
    {
        var c = new Config(); c.SetAppMode("game", "Game", Mode.Xbox); c.OwnProfile("game", "Game").TrackpadMouseInXbox = true;
        Check.Is("trackpad: turned on for the game: mouse", Slide(c, Mode.Xbox) == (true, true));
        Check.Is("trackpad: the default stays off", !c.Default.TrackpadMouseInXbox);
    }
}
