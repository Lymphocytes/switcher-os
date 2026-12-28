using System.Diagnostics;
using SC2Switcher.Controller;

namespace SC2Switcher.UI;

/// <summary>
/// The two help menus: "Fix controller" (fixes tried on the spot, each one undoable, plus fixes that arrive as settings
/// files) and "Report a problem" (pick what's wrong, see the whole report, then send it or delete it). They open from
/// Controller layout > Settings and from their own Start menu shortcuts. Sending is switched off in this version: a report is
/// only saved on this PC.
/// </summary>
internal static class ControllerHelp
{
    public static bool SendingOn => Mailbox.On;

    const Hue Blue = Hue.Blue, Green = Hue.Green, Red = Hue.Red, Orange = Hue.Amber, Amber = Hue.Amber, Purple = Hue.Violet, Teal = Hue.Teal, Pink = Hue.Pink, Gray = Hue.Grey;
    static readonly Color Good = Color.FromArgb(255, 110, 220, 140), Warn = Color.FromArgb(255, 255, 190, 70);

    /// <summary>What Fix controller tried this time, for the report.</summary>
    static readonly List<string> Tried = new();
    static HelpMenu? _fix, _report;
    static string? _withdrawArmed;
    /// <summary>The same words as the README and webpage.</summary>
    public const string WhatHappens = "Reports are read with help from an AI. They're deleted from our mailbox within 90 days, or sooner if you take one back. Backups can last another 7 days. Our private working notes may keep what a report said, and we keep a short record of the controller, the problem and what helped.";

    static HelpMenu.Item H(string t) => new() { Title = t, Header = true };
    static HelpMenu.Item I(string glyph, string t, string sub, Hue c, Action run) => new() { Glyph = glyph, Title = t, Sub = sub, Hue = c, Run = run };

    static void Say(HelpMenu m, string text, bool good = false, bool warn = false)
    {
        m.Status = text;
        m.StatusColor = good ? Good : warn ? Warn : null;
        m.Rebuild();
    }

    /// <summary>Runs slow work off the screen's thread, then updates the menu.</summary>
    static void Work(HelpMenu m, string busy, Func<string> work, Action? done = null) => Work(m, busy, () => (work(), true), done);

    /// <summary>The same, for work that can also say in plain words that it didn't go well: that isn't shown in green.</summary>
    static void Work(HelpMenu m, string busy, Func<(string Text, bool Good)> work, Action? done = null)
    {
        if (m.Busy) return;
        m.Busy = true;
        Say(m, busy);
        Task.Run<(string Text, bool Good)>(() => { try { return work(); } catch (Exception e) { return ("That didn't work: " + e.Message, false); } })
            .ContinueWith(t => { if (!m.IsDisposed) m.BeginInvoke(() => { m.Busy = false; Say(m, t.Result.Text, good: t.Result.Good, warn: !t.Result.Good); done?.Invoke(); }); });
    }

    // ------------------------------------------------------------------ Fix controller

    public static void OpenFix(Engine engine)
    {
        const string start = "Try one fix at a time, then press a button to see if it works. Each one can be undone.";
        if (_fix is not { IsDisposed: false })
            _fix = new HelpMenu(engine, "Fix controller", m => FixItems(engine, m)) { Moved = Disarm };
        _withdrawArmed = null;
        // What the last fix said is old news, unless one is still running.
        if (!_fix.Busy && _trying == null) { _fix.Status = start; _fix.StatusColor = null; }
        _fix.Open();
    }

    /// <summary>Moving to another choice calls off a "press again" that was waiting.</summary>
    static void Disarm(HelpMenu m)
    {
        if (_withdrawArmed == null) return;
        _withdrawArmed = null;
        Say(m, "The report wasn't taken back.");
    }

    const string NoController = "No controller was found. Turn it on or plug it in with a cable, then try again.";

