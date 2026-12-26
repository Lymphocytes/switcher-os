using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using SC2Switcher.Native;
using SC2Switcher.Shell.Hub;
using SC2Switcher.UI;

namespace SC2Switcher.Shell.Perf;

/// <summary>
/// Frame rate and load in a corner of the screen while a game is in front. Drawn once a second in a small see-through window of
/// our own that clicks go through; without a game in front, or switched off, nothing of it runs.
/// </summary>
internal static class PerfOverlay
{
    public static readonly (string Name, string Sub)[] Levels =
    {
        ("Off", "Nothing on screen"),
        ("Frame rate", "Only the frames per second"),
        ("Standard", "Frame rate, processor and graphics, in one line"),
        ("Detailed", "Adds slow frames, watts, heat and memory"),
        ("Full", "Everything, with a graph of the last frames"),
    };
    public static readonly string[] Places = { "Top right", "Top left", "Bottom left", "Bottom right" };

    static Config? _c;
    static Glass? _w;
    static IntPtr _game, _asked; static bool _askedIsGame, _busy;
    static ulong _idle, _total; static double _cpu = -1;

    public static int Level => Math.Clamp(_c?.OwnOverlay ?? 0, 0, Levels.Length - 1);
    public static int Place => Math.Clamp(_c?.OwnOverlayPlace ?? 0, 0, Places.Length - 1);

    public static void Start(Config c) { _c = c; Task.Run(FrameTrace.CleanUp); }

    public static void SetLevel(int i) { if (_c == null) return; _c.OwnOverlay = i; _c.Save(); Show(); }
    public static void SetPlace(int i) { if (_c == null) return; _c.OwnOverlayPlace = i; _c.Save(); Show(); }

    /// <summary>Once a second, on the interface thread.</summary>
    public static void Tick(bool menuOpen)
    {
        if (_c == null) return;
        if (Level == 0 && _game == IntPtr.Zero && !menuOpen) return;
        if (!menuOpen) _game = GameInFront();
        else if (_game != IntPtr.Zero && (!IsWindow(_game) || IsIconic(_game))) _game = IntPtr.Zero;
        Show(!menuOpen);
    }

    /// <summary>The window in front when it's a game's. A window seen for the first time is looked up in the background.</summary>
    static IntPtr GameInFront()
    {
        var h = Win.GetForegroundWindow();
        if (h == IntPtr.Zero) return IntPtr.Zero;
        if (h == _asked) return _askedIsGame ? h : IntPtr.Zero;
        Win.GetWindowThreadProcessId(h, out uint pid);
        if (pid == Environment.ProcessId || _busy) return IntPtr.Zero;
        _busy = true;
        Task.Run(() => { bool g = false; try { g = WindowFit.IsGameWindow(h); } catch { } _askedIsGame = g; _asked = h; _busy = false; });
        return IntPtr.Zero;
    }

    static void Show(bool onTop = false)
    {
        if (_game == IntPtr.Zero || Level == 0)
        {
            FrameTrace.Follow(0); _total = 0; _cpu = -1;
            if (_w != null) { _w.Dispose(); _w = null; }
            return;
        }
        Win.GetWindowThreadProcessId(_game, out uint pid);
        FrameTrace.Follow((int)pid);
        if (Level >= 2) Sensors.StartForGame();
        try
        {
            var screen = Screen.FromHandle(_game).Bounds;
            using var pic = Draw(Read(), Level, Kit.Unit(screen.Size));
            int gap = (int)(16 * Kit.Unit(screen.Size));
            var at = new Point(Place is 0 or 3 ? screen.Right - pic.Width - gap : screen.Left + gap, Place is 0 or 1 ? screen.Top + gap : screen.Bottom - pic.Height - gap);
            _w ??= new Glass();
            _w.Put(pic, at);
            if (!_w.Visible) { _w.Show(); onTop = true; }
            if (onTop) Win.SetWindowPos(_w.Handle, Win.HWND_TOPMOST, 0, 0, 0, 0, Win.SWP_NOMOVE | Win.SWP_NOSIZE | Win.SWP_NOACTIVATE);
        }
        catch (Exception e) { Program.Trace("performance overlay: " + e.Message); }
    }

    // ------------------------------------------------------------------ the numbers

    internal sealed record Numbers(double Fps, double Low, float[] Graph, double Cpu, double? CpuWatts, double? Gpu, double? GpuTemp, double? GpuWatts, double Ram, double RamAll, double? Vram);

    /// <summary>The numbers for one program as a line of text, for checking.</summary>
    internal static string Probe(int pid)
    {
        _c ??= new Config { OwnOverlay = 4 }; FrameTrace.Follow(pid); Sensors.StartForGame(); var n = Read();
        return $"{DateTime.Now:HH:mm:ss} fps {n.Fps:0.0} low {n.Low:0.0} frames {n.Graph.Length} cpu {n.Cpu:0}% {n.CpuWatts:0} W gpu {n.Gpu:0}% {n.GpuTemp:0} C {n.GpuWatts:0} W ram {n.Ram:0.0}/{n.RamAll:0.0} vram {n.Vram:0.0} own cpu {System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime.TotalMilliseconds:0} ms {FrameTrace.Problem}";
    }

