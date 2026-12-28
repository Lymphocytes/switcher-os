using SC2Switcher.Mapping;

/// <summary>Another button than Home for the controller menu.</summary>
static class MenuButtonTests
{
    static (Rig R, Func<int> Taps) With(MenuButton m, Action<Config> more = null)
    {
        var c = new Config(); if (m != null) c.MenuButtons["Fake"] = m; more?.Invoke(c); var r = new Rig(c); int n = 0; r.E.HomeTapped += () => n++; return (r, () => n);
    }
    static MenuButton On(MenuPress p, params Control[] c) => new() { Buttons = c.ToList(), Press = p };
    static bool PadHas(Nefarius.ViGEm.Client.Targets.Xbox360.Xbox360Button b) => Nefarius.ViGEm.Client.Targets.FakeXbox.Last.Down.Contains(b);

    public static void One()
    {
        var (r, taps) = With(On(MenuPress.Press, Control.Menu));
        using (r)
        {
            r.Pad.Send(new() { Buttons = TritonButtons.Start }); Check.Is("the picked button opens the menu", taps() == 1); Check.Is("and the game doesn't get it", !PadHas(Nefarius.ViGEm.Client.Targets.Xbox360.Xbox360Button.Start));
            for (int i = 0; i < 5; i++) r.Pad.Send(new() { Buttons = TritonButtons.Start }); r.Pad.Send(default); Check.Is("once per press", taps() == 1);
            r.Press(TritonButtons.Steam); Check.Is("Home still does as well", taps() == 2);
            var menu = new FakePopup(); r.E.PushNav(menu); r.Pad.Send(default); r.Press(TritonButtons.Start); Check.Is("in a menu: it's the menu button, nothing else", taps() == 3 && menu.Got.Count == 0);
        }
        (r, taps) = With(new MenuButton { Buttons = { }, HomeToo = false }); using (r) { r.Press(TritonButtons.Steam); Check.Is("Home alone can't be switched off", taps() == 1); }
        (r, taps) = With(new MenuButton { Buttons = new() { Control.L4 }, HomeToo = false }); using (r) { r.Press(TritonButtons.Steam); Check.Is("Home off, with another picked", taps() == 0); r.Press(TritonButtons.L4); Check.Is("which works", taps() == 1); }
        (r, taps) = With(On(MenuPress.Press, Control.A)); using (r) { r.Press(TritonButtons.A); Check.Is("A alone never opens it: the menus need it", taps() == 0); }
        (r, taps) = With(null, c => c.MenuButtons["DualSense"] = On(MenuPress.Press, Control.Menu)); using (r) { r.Press(TritonButtons.Start); Check.Is("another kind of controller's button isn't this one's", taps() == 0); }
    }

    public static void Others()
    {
        var (r, taps) = With(On(MenuPress.Press, Control.View, Control.Menu));
        using (r)
        {
            r.Press(TritonButtons.Back); Check.Is("two together: one alone is itself", taps() == 0); r.Pad.Send(new() { Buttons = TritonButtons.Back }); r.Pad.Send(new() { Buttons = TritonButtons.Back | TritonButtons.Start });
            Check.Is("two together: opens, and the game lets go of both", taps() == 1 && Nefarius.ViGEm.Client.Targets.FakeXbox.Last.Down.Count == 0); r.Pad.Send(new() { Buttons = TritonButtons.Start }); Check.Is("the one let go last neither", Nefarius.ViGEm.Client.Targets.FakeXbox.Last.Down.Count == 0); r.Pad.Send(default);
        }
        (r, taps) = With(On(MenuPress.Hold, Control.A));
        using (r)
        {
            r.Pad.Send(new() { Buttons = TritonButtons.A }); Check.Is("hold: a press still reaches the game", PadHas(Nefarius.ViGEm.Client.Targets.Xbox360.Xbox360Button.A) && taps() == 0);
            Thread.Sleep(700); Check.Is("hold: opens, though nothing new was reported", taps() == 1 && Nefarius.ViGEm.Client.Targets.FakeXbox.Last.Down.Count == 0); r.Pad.Send(default); r.Press(TritonButtons.A, 100); Check.Is("hold: not for a short one", taps() == 1);
        }
        (r, taps) = With(On(MenuPress.Double, Control.R3));
        using (r) { r.Press(TritonButtons.R3); Check.Is("double: not the first", taps() == 0); Thread.Sleep(80); r.Press(TritonButtons.R3); Check.Is("double: the second", taps() == 1); Thread.Sleep(80); r.Press(TritonButtons.R3); Check.Is("double: a third is a new first", taps() == 1); Thread.Sleep(500); r.Press(TritonButtons.R3); Check.Is("double: too slow", taps() == 1); }
    }
}
