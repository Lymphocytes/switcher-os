using System.Drawing.Drawing2D;
using SC2Switcher.Mapping;

namespace SC2Switcher.UI;

/// <summary>Draws a layout's on-screen menu: on top of the game, and small in the editor.</summary>
internal static class MenuArt
{
    /// <summary>Where the menu goes on a screen, in the same units as the screen. A ring is square; a grid and a bar are as wide as they need.</summary>
    public static RectangleF Place(RectangleF screen, VirtualMenu m)
    {
        float k = screen.Height / 1080f * (float)Math.Clamp(m.Size, 20, 400) / 100; int n = Count(m); SizeF s;
        if (m.Kind == MenuKind.Radial) s = new(520 * k, 520 * k);
        else if (m.Kind == MenuKind.Touch) { int cols = LayoutRun.Columns(n), rows = (n + cols - 1) / cols; s = new(cols * 170 * k, rows * 130 * k); }
        else s = new(n * 132 * k, 150 * k);
        float f = Math.Min(1, Math.Min(screen.Width * .98f / s.Width, screen.Height * .98f / s.Height)); s = new(s.Width * f, s.Height * f);
        return new(Math.Clamp(screen.X + (float)m.X / 100 * screen.Width - s.Width / 2, screen.X, screen.Right - s.Width), Math.Clamp(screen.Y + (float)m.Y / 100 * screen.Height - s.Height / 2, screen.Y, screen.Bottom - s.Height), s.Width, s.Height);
    }
    static int Count(VirtualMenu m) => Math.Max(1, m.Kind == MenuKind.Radial ? m.Items.Count : Math.Min(16, m.Items.Count));

    public static void Draw(Graphics g, RectangleF screen, VirtualMenu m, int picked, PadLayout? l, float alpha)
    {
        var L = Theme.L; var r = Place(screen, m); int n = Count(m); bool ps = Theme.Pad == PadFamily.PlayStation; Color A(Color c) => Theme.Fade(c, alpha);
        void Item(List<Command> c, RectangleF box, float f)
        {
            var cmd = c.FirstOrDefault(); string text = cmd == null ? "" : Commands.NameOf(cmd, l, ps); if (text.EndsWith(" key")) text = text[..^4]; bool pic = cmd?.Icon is { Length: > 0 }; bool label = m.Labels || !pic; float d = Math.Min(box.Width, box.Height) * (label ? .5f : .7f);
            if (pic) Theme.Pic(g, cmd!.Icon!, d * .8f, A(f > .5f ? Color.White : Kit.OnTile(LayoutScreen.HueOf(cmd))), new RectangleF(box.X + (box.Width - d * .8f) / 2, label ? box.Y + box.Height * .08f : box.Y + (box.Height - d * .8f) / 2, d * .8f, d * .8f));
            if (!label || text.Length == 0) return;
            float size = Math.Max(9, box.Height * (pic ? .22f : .26f)); var font = Theme.T(size, true); while (size > box.Height * .095f && Theme.Width(g, text, font) > box.Width) font = Theme.T(size *= .9f, true);
            Theme.Line(g, text, font, A(f > .5f ? Color.White : L.Text), pic ? new RectangleF(box.X, box.Y + box.Height * .56f, box.Width, box.Height * .4f) : box, 0);
        }
        var back = A(Color.FromArgb(235, L.Panel)); var hot = A(L.GoDeep);
        if (m.Kind == MenuKind.Radial)
        {
            var c = new PointF(r.X + r.Width / 2, r.Y + r.Height / 2); float R = r.Width / 2, inner = R * .34f, part = 360f / n;
            using (var b = new SolidBrush(back)) { using var ring = new GraphicsPath(); ring.AddEllipse(r); ring.AddEllipse(c.X - inner, c.Y - inner, inner * 2, inner * 2); g.FillPath(b, ring); }
            if (picked >= 0 && picked < n) { using var p = new GraphicsPath(); float a0 = -90 + picked * part - part / 2; var o = RectangleF.Inflate(r, R * .03f, R * .03f); if (n == 1) { p.AddEllipse(o); p.AddEllipse(c.X - inner, c.Y - inner, inner * 2, inner * 2); } else { p.AddArc(o, a0 + 1, part - 2); p.AddArc(new RectangleF(c.X - inner, c.Y - inner, inner * 2, inner * 2), a0 + part - 1, -(part - 2)); p.CloseFigure(); } using var b = new SolidBrush(hot); g.FillPath(b, p); }
            else if (n > 1) { using var pen = new Pen(A(Theme.Fade(L.Edge, .5f)), Math.Max(1, R * .006f)); for (int i = 0; i < n; i++) { double a = (-90 + (i + .5) * part) * Math.PI / 180; g.DrawLine(pen, c.X + (float)Math.Cos(a) * inner, c.Y + (float)Math.Sin(a) * inner, c.X + (float)Math.Cos(a) * R, c.Y + (float)Math.Sin(a) * R); } }
            float at = R * (n > 12 ? .76f : .68f), bw = Math.Min(R * .46f, (float)(2 * at * Math.Sin(Math.PI / Math.Max(n, 2))) * .92f), bh = Math.Min(bw, R * .4f);
            for (int i = 0; i < Math.Min(n, m.Items.Count); i++) { double a = i * 2 * Math.PI / n; Item(m.Items[i], new RectangleF(c.X + (float)Math.Sin(a) * at - bw / 2, c.Y - (float)Math.Cos(a) * at - bh / 2, bw, bh), i == picked ? 1 : 0); }
            if (m.Center.Count > 0) { Theme.Dot_(g, c.X, c.Y, inner * .9f, picked == -2 ? hot : back); Item(m.Center, new RectangleF(c.X - inner * .62f, c.Y - inner * .5f, inner * 1.24f, inner), picked == -2 ? 1 : 0); }
            return;
        }
        int cs = m.Kind == MenuKind.Touch ? LayoutRun.Columns(n) : n, rs = (n + cs - 1) / cs; float w = r.Width / cs, h = r.Height / rs, gap = Math.Min(w, h) * .06f;
        for (int i = 0; i < Math.Min(n, m.Items.Count); i++)
        {
            var b = new RectangleF(r.X + i % cs * w + gap / 2, r.Y + i / cs * h + gap / 2, w - gap, h - gap); if (i == picked) b.Inflate(gap / 2, gap / 2); Theme.Fill(g, b, Math.Min(w, h) * .14f, i == picked ? hot : back); if (i == picked) Theme.Ring(g, b, Math.Min(w, h) * .14f, A(L.Text), gap * .3f); Item(m.Items[i], RectangleF.Inflate(b, -gap, -gap), i == picked ? 1 : 0);
        }
    }
}
