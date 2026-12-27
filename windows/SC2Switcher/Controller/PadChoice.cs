namespace SC2Switcher.Controller;

/// <summary>The two decisions that keep several connected controllers from disturbing each other. Nothing here touches a device, so both have tests.</summary>
/// <summary>
/// Buttons used up by a Home shortcut (Home + Y turns the controller off). They belong to the shortcut from the press until they
/// are let go, so neither a menu nor the app in front ever sees them: a video must not get the Y that switched the controller off.
/// </summary>
internal static class HomeShortcut
{
    /// <summary>eaten: what was held back so far. held: every button down now. used: buttons a shortcut just took.</summary>
    public static TritonButtons Eaten(TritonButtons eaten, TritonButtons held, TritonButtons used) => (eaten | used) & held;
}

internal static class PadChoice
{
    /// <summary>
    /// Whether a controller that just reported takes over from the one in charge.
    /// idle: nothing is held on it. pressed: something on it was pressed since its last report.
    /// activeIdle: nothing was held on the one in charge. activeSilentMs: how long ago that one last reported.
    /// </summary>
    public static bool TakesOver(bool idle, bool pressed, bool activeIdle, double activeSilentMs)
    {
        // A controller that's only lying there never takes over from one that works, or it would let go of whatever is held on it.
        // It may once the one in charge has gone quiet (switched off); one that went quiet with a button held gets longer,
        // because some controllers only report when something changes.
        if (idle) return activeSilentMs > (activeIdle ? 3000 : 10000);
        // Another one has to be pressed, not just held: two held ones would keep swapping, and one lying on its stick would keep taking over.
        return pressed || activeSilentMs > (activeIdle ? 3000 : 10000);
    }

    /// <summary>The device instances that have to be hidden and restarted: only the ones that aren't hidden yet, or all of them when hiding was off.</summary>
    public static List<string> ToHide(IEnumerable<string> present, IEnumerable<string> hidden, bool hidingOn)
    {
        var known = new HashSet<string>(hidden, StringComparer.OrdinalIgnoreCase);
        return present.Distinct(StringComparer.OrdinalIgnoreCase).Where(id => !hidingOn || !known.Contains(id)).ToList();
    }
}
