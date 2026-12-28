static class MenuInputTests
{
    static TritonState Stick(int x, int y = 0) => new() { LeftX = (short)x, LeftY = (short)y };

    public static void A_stick_held_from_before_does_not_move_a_new_menu()
    {
        using var r = new Rig(); r.Front("game", full: true); var menu = new FakePopup();
        r.Pad.Send(Stick(30000)); r.E.PushNav(menu); r.Pad.Send(Stick(30000));
        Check.Is("menu: a stick held from before moves nothing", menu.Got.Count == 0);
        r.Pad.Send(default); r.Pad.Send(Stick(30000));
        Check.Is("menu: after letting go the stick works", menu.Got.SequenceEqual(new[] { NavKey.Right }));
    }

    public static void A_trembling_stick_moves_once()
    {
        using var r = new Rig(); var menu = new FakePopup(); r.E.PushNav(menu); r.Pad.Send(default);
        for (int i = 0; i < 20; i++) r.Pad.Send(Stick(0, i % 2 == 0 ? 20300 : 19700));
        Check.Is("menu: one push is one move, however much the stick trembles", menu.Got.SequenceEqual(new[] { NavKey.Up }));
    }

    public static void A_held_stick_still_repeats()
    {
        using var r = new Rig(); var menu = new FakePopup(); r.E.PushNav(menu); r.Pad.Send(default);
        for (int i = 0; i < 60; i++) { r.Pad.Send(Stick(0, -30000)); Thread.Sleep(10); }
        Check.Is("menu: a held stick keeps moving", menu.Got.Count is >= 2 and <= 4 && menu.Got.All(k => k == NavKey.Down));
    }

    public static void Reopening_a_menu_starts_with_one_move()
    {
        using var r = new Rig(); var menu = new FakePopup();
        r.E.PushNav(menu); r.Pad.Send(default); r.Pad.Send(Stick(0, 30000)); r.E.PopNav(menu); r.Pad.Send(default); Thread.Sleep(450);
        menu.Got.Clear(); r.E.PushNav(menu); r.Pad.Send(default); r.Pad.Send(Stick(0, 30000)); r.Pad.Send(Stick(0, 30000));
        Check.Is("menu: opened again, a push is one move", menu.Got.Count == 1);
    }

    static int HomeTaps(TritonButtons before, TritonButtons during, int ms, bool guide = false)
    {
        using var r = new Rig(new Config { SendGuideButton = guide }); int taps = 0; r.E.HomeTapped += () => taps++;
        r.Pad.Send(new() { Buttons = before });
        r.Pad.Send(new() { Buttons = before | TritonButtons.Steam }); r.Pad.Send(new() { Buttons = before | during | TritonButtons.Steam });
        Thread.Sleep(ms); r.Pad.Send(new() { Buttons = before | TritonButtons.Steam });
        r.Pad.Send(new() { Buttons = before }); r.Pad.Send(default);
        return taps;
    }

    public static void Home_opens_the_menu()
    {
        Check.Is("Home: a short press", HomeTaps(0, 0, 30) == 1);
        Check.Is("Home: a slow press, when holding it has no other use", HomeTaps(0, 0, 700) == 1);
        Check.Is("Home: with a finger already on a grip button", HomeTaps(TritonButtons.L4, 0, 30) == 1);
        Check.Is("Home: with a trigger already pulled", HomeTaps(TritonButtons.RightTriggerClick, 0, 30) == 1);
        Check.Is("Home: squeezing a grip button on the way", HomeTaps(0, TritonButtons.R4, 30) == 1);
    }

    public static void Home_keeps_its_other_uses()
    {
        Check.Is("Home + Y isn't a press of Home", HomeTaps(0, TritonButtons.Y, 30) == 0);
        Check.Is("Home held for the Guide button isn't a press of Home", HomeTaps(0, 0, 700, guide: true) == 0);
        Check.Is("Home: with the Guide button on, a short press still opens the menu", HomeTaps(0, 0, 30, guide: true) == 1);
    }

    public static void Holding_Home_until_the_controller_turns_off_is_not_a_press()
    {
        Check.Is("Home: held for seconds, as when turning the controller off, isn't a press", HomeTaps(0, 0, 3200) == 0);
    }

    public static void A_slow_press_of_the_dots_opens_the_pop_up()
    {
        using var r = new Rig(new Config { CaptureButton = false }); int n = 0; r.E.QamTapped += () => n++;
        r.Press(TritonButtons.QAM, 800);
        Check.Is("•••: a slow press opens the pop-up when holding it has no other use", n == 1);
    }

    public static void Holding_the_dots_records_and_a_tap_does_not()
    {
        using var r = new Rig(new Config { CaptureButton = true }); int taps = 0, holds = 0; r.E.QamTapped += () => taps++; r.E.QamHeld += () => holds++;
        r.Press(TritonButtons.QAM, 60);
        Check.Is("•••: a tap opens the pop-up and records nothing", taps == 1 && holds == 0);
        for (int i = 0; i < 20; i++) { r.Pad.Send(new() { Buttons = TritonButtons.QAM }); Thread.Sleep(50); } // it reports all the time while it's held
        r.Pad.Send(default);
        Check.Is("•••: holding it asks for a recording once, and no pop-up", taps == 1 && holds == 1);
    }

    public static void The_dots_press_a_menu_used_does_not_open_the_pop_up()
    {
        using var r = new Rig(new Config { CaptureButton = false }); int n = 0; r.E.QamTapped += () => n++; var menu = new FakePopup();
        r.E.PushNav(menu); r.Pad.Send(new() { Buttons = TritonButtons.QAM }); r.E.PopNav(menu); // e.g. ••• gives the controller back to the game
        r.Pad.Send(new() { Buttons = TritonButtons.QAM }); r.Pad.Send(default);
        Check.Is("•••: the press that closed a menu doesn't open the pop-up", n == 0);
        r.Pad.Send(new() { Buttons = TritonButtons.QAM }); r.E.PushNav(menu); r.Pad.Send(default); r.E.PopNav(menu); r.Pad.Send(default);
        Check.Is("•••: a press that ended in a menu doesn't open the pop-up later", n == 0);
    }

    public static void Home_with_another_button_is_not_a_press_of_Home()
    {
        Check.Is("Home and A together isn't a press of Home", HomeTaps(0, TritonButtons.A, 30) == 0);
    }
}
