namespace SC2Switcher.Shell;

/// <summary>What the --watch helper does once the switcher is gone. Apart from Windows, so it can be checked by the tests.</summary>
public static class GoneRule
{
    /// <summary>A moment for the news that Windows is closing to arrive. Shorter than the 4 to 6 seconds after which the starter starts the switcher again.</summary>
    public const int GraceMs = 1500;
    /// <summary>The switcher was closed for a shutdown that was then cancelled: after this long it counts as gone after all.</summary>
    public const int CancelledMs = 60_000;

    /// <summary>Windows closed the switcher for a shutdown that someone then cancelled: it has to come back, or no menu and no Home is left.</summary>
    /// <param name="calmMs">How long ago Windows' own sign that the session is ending went off, or -1 if it was never seen.</param>
    public static bool StartAgain(bool flag, bool noted, long calmMs, long goneMs) =>
        noted && !flag && goneMs >= GraceMs && (calmMs >= 0 ? calmMs >= GraceMs : goneMs >= CancelledMs);

    /// <summary>After one restart, this long must pass before the next: a switcher that keeps crashing leaves you on the Windows desktop.</summary>
    public const int CrashAgainMs = 600_000;

    /// <summary>The switcher crashed in game mode: it starts again once Windows is back.</summary>
    /// <param name="crashed">See <see cref="IsCrash"/>.</param>
    /// <param name="sinceMs">How long ago it was last started again after a crash, or -1.</param>
    public static bool AfterCrash(bool crashed, bool gameMode, bool setupRuns, long sinceMs) =>
        crashed && gameMode && !setupRuns && (sinceMs < 0 || sinceMs >= CrashAgainMs);

    /// <summary>The exit codes Windows and .NET leave when a program breaks down. Closing it gives 0, Task Manager 1, and Setup, which ends it to replace it, -1.</summary>
    public static bool IsCrash(uint exitCode) => exitCode is 0xE0434352 /* an error nobody caught */ or 0x80131623 or 0x80131506 /* .NET gave up */
        or 0xC0000005 /* wrong memory */ or 0xC00000FD /* stack full */ or 0xC0000374 /* heap damaged */ or 0xC0000409;

    /// <param name="flag">Windows says the session is ending.</param>
    /// <param name="noted">The switcher noted that Windows asked it to close.</param>
    public static bool PutBack(bool running, bool flag, bool noted, long goneMs, long calmMs = -1) =>
        !running && !flag && goneMs >= (noted ? CancelledMs : GraceMs) && !(noted && calmMs >= 0 && calmMs < 2 * GraceMs); // starting it again goes first
}