    static Numbers Read()
    {
        var (fps, low, graph) = FrameTrace.Read(Level == 4 ? 180 : 0);
        double ram = 0, all = 0;
        if (Level >= 2)
        {
            GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
            ulong total = kernel + user; // the kernel's time has the idle time in it
            if (_total != 0 && total - _total > 2_000_000) { _cpu = 100.0 * (1 - (double)(idle - _idle) / (total - _total)); _idle = idle; _total = total; }
            else if (_total == 0) { _idle = idle; _total = total; }
            var m = new MEMORYSTATUSEX { Length = 64 };
            if (GlobalMemoryStatusEx(ref m)) { all = m.TotalPhys / 1073741824.0; ram = all - m.AvailPhys / 1073741824.0; }
        }
        return new(fps, low, graph, _cpu, Sensors.CpuWatts, Sensors.GpuLoad, Sensors.GpuTemp, Sensors.GpuWatts, ram, all, Sensors.VideoMemory);
    }

    // ------------------------------------------------------------------ the picture

    static readonly Color Back = Color.FromArgb(178, 8, 10, 14), Dim = Color.FromArgb(205, 214, 224);

    internal static Bitmap Draw(Numbers n, int level, float u)
    {
        string fps = n.Fps > 0 ? n.Fps.ToString("0") : "–";
        var green = Theme.Knob(Hue.Green); var blue = Theme.Knob(Hue.Blue); var amber = Theme.Knob(Hue.Amber); var pink = Theme.Knob(Hue.Pink);
        var cpu = n.Cpu >= 0 ? $"{n.Cpu:0}%" : "–"; var gpu = n.Gpu is { } l ? $"{l:0}%" : null;
        var rows = new List<(string Label, Color Tint, string[] Cells)>();
        string? T() => n.GpuTemp is { } t ? $"{t:0}°C" : null;
        if (level <= 2)
        {
            rows.Add(("FPS", green, new[] { fps }));
            if (level == 2)
            {
                rows.Add(("CPU", blue, new[] { cpu }));
                var g2 = new[] { gpu, T() }.Where(s => s != null).Select(s => s!).ToArray();
                if (g2.Length > 0) rows.Add(("GPU", amber, g2));
            }
        }
        else
        {
            rows.Add(("FPS", green, new[] { fps, n.Fps > 0 ? $"{1000 / n.Fps:0.0} ms" : "" }));
            rows.Add(("1% low", green, new[] { n.Low > 0 ? n.Low.ToString("0") : "–" }));
            rows.Add(("CPU", blue, new[] { cpu, "", n.CpuWatts is { } w ? $"{w:0} W" : "" }));
            if (gpu != null || n.GpuTemp != null || n.GpuWatts != null) rows.Add(("GPU", amber, new[] { gpu ?? "–", T() ?? "", n.GpuWatts is { } gw ? $"{gw:0} W" : "" }));
            if (n.RamAll > 0) rows.Add(("Memory", pink, new[] { $"{n.Ram:0.0} of {n.RamAll:0} GB" }));
            if (n.Vram is { } v) rows.Add(("Video memory", pink, new[] { $"{v:0.0} GB" }));
        }
        var lf = Theme.T(24 * u, true); var vf = Theme.T(26 * u, true);
        float pad = 16 * u, line = 38 * u, gap = 12 * u;
        using var probe = new Bitmap(1, 1); using var pg = Graphics.FromImage(probe); Theme.Setup(pg);
        float W(string s, Font f) => Theme.Width(pg, s, f);
        // Every cell has room for its widest number, so the box doesn't jump around.
        static string Widest(string s) => System.Text.RegularExpressions.Regex.Replace(s, "[0-9–]+(?=%|°| W|$)", m => m.Value.Length > 3 ? m.Value : "000");
        float w2, h2;
        float labels = 0; var cols = new float[3];
        if (level <= 2) { w2 = pad * 2 - 26 * u; foreach (var r in rows) w2 += 26 * u + W(r.Label, lf) + r.Cells.Sum(c => 10 * u + W(Widest(c), vf)); h2 = 50 * u; }
        else
        {
            foreach (var r in rows) { labels = Math.Max(labels, W(r.Label, lf)); if (r.Cells.Length > 1) for (int i = 0; i < r.Cells.Length; i++) cols[i] = Math.Max(cols[i], W(Widest(r.Cells[i]), vf)); }
            float body = Math.Max(cols.Sum() + gap * 2, rows.Max(r => r.Cells.Length == 1 ? W(r.Cells[0], vf) : 0));
            w2 = pad * 2 + labels + 22 * u + body; h2 = pad * 1.4f + rows.Count * line + (level == 4 ? 104 * u : 0);
        }
        var pic = new Bitmap(Math.Max(1, (int)Math.Ceiling(w2)), Math.Max(1, (int)Math.Ceiling(h2)), PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(pic); Theme.Setup(g);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; // see-through behind: no coloured letter edges
        g.Clear(Color.Transparent);
        Theme.Fill(g, new RectangleF(0, 0, pic.Width, pic.Height), 14 * u * Math.Min(1, Theme.L.Corner), Back);
        if (level <= 2)
        {
            float x = pad, y = h2 / 2;
            foreach (var r in rows)
            {
                Theme.Line(g, r.Label, lf, r.Tint, x, y); x += W(r.Label, lf);
                foreach (var c in r.Cells) { float cw = W(Widest(c), vf); x += 10 * u; Theme.Line(g, c, vf, Color.White, x + cw - W(c, vf), y); x += cw; }
                x += 26 * u;
            }
            return pic;
        }
        float ly = pad * 0.7f + line / 2;
        foreach (var r in rows)
        {
            Theme.Line(g, r.Label, lf, r.Tint, pad, ly);
            float x = pad + labels + 22 * u;
            if (r.Cells.Length == 1 && r.Label != "1% low") Theme.Line(g, r.Cells[0], vf, Color.White, x, ly);
            else for (int i = 0; i < r.Cells.Length; i++) { Theme.Line(g, r.Cells[i], vf, i == 0 ? Color.White : Dim, x + cols[i] - W(r.Cells[i], vf), ly); x += cols[i] + gap; }
            ly += line;
        }
        if (level == 4) Graph(g, new RectangleF(pad, ly - line / 2 + 8 * u, pic.Width - pad * 2, 86 * u), n.Graph, green, u);
        return pic;
    }

    /// <summary>One line, left to right: low is quick, a peak is a frame that took long. The faint line is the usual frame.</summary>
    static void Graph(Graphics g, RectangleF r, float[] ms, Color c, float u)
    {
        Theme.Fill(g, r, 6 * u * Math.Min(1, Theme.L.Corner), Color.FromArgb(60, 255, 255, 255));
        if (ms.Length < 3) return;
        var s = (float[])ms.Clone(); Array.Sort(s);
        float mid = Math.Max(0.5f, s[s.Length / 2]), top = Math.Max(mid * 3, Math.Min(s[^1], mid * 6)) * 1.05f;
        var pts = new PointF[ms.Length];
        for (int i = 0; i < ms.Length; i++) pts[i] = new(r.X + 3 * u + (r.Width - 6 * u) * i / (ms.Length - 1), r.Bottom - 4 * u - (r.Height - 8 * u) * Math.Min(1, ms[i] / top));
        float my = r.Bottom - 4 * u - (r.Height - 8 * u) * (mid / top);
        using (var faint = new Pen(Color.FromArgb(90, 255, 255, 255), 1.5f * u)) g.DrawLine(faint, r.X, my, r.Right, my);
        using var pen = new Pen(c, 2.5f * u) { LineJoin = LineJoin.Round };
        g.DrawLines(pen, pts);
    }

    /// <summary>For checking the look: each level with made-up numbers, over a grey picture.</summary>
    public static void Render(string dir)
    {
        var rnd = new Random(4); var gr = Enumerable.Range(0, 180).Select(i => 16.7f + (float)rnd.NextDouble() * 2 + (i is 60 or 131 ? 22 : 0)).ToArray();
        var all = new Numbers(60, 52, gr, 34, 41, 97, 71, 142, 9.4, 16, 5.2); var few = new Numbers(0, 0, Array.Empty<float>(), 8, null, null, null, null, 12.1, 32, null);
        using var b = new Bitmap(1000, 1240); using var g = Graphics.FromImage(b); g.Clear(Color.FromArgb(96, 120, 90));
        for (int side = 0; side < 2; side++) { float y = 20; for (int l = 1; l < Levels.Length; l++) { using var p = Draw(side == 0 ? all : few, l, 1); g.DrawImage(p, 20 + side * 500, y); y += p.Height + 20; } }
        b.Save(Path.Combine(dir, "performance-overlay.png"));
    }

    // ------------------------------------------------------------------ the window

    /// <summary>A window made only of its picture, see-through where the picture is. Never takes the focus or a click.</summary>
    sealed class Glass : Form
    {
        public Glass() { FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Text = "Performance overlay"; }
        protected override bool ShowWithoutActivation => true;
        // see-through, clicks pass, not in Alt+Tab, never focused, on top
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000 | 0x8; return cp; } }

        public void Put(Bitmap pic, Point at)
        {
            IntPtr dc = CreateCompatibleDC(IntPtr.Zero), bmp = pic.GetHbitmap(Color.FromArgb(0)), old = SelectObject(dc, bmp);
            try
            {
                var size = pic.Size; var from = Point.Empty; uint blend = 0x01FF0000; // the picture's own see-through
                if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref at, ref size, dc, ref from, 0, ref blend, 2)) Program.Trace("performance overlay: window error " + Marshal.GetLastWin32Error());
            }
            finally { SelectObject(dc, old); DeleteObject(bmp); DeleteDC(dc); }
        }
    }

    [StructLayout(LayoutKind.Sequential)] struct MEMORYSTATUSEX { public uint Length, Load; public ulong TotalPhys, AvailPhys, TotalPage, AvailPage, TotalVirt, AvailVirt, AvailExt; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr screen, ref Point at, ref Size size, IntPtr dc, ref Point from, uint key, ref uint blend, uint flags);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
}