    /// <summary>How many controllers there are, a moment after looking again: up to 5 seconds, because some take a while to come back.</summary>
    static int Found(Engine engine)
    {
        Thread.Sleep(2500);
        int n;
        for (int i = 0; (n = engine.ConnectedPads().Count(p => p.Pad.WirelessConnected)) == 0 && i < 5; i++) Thread.Sleep(500);
        return n;
    }

    static System.Windows.Forms.Timer? _trial;
    static ControllerFix? _trying;
    static int _trialLeft;

    static List<HelpMenu.Item> FixItems(Engine engine, HelpMenu m)
    {
        var c = engine.Config;
        var l = new List<HelpMenu.Item>();
        if (_trying != null)
        {
            l.Add(H("Does it work now? With the controller, hold A to answer"));
            l.Add(I("\uE73E", "It works, keep it", "Keeps " + _trying.Name, Green, () => EndTrial(engine, m, keep: true)));
            l.Add(I("\uE7A7", "No, put it back", "Goes back to how it was", Red, () => EndTrial(engine, m, keep: false)));
            return l;
        }
        l.Add(H("Try these, one at a time"));
        l.Add(I("\uE72C", "Find my controller again", "Like unplugging it and plugging it back in", Blue, () =>
            Work(m, "Finding your controllers again…", () =>
            {
                engine.Refind(); Tried.Add("found the controllers again");
                int n = Found(engine);
                return n == 0 ? (NoController, false) : ($"Found {n} controller{(n == 1 ? "" : "s")}. Press a button: does it work now?", true);
            })));
        if (!c.OtherControllers)
            l.Add(I("\uE7FC", "Use other controllers too", "Xbox, PlayStation and the rest, which are off now", Purple, () =>
                Work(m, "Looking for other controllers\u2026", () =>
                {
                    engine.UseOtherControllers(); Tried.Add("turned on other controllers");
                    int n = Found(engine);
                    return n == 0 ? ("Other controllers are used now, but none was found. Turn one on or plug it in with a cable.", false)
                        : ($"Other controllers are used now. Found {n} controller{(n == 1 ? "" : "s")}. Press a button: does it work now?", true);
                })));
        else
        {
            bool xi = c.XboxThroughXInput;
            l.Add(I("\uE7FC", xi ? "Read Xbox controllers the usual way" : "Read Xbox controllers another way",
                xi ? "Through the Xbox driver again" : "Through Windows' XInput, if the Xbox one isn't picked up", Purple, () =>
                Work(m, "Switching how Xbox controllers are read…", () =>
                {
                    engine.SetXboxThroughXInput(!xi); Tried.Add(xi ? "Xbox read the usual way" : "Xbox read through XInput");
                    Thread.Sleep(2500);
                    return (xi ? "Xbox controllers are read the usual way again." : "Xbox controllers are now read through XInput. Pick it again to go back.") + " Does it work now?";
                })));
        }
        bool hiding = c.CutOffSteam;
        l.Add(I("\uE7B3", hiding ? "Stop hiding controllers" : "Hide controllers again",
            hiding ? "Steam and games see your real controller too" : "Only the switcher sees them, as before", Orange, () =>
            Work(m, hiding ? "Showing controllers to Steam and games…" : "Hiding controllers again…", () =>
            {
                engine.SetCutOffSteam(!hiding); Tried.Add(hiding ? "stopped hiding" : "hid again");
                Thread.Sleep(3000);
                if (hiding) return ("Controllers aren't hidden now. A game may see two controllers. Pick it again to hide them.", true);
                return !engine.Cutoff.Available ? ("Controllers can't be hidden: HidHide isn't installed or isn't working. Run Switcher OS Setup again to install it.", false)
                    : engine.Cutoff.Problem is { } p ? ("Controllers can't be hidden. " + p, false)
                    : engine.Mode == Mode.Off ? ("Controllers will be hidden when the switcher is on. It's off now.", true) : ("Controllers are hidden again.", true);
            })));
        foreach (var gp in engine.GenericPads())
        {
            var pad = gp;
            l.Add(I("\uE765", "Set up " + pad.Name, "Press each button when it's asked for", Green, () =>
            { Tried.Add("set up " + pad.ModelKey); m.Close(); new ControllerSetupScreen(engine, pad).Begin(); }));
        }

        l.Add(H("Fixes sent to you"));
        foreach (var o in Mailbox.Load())
            l.Add(new HelpMenu.Item { Glyph = "\uE8BD", Title = "Report " + o.Id + ": " + Mailbox.StateText(o), Sub = o.Message.Length > 0 || o.Final ? Mailbox.MessageText(o) : "Sent " + o.SentUtc.ToLocalTime().ToString("g"), Hue = Pink,
                Run = () => Say(m, Mailbox.MessageText(o)) });
        foreach (var o in Mailbox.Load())
        {
            var id = o.Id;
            bool armed = _withdrawArmed == id;
            l.Add(I("\uE74D", armed ? "Press again to take back report " + id : "Take back report " + id, "The mailbox deletes it, and no fix comes for it", Red, () =>
            {
                if (_withdrawArmed != id) { _withdrawArmed = id; Say(m, "Press it again to take the report back. Anything else leaves it."); return; }
                _withdrawArmed = null;
                Say(m, "Taking it back\u2026");
                Task.Run(() => Mailbox.Withdraw(id)).ContinueWith(t =>
                {
                    bool gone = t.IsCompletedSuccessfully && t.Result;
                    if (!m.IsDisposed) m.BeginInvoke(() => Say(m, gone ? "Report " + id + " is taken back and deleted."
                        : "The mailbox didn't confirm it, so report " + id + " may still be there. Check your internet connection and try again.", good: gone, warn: !gone));
                });
            }));
        }
        var waiting = SignedFix.Waiting();
        ControllerFix? fix = null; string why = "";
        foreach (var f in waiting) { fix = SignedFix.FromAnswerFile(f, out why); if (fix != null) break; }
        if (fix != null)
            l.Add(I("\uE90F", "Try the fix: " + fix.Name, Capital(fix.Describe()), Teal, () => StartTrial(engine, m, fix)));
        else
            l.Add(I("\uE946", "No fix has arrived", waiting.Count > 0 ? "A file arrived but was refused: " + why : "Report a problem, and a fix for your controller can come here", Gray,
                () => Say(m, waiting.Count > 0 ? "A fix file arrived but it was refused, because " + why + ". Nothing was changed." : "Nothing has arrived yet. Report a problem first.")));
        if (ControllerFix.CanUndo)
        {
            var name = ControllerFix.UndoName ?? "the last fix";
            l.Add(I("\uE7A7", "Undo fix: " + name, "Puts your earlier settings back", Red, () =>
                Work(m, "Undoing…", () => { ControllerFix.UndoLast(engine); Thread.Sleep(1000); return "Undone. Your earlier settings are back."; })));
        }
        l.Add(H("Still not right?"));
        l.Add(I("\uE8BD", "Report a problem", "Say what's wrong, and see everything in the report first", Pink, () => { m.Close(); OpenReport(engine); }));
        l.Add(I("\uE8BB", "Close", "Back to where you were", Gray, () => m.Close()));
        return l;
    }

