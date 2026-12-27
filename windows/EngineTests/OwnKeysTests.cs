/// <summary>In Steam Controller mode the controller types too (arrows, Enter): our menus must not count that as a second press.</summary>
static class OwnKeysTests
{
    static (Rig, FakePopup) Menu(Mode mode, bool steam = true)
    {
        var c = new Config(); c.Default.Mode = mode;
        var r = new Rig(c); FakePad p = steam ? new TritonDevice(null) { Path = "sc" } : new FakePad { Path = "other" };
        r.Plug(p); r.Front("notes"); p.Send(default); p.Send(new() { Buttons = TritonButtons.X }); p.Send(default); Sc = p;
        var m = new FakePopup(); r.E.PushNav(m); p.Send(default); return (r, m);
    }
    static FakePad Sc;

    public static void One_press_is_one_move()
    {
        var (r, m) = Menu(Mode.Off); using var _ = r;
        Sc.Send(new() { Buttons = TritonButtons.DpadDown }); bool eaten = r.E.KeyNav(NavKey.Down); Sc.Send(default);
        Check.Is("own keys: button first, then its key: one move", eaten && m.Got.Count == 1);
        Thread.Sleep(300); m.Got.Clear();
        r.E.KeyNav(NavKey.Down); Sc.Send(new() { Buttons = TritonButtons.DpadDown }); Sc.Send(default);
        Check.Is("own keys: key first, then the button: one move", m.Got.Count == 1);
    }

    public static void A_real_keyboard_still_works()
    {
        var (r, m) = Menu(Mode.Off); using var _ = r; Thread.Sleep(300);
        r.E.KeyNav(NavKey.Down); Thread.Sleep(30); r.E.KeyNav(NavKey.Down); r.E.KeyNav(NavKey.Up);
        Check.Is("own keys: a keyboard's presses all count", m.Got.Count == 3);
        Thread.Sleep(300); m.Got.Clear();
        Sc.Send(new() { Buttons = TritonButtons.DpadDown }); Sc.Send(default); r.E.KeyNav(NavKey.Up);
        Check.Is("own keys: another key than the button counts", m.Got.Count == 2);
    }

    public static void Other_modes_are_left_alone()
    {
        var (r, m) = Menu(Mode.Xbox); using var _ = r;
        Sc.Send(new() { Buttons = TritonButtons.DpadDown }); Sc.Send(default); r.E.KeyNav(NavKey.Down);
        Check.Is("own keys: in other modes the controller doesn't type, so both count", m.Got.Count == 2);
    }
}
