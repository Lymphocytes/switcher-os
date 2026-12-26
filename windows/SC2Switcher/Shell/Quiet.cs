using SC2Switcher.UI;

namespace SC2Switcher.Shell;

/// <summary>
/// While a game or an app is in front, nothing of the switcher's can be seen, so what only feeds its screens (what's playing,
/// notifications, launchers, devices, weather, news) stops, and pictures kept for quick drawing are let go. The controller,
/// the Home button and the watchers that look after apps carry on as always. Everything catches up at once on the way back.
/// </summary>
internal static class Quiet
{
    const int After = 3000, SlimAfter = 12_000;
    static volatile bool _on;
    static long _since; static bool _slim; static int _none;

    /// <summary>True while nothing of ours is on screen in front.</summary>
    public static bool On => _on;
    /// <summary>Back on screen: refresh now. Raised on the interface thread.</summary>
    public static event Action? Woke;
    /// <summary>Let go of pictures that can be made again. Raised on the interface thread, once per game or app.</summary>
    public static event Action? Slim;

    /// <summary>Once a second, on the interface thread.</summary>
    public static void Check(bool menuOpen)
    {
        int front = Native.Win.ForegroundPid();
        if (front == Environment.ProcessId || menuOpen) { Wake(); return; }
        // Nothing in front: for a moment that's one window handing over to the next; for longer, an app closed and Home is what you see.
        if (front == 0) { if (++_none >= 2) Wake(); return; }
        _none = 0;
        long now = Environment.TickCount64;
        if (_since == 0) { _since = now; return; }
        if (now - _since >= After) _on = true;
        if (_slim || now - _since < SlimAfter) return;
        _slim = true;
        Program.Trace("quiet: letting go of pictures");
        try { Slim?.Invoke(); } catch (Exception e) { Program.Trace("slim: " + e.Message); }
    }

    /// <summary>One of our screens or the menu is opening.</summary>
    public static void Wake()
    {
        _since = 0; _slim = false;
        if (!_on) return;
        _on = false;
        Program.Trace("quiet: back on screen");
        try { Woke?.Invoke(); } catch { }
    }
}
