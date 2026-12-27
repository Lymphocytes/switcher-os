static class KeyboardModeTests
{
    static Rig Notes(Action<Profile> set = null)
    {
        var c = new Config(); c.Default.Mode = Mode.KeyboardMouse; set?.Invoke(c.Default);
        var r = new Rig(c); r.Front("notes"); return r;
    }
    static int Times(string what) { lock (Input.Held) return Input.Log.Count(x => x == what); }
    static void Hold(Rig r, TritonState s, int ms) { long end = Environment.TickCount64 + ms; while (Environment.TickCount64 < end) { r.Pad.Send(s); Thread.Sleep(5); } r.Pad.Send(default); }

    public static void A_held_arrow_repeats()
    {
        using var r = Notes(); Hold(r, new() { Buttons = TritonButtons.DpadDown }, 800);
        Check.Is("arrow: held, it goes on like on a keyboard", Times("Down down") is >= 5 and <= 14);
        Check.Is("arrow: it's let go once", Times("Down up") == 1 && Input.Held.Count == 0);
        int n = Times("Down down"); Hold(r, default, 200);
        Check.Is("arrow: then it stops", Times("Down down") == n);
    }

    public static void A_short_press_is_one_step()
    {
        using var r = Notes(); Hold(r, new() { Buttons = TritonButtons.DpadDown }, 150);
        Check.Is("arrow: a short press is one step", Times("Down down") == 1);
    }

    public static void Game_keys_do_not_repeat()
    {
        using var r = Notes(); Hold(r, new() { Buttons = TritonButtons.A }, 800);
        Check.Is("Space: held is one press", Times("Space down") == 1);
    }

    public static void A_hair_trigger_works()
    {
        using (var r = Notes()) { r.Pad.Send(new() { RightTrigger = 3000 }); Check.Is("trigger: a light pull does nothing", Input.Held.Count == 0); }
        using (var r = Notes(p => p.RightTrigger.HairTrigger = true)) { r.Pad.Send(new() { RightTrigger = 3000 }); Check.Is("trigger: with hair trigger it clicks", Input.Held.Contains("mouse0")); }
    }
}
