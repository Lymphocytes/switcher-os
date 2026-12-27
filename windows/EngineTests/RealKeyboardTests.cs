static class RealKeyboardTests
{
    sealed class Popup : INavigable, IOverlayNav, ITypesInApps { public List<NavKey> Got = new(); public bool NavOpen => true; public void Nav(NavKey k) => Got.Add(k); }

    public static void The_pop_up_keyboard_leaves_a_real_keyboard_to_the_app()
    {
        using var r = new Rig(); var kb = new Popup(); r.E.PushNav(kb);
        Check.Is("pop-up keyboard: Enter, arrows and Delete on a real keyboard go to the app",
            new[] { NavKey.A, NavKey.Left, NavKey.Down, NavKey.X, NavKey.Y, NavKey.LB, NavKey.RB, NavKey.Menu }.All(k => !r.E.KeyNav(k)) && kb.Got.Count == 0);
        Check.Is("pop-up keyboard: Esc on a real keyboard closes it", r.E.KeyNav(NavKey.B) && kb.Got.SequenceEqual(new[] { NavKey.B }));
        kb.Got.Clear(); r.Press(TritonButtons.A);
        Check.Is("pop-up keyboard: A on the controller still types", kb.Got.SequenceEqual(new[] { NavKey.A }));
    }

    public static void A_menu_still_takes_a_real_keyboard()
    {
        using var r = new Rig(); var menu = new FakePopup(); r.E.PushNav(menu);
        Check.Is("menu: Enter on a real keyboard picks", r.E.KeyNav(NavKey.A) && menu.Got.SequenceEqual(new[] { NavKey.A }));
    }
}
