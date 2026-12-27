namespace SwitcherOS.Updating;

/// <summary>
/// Remembers when a version was last started and how often. An update that can't go in would otherwise close the switcher, fail and
/// come back every few minutes. Choosing Install yourself is always possible.
/// </summary>
public sealed class Tries
{
    readonly string _file;
    string _version = ""; int _count; DateTime _last;

    public Tries(string file)
    {
        _file = file;
        try
        {
            var p = File.ReadAllText(file).Split('|');
            if (p.Length == 3) { _count = int.Parse(p[1]); _last = new DateTime(long.Parse(p[2]), DateTimeKind.Utc); _version = p[0]; }
        }
        catch { }   // none yet, or unreadable: nothing was tried
    }

    public int Count(Version v) => v.ToString() == _version ? _count : 0;

    /// <summary>Whether it may start by itself: at once the first time, then after 6 hours, a day, and a week between all later ones.</summary>
    public bool Due(Version v, DateTime utcNow)
    {
        int n = Count(v);
        if (n == 0 || utcNow < _last) return true;   // before the last time: the clock was set back, so it says nothing
        return utcNow - _last >= (n == 1 ? TimeSpan.FromHours(6) : n == 2 ? TimeSpan.FromDays(1) : TimeSpan.FromDays(7));
    }

    public void Note(Version v, DateTime utcNow)
    {
        _count = Count(v) + 1; _version = v.ToString(); _last = utcNow;
        try { File.WriteAllText(_file, $"{_version}|{_count}|{_last.Ticks}"); } catch { }
    }
}
