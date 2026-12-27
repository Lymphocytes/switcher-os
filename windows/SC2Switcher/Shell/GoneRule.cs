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

    /// <param name="flag">Windows says the session is ending.</param>
    /// <param name="noted">The switcher noted that Windows asked it to close.</param>
    public static bool PutBack(bool running, bool flag, bool noted, long goneMs, long calmMs = -1) =>
        !running && !flag && goneMs >= (noted ? CancelledMs : GraceMs) && !(noted && calmMs >= 0 && calmMs < 2 * GraceMs); // starting it again goes first
}
