namespace SC2Switcher.Shell;

/// <summary>The bare desktop came in front in game mode: how long to wait before going back. Apart from Windows, so it can be checked by the tests.</summary>
public static class DesktopFrontRule
{
    /// <param name="oursBefore">One of the switcher's own screens was in front until then, and it's still open.</param>
    /// <param name="sinceLaunchMs">How long ago you last opened something.</param>
    /// <returns>0: the desktop only pushed itself in front (it does when it starts), so that screen gets the keyboard back at once.</returns>
    public static int WaitMs(bool oursBefore, long sinceLaunchMs) => oursBefore ? 0 : (int)Math.Max(1500, 10_000 - sinceLaunchMs + 200);
}
