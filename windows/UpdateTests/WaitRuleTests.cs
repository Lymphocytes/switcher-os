using SwitcherOS.Updating;

static class WaitRuleTests
{
    public static void Uses()
    {
        Check.Is("nothing in use: nothing to wait for", new InUse().Until == null);
        Check.Is("each thing in use is waited for", new[] { new InUse(true, false, false, false), new InUse(false, true, false, false), new InUse(false, false, true, false), new InUse(false, false, false, true) }.Select(u => u.Until).Distinct().Count(x => x != null) == 4);
    }

    public static void Quiet()
    {
        Check.Is("game mode: on Home for 90 seconds", WaitRule.Quiet(true, true, true, false, 90_000) && !WaitRule.Quiet(true, true, true, false, 89_000) && !WaitRule.Quiet(true, false, false, false, 900_000));
        Check.Is("desktop: ten minutes", WaitRule.Quiet(false, false, false, false, 600_000) && !WaitRule.Quiet(false, false, false, false, 599_000));
        Check.Is("desktop: not while a switcher screen is open or something fills the screen", !WaitRule.Quiet(false, false, true, false, 900_000) && !WaitRule.Quiet(false, false, false, true, 900_000));
    }
}
