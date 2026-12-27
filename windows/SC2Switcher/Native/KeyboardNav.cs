using System.Runtime.InteropServices;

namespace SC2Switcher.Native;

/// <summary>
/// Arrow keys, Enter and Esc on a real keyboard drive the switcher's own screens and menus, like the D-pad and A.
/// Only while one of them has the controller (the same rule as for controller input); everywhere else the keys
/// go to the app as usual. Ctrl+Alt+Home works like the Home button, anywhere. Keys our own keyboard-and-mouse mode sends (injected) are left alone.
/// While the keyboard or a real mouse is what's in use, the guide at the bottom left names these keys instead of controller buttons. Typing in one of our own text boxes is left alone.
/// Also notes mouse clicks (for the on-screen keyboard, which opens only for a text box you clicked).
/// The hooks live on their own thread: a busy UI thread would otherwise make the whole mouse and keyboard lag.
/// </summary>
internal sealed class KeyboardNav : IDisposable
{
    readonly Func<NavKey, bool> _nav;
    readonly Action? _home;
    readonly HookProc _proc, _mouseProc;
    IntPtr _hook, _mouseHook;
    readonly Thread _thread;
    uint _threadId;
    /// <summary>When the left mouse button was last released over another app's window (TickCount64).</summary>
    public static long LastClickAt;
    /// <summary>Where the last click was, and the top-level window under it at that moment.</summary>
    public static System.Drawing.Point LastClickPoint;
    public static IntPtr LastClickRoot;
    /// <summary>A real mouse (not the controller's cursor) moved. Raised at most twice a second, off the hook thread.</summary>
    public static event Action? RealMouseMoved;
    static long _lastRealMove;
    bool _enterDown, _enterOurs;
    long _enterAt;

