using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using SC2Switcher.Shell.Settings;

namespace SC2Switcher.Shell;

/// <summary>
/// Instant replay: the last minutes of a game are always kept, and saved when you ask. AMD Software does the work where it's
/// installed, Windows' Game Bar on other PCs. AMD Software has no shortcut key to turn it on or off, but it comes with a small
/// program for commands (RSServCmd.exe), which tells its recorder what to do. The recorder keeps its settings in the registry.
/// </summary>
internal static class Replay
{
    const string Dvr = @"HKCU\Software\AMD\DVR", DvrFirst = @"HKLM\Software\AMD\DVR"; // the user's choice, and what AMD Software starts with
    const string GameDvr = @"HKCU\Software\Microsoft\Windows\CurrentVersion\GameDVR";
    static string Tool => Path.Combine(Path.GetDirectoryName(Capture.AmdExe)!, "RSServCmd.exe");

    public static bool Amd => Capture.HasAmd;
    public static string By => Amd ? "AMD Software" : "Xbox Game Bar";

    static int Amds(string name, int def) => Sys.RegInt(Dvr, name, Sys.RegInt(DvrFirst, name, def));

    public static bool On => Amd ? Amds("InstantReplayEnabled", 0) != 0 : Sys.RegBool(GameDvr, "HistoricalCaptureEnabled", false) && Sys.RegBool(GameDvr, "AppCaptureEnabled", true);
    public static int Seconds => Math.Clamp(Amd ? Amds("InstantReplayDuration", 60) : Sys.RegInt(GameDvr, "HistoricalBufferLength", 30), 1, 3600);

    /// <summary>Turns it on or off, and says if that worked. Takes up to a few seconds: not for the interface thread.</summary>
    public static bool Set(bool on)
    {
        if (On == on) return true;
        try
        {
            if (!Amd)
            {
                if (on) { Sys.RegSetBool(GameDvr, "AppCaptureEnabled", true); Sys.RegSetBool(@"HKCU\System\GameConfigStore", "GameDVR_Enabled", true); }
                Sys.RegSetBool(GameDvr, "HistoricalCaptureEnabled", on);
                return true;
            }
            // The recorder flips it and writes down that it did. Where that note doesn't change, it's written here: the recorder watches it.
            if (Command("toggle_ir")) for (int i = 0; i < 20 && On != on; i++) Thread.Sleep(100);
            if (On != on) { Program.Trace("replay: AMD's recorder didn't note the change, writing it"); Sys.RegSetBool(Dvr, "InstantReplayEnabled", on); }
            return RecorderRuns;
        }
        catch (Exception e) { Program.Trace("replay: " + e.Message); return false; }
    }

    public static void SetSeconds(int s)
    {
        try
        {
            if (Amd) Sys.RegSet(Dvr, "InstantReplayDuration", s);
            else { Sys.RegSet(GameDvr, "HistoricalBufferLength", s); Sys.RegSet(GameDvr, "HistoricalBufferLengthUnit", 1); }
        }
        catch (Exception e) { Program.Trace("replay length: " + e.Message); }
    }

    /// <summary>A recorder that's already keeping the last minutes starts again with the new length.</summary>
    public static void Restart() { if (Amd && On) { Set(false); Set(true); } }

