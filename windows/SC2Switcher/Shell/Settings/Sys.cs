using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace SC2Switcher.Shell.Settings;

/// <summary>Small helpers the settings pages use: registry, running tools, PowerShell, Windows broadcasts.</summary>
internal static class Sys
{
    // ------------------------------------------------------------------ processes

    /// <summary>Runs a tool hidden and returns what it printed (stdout + stderr).</summary>
    public static string Run(string exe, string args, int timeoutMs = 30000) => Run(exe, args, timeoutMs, out _);

    /// <summary>True when a tool finished and said it worked.</summary>
    public static bool Worked(string exe, string args, int timeoutMs = 30000) { Run(exe, args, timeoutMs, out int code); return code == 0; }

    static string Run(string exe, string args, int timeoutMs, out int code)
    {
        code = -1;
        try
        {
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            using var p = Process.Start(psi)!;
            var o = p.StandardOutput.ReadToEndAsync();
            var e = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(timeoutMs)) { try { p.Kill(true); } catch { } return o.IsCompleted ? o.Result : ""; }
            code = p.ExitCode;
            // Something the tool started can keep its output open after it has gone; what's there by then has to do.
            Task.WaitAll(new Task[] { o, e }, 3000);
            return (o.IsCompleted ? o.Result : "") + (e.IsCompleted ? e.Result : "");
        }
        catch (Exception ex) { return "error: " + ex.Message; }
    }

    /// <summary>Runs a Windows PowerShell script hidden; returns its output. Used for WinRT/COM things (Bluetooth, radios, updates).</summary>
    public static string Ps(string script, int timeoutMs = 120000)
    {
        var full = "$ProgressPreference='SilentlyContinue'; $ErrorActionPreference='Continue'; [Console]::OutputEncoding=[Text.Encoding]::UTF8\n" + script;
        var enc = Convert.ToBase64String(Encoding.Unicode.GetBytes(full));
        return Run("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + enc, timeoutMs);
    }

    /// <summary>PowerShell prelude for awaiting WinRT calls.</summary>
    public const string WinRt = @"
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$asTaskG = ([System.WindowsRuntimeSystemExtensions].GetMethods() | ? { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' })[0]
$asTaskA = ([System.WindowsRuntimeSystemExtensions].GetMethods() | ? { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncAction' })[0]
function Await($op, [Type]$t) { $task = $asTaskG.MakeGenericMethod($t).Invoke($null, @($op)); [void]$task.Wait(60000); $task.Result }
function AwaitA($op) { $task = $asTaskA.Invoke($null, @($op)); [void]$task.Wait(60000) }
";

    /// <summary>A date with the time as Windows shows it. ("t" inside a longer format means something else.)</summary>
    public static string When(DateTime d, string date) => d.ToString(date) + ", " + d.ToString("t");
    /// <summary>A day, with the year when it isn't this one.</summary>
    public static string Day(DateTime d) => d.ToString(d.Year == DateTime.Now.Year ? "d MMM" : "d MMM yyyy");

    /// <summary>Opens a page or app as the signed-in user.</summary>
    public static void Open(string target, string args = "") => ShellMode.Launch(target, args);

    /// <summary>Opens a page of the Windows Settings app (keyboard &amp; mouse mode switches on by itself there).</summary>
    public static void WinPage(string page) => ShellMode.Launch("ms-settings:" + page);

    // ------------------------------------------------------------------ registry

    static RegistryKey? Root(string path, out string sub)
    {
        int i = path.IndexOf('\\');
        string hive = i < 0 ? path : path[..i];
        sub = i < 0 ? "" : path[(i + 1)..];
        return hive.ToUpperInvariant() switch
        {
            "HKCU" => Registry.CurrentUser, "HKLM" => Registry.LocalMachine, "HKCR" => Registry.ClassesRoot, "HKU" => Registry.Users, _ => null,
        };
    }

    public static object? RegGet(string key, string name)
    {
        try { var r = Root(key, out var sub); using var k = r?.OpenSubKey(sub); return k?.GetValue(name); } catch { return null; }
    }

    public static int RegInt(string key, string name, int def)
    {
        var v = RegGet(key, name);
        try { return v switch { int i => i, long l => (int)l, string s when int.TryParse(s, out var p) => p, byte[] b when b.Length >= 4 => BitConverter.ToInt32(b, 0), _ => def }; }
        catch { return def; }
    }

    public static string? RegStr(string key, string name) => RegGet(key, name)?.ToString();

    public static bool RegBool(string key, string name, bool def) => RegInt(key, name, def ? 1 : 0) != 0;

    public static void RegSet(string key, string name, object value, RegistryValueKind kind = RegistryValueKind.DWord)
    {
        var r = Root(key, out var sub) ?? throw new ArgumentException(key);
        using var k = r.CreateSubKey(sub, true);
        k.SetValue(name, value, kind);
    }

    public static void RegSetBool(string key, string name, bool on) => RegSet(key, name, on ? 1 : 0);

    public static bool KeyExists(string key) { try { var r = Root(key, out var sub); using var k = r?.OpenSubKey(sub); return k != null; } catch { return false; } }

    public static string[] SubKeys(string key) { try { var r = Root(key, out var sub); using var k = r?.OpenSubKey(sub); return k?.GetSubKeyNames() ?? Array.Empty<string>(); } catch { return Array.Empty<string>(); } }

    public static string[] ValueNames(string key) { try { var r = Root(key, out var sub); using var k = r?.OpenSubKey(sub); return k?.GetValueNames() ?? Array.Empty<string>(); } catch { return Array.Empty<string>(); } }

    // ------------------------------------------------------------------ Windows messages and system parameters

    /// <summary>Tells running apps a setting changed (e.g. "ImmersiveColorSet" for dark mode, "intl" for clock format).</summary>
    public static void Broadcast(string? area = null)
    {
        try { SendMessageTimeout((IntPtr)0xFFFF, 0x001A /*WM_SETTINGCHANGE*/, IntPtr.Zero, area, 2 /*SMTO_ABORTIFHUNG*/, 1000, out _); } catch { }
    }

    public static int SpiGetInt(uint action) { int v = 0; SystemParametersInfo(action, 0, ref v, 0); return v; }
    public static bool SpiGetBool(uint action) => SpiGetInt(action) != 0;
    /// <summary>SPI setters that take the value in uiParam.</summary>
    public static void SpiSetUi(uint action, uint value) => SystemParametersInfo(action, value, IntPtr.Zero, 3 /*UPDATEINIFILE|SENDCHANGE*/);
    /// <summary>SPI setters that take the value as the pointer itself.</summary>
    public static void SpiSetPv(uint action, int value) => SystemParametersInfo(action, 0, (IntPtr)value, 3);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, string? l, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool SystemParametersInfo(uint action, uint uiParam, ref int pvParam, uint winIni);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool SystemParametersInfo(uint action, uint uiParam, IntPtr pvParam, uint winIni);

    public static string Size(long bytes) => bytes >= 1L << 40 ? $"{bytes / (double)(1L << 40):0.0} TB" : bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB" : bytes >= 1L << 20 ? $"{bytes / (double)(1L << 20):0} MB" : $"{bytes / 1024.0:0} KB";

    public static string OnOff(bool b) => b ? "On" : "Off";
}