    /// <param name="nav">Returns true when a switcher screen took the key (it is then not passed on).</param>
    public KeyboardNav(Func<NavKey, bool> nav, Action? home = null)
    {
        _nav = nav;
        _home = home;
        _proc = Hook;   // keep the delegates alive
        _mouseProc = MouseHook;
        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            _threadId = GetCurrentThreadId();
            var mod = GetModuleHandle(null);
            _hook = SetWindowsHookEx(13 /* WH_KEYBOARD_LL */, _proc, mod, 0);
            _mouseHook = SetWindowsHookEx(14 /* WH_MOUSE_LL */, _mouseProc, mod, 0);
            ready.Set();
            while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0) { }
            if (_hook != IntPtr.Zero) UnhookWindowsHookEx(_hook);
            if (_mouseHook != IntPtr.Zero) UnhookWindowsHookEx(_mouseHook);
        }) { IsBackground = true, Name = "input hooks", Priority = ThreadPriority.Highest };
        _thread.Start();
        ready.Wait(3000);
    }

    IntPtr MouseHook(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0 && wParam == (IntPtr)0x0200 && RealMouseMoved != null) // WM_MOUSEMOVE
        {
            var m = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
            long now = Environment.TickCount64;
            if ((m.flags & 1 /* LLMHF_INJECTED */) == 0 && now - _lastRealMove > 500)
            {
                _lastRealMove = now;
                var h = RealMouseMoved;
                ThreadPool.QueueUserWorkItem(_ => { try { h?.Invoke(); } catch { } });
            }
        }
        if (code >= 0 && wParam == (IntPtr)0x0202) // WM_LBUTTONUP
        {
            try
            {
                var pt = Marshal.PtrToStructure<POINT>(lParam);
                var under = WindowFromPoint(pt);
                GetWindowThreadProcessId(under, out uint pid);
                if (pid != Environment.ProcessId)   // the keyboard's own keys don't count
                {
                    LastClickPoint = new System.Drawing.Point(pt.X, pt.Y);
                    LastClickRoot = GetAncestor(under, 2 /* GA_ROOT */);
                    LastClickAt = Environment.TickCount64;
                }
            }
            catch { }
        }
        return CallNextHookEx(_mouseHook, code, wParam, lParam);
    }

    /// <summary>A text box of ours has the keyboard focus (rename, search...): typing there stays typing.</summary>
    static bool OwnTextBoxFocused()
    {
        var fg = GetForegroundWindow();
        uint tid = GetWindowThreadProcessId(fg, out uint pid);
        if (pid != Environment.ProcessId) return false;
        var gti = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
        if (!GetGUIThreadInfo(tid, ref gti) || gti.hwndFocus == IntPtr.Zero) return false;
        var sb = new System.Text.StringBuilder(64);
        GetClassName(gti.hwndFocus, sb, 64);
        var cls = sb.ToString();
        return cls.Contains("EDIT", StringComparison.OrdinalIgnoreCase) || cls.Contains("RichEdit", StringComparison.OrdinalIgnoreCase);
    }

    IntPtr Hook(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0 && (wParam == (IntPtr)0x101 || wParam == (IntPtr)0x105) && Marshal.ReadInt32(lParam) == 0x0D) _enterDown = _enterOurs = false; // Enter let go
        if (code >= 0 && (wParam == (IntPtr)0x100 || wParam == (IntPtr)0x104)) // WM_KEYDOWN / WM_SYSKEYDOWN
        {
            var k = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
            bool injected = (k.flags & 0x10) != 0;
            bool mods = (GetAsyncKeyState(0x11) & 0x8000) != 0 || (GetAsyncKeyState(0x12) & 0x8000) != 0
                     || (GetAsyncKeyState(0x5B) & 0x8000) != 0 || (GetAsyncKeyState(0x5C) & 0x8000) != 0;
            bool ctrl = (GetAsyncKeyState(0x11) & 0x8000) != 0, alt = (GetAsyncKeyState(0x12) & 0x8000) != 0;
            // Ctrl+Alt+Home: Home on the controller (opens Home / the menu), for when no controller works.
            if (k.vkCode == 0x24 && ctrl && alt && !injected && _home != null) { try { _home(); } catch { } return (IntPtr)1; }
            if (!injected && k.vkCode is 0x1B or 0x0D or 0x25 or 0x26 or 0x27 or 0x28 && OwnTextBoxFocused()) return CallNextHookEx(_hook, code, wParam, lParam);
            if (k.vkCode == 0x1B && !injected && !mods) { try { if (_nav(NavKey.B)) return (IntPtr)1; } catch { } }   // Esc = B (back)
            // Del, Ins, Page Up and Down and F1 to F3 stand for X, Y, the bumpers, Menu, View and ••• (the guide at the bottom left names them).
            NavKey? nk = k.vkCode switch { 0x25 => NavKey.Left, 0x26 => NavKey.Up, 0x27 => NavKey.Right, 0x28 => NavKey.Down, 0x0D => NavKey.A,
                                           0x2E => NavKey.X, 0x2D => NavKey.Y, 0x21 => NavKey.LB, 0x22 => NavKey.RB, 0x70 => NavKey.Menu, 0x71 => NavKey.View, 0x72 => NavKey.QAM, _ => null };
            if (nk != null && k.vkCode is 0x2E or 0x2D && OwnTextBoxFocused()) nk = null;
            // Enter held down repeats: it counts once, or it would answer the "Press again" it just asked for.
            // Let go on the lock screen, where Windows doesn't tell us, it isn't held any more: a held key repeats all the time.
            long now = Environment.TickCount64;
            bool again = k.vkCode == 0x0D && SC2Switcher.Shell.HeldKeyRule.Held(_enterDown, now - _enterAt);
            if (k.vkCode == 0x0D && !injected) { if (!again) _enterOurs = false; _enterDown = true; _enterAt = now; }
            if (again && _enterOurs && !injected) return (IntPtr)1;
            if (nk != null && !injected && !mods)
            {
                try { if (_nav(nk.Value)) { _enterOurs |= k.vkCode == 0x0D; return (IntPtr)1; } } catch { }
            }
        }
        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    public void Dispose() { if (_threadId != 0) PostThreadMessage(_threadId, 0x0012 /* WM_QUIT */, IntPtr.Zero, IntPtr.Zero); }

    delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);
    [StructLayout(LayoutKind.Sequential)] struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr extra; }
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, HookProc fn, IntPtr mod, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string? name);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }
    [DllImport("user32.dll")] static extern int GetMessage(out MSG m, IntPtr h, uint min, uint max);
    [DllImport("user32.dll")] static extern bool PostThreadMessage(uint tid, uint msg, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData, flags, time; public IntPtr extra; }
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    struct GUITHREADINFO { public int cbSize, flags; public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret; public RECT rcCaret; }
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint tid, ref GUITHREADINFO info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int max);
}
