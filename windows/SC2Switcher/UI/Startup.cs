namespace SC2Switcher.UI;

/// <summary>"Start with Windows" via a logon scheduled task (runs elevated without a UAC prompt each time).
/// Setup makes that task. A copy that setup didn't install gets one of its own.</summary>
internal static class Startup
{
    const string Task = "SC2Switcher", Setups = "SC2 Switcher at logon";

    static bool? _on;
    /// <summary>Asked once: asking Windows takes a moment, and the settings page wants this for every frame.</summary>
    public static bool IsEnabled() => _on ??= (Installed() is { } xml && SignInTask.IsOn(xml)) || Run("/query /tn " + Task) == 0;

    public static void Set(bool on)
    {
        _on = null;
        if (Installed() is { } xml)
        {
            // Only its sign-in trigger: game mode's starter and the shortcuts still run the task itself.
            try { Folder().RegisterTask(Setups, SignInTask.With(xml, on), 4 /* update */, null, null, 3 /* the signed-in user */); }
            catch (Exception e) { Program.Trace("start with Windows: " + e.Message); if (on) return; }
            Run($"/delete /f /tn {Task}");    // earlier versions made a second one, which started the switcher twice
        }
        else if (on) Run($"/create /f /tn {Task} /sc onlogon /rl highest /tr \"\\\"{Environment.ProcessPath}\\\" --tray\"");
        else Run($"/delete /f /tn {Task}");
    }

    static dynamic Folder()
    {
        dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true)!)!;
        s.Connect();
        return s.GetFolder("\\");
    }

    /// <summary>Setup's task, when it starts this copy of the switcher. Not through schtasks: that garbles names with accents.</summary>
    static string? Installed()
    {
        try { string xml = Folder().GetTask(Setups).Xml; return SignInTask.Runs(xml, Environment.ProcessPath!) ? xml : null; }
        catch { return null; }
    }

    static int Run(string args)
    {
        try
        {
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("schtasks.exe", args)
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true });
            p!.WaitForExit(5000);
            return p.ExitCode;
        }
        catch { return -1; }
    }
}
