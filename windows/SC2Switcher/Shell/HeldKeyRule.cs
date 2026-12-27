namespace SC2Switcher.Shell;

/// <summary>Is this Enter the key still held down, or a new press? Apart from Windows, so it can be checked by the tests.</summary>
public static class HeldKeyRule
{
    /// <summary>Longer than Windows ever waits between two repeats of a held key (Filter Keys: 2 seconds).</summary>
    public const long LongestGapMs = 2500;

    public static bool Held(bool down, long sinceLastMs) => down && sinceLastMs <= LongestGapMs;
}
