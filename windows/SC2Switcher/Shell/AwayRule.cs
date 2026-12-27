namespace SC2Switcher.Shell;

/// <summary>Is the PC locked, or showing another user? Apart from Windows, so it can be checked by the tests.</summary>
public static class AwayRule
{
    public const int Active = 0, Disconnected = 4;   // WTS_CONNECTSTATE_CLASS
    public const int Locked = 0, Unlocked = 1;       // WTS_SESSIONSTATE_*

    /// <param name="state">What Windows says about this sign-in, or null if it can't say: a controller must never stay dead because of that.</param>
    public static bool Away((int Connect, int Flags)? state) =>
        state is { } s && (s.Connect == Disconnected || s.Flags == Locked);
}
