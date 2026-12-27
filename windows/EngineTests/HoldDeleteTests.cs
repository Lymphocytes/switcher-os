static class HoldDeleteTests
{
    sealed class Box : INavigable, IOverlayNav { public List<NavKey> Got = new(); public bool Typing = true; public bool HoldX => Typing; public bool NavOpen => true; public void Nav(NavKey k) => Got.Add(k); }

    static int Held(bool typing, int ms)
    {
        using var r = new Rig(); var b = new Box { Typing = typing }; r.E.PushNav(b); r.Pad.Send(default);
        long end = Environment.TickCount64 + ms;
        while (Environment.TickCount64 < end) { r.Pad.Send(new() { Buttons = TritonButtons.X }); Thread.Sleep(5); }
        r.Pad.Send(default);
        return b.Got.Count(k => k == NavKey.X);
    }

    public static void Holding_X_deletes_only_while_typing()
    {
        Check.Is("typing: a short press of X deletes one letter", Held(true, 100) == 1);
        Check.Is("typing: holding X keeps deleting", Held(true, 1000) is >= 5 and <= 10);
        Check.Is("elsewhere: holding X acts once", Held(false, 1000) == 1);
    }
}
