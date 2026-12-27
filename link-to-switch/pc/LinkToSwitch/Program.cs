using System.Runtime.InteropServices;
using LinkToSwitch.UI;

namespace LinkToSwitch;

internal static class Program
{
    public static string Folder = "";
    /// <summary>The folder and address this was started with, for starting it again.</summary>
    public static string[] Args = Array.Empty<string>();
    static readonly object LogLock = new();
    /// <summary>A short log of what went wrong, without anything private in it (no names, numbers or texts).</summary>
    public static void Log(string s)
    {
        lock (LogLock) try
        {
            var f = Path.Combine(Folder, "log.txt");
            if (File.Exists(f) && new FileInfo(f).Length > 500_000) File.Move(f, f + ".old", true);
            File.AppendAllText(f, $"{DateTime.Now:MM-dd HH:mm:ss} {s}\n");
        } catch { }
    }

    static SynchronizationContext? _ui;
    /// <summary>Runs something on the interface thread, soon.</summary>
    public static void Ui(Action a) => _ui?.Post(_ => { try { a(); } catch (Exception e) { Log("ui: " + e); } }, null);

    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);

    [STAThread]
    static int Main(string[] args)
    {
        string? Arg(string n) { int i = Array.IndexOf(args, n); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        Folder = Arg("--folder") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LinkToSwitch");
        Directory.CreateDirectory(Folder);
        int rp = Array.IndexOf(args, "--replace"); if (rp >= 0) return args.Length > rp + 3 && int.TryParse(args[rp + 2], out int old) ? Updater.Replace(args[rp + 1], old, args[rp + 3] == "show", args[(rp + 4)..]) : 1;
        Args = new[] { "--folder", "--address", "--port" }.Where(n => Arg(n) != null).SelectMany(n => new[] { n, Arg(n)! }).ToArray();
        if (args.Contains("--allow-network")) return Firewall.AllowNow() ? 0 : 1;
        if (args is ["--hands", var pipe, var parent]) return Hands.Serve(pipe, parent);
        if (args.Contains("--check")) return SelfCheck.Run(Arg("--check"));

        // One at a time: starting it again brings up the one that's running.
        bool background = args.Contains("--background");
        var id = "LinkToSwitch." + (uint)Folder.ToLowerInvariant().Aggregate(17, (h, c) => h * 31 + c);
        using var one = new Mutex(true, id, out bool first);
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, id + ".show");
        if (!first) { if (!background) { try { AllowSetForegroundWindow(-1); } catch { } show.Set(); } return 0; }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Log("screen: " + e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log("crash: " + e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) => { e.SetObserved(); };
        Settings.Load();
        if (Arg("--address") is { } at && System.Net.IPAddress.TryParse(at, out var only)) LinkCore.Addresses.Only = only;
        using var anchor = new Control(); anchor.CreateControl();
        _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(_ui);
        Looks.Pick();

        try { Hub.Start(int.TryParse(Arg("--port"), out var p) ? p : LinkCore.LinkHost.DefaultPort); }
        catch (System.Net.Sockets.SocketException e)
        {
            Log("port: " + e.Message);
            if (!background) MessageBox.Show("Another program is using the connection that Link to Switch needs. Close it, or restart the PC, and try again.", "Link to Switch");
            return 1;
        }
        MenuServer.Start(); Updater.Start();
        using var tray = new Tray();
        var main = new MainForm();
        Tray.Main = main;
        new Thread(() => { while (true) { show.WaitOne(); Ui(main.Bring); } }) { IsBackground = true }.Start();
        if (background) _ = main.Handle; else main.Bring(); // what's copied on the PC is noticed through this window, also while it stays closed
        Application.Run();
        Hub.Stop();
        return 0;
    }
}

/// <summary>Which look is on: Switcher OS's own when it's there, or one the person picked.</summary>
internal static class Looks
{
    public static readonly string[] Wire = { "main", "green", "midnight", "slate", "red" };
    public static string WireName => Wire[Math.Max(0, Array.FindIndex(Theme.Looks, x => x.Id == Theme.L.Id))];
    /// <summary>The look's colours for the phone, when it isn't one of the usual ones.</summary>
    public static string WireColors
    {
        get
        {
            var l = Theme.L; if (l.Base == null) return "";
            var hue = l.Hues[(int)Hue.Blue]; static string X(Color c) => $"{c.R:x2}{c.G:x2}{c.B:x2}";
            return string.Join(",", new[] { l.Ink, l.Panel, l.Tile, l.Mist, l.Go, l.GoDeep, hue.Plate, hue.Knob, l.Edge }.Select(X)) + "," + l.Corner.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
    public static void Pick()
    {
        var was = Theme.L;
        if (Settings.Now.Look.Length == 0) Theme.Follow(); else Theme.Apply(Settings.Now.Look, "");
        if (!ReferenceEquals(was, Theme.L)) { Hub.TellLook(); Hub.Touch(); }
    }
    public static void Choose(string id) { Settings.Now.Look = id; Settings.Save(); if (id.Length == 0) { Theme.Forget(); if (!Theme.Follow()) Theme.Apply("Switcher", ""); } else Theme.Apply(id, ""); Hub.TellLook(); }
}

/// <summary>The icon next to the clock.</summary>
internal sealed class Tray : IDisposable
{
    public static MainForm? Main;
    readonly NotifyIcon _i; readonly System.Windows.Forms.Timer _follow = new() { Interval = 1500 }; // the look, also while the window is closed
    public Tray()
    {
        _i = new NotifyIcon { Icon = Theme.AppIcon(), Text = "Link to Switch", Visible = true, ContextMenuStrip = new ContextMenuStrip() };
        _i.ContextMenuStrip.Items.Add("Open Link to Switch", null, (_, _) => Main?.Bring());
        _i.ContextMenuStrip.Items.Add("Add a phone", null, (_, _) => { Main?.Bring(); Main?.Pair(); });
        _i.ContextMenuStrip.Items.Add("-");
        _i.ContextMenuStrip.Items.Add("Close completely", null, (_, _) => Application.Exit());
        _i.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) Main?.Bring(); };
        Hub.Changed += Say; Say(); _follow.Tick += (_, _) => { Looks.Pick(); Rest(); }; _follow.Start();
    }
    long _used = Environment.TickCount64;
    /// <summary>With no phone paired and nothing open, there's nothing to wait for. The menu starts it again.</summary>
    void Rest()
    {
        if (Hub.Phones.Count > 0 || Main is not { Visible: false } || MenuTalk.Open > 0 || Hub.Host.Pairing.Open || Startup.On) { _used = Environment.TickCount64; return; }
        if (Environment.TickCount64 - _used > 120_000) { Program.Log("no phone, closing"); Application.Exit(); }
    }
    void Say() { var p = Hub.Phone; var t = p is { On: true } ? p.Device.Name + (p.Battery >= 0 ? $", {p.Battery}%" : "") : "No phone linked right now"; t = "Link to Switch\n" + t; _i.Text = t.Length > 120 ? t[..120] : t; }
    public void Dispose() { _follow.Dispose(); _i.Visible = false; _i.Dispose(); }
}
