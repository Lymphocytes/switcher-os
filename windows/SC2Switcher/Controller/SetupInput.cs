namespace SC2Switcher.Controller;

/// <summary>What the controller setup screen makes of what it reads. Nothing here touches a device, so it has tests.</summary>
internal sealed class SetupInput
{
    string _key = ""; string? _button; long _since;

    /// <summary>
    /// The input to save for this step, or null to keep waiting. Many triggers also press a button, often before they have moved far:
    /// a trigger step waits for the travel, until the trigger is let go or 0.7 seconds have gone by.
    /// </summary>
    public string? Take(string key, string? button, string? axis, long now)
    {
        if (key != _key) { _key = key; _button = null; }
        if (key is not ("LT" or "RT")) return button ?? axis;
        if (axis != null) return axis;
        if (_button == null) { _button = button; _since = now; return null; }
        return button == null || now - _since >= 700 ? _button : null;
    }

    /// <summary>What's kept for the model: the buttons just set up, with the dead zones and ranges ("dz.LS", "range.LX") that a fix gave it.</summary>
    public static Dictionary<string, string> Saved(Dictionary<string, string> setUp, Dictionary<string, string>? before)
    {
        var m = new Dictionary<string, string>(setUp);
        foreach (var (k, v) in before ?? new()) if (k.Contains('.')) m[k] = v;
        return m;
    }
}
