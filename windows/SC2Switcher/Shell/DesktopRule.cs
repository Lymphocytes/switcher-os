namespace SC2Switcher.Shell;

/// <summary>Apart from Windows, so it can be checked by the tests.</summary>
public static class DesktopRule
{
    /// <summary>
    /// Should the Windows desktop run although this sign-in started without it? On a PC set up from a USB stick it never ran, so
    /// nothing noted it as turned off, and only the "Shell" setting (standsIn: it names our starter) shows that it's missing.
    /// </summary>
    /// <param name="partsOff">Game mode turns Windows parts off.</param>
    /// <param name="desktopChosen">The desktop is one of those parts.</param>
    public static bool BringBack(bool gameMode, bool standsIn, bool partsOff, bool desktopChosen) =>
        gameMode && standsIn && !(partsOff && desktopChosen);
}
