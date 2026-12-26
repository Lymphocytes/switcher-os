using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace LinkToSwitch.UI;

/// <summary>The eight colours a row, tile or tab can have. A theme decides what each one looks like.</summary>
internal enum Hue { Green, Blue, Violet, Pink, Teal, Amber, Red, Grey }

internal enum KnobShape { Round, Square }
internal enum PlateStyle { Fill, FillEdge, GlowEdge, Gradient, DoubleEdge }
internal enum ButtonLook { Bright, DarkColour, DarkSymbols, Light, White }
internal enum PadFamily { Letters, PlayStation, Nintendo }

/// <summary>One look for the whole of Switcher OS. Every screen keeps its layout; only what's in here changes.</summary>
internal sealed class Look
{
    public string Id = "", Name = "", About = "";
    public Color Ink, Panel, Well, Tile, Key, Text, Mist, Go, GoDeep, Lit, Edge;
    public (Color Knob, Color Plate)[] Hues = Array.Empty<(Color, Color)>();
    public string TextFont = "SW Main", HeadFont = "SW Head", IconFont = "SW Icons Fill";
    public float Corner = 1, TextScale = 1, HeadScale = 1;
    public KnobShape Knob = KnobShape.Round;
    public PlateStyle Plate = PlateStyle.Fill;
    public ButtonLook Buttons = ButtonLook.Bright;
    public Color KnobInk;                 // the picture on a knob
    public string Wall = "Midnight";      // the Home background that goes with it
    public Color Dot;                     // its colour in the picker
    public string? Base;                  // the usual look it's closest to, for programs that only know those
}

