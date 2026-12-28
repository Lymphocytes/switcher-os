namespace SC2Switcher.Shell;

/// <summary>What to do when Windows refuses to sleep. Apart from Windows, so it can be checked by the tests.</summary>
public static class SleepRule
{
    public enum Next { Nothing, ScreenOff, Say }

    /// <param name="slept">Windows took the request (and has woken up again since).</param>
    /// <param name="modernStandby">A PC that sleeps the way a phone does. It refuses the normal request, and sleeps once its screen goes off.</param>
    public static Next After(bool slept, bool modernStandby) => slept ? Next.Nothing : modernStandby ? Next.ScreenOff : Next.Say;

    /// <summary>Windows' list of what this PC can do (SYSTEM_POWER_CAPABILITIES): AoAc is its 21st byte.</summary>
    public static bool ModernStandby(byte[] capabilities) => capabilities.Length > 20 && capabilities[20] != 0;
}
