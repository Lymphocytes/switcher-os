using System.Text;
using SC2Switcher.Controller;

namespace SC2Switcher;

/// <summary>
/// Test hook: drop a script into Documents\SwitcherOS\sim\cmd.txt and it is played as controller input
/// (the real controller is ignored while it runs). Output goes to sim\log.txt. Only in a build with -p:TestHook=true, and only if that folder exists.
/// Script lines: press A | hold Steam 900 | stick 0 32767 600 | rstick 0 -20000 300 | wait 400 | dump label
/// Button names are TritonButtons names (A B X Y LB RB Start Back QAM Steam DpadUp DpadDown DpadLeft DpadRight ...).
/// </summary>
internal sealed class Simulator
{
    public static Func<string> Dump = () => "";
    public static volatile bool Running;
    /// <summary>On by default while a script runs: launching apps, games or links is logged and skipped, so tests never open anything.
    /// A script can turn it off with "safe off".</summary>
    public static volatile bool Safe = true;
    public static bool Blocks(string what)
    {
        if (!Running || !Safe) return false;
        Program.Trace("sim: skipped launch " + what);
        return true;
    }
    readonly Engine _engine;
    readonly string _dir;

    public Simulator(Engine engine)
    {
        _engine = engine;
        _dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "SwitcherOS", "sim");
        if (!Directory.Exists(_dir)) return;
        new Thread(Loop) { IsBackground = true, Name = "sim" }.Start();
    }

    void Loop()
    {
        var cmd = Path.Combine(_dir, "cmd.txt");
        while (true)
        {
            Thread.Sleep(150);
            if (!File.Exists(cmd)) continue;
            string[] lines;
            try { lines = File.ReadAllLines(cmd); File.Delete(cmd); } catch { continue; }
            var log = new StringBuilder();
            Running = true;
            try { Run(lines, log); }
            catch (Exception e) { log.AppendLine("ERROR " + e); }
            finally { Running = false; }
            try { File.WriteAllText(Path.Combine(_dir, "log.txt"), log.ToString()); } catch { }
        }
    }

    TritonState _s;

    void Feed(int ms)
    {
        long end = Environment.TickCount64 + ms;
        do { _engine.SimState(_s); Thread.Sleep(8); } while (Environment.TickCount64 < end);
    }

    static TritonButtons B(string n) => (TritonButtons)Enum.Parse(typeof(TritonButtons), n, true);

    void Run(string[] lines, StringBuilder log)
    {
        _s = default;
        Safe = true;
        Feed(100);
        foreach (var raw in lines)
        {
            var p = raw.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (p.Length == 0 || p[0].StartsWith('#')) continue;
            log.AppendLine("> " + raw.Trim());
            switch (p[0].ToLowerInvariant())
            {
                case "press":
                    _s.Buttons |= B(p[1]); Feed(90); _s.Buttons &= ~B(p[1]); Feed(140); break;
                case "hold":
                    _s.Buttons |= B(p[1]); Feed(int.Parse(p[2])); _s.Buttons &= ~B(p[1]); Feed(140); break;
                case "stick":
                    _s.LeftX = short.Parse(p[1]); _s.LeftY = short.Parse(p[2]); Feed(int.Parse(p[3])); _s.LeftX = 0; _s.LeftY = 0; Feed(100); break;
                case "rstick":
                    _s.RightX = short.Parse(p[1]); _s.RightY = short.Parse(p[2]); Feed(int.Parse(p[3])); _s.RightX = 0; _s.RightY = 0; Feed(100); break;
                case "safe":
                    Safe = p.Length < 2 || p[1] != "off"; break;
                case "launch": // launch <target>[|arguments]: the same call Home's tiles make
                case "desktop-mode": // leave game mode, as Power > Switch to Windows desktop does
                {
                    var a = raw.Trim()[p[0].Length..].Trim().Split('|', 2);
                    var ready = new ManualResetEventSlim();
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    Safe = false;
                    _engine.Ui.Post(_ =>
                    {
                        try { if (p[0] == "launch") SC2Switcher.Shell.ShellMode.Launch(a[0], a.Length > 1 ? a[1] : ""); else SC2Switcher.Shell.ShellMode.SetEnabled?.Invoke(false); }
                        catch (Exception e) { log.AppendLine("ERROR " + e.Message); }
                        ready.Set();
                    }, null);
                    log.AppendLine(ready.Wait(40000) ? $"done in {sw.ElapsedMilliseconds} ms" : "TIMEOUT");
                    Safe = true;
                    break;
                }
                case "wait":
                    Feed(int.Parse(p[1])); break;
                case "speed": // drawing time since the last "speed", and memory
                {
                    using var me = System.Diagnostics.Process.GetCurrentProcess();
                    var (n, t, w) = (SC2Switcher.UI.Motion.Frames, SC2Switcher.UI.Motion.Total, SC2Switcher.UI.Motion.Worst);
                    SC2Switcher.UI.Motion.Frames = 0; SC2Switcher.UI.Motion.Total = SC2Switcher.UI.Motion.Worst = 0;
                    log.AppendLine($"== speed {string.Join(' ', p.Skip(1))}: {n} frames, {t / Math.Max(1, n):0.0} ms each, worst {w:0.0} ms; memory {me.PrivateMemorySize64 >> 20} MB private, {me.WorkingSet64 >> 20} MB in use, cpu {me.TotalProcessorTime.TotalSeconds:0.0} s, {me.HandleCount} handles");
                    break;
                }
                case "shot": // what's on the screen, to sim\\<name>.jpg
                {
                    var b = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
                    using var bmp = new System.Drawing.Bitmap(b.Width, b.Height);
                    using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(b.Location, System.Drawing.Point.Empty, b.Size);
                    bmp.Save(Path.Combine(_dir, p[1] + ".jpg"), System.Drawing.Imaging.ImageFormat.Jpeg);
                    break;
                }
                case "dump":
                    Feed(150);
                    string d = "";
                    var done = new ManualResetEventSlim();
                    _engine.Ui.Post(_ => { try { d = Dump(); } catch (Exception e) { d = "dump failed " + e.Message; } done.Set(); }, null);
                    done.Wait(2000);
                    log.AppendLine("== " + string.Join(' ', p.Skip(1)) + "\n" + d);
                    break;
            }
        }
    }
}