    static bool Command(string what)
    {
        if (!File.Exists(Tool)) return false;
        try
        {
            // It ends with 1 also when the command went through, so what it answers says nothing.
            using var p = Process.Start(new ProcessStartInfo(Tool, what) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(Tool)! });
            return p != null && p.WaitForExit(5000);
        }
        catch (Exception e) { Program.Trace("replay command " + what + ": " + e.Message); return false; }
    }

    static bool RecorderRuns
    {
        get
        {
            var all = Process.GetProcessesByName("AMDRSServ"); foreach (var p in all) p.Dispose();
            return all.Length > 0;
        }
    }

    /// <summary>
    /// How long the recording that's running now has been going, or null when there's none, or when that can't be told. AMD's recorder
    /// shares it with AMD Software's own window: the first byte is 1 while it records, and the seconds are at 12.
    /// </summary>
    public static int? Recording()
    {
        if (!Amd) return null;
        try
        {
            using var map = MemoryMappedFile.OpenExisting("70c6e001-f46b-42a1-a379-4ef61aad863a", MemoryMappedFileRights.Read);
            using var v = map.CreateViewAccessor(0, 64, MemoryMappedFileAccess.Read);
            int s = v.ReadInt32(12);
            return v.ReadByte(0) == 1 && s is >= 0 and < 86400 ? s : null;
        }
        catch { return null; }
    }

    static long _askedAt = -5000; static bool _rec;
    /// <summary>Whether a recording runs, for what's drawn many times a second: asked at most once a second.</summary>
    public static bool IsRecording
    {
        get { long t = Environment.TickCount64; if (t - _askedAt >= 1000) { _askedAt = t; _rec = Recording() != null; } return _rec; }
    }

    static int _toggling;

    /// <summary>
    /// Starts or stops a recording and says which it was, so one never runs without you knowing. Where that can't be told, it says
    /// only what was sent. say is called on another thread.
    /// </summary>
    public static void Record(Config c, Action<string> say) => Task.Run(() =>
    {
        if (Interlocked.Exchange(ref _toggling, 1) == 1) return; // a second press right away would undo the first
        try
        {
            bool was = Recording() != null, now = was;
            Program.Trace("recording: " + (was ? "stop" : Amd ? "start" : "start or stop") + " sent to " + By);
            Capture.ToggleRecording(c);
            for (long until = Environment.TickCount64 + 4000; Amd && now == was && Environment.TickCount64 < until; now = Recording() != null) Thread.Sleep(200);
            say(ReplayRule.Recorded(was, now, By, c.CaptureButton));
        }
        catch (Exception e) { Program.Trace("recording: " + e.Message); say("The recording couldn't be started or stopped"); }
        finally { _toggling = 0; }
    });

    // ------------------------------------------------------------------ saving

    static int _saving;

    /// <summary>Saves the last minutes, and says when the clip is really there, or that none came. say is called on another thread.</summary>
    public static void Save(Config c, Action<string> say) => Task.Run(() =>
    {
        if (!On) { say("Instant Replay is off, so there's nothing to save"); return; }
        if (Interlocked.Exchange(ref _saving, 1) == 1) return;
        try
        {
            var before = Files().Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            say("Saving the " + ReplayRule.Last(Seconds));
            if (!Amd || !Command("save_ir")) Capture.ReplayKeys(c);
            say(WaitForNew(before, Patience) != null ? "Replay saved. It's in My clips" : $"No replay was saved. {By} only keeps them while you're in a game");
        }
        catch (Exception e) { Program.Trace("replay save: " + e.Message); say("The replay couldn't be saved"); }
        finally { _saving = 0; }
    });

    /// <summary>How long to wait for a clip, in milliseconds. A long one takes the disk a while.</summary>
    internal static int Patience = 20000;

    static string? WaitForNew(IReadOnlySet<string> before, int ms)
    {
        for (long until = Environment.TickCount64 + ms; Environment.TickCount64 < until; Thread.Sleep(400))
            if (ReplayRule.New(before, Files().Where(f => ReplayRule.IsFilm(f.Path)).Select(f => (f.Path, f.At))) is { } p) return p;
        return null;
    }

    // ------------------------------------------------------------------ the clips

    public sealed record Clip(string Path, DateTime At, long Size)
    {
        public bool Film => ReplayRule.IsFilm(Path);
        public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);
    }

    static readonly EnumerationOptions Deep = new() { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 4 };

    /// <summary>Where clips are put: the folder set in AMD Software, or the Game Bar's.</summary>
    public static string Folder
    {
        get
        {
            var vids = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            if (Amd) return Sys.RegStr(Dvr, "CaptureFileOutput") is { Length: > 0 } own && Directory.Exists(own) ? own : Path.Combine(vids, "Radeon ReLive");
            return Path.Combine(vids, "Captures");
        }
    }

    /// <summary>Every clip and screenshot, the newest first.</summary>
    public static List<Clip> Files()
    {
        try
        {
            var dir = new DirectoryInfo(Folder);
            if (!dir.Exists) return new();
            return dir.EnumerateFiles("*", Deep).Where(f => ReplayRule.IsCapture(f.Name)).Select(f => new Clip(f.FullName, f.LastWriteTime, f.Length)).OrderByDescending(f => f.At).ToList();
        }
        catch { return new(); }
    }
}
