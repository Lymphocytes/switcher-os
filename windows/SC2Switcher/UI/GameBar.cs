using Microsoft.Win32;

namespace SC2Switcher.UI;

/// <summary>Windows' "Open Xbox Game Bar using this button on a controller" setting.</summary>
internal static class GameBar
{
    const string Key = @"HKEY_CURRENT_USER\Software\Microsoft\GameBar";

    public static bool ControllerOpensGameBar()
    {
        try { return Registry.GetValue(Key, "UseNexusForGameBarEnabled", 1) is not int v || v != 0; }
        catch { return true; }
    }

    public static void SetControllerOpensGameBar(bool on)
    {
        try { Registry.SetValue(Key, "UseNexusForGameBarEnabled", on ? 1 : 0, RegistryValueKind.DWord); } catch { }
    }
}
