using System.Text;
using Microsoft.Win32;

namespace SC2Switcher.Shell.Perf;

/// <summary>
/// The level and corner of Steam's own performance monitor. Steam only reads its settings file when it starts and writes it when
/// it closes, so a choice made while it runs is kept here and put in the file once Steam has closed.
/// </summary>
internal static class SteamDisplay
{
    public static readonly (string Name, string Sub)[] Levels =
    {
        ("Off", "Nothing on screen"),
        ("FPS only", "One number"),
        ("FPS details", "Frame rate with its lowest and highest"),
        ("FPS, processor, graphics", "Adds how busy both are"),
        ("Full details", "Everything Steam can show, with memory"),
    };
    /// <summary>In the order of Steam's own numbers, which start at 1.</summary>
    public static readonly string[] Places = { "Top left", "Top right", "Bottom right", "Bottom left", "Top middle", "Bottom middle" };
    const string Section = "system", Corner = "InGameOverlayShowFPSCorner", Detail = "InGameOverlayShowFPSDetailLevel";

    static Config? _c; static readonly object _lock = new();
    static int _gone; static volatile bool _busy;
    static (string File, DateTime At, int Level, int Place) _seen;

    public static bool Installed => SteamScreen.Installed && SettingsFile() != null;
    /// <summary>What was picked, also when Steam doesn't know it yet.</summary>
    public static int Level => _c?.SteamDisplayLevel ?? Now().Level;
    public static int Place => _c?.SteamDisplayPlace ?? Now().Place;
    /// <summary>A choice is waiting for Steam to close.</summary>
    public static bool Waiting => _c is { } c && (c.SteamDisplayLevel != null || c.SteamDisplayPlace != null);
    public static bool GameRunning => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "RunningAppID", 0) is int n && n != 0;
    public static string Summary => Levels[Level].Name + (Level > 0 ? ", " + Places[Place].ToLowerInvariant() : "") + (Waiting ? ". Shows after Steam restarts" : "");

    public static void Start(Config c) => _c = c;
    public static void SetLevel(int level) => Pick(level, Place);
    public static void SetPlace(int place) => Pick(Level, place);

    static void Pick(int level, int place)
    {
        if (_c == null) return;
        var now = Now();
        bool same = now.Level == level && (level == 0 || now.Place == place);
        _c.SteamDisplayLevel = same ? null : level; _c.SteamDisplayPlace = same ? null : place;
        _c.Save(); _gone = 0;
    }

    /// <summary>Once a second: puts a waiting choice in Steam's file when Steam isn't running.</summary>
    public static void Tick()
    {
        if (!Waiting || _busy) return;
        if (SteamRunning()) { _gone = 0; return; }
        if (++_gone < 2) return; // surely closed, and done writing its settings
        _gone = 0; _busy = true;
        Task.Run(() => { try { Apply(); } finally { _busy = false; } });
    }

    /// <summary>Closes Steam, puts the choice in its file and starts it again, out of sight. Not while a Steam game runs.</summary>
    public static void RestartSteam(Action<string> say)
    {
        if (_busy) return;
        if (GameRunning) { say("Close your Steam game first"); return; }
        if (SteamScreen.SteamExe is not { } exe) return;
        _busy = true; say("Restarting Steam");
        Task.Run(() =>
        {
            string done;
            try
            {
                if (SteamRunning()) ShellMode.LaunchAs(exe, "-shutdown");
                long until = Environment.TickCount64 + 60_000;
                while (SteamRunning() && Environment.TickCount64 < until) Thread.Sleep(500);
                if (SteamRunning()) done = "Steam didn't close. Your choice waits until it does";
                else
                {
                    Thread.Sleep(1000);
                    done = Apply() ? "Steam's performance overlay is set" : "Couldn't change Steam's settings";
                    ShellMode.LaunchAs(exe, "-silent");
                }
            }
            catch (Exception e) { Program.Trace("steam display: " + e.Message); done = "Couldn't change Steam's settings"; }
            finally { _busy = false; }
            say(done);
        });
    }

    static bool SteamRunning() { var l = System.Diagnostics.Process.GetProcessesByName("steam"); foreach (var p in l) p.Dispose(); return l.Length > 0; }

    static string? SettingsFile() => SteamScreen.UserDir() is { } d && Path.Combine(d, "config", "localconfig.vdf") is var f && File.Exists(f) ? f : null;

    static (int Level, int Place) Now()
    {
        try
        {
            if (SettingsFile() is not { } f) return (0, 0);
            var at = File.GetLastWriteTimeUtc(f);
            lock (_lock)
            {
                if (_seen.File == f && _seen.At == at) return (_seen.Level, _seen.Place);
                using var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); using var r = new StreamReader(s, Encoding.Latin1);
                var text = r.ReadToEnd();
                int.TryParse(VdfEdit.Get(text, Section, Corner), out int corner); int.TryParse(VdfEdit.Get(text, Section, Detail), out int level);
                _seen = (f, at, corner is < 1 or > 6 ? 0 : Math.Clamp(level, 1, 4), Math.Clamp(corner - 1, 0, 5));
                return (_seen.Level, _seen.Place);
            }
        }
        catch { return (0, 0); }
    }

    /// <summary>Changes the two values and nothing else. The file as it was is kept beside it until that's done, and comes back if anything goes wrong.</summary>
    static bool Apply()
    {
        lock (_lock)
        {
            if (_c == null || !Waiting) return true;
            int level = Level, place = Place;
            if (SettingsFile() is not { } f) return false;
            var keep = f + ".before-switcher";
            try
            {
                // Latin-1 both ways: every byte of names in other alphabets comes back the same
                var was = File.ReadAllText(f, Encoding.Latin1);
                var values = new List<(string, string)> { (Corner, level == 0 ? "0" : (place + 1).ToString()) };
                if (level > 0) values.Add((Detail, level.ToString()));
                var text = VdfEdit.Set(was, Section, values.ToArray());
                if (SteamRunning()) return false; // started meanwhile: the choice waits on
                File.Copy(f, keep, true);
                try { File.WriteAllBytes(f, Encoding.Latin1.GetBytes(text)); if (File.ReadAllText(f, Encoding.Latin1) != text) throw new IOException("not written whole"); }
                catch { File.Copy(keep, f, true); throw; }
                try { File.Delete(keep); } catch { } // it holds sign-in tickets: no spare copies
                _c.SteamDisplayLevel = null; _c.SteamDisplayPlace = null; _c.Save();
                Program.Trace($"steam display: level {level}, corner {(level == 0 ? 0 : place + 1)}");
                return true;
            }
            catch (Exception e) { Program.Trace("steam display: " + e.Message); return false; }
        }
    }
}
