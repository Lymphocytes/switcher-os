// ShakeCursor: KDE-style "shake the mouse to find it".
// Wiggle the mouse quickly and the pointer grows, then shrinks back when you stop.
// No window, no tray icon. Polls the cursor position ~60 times a second.
// It reads the current cursor scheme from the registry, so it works with any theme.
// Stop it with stop-shake.ps1 (or end ShakeCursor.exe in Task Manager); cursors are restored on exit.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

static class ShakeCursor
{
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr v);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadImage(IntPtr h, string name, uint type, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool SetSystemCursor(IntPtr h, uint id);
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint a, uint b, IntPtr c, uint d);
    [DllImport("user32.dll")] static extern uint GetDpiForSystem();
    [DllImport("user32.dll")] static extern IntPtr CopyImage(IntPtr h, uint type, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyCursor(IntPtr h);

    const uint IMAGE_CURSOR = 2, LR_LOADFROMFILE = 0x10, SPI_SETCURSORS = 0x57;

    // Animated busy cursors (.ani) are left alone: they are big files and too slow to reload every frame.
    static readonly string[] Names = { "Arrow", "IBeam", "Crosshair", "UpArrow", "SizeNWSE", "SizeNESW", "SizeWE",
        "SizeNS", "SizeAll", "No", "Hand", "Help", "Pin", "Person" };
    static readonly uint[] Ids = { 32512, 32513, 32515, 32516, 32642, 32643, 32644,
        32645, 32646, 32648, 32649, 32651, 32671, 32672 };
    static string[] paths = new string[14];

    // Tuning
    const int WindowMs = 350;        // how far back we look for a shake
    const double PathRatio = 2.6;    // path length vs. bounding-box diagonal (back-and-forth makes this big)
    const int MinReversals = 3;      // direction changes within the window
    const double Grow = 2.0;         // how much bigger the pointer gets (capped at 256 px, Windows' max)
    const int HoldMs = 500;          // stay big this long after the shaking stops
    const int Steps = 6;             // animation steps each way

    struct Sample { public int X, Y; public long T; }

    static bool enlarged;
    static readonly string Log = Environment.GetEnvironmentVariable("SHAKE_LOG"); // optional debug log

    static void Restore()
    {
        if (enlarged) { SystemParametersInfo(SPI_SETCURSORS, 0, IntPtr.Zero, 0); enlarged = false; }
    }

    // Reads the current scheme and the real on-screen pointer size (Accessibility size x display scaling).
    static int ReadScheme()
    {
        int baseSize = 32;
        using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Cursors"))
        {
            for (int i = 0; i < Names.Length; i++)
            {
                var p = k == null ? null : k.GetValue(Names[i]) as string;
                paths[i] = string.IsNullOrEmpty(p) || p.EndsWith(".ani", StringComparison.OrdinalIgnoreCase) ? null : Environment.ExpandEnvironmentVariables(p);
            }
            object b = k == null ? null : k.GetValue("CursorBaseSize");
            if (b is int && (int)b >= 16) baseSize = (int)b;
        }
        uint dpi = 96; try { dpi = GetDpiForSystem(); } catch { }
        return (int)Math.Round(baseSize * dpi / 96.0);
    }

    // Frames of the three everyday pointers (Arrow, IBeam, Hand) are kept ready so the grow/shrink is smooth.
    // Every other pointer only switches at full size.
    static readonly int[] Common = { 0, 1, 10 };
    static readonly Dictionary<string, IntPtr> cache = new Dictionary<string, IntPtr>();

    static IntPtr Frame(int i, int size)
    {
        string key = paths[i] + "|" + size;
        IntPtr h;
        if (!cache.TryGetValue(key, out h))
        {
            if (cache.Count > 60) { foreach (var v in cache.Values) DestroyCursor(v); cache.Clear(); }
            h = LoadImage(IntPtr.Zero, paths[i], IMAGE_CURSOR, size, size, LR_LOADFROMFILE);
            if (h == IntPtr.Zero) return IntPtr.Zero;
            cache[key] = h;
        }
        return CopyImage(h, IMAGE_CURSOR, size, size, 0); // SetSystemCursor takes ownership, so hand it a copy
    }

    static void ApplySize(int size, bool all)
    {
        for (int i = 0; i < Names.Length; i++)
        {
            if (paths[i] == null) continue;
            bool common = Array.IndexOf(Common, i) >= 0;
            IntPtr h;
            if (common) h = Frame(i, size);
            else if (all) h = LoadImage(IntPtr.Zero, paths[i], IMAGE_CURSOR, size, size, LR_LOADFROMFILE);
            else continue;
            bool ok = h != IntPtr.Zero && SetSystemCursor(h, Ids[i]);
            if (Log != null) System.IO.File.AppendAllText(Log, DateTime.Now.ToString("HH:mm:ss.fff") + " size " + size + " " + Names[i] + " h=" + h + " ok=" + ok + "\r\n");
        }
        enlarged = true;
    }

    static void Main()
    {
        bool created;
        var mutex = new Mutex(true, @"Local\ShakeCursorKdeStyle", out created);
        if (!created) return;
        try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { } // per-monitor v2: real pixel sizes

        AppDomain.CurrentDomain.ProcessExit += (s, e) => Restore();
        AppDomain.CurrentDomain.UnhandledException += (s, e) => Restore();
        SystemEvents.SessionEnding += (s, e) => Restore();

        var hist = new List<Sample>(64);
        long holdUntil = 0;
        int level = 0; // 0 = normal, Steps = fully enlarged
        int baseSize = 32, bigSize = 64;
        var clock = System.Diagnostics.Stopwatch.StartNew();

        // Warm up the animation frames so even the first shake is smooth
        baseSize = ReadScheme(); bigSize = Math.Min(256, (int)(baseSize * Grow));
        for (int s = 1; s <= Steps; s++) foreach (int i in Common) if (paths[i] != null) DestroyCursor(Frame(i, baseSize + (bigSize - baseSize) * s / Steps));

        while (true)
        {
            Thread.Sleep(15);
            long now = clock.ElapsedMilliseconds;
            POINT p;
            if (!GetCursorPos(out p)) continue;

            if (hist.Count == 0 || hist[hist.Count - 1].X != p.X || hist[hist.Count - 1].Y != p.Y)
                hist.Add(new Sample { X = p.X, Y = p.Y, T = now });
            while (hist.Count > 0 && now - hist[0].T > WindowMs) hist.RemoveAt(0);

            bool shaking = false;
            if (hist.Count >= 6)
            {
                double path = 0; int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue;
                int rev = 0, lastDx = 0, lastDy = 0;
                for (int i = 0; i < hist.Count; i++)
                {
                    var s = hist[i];
                    if (s.X < minX) minX = s.X; if (s.X > maxX) maxX = s.X;
                    if (s.Y < minY) minY = s.Y; if (s.Y > maxY) maxY = s.Y;
                    if (i == 0) continue;
                    int dx = s.X - hist[i - 1].X, dy = s.Y - hist[i - 1].Y;
                    path += Math.Sqrt((double)dx * dx + (double)dy * dy);
                    if (Math.Abs(dx) > 2) { int sx = Math.Sign(dx); if (lastDx != 0 && sx != lastDx) rev++; lastDx = sx; }
                    if (Math.Abs(dy) > 2) { int sy = Math.Sign(dy); if (lastDy != 0 && sy != lastDy) rev++; lastDy = sy; }
                }
                double diag = Math.Sqrt((double)(maxX - minX) * (maxX - minX) + (double)(maxY - minY) * (maxY - minY));
                double minPath = GetSystemMetrics(1) * 0.5; // half the screen height, in pixels
                shaking = rev >= MinReversals && path >= minPath && path >= PathRatio * Math.Max(diag, 1);
            }

            if (shaking)
            {
                holdUntil = now + HoldMs;
                if (level == 0)
                {
                    baseSize = ReadScheme();
                    bigSize = Math.Min(256, (int)(baseSize * Grow));
                }
            }

            int target = now < holdUntil ? Steps : 0;
            if (level != target && bigSize > baseSize)
            {
                level += target > level ? 1 : -1;
                if (level == 0) Restore(); // reload the exact original cursors
                else ApplySize(baseSize + (bigSize - baseSize) * level / Steps, level == Steps);
            }
        }
    }
}




