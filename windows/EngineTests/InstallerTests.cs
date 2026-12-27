/// <summary>Installers and consoles get keyboard and mouse mode. Games with a name like one don't.</summary>
static class InstallerTests
{
    static Mode In(string exe, bool full = false, bool auto = true)
    {
        var c = new Config { AutoSwitchProfiles = auto }; c.Default.Mode = Mode.Xbox;
        using var r = new Rig(c); r.Front(exe, full); return r.E.Mode;
    }

    public static void Installers_and_consoles_get_the_mouse()
    {
        Check.Is("installer: vlc-setup", In("vlc-setup") == Mode.KeyboardMouse);
        Check.Is("installer: InstallWizard", In("InstallWizard") == Mode.KeyboardMouse);
        Check.Is("installer: cmd", In("cmd") == Mode.KeyboardMouse);
    }

    public static void Games_keep_their_mode()
    {
        Check.Is("game: Wizard of Legend", In("Wizard of Legend", full: true) == Mode.Xbox);
        Check.Is("game: Control", In("Control", full: true) == Mode.Xbox);
    }

    public static void Switching_by_itself_can_be_turned_off()
    {
        Check.Is("installer: with automatic switching off the mode stays yours", In("vlc-setup", auto: false) == Mode.Xbox);
    }
}