    static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    static void StartTrial(Engine engine, HelpMenu m, ControllerFix fix)
    {
        // Checks 1 to 5 again right before it's applied (signature, fields, report, version, expiry).
        if (SignedFix.Check(fix.FixText, fix.Signature, out var why2) == null) { Say(m, "The fix wasn't tried, because " + why2 + ". Nothing was changed.", warn: true); return; }
        try { fix.Apply(engine); }
        catch (Exception e) { Say(m, "The fix couldn't be tried: " + e.Message, warn: true); return; }
        Tried.Add("tried fix " + fix.Name);
        _trying = fix; _trialLeft = 30;
        _trial?.Dispose();
        _trial = new System.Windows.Forms.Timer { Interval = 1000 };
        _trial.Tick += (_, _) =>
        {
            if (--_trialLeft <= 0) { EndTrial(engine, m, keep: false, timedOut: true); return; }
            if (!m.IsDisposed) { m.Status = $"Trying it. Press some buttons. If you don't pick \"It works\" in {_trialLeft} s, it goes back by itself."; m.Invalidate(); }
        };
        _trial.Start();
        Say(m, $"Trying it. Press some buttons. If you don't pick \"It works\" in {_trialLeft} s, it goes back by itself.");
        m.SetTesting(HelpMenu.Testing.Holding);   // presses are for testing the fix: only holding A picks an answer
    }

