using System.IO.Compression;
using SwitcherOS.Updating;

static class FileSwapTests
{
    static string Fresh(params (string name, string text)[] files)
    {
        var d = Directory.CreateTempSubdirectory("swap").FullName;
        foreach (var (n, t) in files) { var f = Path.Combine(d, n); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, t); }
        return d;
    }
    static ZipArchive Zip(params (string name, string text)[] files)
    {
        var m = new MemoryStream();
        using (var z = new ZipArchive(m, ZipArchiveMode.Create, true)) foreach (var (n, t) in files) { using var w = new StreamWriter(z.CreateEntry(n).Open()); w.Write(t); }
        return new ZipArchive(m, ZipArchiveMode.Read);
    }
    static string All(string d) => string.Join(" ", Directory.GetFiles(d, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(f => Path.GetRelativePath(d, f).Replace('\\', '/') + "=" + File.ReadAllText(f)));
    static readonly (string, string)[] Old = { ("app/a", "1"), ("app/b", "1"), ("app/mine", "x"), ("log", "l") };

    public static void Works()
    {
        var d = Fresh(Old); var s = new FileSwap(d, _ => { });
        int n = s.Put(Zip(("app/a", "2"), ("app/b", "2"), ("app/new", "2")));
        Check.Is("every new file is counted", n == 3);
        Check.Is("the replaced files are kept aside", All(s.Replaced) == "app/a=1 app/b=1");
        s.Forget();
        Check.Is("the new files are in place, other files untouched, nothing left over", All(d) == "app/a=2 app/b=2 app/mine=x app/new=2 log=l");
    }

    public static void OneFileCantBePlaced()
    {
        // a folder where the third file has to go: it can't be replaced
        var d = Fresh(Old); Directory.CreateDirectory(Path.Combine(d, "app/c/full")); var before = All(d);
        var s = new FileSwap(d, _ => { }) { Tries = 1 }; string said = "";
        try { s.Put(Zip(("app/a", "2"), ("app/new", "2"), ("app/c", "2"), ("app/b", "2"))); } catch (IOException e) { said = e.Message; }
        Check.Is("a file that can't be placed: every old file is back and the new ones are gone", All(d) == before);
        Check.Is("and it says so", said.EndsWith("The version that was there is back in place."));
    }

    public static void DamagedSetup()
    {
        var m = new MemoryStream();
        using (var z = new ZipArchive(m, ZipArchiveMode.Create, true)) foreach (var n in new[] { "app/a", "app/b" }) { using var w = new StreamWriter(z.CreateEntry(n).Open()); w.Write(string.Concat(Enumerable.Range(0, 5000))); }
        var bytes = m.ToArray(); for (int i = bytes.Length / 2 + 200; i < bytes.Length / 2 + 2200; i++) bytes[i] = 0xff;
        var d = Fresh(Old); var before = All(d); bool threw = false;
        try { new FileSwap(d, _ => { }).Put(new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read)); } catch { threw = true; }
        Check.Is("a setup that can't be unpacked changes nothing", threw && All(d) == before);
    }

    public static void PowerCut()
    {
        // as it is on the disk when the power goes after the first file
        var d = Fresh(("app/a", "2"), ("app/b", "1"), ("update.old/app/a", "1"), ("update.new/app/b", "2"), ("update.half", "")); var log = "";
        var s = new FileSwap(d, m => log += m) { Tries = 1 };
        s.Recover();
        Check.Is("after a power cut the old file goes back", File.ReadAllText(Path.Combine(d, "app/a")) == "1" && !File.Exists(Path.Combine(d, "update.half")) && log.Contains("is back"));
        s.Put(Zip(("app/a", "3"), ("app/b", "3"))); s.Forget();
        Check.Is("and the next update goes in whole", All(d) == "app/a=3 app/b=3");
    }

    public static void StillHeld()
    {
        // the old file can't go back (a folder is in its way): the only copy of it must survive the next try
        var d = Fresh(("app/a/x", "2"), ("update.old/app/a", "1"), ("update.half", "")); bool threw = false;
        try { new FileSwap(d, _ => { }) { Tries = 1 }.Put(Zip(("app/b", "3"))); } catch (IOException) { threw = true; }
        Check.Is("old files that can't go back are never thrown away", threw && File.ReadAllText(Path.Combine(d, "update.old/app/a")) == "1");
    }

    public static void Outside()
    {
        var d = Fresh(Old); new FileSwap(d, _ => { }).Put(Zip(("../outside", "2"), ("app/a", "2")));
        Check.Is("a name that leads out of the folder is left out", !File.Exists(Path.Combine(d, "../outside")) && !File.Exists(Path.Combine(d, "outside")));
    }

    public static void Room()
    {
        var s = new FileSwap(Fresh(), _ => { });
        Check.Is("enough space", s.NoRoom(100L << 20, 301L << 20) == null);
        Check.Is("too little space is said with numbers", s.NoRoom(100L << 20, 299L << 20) == "Not enough free space: 300 MB is needed and 299 MB is free. Nothing was changed.");
    }
}
