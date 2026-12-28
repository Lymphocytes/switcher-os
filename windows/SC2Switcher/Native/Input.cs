using System.Runtime.InteropServices;

namespace SC2Switcher.Native;

/// <summary>SendInput helpers. Keys go out as scan codes so games that read DirectInput/raw input see them.</summary>
internal static class Input
{
    public static void Key(ushort vk, bool down)
    {
        ushort scan = (ushort)MapVirtualKey(vk, 0);
        uint flags = KEYEVENTF_SCANCODE | (down ? 0u : KEYEVENTF_KEYUP);
        if (IsExtended(vk)) flags |= KEYEVENTF_EXTENDEDKEY;
        if (scan == 0) flags = down ? 0u : KEYEVENTF_KEYUP; // fall back to VK for keys without scan codes
        Send(new INPUT { type = 1, u = new InputUnion { ki = new KEYBDINPUT { wVk = scan == 0 ? vk : (ushort)0, wScan = scan, dwFlags = flags } } });
    }

    public static void MouseMove(int dx, int dy)
    {
        if (dx == 0 && dy == 0) return;
        Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dx = dx, dy = dy, dwFlags = MOUSEEVENTF_MOVE } } });
    }

    /// <summary>Puts the mouse somewhere on the main screen, in shares of its width and height.</summary>
    public static void MouseTo(double x, double y) =>
        Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dx = (int)(x * 65535), dy = (int)(y * 65535), dwFlags = MOUSEEVENTF_MOVE | 0x8000 /*ABSOLUTE*/ } } });

    /// <summary>Where the mouse is on the main screen, the same way.</summary>
    public static (double X, double Y) MouseAt() => GetCursorPos(out var p) ? (p.X / (double)Math.Max(1, GetSystemMetrics(0) - 1), p.Y / (double)Math.Max(1, GetSystemMetrics(1) - 1)) : (0.5, 0.5);
    /// <summary>Whether the app in front shows the mouse pointer. Games hide it while you play.</summary>
    public static bool PointerShows() { var c = new CURSORINFO { cbSize = Marshal.SizeOf<CURSORINFO>() }; return !GetCursorInfo(ref c) || (c.flags & 1) != 0; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct CURSORINFO { public int cbSize, flags; public IntPtr hCursor; public POINT at; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO c);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);

    public static void MouseButton(int button, bool down)
    {
        uint f = button switch
        {
            0 => down ? 0x0002u : 0x0004u, // left
            1 => down ? 0x0008u : 0x0010u, // right
            2 => down ? 0x0020u : 0x0040u, // middle
            3 => down ? 0x0080u : 0x0100u, // X1 (back)
            _ => down ? 0x0080u : 0x0100u, // X2 (forward)
        };
        uint data = button == 3 ? 1u : button == 4 ? 2u : 0u;
        Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = f, mouseData = data } } });
    }

    public static void Wheel(int amount, bool horizontal = false)
    {
        if (amount == 0) return;
        Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = horizontal ? 0x1000u : 0x0800u, mouseData = unchecked((uint)amount) } } });
    }

    /// <summary>Types text as Unicode key presses (works for any character, any keyboard layout).</summary>
    public static void TypeText(string text)
    {
        foreach (var ch in text)
        {
            Send(new INPUT { type = 1, u = new InputUnion { ki = new KEYBDINPUT { wScan = ch, dwFlags = 4 /*UNICODE*/ } } });
            Send(new INPUT { type = 1, u = new InputUnion { ki = new KEYBDINPUT { wScan = ch, dwFlags = 4 | KEYEVENTF_KEYUP } } });
        }
    }

    /// <summary>Presses a key combination like Ctrl+L (virtual-key codes, pressed in order, released in reverse).</summary>
    public static void Combo(params ushort[] vks)
    {
        foreach (var v in vks) Key(v, true);
        for (int i = vks.Length - 1; i >= 0; i--) Key(vks[i], false);
    }

    static bool IsExtended(ushort vk) => vk is 0x21 or 0x22 or 0x23 or 0x24 or 0x25 or 0x26 or 0x27 or 0x28 or 0x2D or 0x2E
        or 0xA3 or 0xA5 or 0x5B or 0x5C or 0x5D or 0x6F or 0x90 or (>= 0xAD and <= 0xB7);

    static void Send(INPUT i) => SendInput(1, new[] { i }, Marshal.SizeOf<INPUT>());

    const uint KEYEVENTF_EXTENDEDKEY = 1, KEYEVENTF_KEYUP = 2, KEYEVENTF_SCANCODE = 8, MOUSEEVENTF_MOVE = 1;

    [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public InputUnion u; }
    [StructLayout(LayoutKind.Explicit)] struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
}

