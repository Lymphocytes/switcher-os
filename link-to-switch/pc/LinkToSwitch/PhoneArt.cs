using System.Drawing.Drawing2D;
using LinkCore;
using LinkToSwitch.UI;

namespace LinkToSwitch;

/// <summary>The linked phone, drawn in its own proportions and in the colours of the look: the time, what's playing and what's new on it.</summary>
internal static class PhoneArt
{
    /// <summary>How a maker's phones are shaped: their corners, where the front camera sits, and the metal around them.</summary>
    readonly record struct Shape(float Tall, float Round, float Hole, Color Metal);
    static Shape Of(Phone p)
    {
        float w = p.Facts.Num("sw"), h = p.Facts.Num("sh"), tall = w > 0 && h > 0 ? Math.Clamp(h / w, 1.6f, 2.45f) : 2.2f;
        static Color C(int v) => Color.FromArgb(255, v >> 16, (v >> 8) & 255, v & 255);
        return p.Facts.Str("maker").ToLowerInvariant() switch
        {
            "google" => new(tall, .15f, .5f, C(0xb9bcc0)), "samsung" => new(tall, .105f, .5f, C(0x9a9ea8)), "oneplus" => new(tall, .13f, .5f, C(0x6f7a78)), "nothing" => new(tall, .15f, .5f, C(0xd6d6d6)),
            "motorola" => new(tall, .12f, .5f, C(0x7d8594)), "sony" => new(tall, .07f, -1, C(0x4a4d52)), "xiaomi" or "redmi" or "poco" => new(tall, .12f, .5f, C(0x8c9198)), _ => new(tall, .13f, .5f, C(0xa3a8b2)),
        };
    }
    /// <summary>How high a phone of this width is.</summary>
    public static float Height(Phone p, float w) => w * Of(p).Tall;

