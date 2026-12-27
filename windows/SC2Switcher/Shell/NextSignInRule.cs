namespace SC2Switcher.Shell;

/// <summary>Apart from Windows, so it can be checked by the tests.</summary>
public static class NextSignInRule
{
    /// <summary>
    /// Windows is closing while the desktop is only back for a moment, for a Store app. Should the next sign-in skip it, as it
    /// would have a minute later? Not if Windows' "Shell" setting names a program of someone else's.
    /// </summary>
    public static bool SkipDesktop(bool gameMode, bool partsOff, bool desktopChosen, string? shellValue) =>
        gameMode && partsOff && desktopChosen && string.IsNullOrEmpty(shellValue);
}
