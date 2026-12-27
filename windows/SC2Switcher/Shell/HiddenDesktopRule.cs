namespace SC2Switcher.Shell;

/// <summary>In game mode the hidden Windows desktop can have the keyboard while Home is on screen. Apart from Windows, so it can be checked by the tests.</summary>
public static class HiddenDesktopRule
{
    /// <summary>Windows of the desktop itself that can never be what you're using in game mode.</summary>
    public static bool IsDesktop(string windowClass) => windowClass is "Progman" or "WorkerW" or "Shell_TrayWnd" or "ApplicationManager_DesktopShellWindow";

    /// <summary>Go back to our own screen: it has lasted, and no app you just opened is still starting.</summary>
    public static bool GoBack(int seconds, long sinceLaunchMs) => seconds >= 3 && sinceLaunchMs >= 10_000;
}
