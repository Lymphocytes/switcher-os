namespace SC2Switcher.UI;

/// <summary>Moving through a list: a fresh press past either end goes round to the other end, a held direction stops there.</summary>
internal static class ListStep
{
    /// <summary>True while a held direction is repeating.</summary>
    public static bool Repeating;
    /// <summary>Set when a held direction ran into an end, so the move sound stops too.</summary>
    public static bool AtEnd;
    /// <summary>True while a press from the real keyboard is being handled (Enter then finishes typed text instead of pressing an on-screen key).</summary>
    public static bool FromKeys;

    public static int Step(int sel, int d, int count)
    {
        if (count <= 0) return 0;
        int n = sel + d;
        if (n >= 0 && n < count) return n;
        if (Repeating) { AtEnd = true; return Math.Clamp(sel, 0, count - 1); }
        return n < 0 ? count - 1 : 0;
    }

    /// <summary>The same, in a list where only some rows can be picked.</summary>
    public static int Step(int sel, int d, int count, Func<int, bool> ok)
    {
        d = Math.Sign(d);
        if (d == 0) return sel;
        for (int n = sel + d; n >= 0 && n < count; n += d) if (ok(n)) return n;
        if (Repeating) { AtEnd = true; return sel; }
        for (int n = d > 0 ? 0 : count - 1; n != sel && n >= 0 && n < count; n += d) if (ok(n)) return n;
        return sel;
    }
}