    static void EndTrial(Engine engine, HelpMenu m, bool keep, bool timedOut = false)
    {
        _trial?.Stop(); _trial?.Dispose(); _trial = null;
        var keptFile = _trying?.File;
        var report = _trying?.Report;
        _trying = null;
        if (!m.IsDisposed) m.SetTesting(HelpMenu.Testing.No);
        if (keep)
        {
            try { ControllerFix.Keep(); } catch { }
            // Kept: the answer is used up (moved to fixes\used), and Undo stays until it's undone.
            try
            {
                if (keptFile is { Length: > 0 } && File.Exists(keptFile))
                {
                    var used = Path.Combine(ControllerFix.Folder, "used"); Directory.CreateDirectory(used);
                    File.Move(keptFile, Path.Combine(used, DateTime.Now.ToString("yyyyMMdd-HHmmss-") + Path.GetFileName(keptFile)), true);
                }
            }
            catch { }
            if (report is { Length: > 0 }) Task.Run(() => Mailbox.Result(report, worked: true));
            Say(m, "Kept. Undo is below for as long as the fix is on.", good: true);
            return;
        }
        ControllerFix.UndoLast(engine);
        if (!timedOut && report is { Length: > 0 }) Task.Run(() => Mailbox.Result(report, worked: false));
        if (!m.IsDisposed) Say(m, timedOut ? "No answer in 30 seconds, so it went back. Nothing changed." : "Put back. Nothing changed.", warn: timedOut);
    }

    // ------------------------------------------------------------------ Report a problem

    static readonly (string Code, string Text, string Glyph)[] Problems =
    {
        ("not_picked_up", "It isn't picked up", "\uE7BA"), ("wrong_buttons", "Some buttons do the wrong thing", "\uE765"),
        ("home_or_modes", "Home or \u2022\u2022\u2022 doesn't work", "\uE80F"), ("sticks_or_triggers", "Sticks or triggers are wrong", "\uE7FC"),
        ("no_rumble", "No rumble", "\uE877"), ("other", "Something else", "\uE946"),
    };
    static readonly Hue[] ProblemColors = { Orange, Purple, Green, Blue, Amber, Gray };

    // The report being made: the problem, then which controller, then (for buttons and sticks on a generic controller) what each sends.
    static int _problem = -1;
    static bool _pickPad;
    static string? _reportFile;
    /// <summary>What the report in <see cref="_reportFile"/> is about. Kept with it, because the choice above can change while it's being made.</summary>
    static string _reportAbout = "";

    public static void OpenReport(Engine engine)
    {
        if (_report is not { IsDisposed: false }) _report = new HelpMenu(engine, "Report a problem", m => ReportItems(engine, m));
        if (!_report.Busy)
        {
            _pickPad = false;
            _report.Status = _reportFile != null ? "The report is ready. Look at everything in it, then send it or delete it."
                : "Pick what's wrong. You see everything in the report before anything happens with it.";
            _report.StatusColor = null;
        }
        _report.Open();
    }

