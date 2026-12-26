using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace LinkToSwitch.UI;

/// <summary>The darkened wallpaper behind every screen: made once per size and look, in the background.</summary>
internal static class Backdrop
{
    public enum Kind { Ribbons, Orbs, Waves }
    public sealed record Dynamic(string Name, Color A, Color B, Kind Kind, int Seed);

    public static readonly Dynamic[] Dynamics =
    {
        new("Aurora", Color.FromArgb(16, 124, 16), Color.FromArgb(0, 160, 140), Kind.Ribbons, 3),
        new("Nebula", Color.FromArgb(110, 40, 190), Color.FromArgb(220, 40, 140), Kind.Orbs, 7),
        new("Ocean", Color.FromArgb(0, 90, 200), Color.FromArgb(0, 190, 230), Kind.Waves, 11),
        new("Ember", Color.FromArgb(230, 90, 10), Color.FromArgb(200, 20, 40), Kind.Ribbons, 19),
        new("Rose", Color.FromArgb(220, 50, 120), Color.FromArgb(120, 50, 200), Kind.Waves, 23),
        new("Midnight", Color.FromArgb(20, 40, 120), Color.FromArgb(60, 90, 220), Kind.Orbs, 29),
        new("Forest", Color.FromArgb(20, 90, 40), Color.FromArgb(140, 200, 40), Kind.Waves, 31),
        new("Gold", Color.FromArgb(220, 160, 20), Color.FromArgb(230, 90, 20), Kind.Orbs, 37),
        new("Arctic", Color.FromArgb(60, 150, 220), Color.FromArgb(200, 230, 255), Kind.Ribbons, 41),
        new("Crimson", Color.FromArgb(180, 10, 30), Color.FromArgb(90, 20, 120), Kind.Waves, 43),
        new("Xbox", Color.FromArgb(16, 124, 16), Color.FromArgb(80, 200, 60), Kind.Orbs, 47),
        new("Deep blue", Color.FromArgb(0, 60, 160), Color.FromArgb(0, 112, 209), Kind.Waves, 59),
        new("Slate", Color.FromArgb(27, 60, 90), Color.FromArgb(60, 130, 180), Kind.Ribbons, 61),
        new("Red", Color.FromArgb(150, 0, 14), Color.FromArgb(230, 0, 18), Kind.Orbs, 67),
        new("Dusk", Color.FromArgb(240, 120, 60), Color.FromArgb(90, 40, 160), Kind.Ribbons, 53),
    };
    /// <summary>A look with its own colours gets them in its background too.</summary>
    static Dynamic Own(Dynamic d) => Theme.L.Base == null ? d : d with { A = Theme.L.GoDeep, B = Mix(Theme.L.GoDeep, Color.White, .22f) };

    static readonly object _lock = new();
    static Layer? _l; static string _key = "", _making = "";
    /// <summary>Raised on a background thread when a new picture is ready.</summary>
    public static event Action? Ready;

    static Layer Make(string wall, Size s, Color ink) => new(s.Width, s.Height, g =>
    {
        DrawDynamic(g, Own(Dynamics.FirstOrDefault(d => d.Name == wall) ?? Dynamics[0]), s.Width, s.Height);
        using var sh = new SolidBrush(Color.FromArgb(200, ink));
        g.FillRectangle(sh, 0, 0, s.Width, s.Height);
    });

    /// <summary>Fills the screen with the backdrop. Until it's ready the look's own colour stands in.</summary>
    public static void Draw(Graphics g, Size s)
    {
        if (s.Width <= 0 || s.Height <= 0) return;
        var wall = Theme.L.Wall; var ink = Theme.L.Ink; var key = $"{wall}|{Theme.L.Id}|{ink.ToArgb()}|{Theme.L.GoDeep.ToArgb()}|{s.Width}x{s.Height}";
        lock (_lock)
        {
            if (_key == key && _l != null) { _l.Put(g); return; }
            g.Clear(ink);
            if (_making == key) return;
            _making = key;
        }
        Task.Run(() =>
        {
            Layer? b = null; try { b = Make(wall, s, ink); } catch { }
            lock (_lock) { if (_making == key) { if (b != null) { _l?.Dispose(); _l = b; _key = key; b = null; } _making = ""; } }
            b?.Dispose();
            Ready?.Invoke();
        });
    }

