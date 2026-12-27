namespace SC2Switcher.Shell;

/// <summary>
/// Bluetooth devices that share a name. Two controllers of the same kind are two devices; a headset that shows once as
/// normal and once as low-energy Bluetooth is one.
/// </summary>
internal static class SameNameRule
{
    static bool LowEnergy(string id) => id.StartsWith("BluetoothLE", StringComparison.OrdinalIgnoreCase);
    /// <summary>The device's own address: the last part of its Windows id.</summary>
    static string Address(string id) => id[(id.LastIndexOf('-') + 1)..].ToLowerInvariant();

    public static bool OneDevice(string idA, string idB) => LowEnergy(idA) != LowEnergy(idB) || Address(idA) == Address(idB);

    /// <summary>Leaves each device once, the better id of a pair (better comes first), and numbers the ones that share a name.</summary>
    public static List<(T Dev, string Name)> Sort<T>(IEnumerable<T> all, Func<T, string> id, Func<T, string> name, Func<T, bool> better)
    {
        var list = new List<(T, string)>();
        foreach (var g in all.GroupBy(name))
        {
            var kept = new List<T>();
            foreach (var d in g.OrderByDescending(better)) if (!kept.Any(k => OneDevice(id(k), id(d)))) kept.Add(d);
            int n = 0;
            foreach (var d in kept.OrderBy(d => Address(id(d)), StringComparer.Ordinal)) list.Add((d, ++n == 1 ? g.Key : $"{g.Key} ({n})")); // the same number every time
        }
        return list;
    }
}
