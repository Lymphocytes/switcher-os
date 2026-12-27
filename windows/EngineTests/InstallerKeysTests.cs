static class InstallerKeysTests
{
    static string Sent(Rig r, TritonButtons b) { lock (Input.Held) Input.Log.Clear(); r.Press(b, 10); lock (Input.Held) return string.Join(",", Input.Log.Where(x => x.EndsWith(" down"))); }

    public static void Installers_get_keys_for_windows_not_for_games()
    {
        var c = new Config(); c.Default.Mode = Mode.KeyboardMouse;
        using var r = new Rig(c); r.Front("notes");
        Check.Is("an app: A is Space as set", Sent(r, TritonButtons.A) == "Space down");
        r.Front("vlc-setup");
        Check.Is("installer: A is Enter", Sent(r, TritonButtons.A) == "Enter down" || Sent(r, TritonButtons.A) == "Return down");
        Check.Is("installer: View goes to the next field", Sent(r, TritonButtons.Back) == "Tab down");
        r.Pad.Send(new() { LeftY = 30000 });
        Check.Is("installer: the left stick types nothing", Input.Held.Count == 0);
        r.Pad.Send(default); r.Front("notes");
        Check.Is("an app again: A is Space", Sent(r, TritonButtons.A) == "Space down");
    }
}
