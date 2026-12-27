using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Microsoft.Win32;
using SC2Switcher.UI;

namespace SC2Switcher.Shell;

/// <summary>
/// Home backgrounds: built-in animated-look "dynamic" pictures drawn here (no files needed), plain colours,
/// Windows' own wallpapers, your captures, or any picture you pick in Files.
/// Keys: "builtin:Name", "color:#RRGGBB" or a file path.
/// </summary>
internal static class Wallpaper
{
    public static event Action? Changed;
    public static void RaiseChanged() => Changed?.Invoke();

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

    /// <summary>What a moving wallpaper is called on screen. Its name in settings stays the same; the shared build shows no company names.</summary>
    public static string Shown(Dynamic d) => d.Name == "Xbox" ? "Green" : d.Name;

    public static readonly (string Name, Color C)[] Colours =
    {
        ("Green", Color.FromArgb(16, 124, 16)), ("Blue", Color.FromArgb(0, 99, 177)), ("Purple", Color.FromArgb(107, 70, 170)),
        ("Pink", Color.FromArgb(190, 0, 120)), ("Red", Color.FromArgb(180, 20, 30)), ("Orange", Color.FromArgb(210, 80, 10)),
        ("Gold", Color.FromArgb(190, 140, 0)), ("Teal", Color.FromArgb(0, 128, 140)), ("Slate", Color.FromArgb(60, 70, 85)),
        ("Graphite", Color.FromArgb(38, 38, 38)), ("Black", Color.FromArgb(0, 0, 0)),
    };

    public static string Hex(Color c) => $"color:#{c.R:X2}{c.G:X2}{c.B:X2}";

    /// <summary>The background that follows the theme.</summary>
    public const string FromTheme = "builtin:Theme";
    /// <summary>The key with "follow the theme" turned into the picture it means right now.</summary>
    public static string Resolve(string key) => key == FromTheme ? "builtin:" + Theme.L.Wall : key;

    public static string NameOf(string key)
    {
        if (key == FromTheme) return "Goes with the theme";
        if (key.StartsWith("builtin:")) return Dynamics.FirstOrDefault(x => x.Name == key[8..]) is { } d ? Shown(d) : key[8..];
        if (key.StartsWith("color:")) { var c = ParseColor(key); var m = Colours.FirstOrDefault(x => x.C.ToArgb() == c.ToArgb()); return m.Name ?? key[6..]; }
        return Path.GetFileNameWithoutExtension(key);
    }

    static Color ParseColor(string key) { try { return ColorTranslator.FromHtml(key[6..]); } catch { return Color.Black; } }

    public static IEnumerable<string> WindowsPictures()
    {
        var list = new List<string>();
        try
        {
            var cur = Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop", "WallPaper", null) as string;
            if (!string.IsNullOrEmpty(cur) && File.Exists(cur)) list.Add(cur);
        }
        catch { }
        var web = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Web");
        foreach (var sub in new[] { "Wallpaper", "Screen" })
        {
            var d = Path.Combine(web, sub);
            if (!Directory.Exists(d)) continue;
            try { list.AddRange(Directory.EnumerateFiles(d, "*.*", SearchOption.AllDirectories).Where(IsPicture)); } catch { }
        }
        return list.Distinct(StringComparer.OrdinalIgnoreCase).Take(40);
    }

    public static IEnumerable<string> Captures()
    {
        var dirs = new[]
        {
            Capture.RecordingsFolder,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots"),
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        var files = new List<FileInfo>();
        foreach (var d in dirs.Where(Directory.Exists))
            try { files.AddRange(new DirectoryInfo(d).EnumerateFiles("*.*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true }).Where(f => IsPicture(f.FullName))); } catch { }
        return files.GroupBy(f => f.FullName, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).OrderByDescending(f => f.LastWriteTime).Take(30).Select(f => f.FullName);
    }

    public static readonly string[] PictureExts = { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".jfif" }; // not .webp: the drawing code here can't open it
    public static bool IsPicture(string p) => PictureExts.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase);

    // ------------------------------------------------------------------ drawing

    /// <summary>The picture at this size. forHome adds the dark fade on the left and bottom that keeps Home's text readable.</summary>
    public static Bitmap Render(string key, int w, int h, bool forHome)
    {
        key = Resolve(key);
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.Clear(Color.Black);
        try
        {
            if (key.StartsWith("builtin:"))
            {
                var d = Dynamics.FirstOrDefault(x => x.Name.Equals(key[8..], StringComparison.OrdinalIgnoreCase)) ?? Dynamics[0];
                DrawDynamic(g, d, w, h);
            }
            else if (key.StartsWith("color:"))
            {
                var c = ParseColor(key);
                using var br = new LinearGradientBrush(new Rectangle(0, 0, w, h), Mix(c, Color.White, 0.08f), Mix(c, Color.Black, 0.55f), 60f);
                g.FillRectangle(br, 0, 0, w, h);
                Glow(g, new RectangleF(-w * 0.2f, -h * 0.5f, w * 1.0f, h * 1.2f), Color.FromArgb(70, Mix(c, Color.White, 0.3f)));
            }
            else if (File.Exists(key))
            {
                using var fs = File.OpenRead(key);
                using var src = Image.FromStream(fs);
                Upright(src);
                float sc = Math.Max((float)w / src.Width, (float)h / src.Height);
                g.DrawImage(src, (w - src.Width * sc) / 2, (h - src.Height * sc) / 2, src.Width * sc, src.Height * sc);
            }
        }
        catch { }
        if (forHome)
        {
            using (var left = new LinearGradientBrush(new Rectangle(0, 0, w, h), Color.FromArgb(150, 0, 0, 0), Color.FromArgb(20, 0, 0, 0), 0f))
                g.FillRectangle(left, 0, 0, w, h);
            using (var bottom = new LinearGradientBrush(new Rectangle(0, 0, w, h), Color.FromArgb(10, 0, 0, 0), Color.FromArgb(200, 0, 0, 0), 90f))
                g.FillRectangle(bottom, 0, 0, w, h);
        }
        return bmp;
    }

    /// <summary>Phones save a photo the way the sensor saw it, with a note saying which way is up.</summary>
    static void Upright(Image i)
    {
        const int Orientation = 0x0112;
        if (!i.PropertyIdList.Contains(Orientation) || i.GetPropertyItem(Orientation)?.Value is not { Length: >= 2 } v) return;
        var turn = BitConverter.ToUInt16(v, 0) switch
        {
            2 => RotateFlipType.RotateNoneFlipX, 3 => RotateFlipType.Rotate180FlipNone, 4 => RotateFlipType.Rotate180FlipX, 5 => RotateFlipType.Rotate90FlipX,
            6 => RotateFlipType.Rotate90FlipNone, 7 => RotateFlipType.Rotate270FlipX, 8 => RotateFlipType.Rotate270FlipNone, _ => RotateFlipType.RotateNoneFlipNone,
        };
        if (turn != RotateFlipType.RotateNoneFlipNone) i.RotateFlip(turn);
    }

    /// <summary>False for a picture that would leave Home black.</summary>
    public static bool Opens(string key)
    {
        if (key.StartsWith("builtin:") || key.StartsWith("color:")) return true;
        try { using var fs = File.OpenRead(key); using var i = Image.FromStream(fs, false, false); return i.Width > 0; } catch { return false; }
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