    static List<HelpMenu.Item> ReportItems(Engine engine, HelpMenu m)
    {
        var l = new List<HelpMenu.Item>();
        if (_reportFile != null)
        {
            l.Add(H("Your report: " + _reportAbout));
            l.Add(I("\uE8A5", "See everything in it", "Read it here, exactly as it would be sent", Blue, () =>
            ReadReport(engine, m)));
            l.Add(H("What happens to it"));
            l.Add(I("\uE946", "Read with help from an AI", "Deleted from our mailbox within 90 days, or sooner if you take it back", Purple, () => ReadReport(engine, m)));
            l.Add(I("\uE946", "Backups can last another 7 days", "Our private notes may keep what it said, and a short record of what helped", Purple, () => ReadReport(engine, m)));
            l.Add(I("\uE724", "Send it", SendingOn ? "To the Switcher OS project, up to three a day" : "Not switched on yet in this version, it stays saved", SendingOn ? Green : Gray, () =>
            {
                if (!SendingOn) { Say(m, "Sending isn't switched on yet in this version, so nothing was sent. The report stays saved on this PC.", warn: true); return; }
                var f = _reportFile!;
                Work(m, "Sending\u2026", () =>
                {
                    var said = Mailbox.Send(f, out bool sent);
                    if (sent) { _reportFile = null; _problem = -1; }   // done: it can't be sent twice, or "deleted" when it's already there
                    return (said, sent);
                }, done: () => { if (_reportFile == null) m.SetTesting(HelpMenu.Testing.No); });   // back at the top of the list
            }));
            l.Add(I("\uE74D", "Delete it", "Throws the report away", Red, () =>
            {
                ThrowAway();
                Say(m, "Deleted. Nothing was sent.");
            }));
            l.Add(I("\uE72B", "Start again", "Throws this one away and goes back to the list", Gray, () => { ThrowAway(); Say(m, "Pick what's wrong."); }));
            return l;
        }
        if (_pickPad)
        {
            l.Add(H("Which controller?"));
            foreach (var p in engine.ConnectedPads())
            {
                var pp = p;
                l.Add(I(KindGlyph(pp.Kind), pp.Pad.Kind + (pp.Model != "" ? " (" + pp.Model + ")" : ""), Capital(pp.Connection == "bluetooth" ? "Bluetooth" : "USB or other") + ", " + pp.Pad.Connection, Blue,
                    () => { _pickPad = false; MakeReport(engine, m, pp); }));
            }
            l.Add(I("\uE7BA", "It isn't in this list", "Report it as not picked up", Orange, () => { _pickPad = false; _problem = 0; MakeReport(engine, m, null); }));
            l.Add(I("\uE72B", "Back", "Pick a different problem", Gray, () => { _pickPad = false; _problem = -1; Say(m, "Pick what's wrong."); }));
            return l;
        }
        l.Add(H("What's wrong?"));
        for (int i = 0; i < Problems.Length; i++)
        {
            int k = i;
            l.Add(I(Problems[i].Glyph, Problems[i].Text, "Makes a report about it, nothing is sent", ProblemColors[i], () =>
            {
                _problem = k;
                var pads = engine.ConnectedPads();
                if (k == 0 || pads.Count == 0) MakeReport(engine, m, null);
                else if (pads.Count == 1) MakeReport(engine, m, pads[0]);
                else { _pickPad = true; Say(m, "More than one controller is connected. Which one is it about?"); }
            }));
        }
        l.Add(I("\uE90F", "Fix controller", "Try the quick fixes first", Teal, () => { m.Close(); OpenFix(engine); }));
        l.Add(I("\uE8BB", "Close", "Back to where you were", Gray, () => m.Close()));
        return l;
    }

    /// <summary>The report that's ready goes to the Recycle Bin.</summary>
    static void ThrowAway()
    {
        foreach (var ext in new[] { ".json", ".txt" })
            try { Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(Path.ChangeExtension(_reportFile!, ext), Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); } catch { }
        _reportFile = null; _problem = -1;
    }

