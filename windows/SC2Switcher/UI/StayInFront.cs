using System.Runtime.InteropServices;
using SC2Switcher.Native;

namespace SC2Switcher.UI;

/// <summary>
/// Keeps a menu that has the controller where you can see it. A menu puts itself on top when it opens, but another program
/// can put itself on top again after that: the menu then still scrolled and clicked, hidden behind it. While the menu is
/// open this looks a few times a second for another program's window over it, and moves the menu just in front of that window.
/// The switcher's own windows that belong over the menu (the keyboard, messages) stay over it.
/// </summary>
internal sealed class StayInFront
{
    readonly Form _menu;
    readonly System.Windows.Forms.Timer _t = new() { Interval = 300 };
    readonly Dictionary<IntPtr, int> _failed = new();
    readonly HashSet<IntPtr> _logged = new();

    public StayInFront(Form menu)
    {
        _menu = menu;
        _t.Tick += (_, _) => Check();
        menu.VisibleChanged += (_, _) => { _failed.Clear(); _logged.Clear(); _t.Enabled = menu.Visible; };
        menu.Disposed += (_, _) => _t.Dispose();
    }

    void Check()
    {
        if (!_menu.Visible || !_menu.IsHandleCreated) { _t.Stop(); return; }
        var me = _menu.Handle;
        if (!GetWindowRect(me, out var mine)) return;
        IntPtr top = IntPtr.Zero;
        int left = 500; // the order can change while it's being read: never go round for ever
        for (var h = GetWindow(me, 3 /*GW_HWNDPREV*/); h != IntPtr.Zero && left-- > 0; h = GetWindow(h, 3))
            if (Covers(h, mine) && _failed.GetValueOrDefault(h) < 4) top = h;
        if (top == IntPtr.Zero) return;

        var over = GetWindow(top, 3);
        Win.SetWindowPos(me, over == IntPtr.Zero ? Win.HWND_TOPMOST : over, 0, 0, 0, 0, Win.SWP_NOMOVE | Win.SWP_NOSIZE | Win.SWP_NOACTIVATE);
        bool ok = Above(me, top);
        if (ok) _failed.Remove(top);
        else _failed[top] = _failed.GetValueOrDefault(top) + 1; // Windows keeps a few of its own windows higher: those are left alone after a few tries
        if (_logged.Add(top)) Program.Trace($"{_menu.Text}: {Name(top)} was over it, {(ok ? "back in front" : "still over it")}");
    }

    /// <summary>Another program's window that you'd really see over the menu.</summary>
    static bool Covers(IntPtr h, RECT mine)
    {
        if (!IsWindowVisible(h) || IsIconic(h) || !GetWindowRect(h, out var r)) return false;
        int w = Math.Min(r.Right, mine.Right) - Math.Max(r.Left, mine.Left), t = Math.Min(r.Bottom, mine.Bottom) - Math.Max(r.Top, mine.Top);
        if (w < 40 || t < 40) return false;
        GetWindowThreadProcessId(h, out uint pid);
        if (pid == Environment.ProcessId) return false;
        if ((GetWindowLongPtr(h, -20).ToInt64() & 0x20 /*TRANSPARENT: clicks go through, like a frame counter*/) != 0) return false;
        return DwmGetWindowAttribute(h, 14 /*CLOAKED*/, out int cloaked, 4) != 0 || cloaked == 0;
    }

    static bool Above(IntPtr a, IntPtr b)
    {
        int left = 500;
        for (var h = GetWindow(b, 3); h != IntPtr.Zero && left-- > 0; h = GetWindow(h, 3)) if (h == a) return true;
        return false;
    }

    static string Name(IntPtr h)
    {
        GetWindowThreadProcessId(h, out uint pid);
        try { using var p = System.Diagnostics.Process.GetProcessById((int)pid); return p.ProcessName; } catch { return "a window"; }
    }

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int size);
}
