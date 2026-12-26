namespace SC2Switcher.UI;

/// <summary>"Start with Windows" via a logon scheduled task (runs elevated without a UAC prompt each time).</summary>
internal static class Startup
{
    const string Task = "SC2Switcher";

    static bool? _on;
    /// <summary>Asked once: starting schtasks takes a tenth of a second, and the settings page wants this for every frame.</summary>
    public static bool IsEnabled() => _on ??= Run("/query /tn " + Task) == 0;

    public static void Set(bool on)
    {
        _on = null;
        if (on) Run($"/create /f /tn {Task} /sc onlogon /rl highest /tr \"\\\"{Environment.ProcessPath}\\\" --tray\"");
        else Run($"/delete /f /tn {Task}");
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