    /// <param name="f">How far it's picked, 0 to 1.</param>
    public static void Draw(Graphics g, RectangleF r, Phone p, float f)
    {
        var L = Theme.L; var s = Of(p); float w = r.Width, k = w / 400f; float rad = w * s.Round; bool on = p.On;
        if (f > 0) for (int i = 5; i > 0; i--) Theme.Ring(g, RectangleF.Inflate(r, (4 + i * 3.4f) * k, (4 + i * 3.4f) * k), rad + (4 + i * 3.4f) * k, Theme.Fade(Theme.Plate(Hue.Blue), f * .16f), 6 * k);
        // the buttons on its side, the metal, the glass
        var metal = Theme.Mix(s.Metal, L.Ink, .18f); float b = 5 * k;
        Theme.Fill(g, new RectangleF(r.Right - b, r.Y + r.Height * .19f, b * 1.9f, r.Height * .075f), b * .8f, Theme.Mix(metal, Color.Black, .25f)); Theme.Fill(g, new RectangleF(r.Right - b, r.Y + r.Height * .3f, b * 1.9f, r.Height * .135f), b * .8f, Theme.Mix(metal, Color.Black, .25f));
        using (var path = Theme.Round(r, rad)) using (var br = new LinearGradientBrush(RectangleF.Inflate(r, 1, 1), Theme.Mix(metal, Color.White, .45f), Theme.Mix(metal, Color.Black, .45f), 55f)) g.FillPath(br, path);
        Theme.Fill(g, RectangleF.Inflate(r, -4 * k, -4 * k), rad - 4 * k, Color.Black);
        var sc = RectangleF.Inflate(r, -13 * k, -13 * k); float sr = Math.Max(2, rad - 13 * k);
        using (var path = Theme.Round(sc, sr))
        {
            Theme.Fill(g, sc, sr, Theme.Mix(L.Ink, Color.Black, on ? .1f : .45f));
            using (var br = new LinearGradientBrush(RectangleF.Inflate(sc, 1, 1), Theme.Fade(Theme.Plate(Hue.Blue), on ? .95f : .2f), Theme.Fade(L.Ink, .2f), 68f)) g.FillPath(br, path);
            // two soft hills, the same on every look, in its colours
            var st = g.Save(); g.SetClip(path, CombineMode.Intersect);
            using (var hill = new SolidBrush(Theme.Fade(L.GoDeep, on ? .5f : .12f))) g.FillEllipse(hill, sc.X - w * .55f, sc.Bottom - w * .62f, w * 1.35f, w * 1.1f);
            using (var hill = new SolidBrush(Theme.Fade(Theme.Mix(Theme.Plate(Hue.Blue), L.Ink, .45f), on ? .8f : .2f))) g.FillEllipse(hill, sc.X + w * .2f, sc.Bottom - w * .45f, w * 1.3f, w);
            g.Restore(st);
        }
        if (s.Hole >= 0) { Theme.Dot_(g, sc.X + sc.Width * s.Hole, sc.Y + 27 * k, 11 * k, Color.Black); Theme.Dot_(g, sc.X + sc.Width * s.Hole + 2 * k, sc.Y + 25 * k, 3.4f * k, Color.FromArgb(255, 30, 38, 58)); }
        var ink = on ? Color.White : Theme.Fade(Color.White, .55f); float pad = sc.X + 30 * k + sr * .15f, end = sc.Right - 30 * k - sr * .15f;
        if (p.Battery >= 0 && on) { Battery(g, new RectangleF(end - 34 * k, sc.Y + 18 * k, 34 * k, 18 * k), p, ink); }
        Theme.Line(g, DateTime.Now.ToString("t"), Theme.H(68 * k), ink, new RectangleF(sc.X, sc.Y + 78 * k, sc.Width, 84 * k), 0);
        Theme.Line(g, DateTime.Now.ToString("ddd d MMMM"), Theme.T(22 * k), Theme.Fade(ink, .85f), new RectangleF(sc.X, sc.Y + 156 * k, sc.Width, 32 * k), 0);
        float y = sc.Y + 214 * k, x = sc.X + 16 * k, iw = sc.Width - 32 * k;
        if (!on) { Theme.Line(g, "Not linked", Theme.T(24 * k, true), ink, new RectangleF(sc.X, y + 30 * k, sc.Width, 40 * k), 0); return; }
        float room = sc.Bottom - 44 * k; var card = Theme.Fade(Theme.Mix(L.Ink, L.Tile, .55f), .86f); float cr = 20 * k;
        if (p.Media is { } m && y + 96 * k < room)
        {
            var c = new RectangleF(x, y, iw, 92 * k); Theme.Fill(g, c, cr, card); var ar = new RectangleF(c.X + 12 * k, c.Y + 12 * k, 68 * k, 68 * k);
            if (m.Art.Length > 0 && Pics.Get(p, "art", m.Art, 256) is { } a) { var st = g.Save(); using (var cl = Theme.Round(ar, 10 * k)) g.SetClip(cl, CombineMode.Intersect); g.DrawImage(a, ar); g.Restore(st); } else { Theme.Fill(g, ar, 10 * k, L.Well); Theme.Pic(g, "\uE767", 32 * k, L.Mist, ar); }
            Two(g, k, m.Title.Length > 0 ? m.Title : m.App, m.Artist, ar.Right + 14 * k, c); y = c.Bottom + 12 * k;
        }
        foreach (var n in p.Notices.Where(n => !n.Quiet).Take(6))
        {
            if (y + 78 * k > room) break; var c = new RectangleF(x, y, iw, 78 * k); Theme.Fill(g, c, cr, card); var ir = new RectangleF(c.X + 14 * k, c.Y + 17 * k, 44 * k, 44 * k);
            if (Pics.Get(p, "icon", n.Pkg, 96) is { } i) g.DrawImage(i, ir); else Theme.Fill(g, ir, 11 * k, L.Well);
            Two(g, k, n.Title.Length > 0 ? n.Title : n.App, n.Text.Replace('\n', ' '), ir.Right + 14 * k, c); y = c.Bottom + 10 * k;
        }
        Theme.Fill(g, new RectangleF(sc.X + sc.Width / 2 - 62 * k, sc.Bottom - 17 * k, 124 * k, 6 * k), 3 * k, Theme.Fade(Color.White, .8f));
    }
    static void Two(Graphics g, float k, string a, string b, float x, RectangleF c)
    {
        float w = c.Right - x - 14 * k, y = c.Y + c.Height / 2; Theme.Line(g, a, Theme.T(22 * k, true), Color.White, new RectangleF(x, y - 29 * k, w, 30 * k)); Theme.Line(g, b, Theme.T(20 * k), Theme.Fade(Color.White, .75f), new RectangleF(x, y + 1 * k, w, 28 * k));
    }

