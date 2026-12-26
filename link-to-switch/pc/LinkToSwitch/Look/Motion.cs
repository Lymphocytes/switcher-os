using System.Runtime.InteropServices;

namespace LinkToSwitch.UI;

/// <summary>
/// Movement for one screen. While drawing, a screen asks for "where is this value now, on its way to its target";
/// if anything is still on its way when the drawing ends, another frame is asked for. When everything has arrived
/// nothing runs at all, so a screen that just sits there costs nothing.
/// </summary>
internal sealed class Motion
{
    struct Tween { public float From, To; public long At; public int Ms; public bool Over; }
    readonly Dictionary<string, Tween> _t = new();
    readonly System.Windows.Forms.Control _owner;
    readonly System.Windows.Forms.Timer _late = new() { Interval = 15 };
    bool _moving, _asked;
    /// <summary>Everything is at its target straight away (used for pictures and when a screen first opens).</summary>
    public bool Still;
    /// <summary>The part of the screen that moves. Null means all of it.</summary>
    public Func<Rectangle?>? Area;

    public Motion(System.Windows.Forms.Control owner)
    {
        _owner = owner;
        _late.Tick += (_, _) => { _late.Stop(); _asked = false; Redraw(); };
    }

    static float Out(float x) => 1 - (1 - x) * (1 - x) * (1 - x);
    static float Back(float x) { const float c = 1.3f; float y = x - 1; return 1 + (c + 1) * y * y * y + c * y * y; }
    static long Now => System.Diagnostics.Stopwatch.GetTimestamp();
    static float Since(long at) => (float)((Now - at) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);

    static float At(in Tween t)
    {
        float k = t.Ms <= 0 ? 1 : Math.Clamp(Since(t.At) / t.Ms, 0, 1);
        return t.From + (t.To - t.From) * (t.Over ? Back(k) : Out(k));
    }

    /// <summary>The value on its way to target. The first time a key is seen it starts at the target. over: go a little past and settle.</summary>
    public float To(string key, float target, int ms = 170, bool over = false)
    {
        if (Still || !_t.TryGetValue(key, out var t)) { _t[key] = new Tween { From = target, To = target }; return target; }
        if (t.To != target) { t = new Tween { From = At(t), To = target, At = Now, Ms = ms, Over = over }; _t[key] = t; }
        if (t.From == t.To) return t.To;
        if (Since(t.At) >= t.Ms) { t.From = t.To; _t[key] = t; return t.To; }
        _moving = true;
        return At(t);
    }

    /// <summary>Starts a value somewhere so the next To() glides from there.</summary>
    public void From(string key, float value) => _t[key] = new Tween { From = value, To = value };
    public void Forget(string prefix) { foreach (var k in _t.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList()) _t.Remove(k); }
    public void Clear() => _t.Clear();
    /// <summary>For things that keep moving by themselves (a loading lever).</summary>
    public void Keep() => _moving = true;

    /// <summary>How long drawing took lately, for the test log.</summary>
    public static int Frames; public static float Total, Worst;
    long _began;

    public void Begin() { _moving = false; _began = Now; }

    /// <summary>Call at the end of drawing.</summary>
    public void End()
    {
        float took = Since(_began); Frames++; Total += took; Worst = Math.Max(Worst, took);
        if (!_moving || _asked || !_owner.IsHandleCreated || !_owner.Visible) return;
        _asked = true;
        // The next frame waits for the screen's own refresh when it can, which is steadier than a timer.
        _owner.BeginInvoke(() =>
        {
            if (DwmFlushOk()) { _asked = false; Timers(); Redraw(); }
            else _late.Start();
        });
    }

    void Redraw()
    {
        if (_owner.IsDisposed || !_owner.Visible) return;
        if (Area?.Invoke() is { } r) _owner.Invalidate(r); else _owner.Invalidate();
    }

    /// <summary>
    /// Windows only hands out timer ticks when there's nothing else to do, and a screen that keeps moving always has something
    /// to do. So the ones that are due get their turn between two frames.
    /// </summary>
    static void Timers()
    {
        for (int i = 0; i < 8 && PeekMessage(out var m, IntPtr.Zero, 0x113, 0x113, 1); i++) DispatchMessage(ref m);
    }
    [StructLayout(LayoutKind.Sequential)] struct Msg { public IntPtr Hwnd; public uint Id; public IntPtr W, L; public uint Time; public int X, Y; public uint Private; }
    [DllImport("user32.dll", EntryPoint = "PeekMessageW")] static extern bool PeekMessage(out Msg m, IntPtr h, uint from, uint to, uint remove);
    [DllImport("user32.dll", EntryPoint = "DispatchMessageW")] static extern IntPtr DispatchMessage(ref Msg m);

    static bool _noFlush;
    static bool DwmFlushOk()
    {
        if (_noFlush) return false;
        long t = Now;
        try { if (DwmFlush() != 0) { _noFlush = true; return false; } } catch { _noFlush = true; return false; }
        // Some setups return at once instead of waiting; without this the screen would redraw as fast as it can.
        if (Since(t) < 1) Thread.Sleep(4);
        return true;
    }
    [DllImport("dwmapi.dll")] static extern int DwmFlush();
}