    static string KindGlyph(string kind) => kind switch { "steam" => "\uE7FC", "xbox" => "\uE7FC", "playstation" => "\uE7FC", _ => "\uE765" };

    /// <summary>The whole report, readable with the controller. It can't be changed there, so what's read is what goes.</summary>
    static void ReadReport(Engine engine, HelpMenu m)
    {
        string text;
        try { text = File.ReadAllText(Path.ChangeExtension(_reportFile!, ".txt")); }
        catch (Exception e) { Say(m, "The report can't be opened: " + e.Message, warn: true); return; }
        TextScreen.Read(engine, m, "Everything in the report", text);
    }

    static string InstallId()
    {
        var f = Path.Combine(Config.Dir, "install-id.txt");
        try { var t = File.ReadAllText(f).Trim(); if (System.Text.RegularExpressions.Regex.IsMatch(t, "\\A[0-9a-f]{32}\\z")) return t; } catch { }
        var id = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        try { Directory.CreateDirectory(Config.Dir); File.WriteAllText(f, id); } catch { }
        return id;
    }

    /// <summary>Plain ASCII: the report goes out as exactly what was shown.</summary>
    static string Ascii(string s)
    {
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (var ch in s.Replace("\u2022", ".").Replace("\u00b7", "-").Replace("\u2026", "...").Replace("\r\n", "\n"))
            sb.Append(ch == '\n' || (ch >= 32 && ch < 127) ? ch : '?');
        return sb.ToString();
    }

    static void MakeReport(Engine engine, HelpMenu m, (IPad Pad, string Kind, string Connection, string Model)? pad)
    {
        var problem = Problems[_problem];
        // Buttons or sticks on a generic controller: ask for each one, so the report says what each really sends.
        if (pad is { Pad: GenericHidPad gp } && problem.Code is "wrong_buttons" or "sticks_or_triggers")
        {
            Say(m, "Press each button when asked. It only records them for the report and changes nothing.");
            var screen = new ControllerSetupScreen(engine, gp);
            screen.Recorded = map => { if (!m.IsDisposed) m.BeginInvoke(() => { m.Activate(); BuildReport(engine, m, pad, map); }); };
            screen.Begin();
            return;
        }
        BuildReport(engine, m, pad, null);
    }