    public static void Battery(Graphics g, RectangleF r, Phone p, Color c)
    {
        float t = r.Height * .13f; var box = new RectangleF(r.X, r.Y, r.Width * .9f, r.Height); Theme.Ring(g, box, r.Height * .3f, c, t); Theme.Fill(g, new RectangleF(box.Right + t * .6f, r.Y + r.Height * .3f, r.Width * .07f, r.Height * .4f), t * .5f, c);
        var full = RectangleF.Inflate(box, -t * 1.7f, -t * 1.7f); full.Width *= Math.Clamp(p.Battery / 100f, .06f, 1); Theme.Fill(g, full, r.Height * .12f, p.Charging ? Theme.L.Go : p.Battery <= 15 ? Theme.Warn : c);
    }

    /// <summary>The words that go with it: the model when the name doesn't say it, and how it's linked.</summary>
    public static string Model(Phone p) { var m = p.Device.Model; return m.Length == 0 || p.Name.Contains(m, StringComparison.OrdinalIgnoreCase) ? "" : m; }
    public static string Net(Phone p) => !p.On ? p.Device.LastSeen > default(DateTime) ? "Last seen " + MainForm.Ago(p.Device.LastSeen.ToLocalTime()) : "Not linked" : p.Facts.Str("net") switch { "wifi" => "Linked over Wi-Fi", "mobile" => "Linked, on mobile data", _ => "Linked" };

    // ------------------------------------------------------------------ the card for the controller menu

    static Bitmap? _card; static string _made = "";
    /// <summary>The phone with its name, as one picture with a clear background. Menus put it on their own colours.</summary>
    public const float CardW = 624, CardH = 250;
    public static Bitmap Card(Phone p)
    {
        var L = Theme.L; var key = string.Join("|", L.Id, L.Ink.ToArgb(), L.GoDeep.ToArgb(), DateTime.Now.ToString("t"), p.Device.Id, p.Name, p.On, p.Battery, p.Charging, p.Facts.Str("net"), p.Facts.Str("carrier"), p.Media?.Title, p.Media?.Art, p.Media?.Art.Length > 0 && Pics.Get(p, "art", p.Media.Art, 256) != null,
            string.Join(",", p.Notices.Where(n => !n.Quiet).Take(2).Select(n => n.Key + n.Text.GetHashCode() + (Pics.Get(p, "icon", n.Pkg, 96) != null))));
        if (_card != null && key == _made) return _card;
        const float u = 1.4f; var b = new Bitmap((int)(CardW * u), (int)(CardH * u), System.Drawing.Imaging.PixelFormat.Format32bppPArgb) { Tag = "card" };
        using (var g = Graphics.FromImage(b))
        {
            Theme.Setup(g); g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; float pw = 214 * u; var at = new RectangleF(16 * u, 12 * u, pw, Height(p, pw));
            Draw(g, at, p, 0);
            float x = at.Right + 30 * u, w = CardW * u - x, ty = 30 * u; var mist = Theme.Fade(Color.White, .8f);
            Theme.Line(g, p.Name, Theme.H(42 * u), Color.White, new RectangleF(x, ty, w, 52 * u)); ty += 54 * u;
            if (Model(p) is { Length: > 0 } m) { Theme.Line(g, m, Theme.T(24 * u), mist, new RectangleF(x, ty, w, 32 * u)); ty += 34 * u; }
            Theme.Line(g, Net(p), Theme.T(24 * u), mist, new RectangleF(x, ty, w, 32 * u)); ty += 34 * u;
            if (p.On && p.Facts.Str("carrier") is { Length: > 0 } c) { Theme.Line(g, c, Theme.T(24 * u), mist, new RectangleF(x, ty, w, 32 * u)); ty += 34 * u; }
            if (p.On && p.Battery >= 0) { Battery(g, new RectangleF(x, ty + 12 * u, 46 * u, 23 * u), p, Color.White); Theme.Line(g, p.Battery + "%" + (p.Charging ? ", charging" : ""), Theme.T(26 * u, true), Color.White, new RectangleF(x + 60 * u, ty + 6 * u, w - 60 * u, 36 * u)); }
        }
        _made = key; return _card = b;
    }
}
