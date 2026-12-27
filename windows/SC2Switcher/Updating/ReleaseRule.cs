namespace SwitcherOS.Updating;

/// <summary>Which published releases are for everyone.</summary>
public static class ReleaseRule
{
    /// <summary>A release marked "pre-release" on GitHub, or named like one ("v2.1-beta"), is for people who fetch it themselves.
    /// Its number says nothing about the "-beta", so it would otherwise go to everyone, and the finished 2.1 after it to nobody.</summary>
    public static bool IsPreview(string? tag, bool marked) => marked || (tag ?? "").Contains('-');

    /// <summary>Whether a finished release replaces what is installed: a higher number, or the same one when a preview of it is installed.
    /// name: the installed version as it was built, such as "2.1.0-beta+1a2b3c".</summary>
    public static bool Replaces(Version release, Version installed, string? name) =>
        release > installed || (release == installed && IsPreview((name ?? "").Split('+')[0], false));
}
