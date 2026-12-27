using SwitcherOS.Updating;

static class TriesTests
{
    public static void Waits()
    {
        var f = Path.Combine(Directory.CreateTempSubdirectory("tries").FullName, "tried.txt"); var v = new Version(2, 1, 0); var t = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var a = new Tries(f);
        Check.Is("the first time at once", a.Due(v, t));
        a.Note(v, t); a = new Tries(f);
        Check.Is("remembered after a restart: not again for 6 hours", a.Count(v) == 1 && !a.Due(v, t.AddHours(5)) && a.Due(v, t.AddHours(6)));
        a.Note(v, t); Check.Is("then a day", !a.Due(v, t.AddHours(23)) && a.Due(v, t.AddDays(1)));
        a.Note(v, t); a.Note(v, t); Check.Is("then a week each time", !a.Due(v, t.AddDays(6)) && a.Due(v, t.AddDays(7)));
        Check.Is("a newer version starts afresh", a.Due(new Version(2, 1, 1), t));
        Check.Is("a clock that was set back doesn't block it", a.Due(v, t.AddDays(-30)));
        File.WriteAllText(f, "x|y"); Check.Is("an unreadable note counts as none", new Tries(f).Due(v, t));
    }
}
