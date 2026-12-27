using System.Runtime.InteropServices;
using SC2Switcher.Native;

namespace SC2Switcher.Shell;

/// <summary>Windows features reached through their own shortcuts: lock, switch user, cast, second screen,
/// snapping windows side by side, emoji, clipboard history and voice typing.</summary>
internal static class WinTools
{
    [DllImport("user32.dll")] static extern bool LockWorkStation();
    const ushort WIN = 0x5B;

    public static void Lock() { Program.Trace("wintools: lock"); LockWorkStation(); }

    /// <summary>Leaves this account signed in and goes to the sign-in screen, where another user can pick theirs.</summary>
    public static void SwitchUser()
    {
        Program.Trace("wintools: switch user");
        var ts = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "tsdiscon.exe");
        try { if (File.Exists(ts)) { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ts) { UseShellExecute = false, CreateNoWindow = true }); return; } } catch { }
        LockWorkStation();
    }

    public static void Cast() => Later(() => { Desktop("cast"); Input.Combo(WIN, 0x4B); });      // Win+K
    public static void Project() => Later(() => { Desktop("second screen"); Input.Combo(WIN, 0x50); });   // Win+P
    /// <summary>These two belong to Windows' desktop: when game mode turned it off, it comes back for them first.</summary>
    static void Desktop(string what) { if (!WindowsParts.Explorer.TrayThere && WindowsParts.DesktopFor(what)) Thread.Sleep(1500); }
    public static void Emoji() => Input.Combo(WIN, 0xBE);                  // Win+.
    public static void ClipboardHistory() => Input.Combo(WIN, 0x56);       // Win+V
    public static void VoiceTyping() => Input.Combo(WIN, 0x48);            // Win+H

    /// <summary>Puts a window on the left or right half of its screen, directly (no Snap Assist, which needs arrow keys).</summary>
    public static void Half(IntPtr hwnd, bool left)
    {
        Program.Trace("wintools: half " + (left ? "left" : "right"));
        Later(() =>
        {
            SC2Switcher.Shell.WindowFit.Unfit(hwnd);
            ShowWindow(hwnd, 9 /* SW_RESTORE */);
            var area = System.Windows.Forms.Screen.FromHandle(hwnd).WorkingArea;
            int half = area.Width / 2;
            if (left) Place(hwnd, area.Left, area.Top, half, area.Height);
            else Place(hwnd, area.Left + half, area.Top, area.Width - half, area.Height);
            Foreground.Bring(hwnd);
        });
    }

    /// <summary>Minimizes a window (it stays open, in Recent Apps).</summary>
    public static void Minimize(IntPtr hwnd) { Program.Trace("wintools: minimize"); Later(() => ShowWindow(hwnd, 6 /* SW_MINIMIZE */)); }

    /// <summary>
    /// Two windows side by side, each on half of the screen, placed directly (no Snap Assist to pick from, which
    /// needs arrow keys). The left one ends up in front. Both can then be used with the mouse cursor, files dragged between them.
    /// </summary>
    public static void SideBySide(IntPtr left, IntPtr right)
    {
        Program.Trace("wintools: side by side");
        Later(() =>
        {
            foreach (var h in new[] { left, right })
            {
                SC2Switcher.Shell.WindowFit.Unfit(h);
                ShowWindow(h, 9 /* SW_RESTORE */);
            }
            var area = System.Windows.Forms.Screen.FromHandle(left).WorkingArea;
            int half = area.Width / 2;
            Place(right, area.Left + half, area.Top, area.Width - half, area.Height);
            Place(left, area.Left, area.Top, half, area.Height);
            Foreground.Bring(right);
            Thread.Sleep(120);
            Foreground.Bring(left);
        });
    }

    /// <summary>Moves a window so its visible frame fills the given box (windows have invisible borders of a few pixels).</summary>
    static void Place(IntPtr h, int x, int y, int w, int hgt)
    {
        int l = 0, t = 0, r = 0, b = 0;
        if (GetWindowRect(h, out var wr) && DwmGetWindowAttribute(h, 9 /* EXTENDED_FRAME_BOUNDS */, out var fr, 16) == 0)
        { l = fr.Left - wr.Left; t = fr.Top - wr.Top; r = wr.Right - fr.Right; b = wr.Bottom - fr.Bottom; }
        SetWindowPos(h, IntPtr.Zero, x - l, y - t, w + l + r, hgt + t + b, 0x0004 /* NOZORDER */ | 0x0040 /* SHOWWINDOW */);
    }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);

    /// <summary>Our menu closes first so the shortcut reaches Windows, not us.</summary>
    static void Later(Action a) => ThreadPool.QueueUserWorkItem(_ => { Thread.Sleep(250); try { a(); } catch { } });
}
