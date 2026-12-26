namespace SC2Switcher.Shell;

/// <summary>What the --watch helper does once the switcher is gone. Apart from Windows, so it can be checked by the tests.</summary>
public static class GoneRule
{
    /// <summary>A moment for the news that Windows is closing to arrive. Shorter than the 4 to 6 seconds after which the starter starts the switcher again.</summary>
    public const int GraceMs = 1500;
    /// <summary>The switcher was closed for a shutdown that was then cancelled: after this long it counts as gone after all.</summary>
    public const int CancelledMs = 60_000;

    /// <param name="flag">Windows says the session is ending.</param>
    /// <param name="noted">The switcher noted that Windows asked it to close.</param>
    public static bool PutBack(bool running, bool flag, bool noted, long goneMs) =>
        !running && !flag && goneMs >= (noted ? CancelledMs : GraceMs);
}
