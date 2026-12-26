using Microsoft.Win32;

namespace SC2Switcher.Shell.Settings;

/// <summary>Night light on/off through the same CloudStore value Windows Settings writes.
/// If the value doesn't look the way we expect, nothing is written and Windows Settings opens instead.</summary>
internal static class NightLight
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\DefaultAccount\Current\default$windows.data.bluelightreduction.bluelightreductionstate\windows.data.bluelightreduction.bluelightreductionstate";

    static byte[]? Read()
    {
        using var k = Registry.CurrentUser.OpenSubKey(Key);
        return k?.GetValue("Data") as byte[];
    }

    static bool Valid(byte[]? d) => d != null && d.Length > 24 && d[0] == 0x43 && d[1] == 0x42 && (d[18] == 0x13 || d[18] == 0x15);

    public static bool? IsOn() { var d = Read(); return Valid(d) ? d![18] == 0x15 : null; }

    public static void Set(bool on)
    {
        var d = Read();
        if (!Valid(d)) { Sys.WinPage("nightlight"); return; }
        bool now = d![18] == 0x15;
        try { var bak = Path.Combine(Config.Dir, "nightlight-original.bin"); if (!File.Exists(bak)) File.WriteAllBytes(bak, d); } catch { }
        if (now == on) return;
        byte[] n;
        if (on)
        {
            n = new byte[d.Length + 2];
            Array.Copy(d, 0, n, 0, 23);
            n[23] = 0x10; n[24] = 0x00;
            Array.Copy(d, 23, n, 25, d.Length - 23);
            n[18] = 0x15;
        }
        else
        {
            if (d[23] != 0x10 || d[24] != 0x00) { Sys.WinPage("nightlight"); return; }
            n = new byte[d.Length - 2];
            Array.Copy(d, 0, n, 0, 23);
            Array.Copy(d, 25, n, 23, d.Length - 25);
            n[18] = 0x13;
        }
        // bump the change stamp so Windows applies it
        for (int i = 10; i < 15; i++) { if (n[i] != 0xff) { n[i]++; break; } }
        using var k = Registry.CurrentUser.OpenSubKey(Key, true);
        k?.SetValue("Data", n, RegistryValueKind.Binary);
        Program.Trace("night light: " + (on ? "on" : "off"));
    }
}
