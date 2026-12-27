using System.Runtime.InteropServices;

namespace SC2Switcher.Shell;

/// <summary>
/// Is Windows shutting down, restarting or signing out? Then the switcher being closed is not a crash, and nothing may be put back:
/// the "Shell" setting has to stay, so that the next sign-in goes straight to Switcher OS. Two signs are used, since Windows closes
/// programs one after the other: Windows' own flag, and a note the switcher leaves the moment Windows asks it to close.
/// </summary>
internal static class SessionEnd
{
    static readonly EventWaitHandle? Noted = Open();
    static EventWaitHandle? Open() { try { return new EventWaitHandle(false, EventResetMode.ManualReset, @"Global\SC2Switcher.SessionEnding"); } catch { return null; } }

    /// <summary>Opens the note, so that it outlives the switcher for as long as the helper runs.</summary>
    public static void Hold() => _ = Noted;
    public static bool IsNoted => Noted?.WaitOne(0) == true;
    public static void Note(bool ending) { try { if (ending) Noted?.Set(); else Noted?.Reset(); } catch { } }

    /// <summary>Windows' own flag for this session.</summary>
    public static bool Flag => GetSystemMetrics(0x2000 /* SM_SHUTTINGDOWN */) != 0;
    public static bool Now => Flag || IsNoted;

    /// <summary>Hears Windows ask whether the session may end, and whether it then really does (someone can still cancel it).</summary>
    public sealed class Listener : NativeWindow, IDisposable
    {
        /// <summary>Windows asks to end the session. The last safe moment to get ready: the switcher may be closed before it hears that it really ends.</summary>
        public Action? Asked;
        /// <summary>Someone cancelled: what was got ready is undone.</summary>
        public Action? GoesOn;
        static void Tell(Action? a) { try { a?.Invoke(); } catch (Exception e) { Program.Trace("session end: " + e.Message); } }
        public Listener() { Note(false); CreateHandle(new CreateParams { Caption = "SC2Switcher.SessionEnd" }); }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0011 /* WM_QUERYENDSESSION */) { Note(true); Program.Trace("Windows asks to end the session"); Tell(Asked); }
            else if (m.Msg == 0x0016 /* WM_ENDSESSION */) { bool ends = m.WParam != IntPtr.Zero; Note(ends); Program.Trace(ends ? "the session ends" : "the session goes on after all"); if (!ends) Tell(GoesOn); }
            base.WndProc(ref m);
        }
        public void Dispose() => DestroyHandle();
    }

    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
}