/// <summary>The current look, its fonts, and the small drawing pieces every screen shares.</summary>
internal static class Theme
{
    static Color C(int rgb, int a = 255) => Color.FromArgb(a, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
    static (Color, Color)[] Same(int knob, int plate, int redKnob, int redPlate)
    {
        var a = new (Color, Color)[8];
        for (int i = 0; i < 8; i++) a[i] = i == (int)Hue.Red ? (C(redKnob), C(redPlate)) : (C(knob), C(plate));
        return a;
    }

    static readonly Look[] Usual =
    {
        new()
        {
            Id = "Switcher", Name = "Switcher OS", About = "The original deep blue look", TextScale = 0.92f, HeadScale = 0.83f,
            Ink = C(0x070d2b), Panel = C(0x0a1238), Well = C(0x18235c), Tile = C(0x1a2766), Key = C(0x25337c), Text = C(0xf4f6ff), Mist = C(0xb3bfec),
            Go = C(0x23d366), GoDeep = C(0x0b8f42), Lit = Color.White, Edge = C(0xf4f6ff), KnobInk = C(0x0a1030), Dot = C(0x5aa2ff),
            Hues = new[] { (C(0x2ddc70), C(0x0b8f42)), (C(0x5aa2ff), C(0x1c5ce0)), (C(0xab84ff), C(0x6b38e6)), (C(0xff72b0), C(0xd02a78)),
                           (C(0x2ad4c4), C(0x07857f)), (C(0xffb83d), C(0xb56400)), (C(0xff6a5a), C(0xcf3026)), (C(0xaab6e6), C(0x47549a)) },
        },
        new()
        {
            Id = "Xbox", Name = "Green", About = "Charcoal and green, outlined pictures",
            Ink = C(0x0e0f10), Panel = C(0x17181a), Well = C(0x2a2c2e), Tile = C(0x2d2f32), Key = C(0x3a3d40), Text = C(0xffffff), Mist = C(0xbdc1c6),
            Go = C(0x54b948), GoDeep = C(0x107c10), Lit = Color.White, Edge = C(0xffffff), KnobInk = C(0xffffff), Dot = C(0x107c10),
            Hues = Same(0x3b3e42, 0x107c10, 0x7a2b26, 0xb3261e),
            TextFont = "SW Green", HeadFont = "SW Green", IconFont = "SW Icons Regular", TextScale = 0.94f, HeadScale = 0.84f,
            Corner = 0.5f, Plate = PlateStyle.FillEdge, Buttons = ButtonLook.DarkColour, Wall = "Xbox",
        },
        new()
        {
            Id = "PlayStation", Name = "Midnight", About = "Midnight blue, light lines and a soft glow",
            Ink = C(0x05070f), Panel = C(0x0b101d), Well = C(0x1a2236), Tile = C(0x19233a), Key = C(0x25304b), Text = C(0xffffff), Mist = C(0xaebbd4),
            Go = C(0x3d9bff), GoDeep = C(0x0070d1), Lit = Color.White, Edge = C(0xffffff), KnobInk = C(0xffffff), Dot = C(0x0070d1),
            Hues = Same(0x233252, 0x0062b8, 0x5a2333, 0xb8274a),
            TextFont = "SW Midnight", HeadFont = "SW Midnight", IconFont = "SW Icons Light", TextScale = 0.92f, HeadScale = 0.84f,
            Corner = 1.1f, Plate = PlateStyle.GlowEdge, Buttons = ButtonLook.DarkSymbols, Wall = "Deep blue",
        },
        new()
        {
            Id = "Steam", Name = "Slate", About = "Slate blue with bright blue highlights",
            Ink = C(0x0e141b), Panel = C(0x171d25), Well = C(0x283340), Tile = C(0x23303e), Key = C(0x33424f), Text = C(0xffffff), Mist = C(0xa9b8c6),
            Go = C(0x59bf40), GoDeep = C(0x3c8f2a), Lit = Color.White, Edge = C(0xffffff), KnobInk = C(0x0e141b), Dot = C(0x1a9fff),
            Hues = Same(0x66c0f4, 0x1a77d4, 0xf08a7c, 0xc0392b),
            TextFont = "SW Slate", HeadFont = "SW Slate", IconFont = "SW Icons Fill", TextScale = 0.95f, HeadScale = 0.84f,
            Corner = 0.35f, Knob = KnobShape.Square, Plate = PlateStyle.Gradient, Buttons = ButtonLook.Light, Wall = "Slate",
        },
        new()
        {
            Id = "Nintendo", Name = "Red", About = "Charcoal and red with a neon blue edge",
            Ink = C(0x1b1b1d), Panel = C(0x28282b), Well = C(0x3c3c40), Tile = C(0x3a3a3e), Key = C(0x4b4b50), Text = C(0xffffff), Mist = C(0xc4c4ca),
            Go = C(0x00c3e3), GoDeep = C(0x008ba3), Lit = Color.White, Edge = C(0x2fe3ff), KnobInk = C(0x28282b), Dot = C(0xe60012),
            Hues = Same(0xf2f2f4, 0xd3000f, 0xffb3b3, 0x8c0a12),
            TextFont = "SW Red", HeadFont = "SW Red", IconFont = "SW Icons Bold", TextScale = 0.84f, HeadScale = 0.78f,
            Corner = 1.35f, Plate = PlateStyle.DoubleEdge, Buttons = ButtonLook.White, Wall = "Red",
        },
    };

    /// <summary>Every look in this build: the usual ones first.</summary>
    public static readonly Look[] Looks = Usual;

    // ------------------------------------------------------------------ which look is on

    public static Look L { get; private set; } = Looks[0];
    /// <summary>What the buttons of the controller in use are called.</summary>
    public static PadFamily Pad { get; private set; } = PadFamily.Letters;
    /// <summary>Raised on the interface thread after the look or the button names changed.</summary>
    public static event Action? Changed;
    public const string Match = "Match";
    const string SteamMark = "\uF00F";

    public static Look Find(string? id) => Looks.FirstOrDefault(l => l.Id.Equals(id ?? "", StringComparison.OrdinalIgnoreCase)) ?? Looks[0];

    public static PadFamily FamilyOf(string kind) =>
        kind.StartsWith("Dual", StringComparison.OrdinalIgnoreCase) || kind.Contains("PlayStation", StringComparison.OrdinalIgnoreCase) ? PadFamily.PlayStation
        : kind.Contains("Switch", StringComparison.OrdinalIgnoreCase) || kind.Contains("Nintendo", StringComparison.OrdinalIgnoreCase) || kind.Contains("Joy-Con", StringComparison.OrdinalIgnoreCase) ? PadFamily.Nintendo
        : PadFamily.Letters;

    /// <summary>The look that goes with a kind of controller, or null when it has none of its own.</summary>
    public static Look? ForPad(string kind)
    {
        if (kind.Length == 0) return null;
        return FamilyOf(kind) switch
        {
            PadFamily.PlayStation => Find("PlayStation"),
            PadFamily.Nintendo => Find("Nintendo"),
            _ => kind.Contains("Steam", StringComparison.OrdinalIgnoreCase) ? Find("Steam") : kind.Contains("Xbox", StringComparison.OrdinalIgnoreCase) ? Find("Xbox") : Looks[0],
        };
    }

    /// <summary>
    /// Picks the look from the setting and the controller in use. With no controller, "Match my controller" keeps the look it had,
    /// so a pad going to sleep doesn't repaint the screen.
    /// </summary>
    public static void Apply(string setting, string padKind)
    {
        var look = setting.Equals(Match, StringComparison.OrdinalIgnoreCase) ? ForPad(padKind) ?? L : Find(setting);
        var pad = padKind.Length > 0 ? FamilyOf(padKind) : Pad;
        if (ReferenceEquals(look, L) && pad == Pad) return;
        L = look; Pad = pad;
        Changed?.Invoke();
    }

    static string ShareFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwitcherBrowser", "look.txt");

    /// <summary>A look's own colours changed (an accent picked in its settings).</summary>
    public static void Recoloured() => Changed?.Invoke();

    /// <summary>Leaves the look where Switcher Browser (its own program) finds it.</summary>
    public static void Share()
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(ShareFile)!); File.WriteAllText(ShareFile, (L.Base ?? L.Id) + "|" + Pad); } catch { }
    }

    static DateTime _sharedAt;
    public static void Forget() => _sharedAt = default;
    /// <summary>In Switcher Browser: takes over the look the switcher left. True when it changed.</summary>
    public static bool Follow()
    {
        try
        {
            var at = File.GetLastWriteTimeUtc(ShareFile);
            if (at == _sharedAt) return false;
            var all = File.ReadAllText(ShareFile); if (all.Length == 0) return false; var p = all.Split('|', 3);
            var look = p.Length > 2 ? Read(p[0], p[2]) : Find(p[0]); _sharedAt = at; var pad = p.Length > 1 && Enum.TryParse<PadFamily>(p[1], out var f) ? f : Pad;
            if (ReferenceEquals(look, L) && pad == Pad) return false;
            L = look; Pad = pad;
            Changed?.Invoke();
            return true;
        }
        catch { return false; }
    }

    /// <summary>A look that Switcher OS spelled out in full, because it isn't one of the usual ones.</summary>
    static Look Read(string near, string json)
    {
        var n = Find(near);
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json); var r = doc.RootElement;
            string S(string k, string or) => r.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString()! : or;
            float F(string k, float or, float lo, float hi) => r.TryGetProperty(k, out var v) && v.TryGetSingle(out var x) ? Math.Clamp(x, lo, hi) : or;
            Color X(string k, Color or) => int.TryParse(S(k, ""), System.Globalization.NumberStyles.HexNumber, null, out int v) ? C(v & 0xffffff) : or;
            T E<T>(string k, T or) where T : struct, Enum => Enum.TryParse<T>(S(k, ""), out var v) && Enum.IsDefined(v) ? v : or;
            string Fam(string k, string or) => S(k, or) is { } f && f.StartsWith("SW ") ? f[3..] switch { "Xbox" => "SW Green", "Play" => "SW Midnight", "Steam" => "SW Slate", "Nin" => "SW Red", _ => f } : or; // Switcher OS up to 2.0 calls them by their old names
            var l = new Look
            {
                Id = n.Id, Name = n.Name, About = n.About, Base = n.Id, Ink = X("ink", n.Ink), Panel = X("panel", n.Panel), Well = X("well", n.Well), Tile = X("tile", n.Tile), Key = X("key", n.Key), Text = X("text", n.Text), Mist = X("mist", n.Mist),
                Go = X("go", n.Go), GoDeep = X("deep", n.GoDeep), Lit = X("lit", n.Lit), Edge = X("edge", n.Edge), KnobInk = X("knobInk", n.KnobInk), Dot = X("deep", n.Dot), Hues = n.Hues.ToArray(),
                TextFont = Fam("font", n.TextFont), HeadFont = Fam("head", n.HeadFont), IconFont = Fam("icons", n.IconFont), Corner = F("corner", n.Corner, 0, 2), TextScale = F("scale", n.TextScale, .6f, 1.4f), HeadScale = F("headScale", n.HeadScale, .6f, 1.4f),
                Knob = E("knob", n.Knob), Plate = E("plate", n.Plate), Buttons = E("buttons", n.Buttons), Wall = S("wall", n.Wall),
            };
            if (r.TryGetProperty("hues", out var h) && h.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                int i = 0; foreach (var v in h.EnumerateArray()) { if (i < l.Hues.Length && v.GetString() is { Length: 12 } t && int.TryParse(t[..6], System.Globalization.NumberStyles.HexNumber, null, out int a) && int.TryParse(t[6..], System.Globalization.NumberStyles.HexNumber, null, out int b)) l.Hues[i] = (C(a), C(b)); i++; }
            }
            return l;
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException) { return n; }
    }

    /// <summary>Draws one piece in another look (the theme picker's cards).</summary>
    public static void With(Look l, Action draw) { var was = L; L = l; try { draw(); } finally { L = was; } }

    // ------------------------------------------------------------------ colours

    public static Color Bg => L.Ink;
    public static Color Panel => L.Panel;
    public static Color Well => L.Well;
    public static Color Tile => L.Tile;
    public static Color TileHover => Mix(L.Tile, Color.White, 0.14f);
    public static Color Accent => L.GoDeep;
    public static Color AccentLight => L.Go;
    public static Color Text => L.Text;
    public static Color SubText => L.Mist;
    public static Color Warn => Color.FromArgb(255, 255, 184, 61);
    public static Color Bad => Color.FromArgb(255, 255, 122, 108);
    public static readonly Color BtnA = C(0x3ddc6c), BtnB = C(0xff5f52), BtnX = C(0x4f9dff), BtnY = C(0xffc53a);

    public static Color Knob(Hue h) => L.Hues[(int)h].Knob;
    public static Color Plate(Hue h) => L.Hues[(int)h].Plate;

    public static Color Mix(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0, 1);
        return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }
    public static Color Fade(Color c, float a) => Color.FromArgb((int)(c.A * Math.Clamp(a, 0, 1)), c);

    // ------------------------------------------------------------------ fonts (built in, so every PC looks the same)

    // One collection per file: with several in one, Windows drops some of them at random.
    static readonly List<PrivateFontCollection> _fonts = new();
    static readonly Dictionary<(string, bool), FontFamily> _families = LoadFonts();

    static Dictionary<(string, bool), FontFamily> LoadFonts()
    {
        var found = new Dictionary<(string, bool), FontFamily>();
        var asm = typeof(Theme).Assembly;
        foreach (var n in asm.GetManifestResourceNames().Where(n => n.EndsWith(".ttf")))
        {
            try
            {
                using var st = asm.GetManifestResourceStream(n)!;
                var data = new byte[st.Length];
                st.ReadExactly(data);
                var mem = Marshal.AllocCoTaskMem(data.Length); // stays allocated: GDI+ reads fonts from it for as long as the app runs
                Marshal.Copy(data, 0, mem, data.Length);
                var one = new PrivateFontCollection();
                one.AddMemoryFont(mem, data.Length);
                _fonts.Add(one); // kept, or its families stop working
                foreach (var f in one.Families) found[(f.Name, n.EndsWith("-b.ttf"))] = f;
            }
            catch { }
        }
        return found;
    }

    internal static FontFamily Family(string name, FontStyle style = FontStyle.Regular) => _families.TryGetValue((name, (style & FontStyle.Bold) != 0), out var f) || _families.TryGetValue((name, false), out f) ? f : FontFamily.GenericSansSerif;

    /// <summary>Fonts and formats for one thread: they're made once and kept (GDI+ objects can't be shared between threads).</summary>
    sealed class Kept
    {
        public readonly Dictionary<(string, float, FontStyle), Font> Fonts = new();
        public readonly StringFormat Left = Fmt(StringAlignment.Near), Mid = Fmt(StringAlignment.Center), Right = Fmt(StringAlignment.Far), Wrap = WrapFmt();
        static StringFormat Fmt(StringAlignment a) => new(StringFormat.GenericTypographic)
        {
            Alignment = a, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces,
        };
        static StringFormat WrapFmt() => new(StringFormat.GenericTypographic) { Trimming = StringTrimming.EllipsisWord, FormatFlags = 0 };
    }
    [ThreadStatic] static Kept? _kept;
    static Kept K => _kept ??= new Kept();

    static Font Get(string family, float px, FontStyle style)
    {
        px = MathF.Round(px * 4) / 4;
        var key = (family, px, style);
        if (!K.Fonts.TryGetValue(key, out var f))
        {
            if (K.Fonts.Count > 160) { foreach (var o in K.Fonts.Values) o.Dispose(); K.Fonts.Clear(); }
            K.Fonts[key] = f = new Font(Family(family, style), Math.Max(1, px), style, GraphicsUnit.Pixel);
        }
        return f;
    }

    /// <summary>Text at a size in screen pixels. Shared: never dispose it.</summary>
    public static Font T(float px, bool bold = false) => Get(L.TextFont, px * L.TextScale, bold ? FontStyle.Bold : FontStyle.Regular);
    /// <summary>Headings and big numbers. Shared: never dispose it.</summary>
    public static Font H(float px) => Get(L.HeadFont, px * L.HeadScale, FontStyle.Bold);
    /// <summary>Pictures. Shared: never dispose it.</summary>
    public static Font I(float px) => Get(L.IconFont, px, FontStyle.Regular);

    /// <summary>A font of your own at a point size (for code that disposes it).</summary>
    public static Font F(float size, FontStyle style = FontStyle.Regular) => new(Family(L.TextFont, style), size * L.TextScale, style, GraphicsUnit.Point);
    public static Font Glyphs(float size) => new(Family(L.IconFont), size, FontStyle.Regular, GraphicsUnit.Point);
    public static Font GlyphsPx(float px) => new(Family(L.IconFont), px, FontStyle.Regular, GraphicsUnit.Pixel);

    // Segoe names for the pictures; the built-in icon fonts answer to the same codes. F0xx are extra ones of our own.
    public const string GlyphGame = "\uE7FC", GlyphKeyboard = "\uE765", GlyphPower = "\uE7E8", GlyphSettings = "\uE713",
        GlyphLibrary = "\uE8F1", GlyphExit = "\uE7E8", GlyphBattery = "\uE83F", GlyphCharging = "\uEA93", GlyphPlug = "\uE839",
        GlyphBluetooth = "\uE702", GlyphWarn = "\uE7BA", GlyphCheck = "\uE73E", GlyphPlay = "\uE768", GlyphAdd = "\uE710",
        GlyphSteam = SteamMark, GlyphList = "\uF001", GlyphBackspace = "\uF002", GlyphShift = "\uF003", GlyphCopy = "\uF004", GlyphDots = "\uF005",
        GlyphPalette = "\uF009", GlyphPlayStation = "\uF100"; // the last one is drawn, not a letter

    // ------------------------------------------------------------------ shapes

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void Fill(Graphics g, RectangleF r, float radius, Color c)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        using var b = new SolidBrush(c);
        if (radius <= 0) { g.FillRectangle(b, r); return; }
        using var p = Round(r, radius);
        g.FillPath(b, p);
    }

    public static void Ring(Graphics g, RectangleF r, float radius, Color c, float width)
    {
        using var p = Round(r, radius);
        using var pen = new Pen(c, width);
        g.DrawPath(pen, p);
    }

    public static void Dot_(Graphics g, float cx, float cy, float r, Color c) { using var b = new SolidBrush(c); g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2); }

    public static void Setup(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
    }

    // ------------------------------------------------------------------ text

    public static float Width(Graphics g, string s, Font f) => s.Length == 0 ? 0 : g.MeasureString(s, f, PointF.Empty, K.Left).Width;

    /// <summary>One line of text, centred top to bottom in the box, cut with … when it doesn't fit. align: -1 left, 0 middle, 1 right.</summary>
    public static void Line(Graphics g, string s, Font f, Color c, RectangleF r, int align = -1)
    {
        if (s.Length == 0 || r.Width <= 1 || c.A == 0) return;
        using var b = new SolidBrush(c);
        // Text that just fits must not be cut by a rounding difference between measuring and drawing.
        if (align < 0) r.Width += 1; else if (align > 0) { r.X -= 1; r.Width += 1; }
        g.DrawString(s, f, b, r, align < 0 ? K.Left : align > 0 ? K.Right : K.Mid);
    }
    public static void Line(Graphics g, string s, Font f, Color c, float x, float midY) => Line(g, s, f, c, new RectangleF(x, midY - f.Size, 8000, f.Size * 2));

    public static void Para(Graphics g, string s, Font f, Color c, RectangleF r)
    {
        using var b = new SolidBrush(c);
        g.DrawString(s, f, b, r, K.Wrap);
    }

    /// <summary>How high a wrapped text gets at a width.</summary>
    public static float Tall(Graphics g, string s, Font f, float w) => g.MeasureString(s, f, new SizeF(w, 4000), K.Wrap).Height;

    /// <summary>A picture in the middle of a box.</summary>
    public static void Pic(Graphics g, string glyph, float px, Color c, RectangleF r)
    {
        if (glyph.Length == 0 || c.A == 0) return;
        if (glyph == GlyphPlayStation) { Shapes(g, r, px, c); return; }
        using var b = new SolidBrush(c);
        var f = I(px);
        r.Inflate(px, px); // never clipped or cut with an ellipsis
        g.DrawString(glyph, f, b, r, K.Mid);
    }

    /// <summary>Triangle, circle, cross and square: the PlayStation mode's picture.</summary>
    static void Shapes(Graphics g, RectangleF r, float px, Color c)
    {
        float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, d = px * 0.31f, q = px * 0.165f;
        using var pen = new Pen(c, Math.Max(1.4f, px * 0.075f)) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawPolygon(pen, new[] { new PointF(cx, cy - d - q), new PointF(cx + q, cy - d + q * .7f), new PointF(cx - q, cy - d + q * .7f) });
        g.DrawEllipse(pen, cx + d + px * .05f - q * .9f, cy - q * .9f, q * 1.8f, q * 1.8f);
        g.DrawLine(pen, cx - q * .8f, cy + d + px * .05f - q * .8f, cx + q * .8f, cy + d + px * .05f + q * .8f); g.DrawLine(pen, cx - q * .8f, cy + d + px * .05f + q * .8f, cx + q * .8f, cy + d + px * .05f - q * .8f);
        g.DrawRectangle(pen, cx - d - px * .05f - q * .85f, cy - q * .85f, q * 1.7f, q * 1.7f);
    }

    // ------------------------------------------------------------------ old-style prompts (a letter, its colour and a label), drawn the theme's way

    public static float PromptWidth(Graphics g, string label, Font font, float scale) => 26 * scale + 7 * scale + Width(g, label, font) + 20 * scale;

    public static float Prompt(Graphics g, float x, float y, string letter, Color color, string label, Font font, float scale)
    {
        float d = 26 * scale;
        float w = Kit.Button(g, letter, x, y - 2 * scale, d);
        Line(g, label, font, Text, x + w + 7 * scale, y - 2 * scale + d / 2);
        return w + 7 * scale + Width(g, label, font) + 20 * scale;
    }

    // ------------------------------------------------------------------ app icon

    /// <summary>The app icon (controller with a settings cog), at the size Windows wants for small icons unless given.</summary>
    public static Icon AppIcon(Size? size = null)
    {
        try
        {
            using var st = typeof(Theme).Assembly.GetManifestResourceStream("app.ico");
            if (st != null) return new Icon(st, size ?? SystemInformation.SmallIconSize);
        }
        catch { }
        return SystemIcons.Application;
    }
}
