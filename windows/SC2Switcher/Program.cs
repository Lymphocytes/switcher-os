using SC2Switcher.Controller;

namespace SC2Switcher;

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        // --restore: undo everything (unhide controller from Steam) without starting the app.
        if (args.Contains("--restore", StringComparer.OrdinalIgnoreCase))
        {
            var cfg = Config.Load();
            new SteamCutoff(cfg).Unhide();
            SC2Switcher.Shell.WindowsParts.PutBack();   // every part of Windows that game mode turned off
            SC2Switcher.Shell.ShellMode.RestoreTaskbar(); SC2Switcher.Native.PointerHider.Restore();
            return 0;
        }

        // --hub-test <file>: gather notifications, media, devices, weather, news and downloads once and write them out.
        int hti = Array.FindIndex(args, a => a.Equals("--hub-test", StringComparison.OrdinalIgnoreCase));
        if (hti >= 0 && hti + 1 < args.Length)
        {
            var sb = new System.Text.StringBuilder();
            var eng0 = new Engine(Config.Load(), new SynchronizationContext());
            SC2Switcher.Shell.Hub.Hub.Start(eng0);
            void T(string n, Action a) { var sw = System.Diagnostics.Stopwatch.StartNew(); try { a(); sb.AppendLine($"{n}: ok {sw.ElapsedMilliseconds} ms"); } catch (Exception e) { sb.AppendLine($"{n}: {e.GetType().Name} {e.Message}"); } }
            T("launchers", SC2Switcher.Shell.Hub.LauncherNews.Poll); T("launcher downloads", SC2Switcher.Shell.Hub.Downloads.Poll); T("notifs", SC2Switcher.Shell.Hub.Notifs.Poll); T("media", SC2Switcher.Shell.Hub.Media.Poll); T("devices", SC2Switcher.Shell.Hub.Devices.Poll);
            T("weather", SC2Switcher.Shell.Hub.Weather.Poll); T("ticker", SC2Switcher.Shell.Hub.Ticker.Poll); T("downloads", SC2Switcher.Shell.Hub.Downloads.Poll); T("phone", SC2Switcher.Shell.Hub.Phone.Poll);
            foreach (var l in SC2Switcher.UI.Launchers.All) sb.AppendLine($"  {l.Id}: {SC2Switcher.UI.Launchers.Games(l, 60000).Count} games, program {(l.Exe() != null ? "found" : "not found")}");
            foreach (var n in SC2Switcher.Shell.Hub.LauncherNews.List) sb.AppendLine($"  news {n.App} | {n.Title} | {n.Body}");
            foreach (var n in SC2Switcher.Shell.Hub.Notifs.All.Take(5)) sb.AppendLine($"  notif {n.App} | {n.Title} | {n.Body} | {n.At}");
            sb.AppendLine($"  media {SC2Switcher.Shell.Hub.Media.Current}");
            foreach (var d in SC2Switcher.Shell.Hub.Devices.List) sb.AppendLine($"  dev {d.Kind} | {d.Name} | {d.Detail}");
            sb.AppendLine($"  bt on {SC2Switcher.Shell.Hub.Devices.BluetoothOn}");
            sb.AppendLine($"  weather {SC2Switcher.Shell.Hub.Weather.Temp} {SC2Switcher.Shell.Hub.Weather.Conditions}");
            foreach (var n in SC2Switcher.Shell.Hub.Ticker.News.Take(3)) sb.AppendLine($"  news {n}");
            foreach (var d in SC2Switcher.Shell.Hub.Downloads.Active) sb.AppendLine($"  dl {d.Name} {d.Done}/{d.Total}");
            sb.AppendLine($"  phone installed {SC2Switcher.Shell.Hub.Phone.Installed} linked {SC2Switcher.Shell.Hub.Phone.Linked}");
            sb.AppendLine($"  music folder {SC2Switcher.Shell.Hub.Music.Folder} tracks {SC2Switcher.Shell.Hub.Music.Read()}");
            File.WriteAllText(args[hti + 1], sb.ToString());
            return 0;
        }

        // --steam-display <level 0-4> <place 0-5> <file>: sets Steam's performance monitor as the menu would, restarting Steam (changes no switcher setting).
        int sdi = Array.FindIndex(args, a => a.Equals("--steam-display", StringComparison.OrdinalIgnoreCase));
        if (sdi >= 0 && args.Length > sdi + 3)
        {
            Config.ReadOnly = true;
            using var to = new StreamWriter(args[sdi + 3]) { AutoFlush = true }; using var over = new ManualResetEventSlim();
            var c = Config.Load(); c.SteamDisplayLevel = c.SteamDisplayPlace = null; SC2Switcher.Shell.Perf.SteamDisplay.Start(c);
            to.WriteLine("was: " + SC2Switcher.Shell.Perf.SteamDisplay.Summary);
            SC2Switcher.Shell.Perf.SteamDisplay.SetLevel(int.Parse(args[sdi + 1])); SC2Switcher.Shell.Perf.SteamDisplay.SetPlace(int.Parse(args[sdi + 2]));
            to.WriteLine("picked: " + SC2Switcher.Shell.Perf.SteamDisplay.Summary);
            SC2Switcher.Shell.Perf.SteamDisplay.RestartSteam(t => { to.WriteLine(DateTime.Now.ToString("HH:mm:ss ") + t); if (t != "Restarting Steam") over.Set(); });
            over.Wait(90_000); Thread.Sleep(2000);
            to.WriteLine("now: " + SC2Switcher.Shell.Perf.SteamDisplay.Summary); to.WriteLine("done");
            return 0;
        }

        // --frames <process id> <seconds> <file>: what the performance overlay would show for a program, once a second (changes nothing).
        int fri = Array.FindIndex(args, a => a.Equals("--frames", StringComparison.OrdinalIgnoreCase));
        if (fri >= 0 && args.Length > fri + 3)
        {
            using var to = new StreamWriter(args[fri + 3]) { AutoFlush = true };
            for (int s = 0; s <= int.Parse(args[fri + 2]); s++) { to.WriteLine(SC2Switcher.Shell.Perf.PerfOverlay.Probe(int.Parse(args[fri + 1]))); Thread.Sleep(1000); }
            SC2Switcher.Shell.Perf.FrameTrace.StopNow(); to.WriteLine("done");
            return 0;
        }

        // --render <folder> [look,look,...]: draw every screen to pictures in each look (reads settings, changes nothing).
        int rsi = Array.FindIndex(args, a => a.Equals("--render", StringComparison.OrdinalIgnoreCase));
        if (args.Contains("--mouse")) SC2Switcher.UI.Kit.Keys = SC2Switcher.UI.Kit.Mouse = true;
        if (args.Contains("--keys")) SC2Switcher.UI.Kit.Keys = true;   // pictures with the keyboard guide instead of controller buttons
        if (rsi >= 0 && rsi + 1 < args.Length)
        {
            ApplicationConfiguration.Initialize();
            var cfg0 = Config.Load(); Config.ReadOnly = true;
            var eng = new Engine(cfg0, new WindowsFormsSynchronizationContext());
            SC2Switcher.Shell.Hub.Music.Init(eng.Config);
            SC2Switcher.Shell.Hub.Hub.ForPictures(eng);
            foreach (var poll in new Action[] { SC2Switcher.Shell.Hub.Notifs.Poll, SC2Switcher.Shell.Hub.Media.Poll, SC2Switcher.Shell.Hub.Devices.Poll, SC2Switcher.Shell.Hub.Weather.Poll, SC2Switcher.Shell.Hub.Ticker.Poll, SC2Switcher.Shell.Hub.Phone.Poll })
                try { poll(); } catch { }
            var looks = rsi + 2 < args.Length && !args[rsi + 2].StartsWith('-') ? args[rsi + 2].Split(',') : SC2Switcher.UI.Theme.Looks.Select(l => l.Id).ToArray();
            string only = args.FirstOrDefault(a => a.StartsWith("--only=")) is { } o ? o[7..] : "";
            foreach (var look in looks)
            {
                SC2Switcher.UI.Theme.Apply(look, "");
                var dir = Path.Combine(args[rsi + 1], look); Directory.CreateDirectory(dir);
                void Try(string name, Action a)
                {
                    if (only.Length > 0 && !only.Split(',').Contains(name)) return;
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    try { a(); Console.WriteLine($"{look} {name}: {sw.ElapsedMilliseconds} ms"); } catch (Exception e) { Console.WriteLine($"{look} {name}: FAILED {e}"); }
                }
                SC2Switcher.Shell.ShellMode.SteamPanel ??= new SC2Switcher.Shell.SteamScreen(eng);
                Try("steam", () => SC2Switcher.Shell.ShellMode.SteamPanel.Render(dir));
                Try("launchers", () => { foreach (var l in SC2Switcher.UI.Launchers.All) if (l.Id != "Steam" && SC2Switcher.UI.Launchers.Games(l).Count > 0) SC2Switcher.UI.Launchers.Panel(l.Id)?.Render(dir); });
                Try("home", () => { using var home = new SC2Switcher.Shell.HomeScreen(eng, () => { }, () => { }, () => { }, () => { }, () => { }, () => { }, () => { }, () => { }, () => { }, () => { }); home.RenderPreview(dir); });
                Try("layout", () => SC2Switcher.UI.Layouts.Render?.Invoke(eng, dir));
                Try("themes", () => { using var tp = new SC2Switcher.Shell.ThemePicker(eng); tp.Render(Path.Combine(dir, "themes.png")); });
                Try("menu", () => { using var menu = new SC2Switcher.UI.OverlayMenu(eng, () => { }, () => { }, () => { }); menu.RenderAll(dir); });
                Try("mode", () => { using var mp = new SC2Switcher.Shell.ModePopup(eng); mp.Render(Path.Combine(dir, "mode-popup.png")); });
                Try("replay", () => { SC2Switcher.UI.ReplayMenu.Render(eng, dir); SC2Switcher.UI.ClipsScreen.Render(eng, dir); });
                Try("recent", () => { using var tm = new SC2Switcher.UI.TaskManagerScreen(eng); tm.RenderPreview(Path.Combine(dir, "recent-apps.png")); });
                Try("apps", () => { using var ap = new SC2Switcher.Shell.AppsScreen(eng, () => { }); ap.Render(Path.Combine(dir, "all-apps.png")); });
                Try("library", () => { using var lf = new SC2Switcher.UI.LibraryForm(eng, () => { }); lf.Render(Path.Combine(dir, "all-games.png")); });
                Try("keyboard", () =>
                {
                    using var bmp = new Bitmap(1920, 1080); using var g = Graphics.FromImage(bmp); g.Clear(Color.DimGray); SC2Switcher.UI.Theme.Setup(g);
                    var kb = new SC2Switcher.Shell.OnScreenKeyboard(() => { }) { Live = true };
                    kb.Open("Search or enter a web address", "steam controller"); kb.Nav(NavKey.Right);
                    kb.Paint(g, new Rectangle(0, 0, 1920, 1080), 1); bmp.Save(Path.Combine(dir, "keyboard.png"));
                });
                Try("controls", () => { using var cs = new SC2Switcher.Shell.ControlsScreen(eng, (_, _, _, _) => { }); cs.Render(dir); });
                Try("wallpaper", () => { using var wp = new SC2Switcher.Shell.WallpaperScreen(eng, (_, _) => { }); wp.Render(dir); });
                Try("browser", () => new SC2Switcher.Shell.BraveMode(eng).RenderMenuPreview(dir));
                Try("files", () => { using var fs = new SC2Switcher.Shell.FilesScreen(eng, (_, _) => { }); fs.Render(dir); });
                Try("search", () => { using var ss = new SC2Switcher.Shell.SearchScreen(eng, _ => { }, _ => { }); ss.RenderPreview(dir, "set"); });
                Try("layouts", () => { using var ls = new SC2Switcher.UI.LayoutScreen(eng); ls.Render(dir); });
                Try("help", () => { SC2Switcher.UI.ControllerHelp.Render(eng, dir); SC2Switcher.UI.ControllerSetupScreen.Render(eng, Path.Combine(dir, "help-setup.png")); });
                Try("settings", () => { using var hub = new SC2Switcher.Shell.SettingsHub(eng, () => { }); hub.RenderAll(dir); });
                Try(only == "boot-all" ? "boot-all" : "boot", () => SC2Switcher.Shell.BootSplash.RenderFrames(dir, only == "boot-all"));
            }
            return 0;
        }

        int cri = Array.FindIndex(args, x => x.Equals("--controller-report", StringComparison.OrdinalIgnoreCase));
        if (cri >= 0) return SC2Switcher.Controller.ControllerReport.Run(cri + 1 < args.Length ? args[cri + 1] : null);
        int pti = Array.FindIndex(args, x => x.Equals("--pad-test", StringComparison.OrdinalIgnoreCase));
        if (pti >= 0 && pti + 1 < args.Length) return SC2Switcher.Controller.PadTest.Run(args[pti + 1], pti + 2 < args.Length && int.TryParse(args[pti + 2], out var sec) ? sec : 60);

        // --watch: tiny background helper that reopens the app when Home is pressed (see Watcher.cs).
        if (args.Contains("--watch", StringComparer.OrdinalIgnoreCase)) return Watcher.Run();

        using var mutex = new Mutex(true, Watcher.MainMutex, out bool first);
        if (!first) return 0;
        Trace("main start " + string.Join(" ", args));
        Watcher.MainStarts();

        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Log(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Log(e.ExceptionObject as Exception);
            // Never leave the controller hidden from Steam if we die.
            try { new SteamCutoff(Config.Load()).Unhide(); } catch { }
            try { SC2Switcher.Shell.WindowsParts.PutBack(); } catch { }
            try { SC2Switcher.Shell.ShellMode.RestoreTaskbar(); SC2Switcher.Native.PointerHider.Restore(); } catch { }
        };

        try { var bc = Config.Load(); if (bc.ShellMode && bc.BootAnimation && !Updater.JustUpdated) SC2Switcher.Shell.BootSplash.Start(); } catch { }
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        using var app = new TrayApp(args.Contains("--tray", StringComparer.OrdinalIgnoreCase));
        Application.Run(app);
        return 0;
    }

    /// <summary>Startup trace (trace.log in the config folder), kept small.</summary>
    public static void Trace(string m)
    {
        SC2Switcher.Shell.BootSplash.Verbose(m);
        try
        {
            Directory.CreateDirectory(Config.Dir);
            var file = Path.Combine(Config.Dir, "trace.log");
            // Kept small: past 2 MB the old part is set aside as trace.old.log (replacing the one before).
            var fi = new FileInfo(file);
            if (fi.Exists && fi.Length > 2_000_000) File.Move(file, Path.Combine(Config.Dir, "trace.old.log"), true);
            File.AppendAllText(file, $"[{DateTime.Now:MM-dd HH:mm:ss.fff}] {m}\n");
        }
        catch { }
    }

    static string? _lastErr; static long _lastErrAt;
    static void Log(Exception? e)
    {
        try
        {
            Directory.CreateDirectory(Config.Dir);
            var file = Path.Combine(Config.Dir, "error.log");
            // Never let the log grow without end: past 5 MB it is set aside (renamed, kept) and a new one started.
            var fi = new FileInfo(file);
            if (fi.Exists && fi.Length > 5_000_000) File.Move(file, Path.Combine(Config.Dir, $"error-{DateTime.Now:yyyyMMdd-HHmmss}.log"));
            // and the same error repeated over and over is written once a second at most
            var text = e?.GetType().Name + e?.Message;
            long now = Environment.TickCount64;
            if (text == _lastErr && now - _lastErrAt < 1000) return;
            _lastErr = text; _lastErrAt = now;
            File.AppendAllText(file, $"[{DateTime.Now:u}] {e}\n\n");
        }
        catch { }
    }
}



