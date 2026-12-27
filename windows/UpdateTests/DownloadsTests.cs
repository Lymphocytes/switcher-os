using SwitcherOS.Updating;

static class DownloadsTests
{
    static string Folder(params string[] files)
    {
        var d = Path.Combine(Directory.CreateTempSubdirectory("dl").FullName, "SwitcherOS", "updates"); Directory.CreateDirectory(d);
        foreach (var f in files) File.WriteAllText(Path.Combine(d, f), "x");
        return d;
    }
    static string Names(string d) => string.Join(" ", Directory.GetFiles(d).Select(Path.GetFileName).Order(StringComparer.Ordinal));

    public static void Clear()
    {
        var d = Folder("SwitcherOS-Setup-2.0.1.exe", "SwitcherOS-Setup-2.1.0.exe", "SwitcherOS-Setup-2.1.0.exe.part", "mine.exe");
        Downloads.Clear(d, Path.Combine(d, "SwitcherOS-Setup-2.1.0.exe"));
        Check.Is("old and unfinished downloads go, the one still needed and other files stay", Names(d) == "SwitcherOS-Setup-2.1.0.exe mine.exe");
        Downloads.Clear(Path.Combine(d, "none"));
        Check.Is("a folder that isn't there is fine", !Directory.Exists(Path.Combine(d, "none")));
    }

    public static void Leave()
    {
        var d = Folder("SwitcherOS-Setup-2.0.1.exe"); Downloads.Leave(d);
        Check.Is("the old folder goes with its last download", !Directory.Exists(Path.GetDirectoryName(d)));
        d = Folder("SwitcherOS-Setup-2.0.1.exe", "notes.txt"); Downloads.Leave(d);
        Check.Is("but not when something else is in it", Names(d) == "notes.txt");
    }

    public static void Link()
    {
        var real = Folder("SwitcherOS-Setup-2.0.1.exe"); var top = Directory.CreateTempSubdirectory("dl").FullName;
        Directory.CreateSymbolicLink(Path.Combine(top, "updates"), real); Directory.CreateSymbolicLink(Path.Combine(top, "SwitcherOS"), Path.GetDirectoryName(real)!);
        Downloads.Leave(Path.Combine(top, "updates")); Downloads.Leave(Path.Combine(top, "SwitcherOS", "updates"));
        Check.Is("a link to another place is not followed", Names(real) == "SwitcherOS-Setup-2.0.1.exe");
    }
}
