using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using WallRules_ = LinkCore.WallRules;

namespace LinkToSwitch;

/// <summary>The one Windows Firewall rule the app needs, so the phone can reach it from the same network.</summary>
internal static class Firewall
{
    const string Rule = "Link to Switch";
    static string Exe => Environment.ProcessPath!;
        static int Netsh(params string[] a)
    {
        var i = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "netsh.exe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        foreach (var x in a) i.ArgumentList.Add(x);
        using var p = Process.Start(i)!; _ = p.StandardOutput.ReadToEndAsync();
        if (!p.WaitForExit(15000)) { try { p.Kill(); } catch { } return -1; }
        return p.ExitCode;
    }

    /// <summary>Null while unknown.</summary>
    public static bool? Allowed { get; private set; }
    static int _busy;
    /// <summary>Reads whether phones can reach this very program on the networks the PC is on now.</summary>
    public static void Read()
    {
        try
        {
            int now = WallRules_.All; bool on = true;
            try
            {
                dynamic p = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2")!)!; now = (int)p.CurrentProfileTypes & WallRules_.All; if (now == 0) now = WallRules_.Public; on = false;
                foreach (var k in new[] { 1, 2, 4 }) if ((now & k) != 0 && (bool)p.FirewallEnabled[k]) on = true;
            }
            catch (Exception e) { on = true; Program.Log("firewall: " + e.GetType().Name); }
            using var r = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\FirewallRules");
            Allowed = !on ? true : r == null ? null : WallRules_.LetsIn(r.GetValueNames().Select(n => r.GetValue(n) as string ?? ""), Exe, now);
        }
        catch (Exception e) { Allowed = null; Program.Log("firewall: " + e.GetType().Name); }
    }
    public static void Look() { if (Interlocked.Exchange(ref _busy, 1) == 0) Task.Run(() => { Read(); _busy = 0; Program.Ui(() => { Hub.OpenUp(); Hub.Touch(); }); }); }

    /// <summary>Runs as administrator, started by <see cref="Ask"/>.</summary>
    public static bool AllowNow()
    {
        Netsh("advfirewall", "firewall", "delete", "rule", "name=" + Rule);
        // Rules that Windows added for this program when it asked by itself. One that blocks would win from ours.
        Netsh("advfirewall", "firewall", "delete", "rule", "name=all", "dir=in", "program=" + Exe);
        // Only from the home network, on every kind of network: many home networks are marked "public" in Windows.
        return Netsh("advfirewall", "firewall", "add", "rule", "name=" + Rule, "dir=in", "action=allow", "enable=yes", "profile=any", "remoteip=localsubnet", "program=" + Exe,
            "description=Lets your phone reach Link to Switch from your own network") == 0;
    }

    /// <summary>Asks Windows for permission. True when the rule is there afterwards.</summary>
    public static async Task<bool> Ask()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Exe, "--allow-network") { UseShellExecute = true, Verb = "runas" })!;
            await p.WaitForExitAsync();
            await Task.Run(Read); Program.Ui(() => { Hub.OpenUp(); Hub.Touch(); });
            return p.ExitCode == 0 && Allowed != false;
        }
        catch (Win32Exception) { return false; } // the person said no
    }
}

internal static class Startup
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "Link to Switch";
    static string Line => $"\"{Environment.ProcessPath}\" --background";
    public static bool On
    {
        get { try { using var k = Registry.CurrentUser.OpenSubKey(Key); return k?.GetValue(Name) as string == Line; } catch { return false; } }
        set { try { using var k = Registry.CurrentUser.CreateSubKey(Key); if (value) k.SetValue(Name, Line); else k.DeleteValue(Name, false); } catch (Exception e) { Program.Log("startup: " + e.Message); } }
    }
}

internal static class Win
{
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool on);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
    [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] public static extern bool AddClipboardFormatListener(IntPtr h);
    [DllImport("user32.dll")] public static extern uint RegisterClipboardFormat(string s);

    /// <summary>Brings a window to the front, also when another program is there.</summary>
    public static void Front(IntPtr h)
    {
        if (SetForegroundWindow(h) && GetForegroundWindow() == h) return;
        uint me = GetCurrentThreadId(), them = GetWindowThreadProcessId(GetForegroundWindow(), out _);
        if (them != 0 && them != me && AttachThreadInput(me, them, true)) { SetForegroundWindow(h); AttachThreadInput(me, them, false); }
    }
    /// <summary>Opens a web page or a folder with the program Windows uses for it.</summary>
    public static bool Open(string what) { try { if (Path.IsPathRooted(what) && !Path.HasExtension(what)) Directory.CreateDirectory(what); Process.Start(new ProcessStartInfo(what) { UseShellExecute = true })?.Dispose(); return true; } catch { return false; } }
}
