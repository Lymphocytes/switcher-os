namespace SwitcherBrowser;

/// <summary>Which page may send which message to the browser. Everything not listed here is left for the browser's own pages.</summary>
internal static class PageMessages
{
    const string OwnHost = "browser.switcher", MusicHost = "music.switcher";

    /// <param name="source">The address of the page that sent the message, as the web engine reports it (never the tab's current address).</param>
    public static bool Allowed(string? source, string? message)
    {
        if (string.IsNullOrEmpty(message)) return false;
        if (message.StartsWith("snap:", StringComparison.Ordinal)) return true; // the D-pad helper runs in every page
        if (!Uri.TryCreate(source, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps || !u.IsDefaultPort) return false;
        return string.Equals(u.Host, message.StartsWith("music:", StringComparison.Ordinal) ? MusicHost : OwnHost, StringComparison.OrdinalIgnoreCase);
    }
}
