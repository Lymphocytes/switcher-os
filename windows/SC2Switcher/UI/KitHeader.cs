using System.Drawing.Drawing2D;

namespace SC2Switcher.UI;

/// <summary>The parts that show the controller's state. The browser shares the rest of Kit, not these.</summary>
internal static partial class Kit
{
    /// <summary>Time at the top right with the controller's battery beside it. Returns the left edge of what it drew.</summary>
    public static float Clock(Graphics g, float u, float w, Engine? e, float top = 66)
    {
        var t = DateTime.Now.ToString("t"); var f = Theme.H(48 * u);
        float x = w - 96 * u - Theme.Width(g, t, f), my = (top + 29) * u;
        Theme.Line(g, t, f, L.Text, x, my);
        if (e != null) { x -= 60 * u; Battery(g, new RectangleF(x, my - 20 * u, 40 * u, 40 * u), e); }
        if (e != null && SC2Switcher.Shell.Replay.IsRecording)
        {
            var rf = Theme.T(28 * u, true); x -= 36 * u + Theme.Width(g, "Recording", rf);
            Theme.Line(g, "Recording", rf, L.Text, x, my);
            x -= 26 * u; Theme.Dot_(g, x + 8 * u, my, 9 * u, Theme.Bad);
        }
        return x;
    }

    public static void Battery(Graphics g, RectangleF r, Engine e)
    {
        if (!e.Connected) { Theme.Pic(g, "\uE7FC", r.Height, Theme.Fade(L.Mist, 0.55f), r); using var sl = new Pen(Theme.Bad, r.Height * 0.08f) { StartCap = LineCap.Round, EndCap = LineCap.Round }; g.DrawLine(sl, r.X + r.Width * .1f, r.Bottom - r.Height * .12f, r.Right - r.Width * .1f, r.Y + r.Height * .12f); return; }
        if (e.Battery < 0) { Theme.Pic(g, "\uE7FC", r.Height, L.Mist, r); return; }
        bool low = e.Battery <= 20 && !e.Charging;
        Theme.Pic(g, e.Charging ? "\uEA93" : e.Battery > 85 ? "\uF00E" : e.Battery > 55 ? "\uE83F" : e.Battery > 25 ? "\uF007" : "\uF006", r.Height, low ? Theme.Bad : L.Mist, r);
    }

    /// <summary>Screen name at the top left and the time at the top right. note: a quieter line after the name.</summary>
    public static void Header(Graphics g, float u, float w, string title, Engine? e, string? note = null)
    {
        float right = Clock(g, u, w, e) - 40 * u;
        var f = Theme.H(72 * u);
        float tw = Math.Min(Theme.Width(g, title, f) + 4 * u, right - 96 * u);
        Theme.Line(g, title, f, L.Text, new RectangleF(96 * u, 54 * u, tw, 92 * u));
        if (!string.IsNullOrEmpty(note)) Theme.Line(g, note, Theme.T(28 * u), L.Mist, new RectangleF(96 * u + tw + 28 * u, 68 * u, Math.Max(0, right - 96 * u - tw - 28 * u), 78 * u));
    }
}