internal static class Win
{
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
    public const int SW_SHOWNOACTIVATE = 4;

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int max);
    struct RECT { public int Left, Top, Right, Bottom; }

    /// <summary>True when the foreground window covers its whole monitor (a full-screen game), excluding the desktop itself.</summary>
    public static bool ForegroundIsFullscreen()
    {
        var h = GetForegroundWindow();
        if (h == IntPtr.Zero || !GetWindowRect(h, out var r)) return false;
        var sb = new System.Text.StringBuilder(64);
        GetClassName(h, sb, 64);
        var cls = sb.ToString();
        if (cls is "WorkerW" or "Progman" or "Shell_TrayWnd") return false;
        var screen = System.Windows.Forms.Screen.FromHandle(h).Bounds;
        return r.Left <= screen.Left && r.Top <= screen.Top && r.Right >= screen.Right && r.Bottom >= screen.Bottom;
    }

    /// <summary>A window of another program fills a whole screen, also when Home is in front of it: a game, most likely. Frames, tool windows
    /// and overlays that can't be clicked don't count, nor do windows that Windows hides (cloaked).</summary>
    public static bool AnyFullscreen()
    {
        bool any = false; int self = Environment.ProcessId;
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h) || IsIconic(h) || !GetWindowRect(h, out var r)) return true;
            long style = GetWindowLongPtr(h, -16).ToInt64(), ex = GetWindowLongPtr(h, -20).ToInt64();
            if ((style & 0xC00000) == 0xC00000 || (ex & 0x080000A0) != 0) return true;   // caption; tool window, click-through, never active
            if (DwmGetWindowAttribute(h, 14, out int cloaked, 4) == 0 && cloaked != 0) return true;
            GetWindowThreadProcessId(h, out uint pid); if (pid == self) return true;
            var sb = new System.Text.StringBuilder(64); GetClassName(h, sb, 64);
            if (sb.ToString() is "WorkerW" or "Progman" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return true;
            var screen = System.Windows.Forms.Screen.FromHandle(h).Bounds;
            any = r.Left <= screen.Left && r.Top <= screen.Top && r.Right >= screen.Right && r.Bottom >= screen.Bottom;
            return !any;
        }, IntPtr.Zero);
        return any;
    }
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int size);

    public static int ForegroundPid()
    {
        var h = GetForegroundWindow();
        if (h == IntPtr.Zero) return 0;
        GetWindowThreadProcessId(h, out uint pid);
        return (int)pid;
    }

    public static string? ForegroundProcessName()
    {
        try
        {
            var h = GetForegroundWindow();
            if (h == IntPtr.Zero) return null;
            GetWindowThreadProcessId(h, out uint pid);
            // Asked many times a second, and looking a name up makes Windows list every process: the last answer is kept while the same window is in front.
            var last = _frontName;
            if (last != null && last.Hwnd == h && last.Pid == pid) return last.Name;
            using var p = System.Diagnostics.Process.GetProcessById((int)pid);
            var name = p.ProcessName;
            _frontName = new FrontName(h, pid, name);
            return name;
        }
        catch { return null; }
    }
    sealed record FrontName(IntPtr Hwnd, uint Pid, string Name);
    static volatile FrontName? _frontName;
}