    static Color Mix(Color a, Color b, float t) => Color.FromArgb(255, (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    static void Glow(Graphics g, RectangleF r, Color c)
    {
        using var path = new GraphicsPath();
        path.AddEllipse(r);
        using var br = new PathGradientBrush(path) { CenterColor = c, SurroundColors = new[] { Color.FromArgb(0, c) } };
        g.FillEllipse(br, r);
    }

    /// <summary>Soft shapes drawn small and scaled up (that's the blur), then crisp light lines on top.</summary>
    static void DrawDynamic(Graphics g, Dynamic d, int w, int h)
    {
        var rnd = new Random(d.Seed);
        int sw = Math.Max(32, w / 6), sh = Math.Max(18, h / 6);
        using (var small = new Bitmap(sw, sh, PixelFormat.Format32bppPArgb))
        {
            using (var sg = Graphics.FromImage(small))
            {
                sg.SmoothingMode = SmoothingMode.AntiAlias;
                using (var bg = new LinearGradientBrush(new Rectangle(0, 0, sw, sh), Mix(d.A, Color.Black, 0.72f), Color.FromArgb(255, 4, 4, 8), 70f))
                    sg.FillRectangle(bg, 0, 0, sw, sh);
                switch (d.Kind)
                {
                    case Kind.Orbs:
                        for (int i = 0; i < 7; i++)
                        {
                            float r = sh * (0.35f + (float)rnd.NextDouble() * 0.7f);
                            float cx = sw * (float)rnd.NextDouble(), cy = sh * (float)(rnd.NextDouble() * 0.9);
                            Glow(sg, new RectangleF(cx - r, cy - r, r * 2, r * 2), Color.FromArgb(120 + rnd.Next(80), i % 2 == 0 ? d.A : d.B));
                        }
                        break;
                    case Kind.Ribbons:
                        for (int i = 0; i < 5; i++)
                        {
                            using var pen = new Pen(Color.FromArgb(110 + rnd.Next(90), i % 2 == 0 ? d.A : d.B), sh * (0.08f + (float)rnd.NextDouble() * 0.16f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                            float y0 = sh * (float)(0.1 + rnd.NextDouble() * 0.8);
                            sg.DrawBezier(pen, -sw * 0.1f, y0, sw * 0.3f, y0 - sh * (float)(rnd.NextDouble() - 0.2), sw * 0.65f, y0 + sh * (float)(rnd.NextDouble() - 0.6), sw * 1.1f, sh * (float)rnd.NextDouble());
                        }
                        Glow(sg, new RectangleF(sw * 0.4f, -sh * 0.4f, sw * 0.8f, sh * 1.1f), Color.FromArgb(120, d.B));
                        break;
                    case Kind.Waves:
                        for (int i = 0; i < 4; i++)
                        {
                            using var path = new GraphicsPath();
                            float baseY = sh * (0.45f + i * 0.14f), amp = sh * (0.08f + (float)rnd.NextDouble() * 0.1f), ph = (float)(rnd.NextDouble() * Math.PI * 2);
                            var pts = new List<PointF>();
                            for (int x = -2; x <= sw + 2; x += 2) pts.Add(new PointF(x, baseY + amp * (float)Math.Sin(x / (float)sw * Math.PI * (1.5 + i * 0.4) + ph)));
                            pts.Add(new PointF(sw + 2, sh + 2)); pts.Add(new PointF(-2, sh + 2));
                            path.AddPolygon(pts.ToArray());
                            using var br = new SolidBrush(Color.FromArgb(70 + i * 25, Mix(i % 2 == 0 ? d.A : d.B, Color.Black, i * 0.18f)));
                            sg.FillPath(br, path);
                        }
                        Glow(sg, new RectangleF(sw * 0.1f, -sh * 0.5f, sw * 0.9f, sh), Color.FromArgb(90, d.B));
                        break;
                }
            }
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(small, new Rectangle(0, 0, w, h));
        }

        // fine light lines and a little sparkle, drawn sharp at full size
        rnd = new Random(d.Seed * 7);
        float unit = h / 1080f;
        for (int i = 0; i < 9; i++)
        {
            using var pen = new Pen(Color.FromArgb(18 + rnd.Next(40), Mix(i % 2 == 0 ? d.A : d.B, Color.White, 0.5f)), (1 + rnd.Next(3)) * unit);
            float y0 = h * (float)rnd.NextDouble();
            g.DrawBezier(pen, -20, y0, w * 0.35f, y0 + h * (float)(rnd.NextDouble() - 0.5) * 0.6f, w * 0.7f, y0 + h * (float)(rnd.NextDouble() - 0.5) * 0.6f, w + 20, h * (float)rnd.NextDouble());
        }
        for (int i = 0; i < 60; i++)
        {
            float x = w * (float)rnd.NextDouble(), y = h * (float)rnd.NextDouble(), r = (0.8f + (float)rnd.NextDouble() * 1.8f) * unit;
            using var b = new SolidBrush(Color.FromArgb(25 + rnd.Next(70), 255, 255, 255));
            g.FillEllipse(b, x - r, y - r, r * 2, r * 2);
        }
    }
}