    static void BuildReport(Engine engine, HelpMenu m, (IPad Pad, string Kind, string Connection, string Model)? pad, Dictionary<string, string>? pressed)
    {
        var problem = Problems[_problem];
        var dir = Path.Combine(Config.Dir, "reports");
        var file = Path.Combine(dir, "report-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json");
        var c = engine.Config;
        var tried = Tried.TakeLast(12).Select(t => Ascii(t).Length > 120 ? Ascii(t)[..120] : Ascii(t)).ToList();
        if (!m.Busy) m.SetTesting(HelpMenu.Testing.Pressing);   // it asks for presses, so they mustn't pick anything here
        Work(m, "Making the report. Press a few buttons on the controller now\u2026", () =>
        {
            Directory.CreateDirectory(dir);
            using var presses = new PressLog(engine);
            var raw = Path.Combine(dir, "part-" + Guid.NewGuid().ToString("N") + ".txt");
            using (var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--controller-report \"" + raw + "\"") { UseShellExecute = false, CreateNoWindow = true }))
                if (p == null || !p.WaitForExit(30000)) { try { p?.Kill(); } catch { } throw new InvalidOperationException("the report couldn't be made. Try again."); }
            var body = File.Exists(raw) ? File.ReadAllText(raw) : "(the controller report couldn't be made)";
            try { File.Delete(raw); } catch { }
            if (pressed != null)
                body += "\nPressed when asked (" + pressed.Count + " of 21):\n" + string.Join("\n", pressed.Select(x => "  " + x.Key + " = " + x.Value)) + "\n";
            else if (pad is { Pad: GenericHidPad } && problem.Code is "wrong_buttons" or "sticks_or_triggers")
                body += "\nPressed when asked: cancelled\n";
            // What was pressed goes last and is never what's cut off.
            string text = Ascii(body), seen = Ascii(presses.ToString());
            text = (text.Length > 12000 - seen.Length ? text[..(12000 - seen.Length)] : text) + seen;
            var payload = new Dictionary<string, object?>
            {
                ["app_version"] = typeof(ControllerHelp).Assembly.GetName().Version?.ToString() ?? "0.0.0.0",
                ["windows_version"] = Environment.OSVersion.Version.ToString(),
                ["install_id"] = InstallId(),
                ["problem"] = problem.Code,
                ["report"] = text,
            };
            if (pad is { } pd)
            {
                if (pd.Model != "") payload["controller"] = pd.Model;
                payload["kind"] = pd.Kind;
                payload["connection"] = pd.Connection;
            }
            payload["hidden_from_steam"] = c.CutOffSteam;
            payload["xbox_reader"] = c.XboxThroughXInput ? "xinput" : "driver";
            if (tried.Count > 0) payload["tried"] = tried;
            var json = System.Text.Json.JsonSerializer.Serialize(payload, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(file, json);
            // What the tester sees: every field, exactly as it would go.
            var view = new System.Text.StringBuilder();
            view.AppendLine("This is everything in the report. Nothing has been sent.");
            view.AppendLine(WhatHappens);
            view.AppendLine("Never in it: your Windows user name, the PC's name, serial numbers, Bluetooth addresses, Steam name, games, files or anything you typed.");
            view.AppendLine();
            foreach (var (k, v) in payload.Where(x => x.Key != "report"))
                view.AppendLine(k + ": " + (v is List<string> ls ? string.Join("; ", ls) : v is bool b ? (b ? "yes" : "no") : v));
            view.AppendLine("install_id is a random number made by this app, only used to limit reports to up to three a day.");
            view.AppendLine();
            view.AppendLine("report:");
            view.Append(text);
            File.WriteAllText(Path.ChangeExtension(file, ".txt"), view.ToString());
            _reportAbout = problem.Text;   // before the file: the screen looks for that first
            _reportFile = file;
            Program.Trace("report a problem: saved a report (" + problem.Code + ")");
            return "The report is ready. Look at everything in it, then send it or delete it.";
        }, done: () => m.SetTesting(HelpMenu.Testing.No));
    }

    /// <summary>For pictures of both menus.</summary>
    public static void Render(Engine engine, string folder)
    {
        using (var f = new HelpMenu(engine, "Fix controller", m => FixItems(engine, m)) { Status = "Try one fix at a time, then press a button to see if it works. Each one can be undone." })
            f.RenderTo(Path.Combine(folder, "help-fix-controller.png"), 1, true);
        using (var r = new HelpMenu(engine, "Report a problem", m => ReportItems(engine, m)) { Status = "Pick what's wrong. You see everything in the report before anything happens with it." })
            r.RenderTo(Path.Combine(folder, "help-report-a-problem.png"), 1);
        _reportFile = "x.json"; _problem = 1; _reportAbout = Problems[1].Text;
        using (var r = new HelpMenu(engine, "Report a problem", m => ReportItems(engine, m)) { Status = "The report is ready. Look at everything in it, then send it or delete it." })
            r.RenderTo(Path.Combine(folder, "help-report-ready.png"), 1);
        TextScreen.RenderTo(engine, "Everything in the report", WhatHappens + "\n\n" + string.Join("\n", Enumerable.Range(1, 60).Select(i => "Line " + i)), Path.Combine(folder, "help-report-read.png"));
        _reportFile = null; _problem = -1;
        _pickPad = true; _problem = 1;
        using (var r = new HelpMenu(engine, "Report a problem", m => ReportItems(engine, m)) { Status = "More than one controller is connected. Which one is it about?" })
            r.RenderTo(Path.Combine(folder, "help-report-which.png"), 1);
        _pickPad = false; _problem = -1;
    }
}
