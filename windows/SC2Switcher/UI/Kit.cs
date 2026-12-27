using System.Drawing.Drawing2D;

namespace SC2Switcher.UI;

/// <summary>What one row of a list shows. Every list in the switcher is made of these.</summary>
internal struct RowLook
{
    public string Glyph; public Image? Image; public Hue Hue;
    public string Title, Sub;
    public string? Value;
    public bool? On;          // a lever
    public float? Level;      // a slider
    public bool Fixed;        // the slider only shows something, so it has no knob to move
    public Action<RectangleF>? Slid; // told where the slider is, for the mouse
    public string? End;       // a small picture at the far right
    public bool Dim;          // can't be picked right now
    public string Key;        // names the lever, so it can swing
    public string? Header;    // a group's name instead of a row
    public float Height;      // units, when it isn't the list's own row height
    public bool Long;         // the second line may wrap
    public Action<Graphics, RectangleF, float>? Paint; // draws the whole row itself; the number is how lit it is
}

/// <summary>The parts every screen is built from, drawn the way the current look wants them.</summary>
internal static partial class Kit
{
    static Look L => Theme.L;

    /// <summary>Screen units: the layouts are drawn for 1920 by 1080 and scale from there.</summary>
    public static float Unit(Size s) => Math.Min(s.Width / 1920f, s.Height / 1080f);

    // ------------------------------------------------------------------ controller buttons

    /// <summary>What a button is called on the controller in use, or with the PlayStation and Nintendo looks on that brand's own.</summary>
    static PadFamily Family => L.Id == "PlayStation" ? PadFamily.PlayStation : Theme.Pad;

    /// <summary>The keyboard or mouse is in use: the guide names keys. Set by the engine.</summary>
    public static volatile bool Keys;
    /// <summary>With Keys: it's the mouse rather than the keyboard, so picking and going back are drawn as mouse buttons and the wheel is named.</summary>
    public static volatile bool Mouse;

    /// <summary>A small mouse with one part lit: 0 left button, 1 right button, 2 the wheel. Returns its width.</summary>
    static float MouseIcon(Graphics g, int part, float x, float y, float d)
    {
        float w = d * 0.66f, h = d * 0.94f, top = y + (d - h) / 2, split = top + h * 0.42f, rad = w / 2;
        var body = new RectangleF(x, top, w, h);
        bool dark = L.Buttons is ButtonLook.DarkColour or ButtonLook.DarkSymbols;
        Color shell = dark ? Color.FromArgb(255, 20, 27, 42) : L.Buttons == ButtonLook.White ? Color.White : Color.FromArgb(255, 205, 214, 247);
        Color line = dark ? Color.FromArgb(170, 255, 255, 255) : Color.FromArgb(255, 40, 44, 60), lit = L.Go;
        using var path = Theme.Round(body, rad);
        using (var sb = new SolidBrush(shell)) g.FillPath(sb, path);
        var state = g.Save();
        g.SetClip(path, CombineMode.Intersect);
        using (var lb = new SolidBrush(lit))
        {
            if (part == 0) g.FillRectangle(lb, x, top, w / 2, split - top);
            else if (part == 1) g.FillRectangle(lb, x + w / 2, top, w / 2, split - top);
        }
        g.Restore(state);
        using var pen = new Pen(line, Math.Max(1.2f, d * 0.045f));
        g.DrawPath(pen, path);
        g.DrawLine(pen, x, split, x + w, split);
        if (part == 2)
        {
            var wheel = new RectangleF(x + w / 2 - d * 0.075f, top + h * 0.1f, d * 0.15f, h * 0.27f);
            Theme.Fill(g, wheel, d * 0.075f, lit);
        }
        else g.DrawLine(pen, x + w / 2, top, x + w / 2, split);
        return w;
    }

    /// <summary>The key that does what this controller button does, or null when there's none.</summary>
    static string? KeyFor(string b) => b switch
    {
        "A" => "Enter", "B" => "Esc", "X" => "Del", "Y" => "Ins", "LB" => "PgUp", "RB" => "PgDn",
        "Menu" => "F1", "View" => "F2", "Dots" => "F3", "Left" => "←", "Right" => "→", "Home" => "Ctrl Alt Home", _ => null,
    };

    public static int Step(int sel, int d, int count) => ListStep.Step(sel, d, count);
    public static int Step(int sel, int d, int count, Func<int, bool> ok) => ListStep.Step(sel, d, count, ok);

    static (string Text, string? Glyph) NameOf(string b)
    {
        var f = Family;
        if (b is "Left" or "Right") return ("", b == "Left" ? "\uE76B" : "\uE76C");
        if (f == PadFamily.PlayStation)
            return b switch { "LB" => ("L1", null), "RB" => ("R1", null), "LT" => ("L2", null), "RT" => ("R2", null), "Menu" => ("", "\uF001"), "View" => ("", "\uF004"), "Dots" => ("•••", null), "Home" => ("PS", null), _ => (b, null) };
        bool n = f == PadFamily.Nintendo || L.Id == "Nintendo";
        // Only a real Nintendo controller has its letters the other way round; the look alone must never name the wrong button.
        if (f == PadFamily.Nintendo) b = b switch { "A" => "B", "B" => "A", "X" => "Y", "Y" => "X", _ => b };
        if (n) return b switch { "LB" => ("L", null), "RB" => ("R", null), "LT" => ("ZL", null), "RT" => ("ZR", null), "Menu" => ("", "\uE710"), "View" => ("", "\uE921"), "Dots" => ("•••", null), "Home" => ("", "\uE80F"), _ => (b, null) };
        return b switch { "Menu" => ("", "\uF001"), "View" => ("", "\uF004"), "Dots" => ("•••", null), "Home" => ("", L.Id == "Steam" ? Theme.GlyphSteam : "\uE80F"), _ => (b, null) };
    }

    static Color Letter(string b) => b switch { "A" => Theme.BtnA, "B" => Theme.BtnB, "X" => Theme.BtnX, "Y" => Theme.BtnY, _ => Theme.L.Text };

    public static float ButtonWidth(Graphics g, string b, float d)
    {
        if (Keys && Mouse && b is "A" or "B" or "Wheel") return d * 0.66f;
        if (Keys && KeyFor(b) is { } key) return Math.Max(d * 1.12f, Theme.Width(g, key, Theme.T(d * 0.46f, true)) + d * 0.62f);
        var (t, gl) = NameOf(b);
        if (gl != null || t.Length <= 1) return d;
        return Math.Max(d, Theme.Width(g, t, Theme.T(d * 0.5f, true)) + d * 0.55f);
    }

    /// <summary>One controller button, d high. Returns its width.</summary>
    public static float Button(Graphics g, string b, float x, float y, float d)
    {
        if (Keys && Mouse && b is "A" or "B" or "Wheel") return MouseIcon(g, b == "A" ? 0 : b == "B" ? 1 : 2, x, y, d);
        if (Keys && KeyFor(b) is { } key) return KeyCap(g, key, x, y, d, ButtonWidth(g, b, d));
        bool face = b is "A" or "B" or "X" or "Y";
        var (t, gl) = NameOf(b);
        float w = ButtonWidth(g, b, d);
        var r = new RectangleF(x, y, w, d);
        bool round = w <= d + 0.5f;
        float rad = round ? d / 2 : d * 0.27f;
        if (!round) r.Inflate(0, -d * 0.06f);
        if (face && Family == PadFamily.PlayStation) { PsButton(g, b, r); return w; }

        Color fill, ink;
        switch (L.Buttons)
        {
            case ButtonLook.DarkColour: fill = Color.FromArgb(255, 12, 13, 14); ink = face ? Letter(b) : L.Text; break;
            case ButtonLook.DarkSymbols: fill = Color.FromArgb(255, 20, 27, 42); ink = L.Text; break;
            case ButtonLook.Light: fill = Color.FromArgb(255, 214, 222, 230); ink = Color.FromArgb(255, 14, 20, 27); break;
            case ButtonLook.White: fill = Color.White; ink = Color.FromArgb(255, 40, 40, 43); break;
            default: fill = face ? Letter(b) : Color.FromArgb(255, 205, 214, 247); ink = L.KnobInk; break;
        }
        if (round) { using var fb = new SolidBrush(fill); g.FillEllipse(fb, r); } else Theme.Fill(g, r, rad, fill);
        if (L.Buttons is ButtonLook.DarkColour or ButtonLook.DarkSymbols)
            Theme.Ring(g, RectangleF.Inflate(r, -d * 0.02f, -d * 0.02f), rad, Color.FromArgb(120, 255, 255, 255), Math.Max(1, d * 0.035f));
        if (gl != null) Theme.Pic(g, gl, d * 0.58f, ink, r);
        else Theme.Line(g, t, Theme.T(d * (t.Length > 1 ? 0.5f : 0.6f), true), ink, r, 0);
        return w;
    }

    /// <summary>A key from the keyboard, drawn as a keycap in the look's own button colours.</summary>
    static float KeyCap(Graphics g, string key, float x, float y, float d, float w)
    {
        var r = new RectangleF(x, y + d * 0.07f, w, d * 0.86f);
        bool dark = L.Buttons is ButtonLook.DarkColour or ButtonLook.DarkSymbols;
        Color fill = L.Buttons switch
        {
            ButtonLook.DarkColour => Color.FromArgb(255, 12, 13, 14), ButtonLook.DarkSymbols => Color.FromArgb(255, 20, 27, 42),
            ButtonLook.White => Color.White, ButtonLook.Light => Color.FromArgb(255, 214, 222, 230), _ => Color.FromArgb(255, 205, 214, 247),
        };
        Color ink = dark ? L.Text : L.Buttons == ButtonLook.White ? Color.FromArgb(255, 40, 40, 43) : L.Buttons == ButtonLook.Light ? Color.FromArgb(255, 14, 20, 27) : L.KnobInk;
        Theme.Fill(g, new RectangleF(r.X, r.Y + d * 0.07f, r.Width, r.Height), d * 0.2f, Color.FromArgb(dark ? 150 : 110, 0, 0, 0));   // the cap's lower edge
        Theme.Fill(g, r, d * 0.2f, fill);
        if (dark) Theme.Ring(g, RectangleF.Inflate(r, -d * 0.02f, -d * 0.02f), d * 0.2f, Color.FromArgb(120, 255, 255, 255), Math.Max(1, d * 0.035f));
        Theme.Line(g, key, Theme.T(d * 0.46f, true), ink, r, 0);
        return w;
    }

    static void PsButton(Graphics g, string b, RectangleF r)
    {
        float d = r.Height, cx = r.X + r.Width / 2, cy = r.Y + d / 2, q = d * 0.21f;
        bool bright = L.Buttons == ButtonLook.Bright;
        var col = b switch { "A" => Color.FromArgb(255, 124, 178, 232), "B" => Color.FromArgb(255, 255, 102, 102), "X" => Color.FromArgb(255, 255, 105, 180), _ => Color.FromArgb(255, 64, 226, 160) };
        using (var fb = new SolidBrush(bright ? col : L.Buttons is ButtonLook.Light or ButtonLook.White ? Color.White : Color.FromArgb(255, 20, 27, 42))) g.FillEllipse(fb, r);
        if (L.Buttons is ButtonLook.DarkColour or ButtonLook.DarkSymbols)
            using (var ep = new Pen(Color.FromArgb(120, 255, 255, 255), Math.Max(1, d * 0.035f))) g.DrawEllipse(ep, RectangleF.Inflate(r, -d * 0.02f, -d * 0.02f));
        using var pen = new Pen(bright || L.Buttons is ButtonLook.Light or ButtonLook.White ? L.KnobInk == Color.White ? L.Ink : L.KnobInk : col, Math.Max(1.5f, d * 0.075f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        switch (b)
        {
            case "A": g.DrawLine(pen, cx - q, cy - q, cx + q, cy + q); g.DrawLine(pen, cx - q, cy + q, cx + q, cy - q); break;
            case "B": g.DrawEllipse(pen, cx - q * 1.12f, cy - q * 1.12f, q * 2.24f, q * 2.24f); break;
            case "X": g.DrawRectangle(pen, cx - q, cy - q, q * 2, q * 2); break;
            default: g.DrawPolygon(pen, new[] { new PointF(cx, cy - q * 1.25f), new PointF(cx + q * 1.2f, cy + q * .8f), new PointF(cx - q * 1.2f, cy + q * .8f) }); break;
        }
    }

    /// <summary>What a button is called, for sentences ("Press A again").</summary>
    public static string Say(string b)
    {
        if (Keys && Mouse && b is "A" or "B") return b == "A" ? "left click" : "right click";
        if (Keys && KeyFor(b) is { } key) return key;
        var f = Family;
        if (f == PadFamily.PlayStation) return b switch { "A" => "✕", "B" => "○", "X" => "□", "Y" => "△", "LB" => "L1", "RB" => "R1", _ => b };
        if (f == PadFamily.Nintendo) return b switch { "A" => "B", "B" => "A", "X" => "Y", "Y" => "X", "LB" => "L", "RB" => "R", _ => b };
        return b;
    }

    /// <summary>The button guide along the bottom left. A null label leaves that one out. Buttons can be pairs: "LB RB".</summary>
    public static float Prompts(Graphics g, float u, float x, float midY, params (string Button, string? Label)[] items) => PromptsAt(g, u, x, midY, 44, 28, 40, items);

    public static float PromptsAt(Graphics g, float u, float x, float midY, float size, float text, float gap, params (string Button, string? Label)[] items)
    {
        float d = size * u; var f = Theme.T(text * u, true);
        if (Keys && Mouse && size >= 40 && !items.Any(i => i.Button == "Wheel")) items = items.Append(("Wheel", (string?)"Scroll")).ToArray();   // the main guide also names the wheel
        foreach (var (b, label) in items)
        {
            if (label == null) continue;
            foreach (var one in b.Split(' ')) x += Button(g, one, x, midY - d / 2, d) + 8 * u;
            x += 4 * u;
            Theme.Line(g, label, f, L.Text, x, midY);
            x += Theme.Width(g, label, f) + gap * u;
        }
        return x;
    }

    public static float PromptsWidth(Graphics g, float u, float size, float text, float gap, params (string Button, string? Label)[] items)
    {
        float x = 0; var f = Theme.T(text * u, true);
        foreach (var (b, label) in items)
        {
            if (label == null) continue;
            foreach (var one in b.Split(' ')) x += ButtonWidth(g, one, size * u) + 8 * u;
            x += 4 * u + Theme.Width(g, label, f) + gap * u;
        }
        return Math.Max(0, x - gap * u);
    }

    // ------------------------------------------------------------------ knobs, plates, levers, sliders

    /// <summary>The bright round (or square) piece with a picture on it. f: how lit its row is, 0 to 1.</summary>
    public static void Knob(Graphics g, RectangleF r, string glyph, Hue hue, float f = 0)
    {
        var (knob, plate) = L.Hues[(int)hue];
        var face = Theme.Mix(knob, L.Lit, f);
        using (var b = new SolidBrush(face))
            if (L.Knob == KnobShape.Round) g.FillEllipse(b, r); else { using var p = Theme.Round(r, r.Width * 0.2f); g.FillPath(b, p); }
        Theme.Pic(g, glyph, r.Width * 0.58f, f > 0.5f ? plate : L.KnobInk, r);
    }

    /// <summary>The one lit thing on a screen. strength fades it in; press (0..1) flashes it.</summary>
    public static void Plate(Graphics g, RectangleF r, float u, Hue hue, float strength = 1, float press = 0, float corner = 16) => Plate(g, r, u, Theme.Plate(hue), strength, press, corner);

    public static void Plate(Graphics g, RectangleF r, float u, Color c, float strength = 1, float press = 0, float corner = 16)
    {
        if (strength <= 0.01f) return;
        float rad = corner * u * L.Corner;
        if (press > 0) c = Theme.Mix(c, Color.White, press * 0.3f);
        // soft shadow: a few see-through layers
        for (int i = 3; i >= 1; i--)
        {
            var s = RectangleF.Inflate(r, (i * 3 - 2) * u, (i * 3 - 2) * u); s.Offset(0, 7 * u);
            Theme.Fill(g, s, rad + i * 3 * u, Color.FromArgb((int)(20 * strength), 0, 0, 0));
        }
        var fill = Theme.Fade(c, strength);
        var edge = Theme.Fade(L.Edge, strength);
        switch (L.Plate)
        {
            case PlateStyle.Gradient:
            {
                using var p = Theme.Round(r, rad);
                using var b = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2), Theme.Mix(fill, Theme.Fade(Color.White, strength), 0.12f), Theme.Mix(fill, Theme.Fade(Color.Black, strength), 0.18f), 0f);
                g.FillPath(b, p);
                break;
            }
            case PlateStyle.FillEdge:
                Theme.Fill(g, r, rad, fill);
                Theme.Ring(g, RectangleF.Inflate(r, 3.5f * u, 3.5f * u), rad + 3 * u, edge, 3 * u);
                break;
            case PlateStyle.GlowEdge:
                for (int i = 3; i >= 1; i--) Theme.Ring(g, RectangleF.Inflate(r, i * 3 * u, i * 3 * u), rad + i * 3 * u, Color.FromArgb((int)(26 * strength), 120, 190, 255), 5 * u);
                Theme.Fill(g, r, rad, fill);
                Theme.Ring(g, r, rad, Theme.Fade(edge, 0.9f), 2 * u);
                break;
            case PlateStyle.DoubleEdge:
                Theme.Fill(g, r, rad, fill);
                Theme.Ring(g, RectangleF.Inflate(r, 5 * u, 5 * u), rad + 5 * u, edge, 4 * u);
                break;
            default:
                Theme.Fill(g, r, rad, fill);
                break;
        }
    }

    /// <summary>The edge around a picked cover or picture.</summary>
    public static void CoverEdge(Graphics g, RectangleF r, float u, float f, float corner = 10)
    {
        if (f <= 0.01f) return;
        float w = 7 * u * f, rad = corner * u * L.Corner;
        if (L.Plate == PlateStyle.GlowEdge)
        {
            for (int i = 3; i >= 1; i--) Theme.Ring(g, RectangleF.Inflate(r, i * 4 * u, i * 4 * u), rad + i * 4 * u, Color.FromArgb((int)(34 * f), 120, 190, 255), 7 * u);
            w = 4 * u * f;
        }
        Theme.Ring(g, RectangleF.Inflate(r, w / 2 + 1 * u, w / 2 + 1 * u), rad + w / 2, Theme.Fade(L.Edge, f), w);
    }

    /// <summary>The lever from the start-up scene as an on/off switch. v: 0 is off, 1 is on.</summary>
    public static void Lever(Graphics g, float x, float y, float k, float v)
    {
        var seat = new RectangleF(x + 10 * k, y + 42 * k, 68 * k, 16 * k);
        Theme.Fill(g, seat, 8 * k, Theme.Mix(L.Well, Color.White, 0.18f));
        if (v > 0) Theme.Fill(g, seat, 8 * k, Theme.Fade(L.Go, Math.Clamp(v, 0, 1)));
        double a = (-40 + 80 * v) * Math.PI / 180;
        float px = x + 44 * k, py = y + 50 * k;
        PointF At(float up) => new(px + (float)Math.Sin(a) * up * k, py - (float)Math.Cos(a) * up * k);
        using (var pen = new Pen(Color.FromArgb(255, 232, 236, 255), 8 * k) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(pen, At(2), At(34));
        var b = At(36);
        Theme.Dot_(g, b.X, b.Y, 14 * k, Theme.Mix(Theme.Mix(L.Mist, L.Well, 0.15f), Theme.Mix(L.Go, Color.White, 0.15f), v));
        Theme.Dot_(g, b.X - 4 * k, b.Y - 5 * k, 3.4f * k, Color.FromArgb(150, 255, 255, 255));
    }

    public static void Slider(Graphics g, RectangleF r, float v, float f, bool grip = true)
    {
        v = Math.Clamp(v, 0, 1);
        Theme.Fill(g, r, r.Height / 2, Color.FromArgb(120, 0, 0, 0));
        if (v > 0) Theme.Fill(g, new RectangleF(r.X, r.Y, Math.Max(r.Height, r.Width * v), r.Height), r.Height / 2, Theme.Mix(L.Go, Color.White, f));
        if (grip) Theme.Dot_(g, r.X + r.Width * v, r.Y + r.Height / 2, r.Height * 1.33f, L.Text);
    }

    // ------------------------------------------------------------------ list rows

    /// <summary>
    /// One row: picture, title, second line, and what it's set to. f: how lit it is (its text goes white on the plate).
    /// The plate itself is drawn first, by the list, because it slides between rows.
    /// </summary>
    public static void Row(Graphics g, RectangleF r, float u, in RowLook it, float f, Motion? m = null, float knob = 56, float title = 31, float sub = 24)
    {
        float x = r.X + 22 * u + 10 * u * f, cy = r.Y + r.Height / 2, a = it.Dim ? 0.5f : 1;
        if (it.Image != null)
        {
            var ir = new RectangleF(x, cy - knob * u / 2, knob * u, knob * u);
            try { g.DrawImage(it.Image, ir); } catch { }
            x += (knob + 20) * u;
        }
        else if (!string.IsNullOrEmpty(it.Glyph)) { Knob(g, new RectangleF(x, cy - knob * u / 2, knob * u, knob * u), it.Glyph, it.Hue, f); x += (knob + 20) * u; }
        var mist = Theme.Fade(Theme.Mix(L.Mist, L.Lit, f), a); var chalk = Theme.Fade(Theme.Mix(L.Text, L.Lit, f), a);
        float right = r.Right - 24 * u;

        if (it.End != null) { Theme.Pic(g, it.End, 28 * u, mist, new RectangleF(right - 28 * u, cy - 14 * u, 28 * u, 28 * u)); right -= 42 * u; }
        if (it.On is { } on)
        {
            float v = m?.To("lever " + (it.Key ?? it.Title), on ? 1 : 0, 260, true) ?? (on ? 1 : 0);
            Lever(g, right - 88 * u, cy - 34 * u, u, v); right -= 104 * u;
        }
        if (it.Value is { Length: > 0 } val)
        {
            var vf = Theme.T(27 * u, true);
            float vw = Math.Min(Theme.Width(g, val, vf) + 2, r.Width * (it.Level != null ? 0.24f : 0.5f));
            Theme.Line(g, val, vf, mist, new RectangleF(right - vw, r.Y, vw, r.Height), 1);
            right -= (it.Level != null ? Math.Max(vw, 78 * u) : vw) + 18 * u;
        }
        if (it.Level is { } lv)
        {
            float sw = Math.Min(250 * u, r.Width * 0.34f);
            var bar = new RectangleF(right - sw, cy - 6 * u, sw, 12 * u);
            Slider(g, bar, m?.To("level " + (it.Key ?? it.Title), lv, 90) ?? lv, f, !it.Fixed); it.Slid?.Invoke(bar); right -= sw + 28 * u;
        }
        float w = right - x;
        if (string.IsNullOrEmpty(it.Sub)) Theme.Line(g, it.Title, Theme.T(title * u, true), chalk, new RectangleF(x, r.Y, w, r.Height));
        else
        {
            if (it.Long)
            {
                Theme.Line(g, it.Title, Theme.T(title * u, true), chalk, new RectangleF(x, r.Y + 6 * u, w, 38 * u));
                using var brush = new SolidBrush(mist); // whole lines only, and dots where there's more
                g.DrawString(it.Sub, Theme.T(sub * u), brush, new RectangleF(x, r.Y + 46 * u, w, r.Height - 46 * u), WholeLines);
                return;
            }
            Theme.Line(g, it.Title, Theme.T(title * u, true), chalk, new RectangleF(x, cy - 36 * u, w, 38 * u));
            Theme.Line(g, it.Sub, Theme.T(sub * u), mist, new RectangleF(x, cy + 2 * u, w, 30 * u));
        }
    }

    static readonly StringFormat WholeLines = new(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.LineLimit, Trimming = StringTrimming.EllipsisWord };

    /// <summary>
    /// A whole list: the plate slides to the picked row, rows light up as it passes, and the list scrolls to keep it in view.
    /// Returns nothing; hits gets where each row is, for the mouse.
    /// </summary>
    public static void List(Graphics g, float u, ListMotion lm, Motion m, RectangleF view, IReadOnlyList<RowLook> rows, int sel, List<(RectangleF R, int I)>? hits = null, float rowH = 84, float pull = 22, bool focus = true, float knob = 56, float title = 31, float sub = 24)
    {
        hits?.Clear();
        if (rows.Count == 0) return;
        var ys = new float[rows.Count + 1];
        for (int i = 0; i < rows.Count; i++) ys[i + 1] = ys[i] + (rows[i].Header != null ? (i == 0 ? 46 : 60) : rows[i].Height > 0 ? rows[i].Height : rowH) * u;
        sel = Math.Clamp(sel, 0, rows.Count - 1);
        float top = ys[sel], h = ys[sel + 1] - top;
        if (sel > 0 && rows[sel - 1].Header != null) { h += top - ys[sel - 1]; top = ys[sel - 1]; } // a group's name comes along with its first row
        lm.Show(top, h, view.Height, ys[^1], sel < rows.Count - 1 && top > 0 ? 24 * u : 0);
        float sc = lm.Now, edge = 16 * u;
        var was = g.Save();
        g.SetClip(new RectangleF(view.X - edge, view.Y - 8 * u, view.Width + pull * u + edge * 2, view.Height + 16 * u), CombineMode.Intersect);
        RectangleF plate = default;
        bool lit = focus && rows[sel].Header == null;
        if (lit) plate = lm.Plate(g, u, view.X, view.Y - sc, view.Width, ys[sel], ys[sel + 1] - ys[sel], rows[sel].Hue, pull);
        for (int i = 0; i < rows.Count; i++)
        {
            var r = new RectangleF(view.X, view.Y + ys[i] - sc, view.Width, ys[i + 1] - ys[i]);
            if (r.Bottom < view.Y - edge || r.Y > view.Bottom + edge) continue;
            if (rows[i].Header is { } hd) { GroupHeader(g, r.X, r.Bottom, u, hd); continue; }
            hits?.Add((r, i));
            float f = lit ? ListMotion.Lit(plate, r) : 0;
            if (f > 0) r.Width += (pull - 4) * u * f;
            if (rows[i].Paint is { } own) own(g, r, f); else Row(g, r, u, rows[i], f, m, knob, title, sub);
        }
        g.Restore(was);
    }

    /// <summary>A grid that scrolls to keep the picked cell in view. draw gets each visible cell and how picked it is; the picked one is drawn last.</summary>
    public static void Grid(Graphics g, float u, ListMotion lm, Motion m, string key, RectangleF view, int count, int sel, int cols, SizeF cell, SizeF gap, Action<int, RectangleF, float> draw, List<(RectangleF R, int I)>? hits = null)
    {
        hits?.Clear();
        if (count == 0) return;
        sel = Math.Clamp(sel, 0, count - 1);
        float rh = (cell.Height + gap.Height) * u; int rows = (count + cols - 1) / cols;
        lm.Show(sel / cols * rh, cell.Height * u, view.Height, rows * rh - gap.Height * u, sel / cols < rows - 1 ? gap.Height * u : 0);
        float sc = lm.Now, room = 26 * u;
        var was = g.Save();
        g.SetClip(new RectangleF(view.X - room * 2, view.Y - room, view.Width + room * 4, view.Height + room * 2), CombineMode.Intersect);
        RectangleF At(int i) => new(view.X + i % cols * (cell.Width + gap.Width) * u, view.Y + i / cols * rh - sc, cell.Width * u, cell.Height * u);
        for (int i = Math.Max(0, (int)(sc / rh) * cols - cols); i < count; i++)
        {
            var r = At(i);
            if (r.Y > view.Bottom + room) break;
            float f = m.To($"{key} {i}", i == sel ? 1 : 0, 170);
            if (r.Bottom < view.Y - room) continue;
            hits?.Add((r, i));
            if (i != sel) draw(i, r, f);
        }
        draw(sel, At(sel), m.To($"{key} {sel}", 1, 170));
        g.Restore(was);
    }

    /// <summary>A square button with a picture: grows and fills with its colour when picked.</summary>
    public static void Tile(Graphics g, RectangleF r, float u, float f, Hue hue, string glyph, Image? img = null, float pic = 0.46f)
    {
        r = RectangleF.Inflate(r, r.Width * 0.045f * f, r.Height * 0.045f * f);
        Theme.Fill(g, r, 16 * u * L.Corner, Theme.Tile);
        if (f > 0) Plate(g, r, u, hue, f);
        float d = Math.Min(r.Width, r.Height) * pic;
        var pr = new RectangleF(r.X + (r.Width - d) / 2, r.Y + (r.Height - d) / 2, d, d);
        if (img != null) { try { g.DrawImage(img, pr); } catch { } }
        else Theme.Pic(g, glyph, d, Theme.Mix(OnTile(hue), L.Lit, f), pr);
    }

    /// <summary>A colour that shows on a tile: a dark knob colour (the brand looks) would vanish there, so those use the text colour.</summary>
    public static Color OnTile(Hue h) { var k = Theme.Knob(h); return k.GetBrightness() < 0.4f ? L.Text : k; }

    /// <summary>The box you type in.</summary>
    public static void Field(Graphics g, RectangleF r, float u, string text, string hint, float f, bool caret = false, string glyph = "\uE721")
    {
        Theme.Fill(g, r, 18 * u * Math.Min(1, L.Corner * 1.2f), Theme.Mix(L.Well, Color.White, f));
        if (f < 0.5f) Theme.Ring(g, r, 18 * u * Math.Min(1, L.Corner * 1.2f), Theme.Fade(L.Mist, 0.35f), 2 * u);
        var mist = Theme.Mix(L.Mist, Color.FromArgb(255, 82, 92, 130), f); var ink = Theme.Mix(L.Text, Color.FromArgb(255, 10, 16, 48), f);
        Theme.Pic(g, glyph, 40 * u, mist, new RectangleF(r.X + 28 * u, r.Y, 44 * u, r.Height));
        float x = r.X + 94 * u, w = r.Right - x - 28 * u; var tf = Theme.T(36 * u, text.Length > 0);
        float tw = text.Length == 0 ? 0 : Theme.Width(g, text, tf);
        // a long text shows its end, where you're typing
        var st = g.Save(); g.SetClip(new RectangleF(x, r.Y, w, r.Height), CombineMode.Intersect);
        float tx = x - (caret ? Math.Max(0, tw - w + 10 * u) : 0);
        if (text.Length > 0) Theme.Line(g, text, tf, ink, tx, r.Y + r.Height / 2); else Theme.Line(g, hint, tf, mist, x + (caret ? 14 * u : 0), r.Y + r.Height / 2);
        if (caret) { using var cb = new SolidBrush(Theme.Plate(Hue.Blue)); g.FillRectangle(cb, tx + tw + 4 * u, r.Y + r.Height / 2 - 23 * u, 4 * u, 46 * u); }
        g.Restore(st);
    }

    public static void GroupHeader(Graphics g, float x, float bottom, float u, string text) => Theme.Line(g, text, Theme.T(25 * u, true), L.Mist, x + 22 * u, bottom - 20 * u);

    // ------------------------------------------------------------------ headers, tabs, toasts

    /// <summary>
    /// Tabs with a pill that slides under the picked one. brief: the others show only their picture.
    /// Returns where each tab is, for the mouse.
    /// </summary>
    public static RectangleF[] Tabs(Graphics g, float u, float x, float y, (string Glyph, string Label)[] tabs, int sel, Motion m, string key = "tab", bool brief = false, bool bumpers = true, float h = 64)
    {
        var hit = new RectangleF[tabs.Length];
        float d = 38 * u, cy = y + h * u / 2;
        if (bumpers) x += Button(g, "LB", x, cy - d / 2, d) + 12 * u;
        var f = Theme.T(29 * u, true);
        float pad = (brief ? 15 : 24) * u;
        for (int i = 0; i < tabs.Length; i++)
        {
            float s = m.To($"{key} s{i}", i == sel ? 1 : 0, 200), lw = tabs[i].Label.Length == 0 ? 0 : Theme.Width(g, tabs[i].Label, f) + 2;
            bool pic = tabs[i].Glyph.Length > 0;
            float shown = brief && pic ? s : 1;
            float w = pad * 2 + (pic ? 32 * u : 0) + (lw > 0 ? (lw + (pic ? 12 * u : 0)) * shown : 0);
            hit[i] = new RectangleF(x, y, w, h * u);
            x += w + (brief ? 6 : 12) * u;
        }
        var to = hit[Math.Clamp(sel, 0, tabs.Length - 1)];
        float px = m.To(key + " x", to.X, 200), pw = m.To(key + " w", to.Width, 200);
        Theme.Fill(g, new RectangleF(px, y, pw, h * u), h * u / 2 * Math.Min(1, L.Corner * 1.2f), L.Text);
        for (int i = 0; i < tabs.Length; i++)
        {
            float s = m.To($"{key} s{i}", i == sel ? 1 : 0, 200), tx = hit[i].X + pad;
            var c = Theme.Mix(L.Mist, L.Ink, s);
            if (tabs[i].Glyph.Length > 0) { Theme.Pic(g, tabs[i].Glyph, 32 * u, c, new RectangleF(tx, cy - 16 * u, 32 * u, 32 * u)); tx += 44 * u; }
            if (tabs[i].Label.Length > 0 && (!brief || s > 0.35f || tabs[i].Glyph.Length == 0)) Theme.Line(g, tabs[i].Label, f, Theme.Fade(c, brief && tabs[i].Glyph.Length > 0 ? (s - 0.35f) / 0.65f : 1), tx, cy);
        }
        if (bumpers) Button(g, "RB", x, cy - d / 2, d);
        return hit;
    }

    /// <summary>A short message above the button guide.</summary>
    public static void Toast(Graphics g, float u, Size s, string text)
    {
        var f = Theme.T(30 * u, true);
        float w = Math.Min(Theme.Width(g, text, f) + 2, s.Width - 200 * u);
        var r = new RectangleF((s.Width - w) / 2 - 36 * u, s.Height - 190 * u, w + 72 * u, 72 * u);
        Theme.Fill(g, RectangleF.Inflate(r, 4 * u, 4 * u), 40 * u, Color.FromArgb(60, 0, 0, 0));
        Theme.Fill(g, r, 36 * u * Math.Min(1, L.Corner * 1.2f), L.GoDeep);
        Theme.Line(g, text, f, Color.White, new RectangleF(r.X + 36 * u, r.Y, w, r.Height));
    }

    /// <summary>"Loading…" with the lever swinging back and forth.</summary>
    public static void Loading(Graphics g, float u, RectangleF r, string text, Motion? m)
    {
        double t = Environment.TickCount64 / 900.0; int s = (int)t % 2; float p = (float)(t - Math.Floor(t));
        float k = p < .55f ? 0 : 1 - MathF.Pow(1 - (p - .55f) / .45f, 3), v = s == 0 ? k : 1 - k;
        if (m is { Still: true }) v = 1;
        Lever(g, r.X + r.Width / 2 - 66 * u, r.Y + r.Height / 2 - 70 * u, 1.5f * u, v);
        Theme.Line(g, text, Theme.T(30 * u, true), L.Mist, new RectangleF(r.X, r.Y + r.Height / 2 + 34 * u, r.Width, 44 * u), 0);
        m?.Keep();
    }

    /// <summary>A line of words in the middle of an empty list.</summary>
    public static void Empty(Graphics g, float u, RectangleF r, string text) => Theme.Line(g, text, Theme.T(34 * u), L.Mist, r, 0);
}

/// <summary>
/// The lit plate of one list and the list's scrolling: remembers where the plate is, slides it to the picked row and keeps that
/// row in view. The same few lines do it for every list in the switcher.
/// </summary>
internal sealed class ListMotion
{
    readonly Motion _m; readonly string _k;
    public float Scroll;           // where the list is heading
    public ListMotion(Motion m, string key) { _m = m; _k = key; }

    /// <summary>Scroll so that top..top+h (list coordinates) is inside a view of this height.</summary>
    public void Show(float top, float h, float view, float total, float peek)
    {
        if (top + h + peek > Scroll + view) Scroll = top + h + peek - view;
        if (top - peek < Scroll) Scroll = top - peek;
        Scroll = Math.Clamp(Scroll, 0, Math.Max(0, total - view));
    }

    public float Now => _m.To(_k + " scroll", Scroll, 220);

    /// <summary>Draws the plate at its row (in list coordinates, on its way there) and returns where it is, so rows can light up as it passes.</summary>
    public RectangleF Plate(Graphics g, float u, float x, float originY, float w, float y, float h, Hue hue, float pull = 22, float press = 0)
    {
        float py = _m.To(_k + " y", y, 190, true), ph = _m.To(_k + " h", h, 160), c = 0;
        var to = Theme.Plate(hue);
        var col = Color.FromArgb(255, (int)Math.Clamp(_m.To(_k + " r", to.R, 160), 0, 255), (int)Math.Clamp(_m.To(_k + " g", to.G, 160), 0, 255), (int)Math.Clamp(_m.To(_k + " b", to.B, 160), 0, 255));
        _ = c;
        var r = new RectangleF(x, originY + py, w + (pull - 10 * press) * u, ph);
        Kit.Plate(g, r, u, col, 1, press);
        return r;
    }

    /// <summary>How much of a row the plate covers: 1 when it's on it, 0 when it's elsewhere.</summary>
    public static float Lit(RectangleF plate, RectangleF row)
    {
        float o = Math.Min(plate.Bottom, row.Bottom) - Math.Max(plate.Y, row.Y);
        return row.Height <= 0 ? 0 : Math.Clamp(o / row.Height * 1.6f - 0.6f, 0, 1);
    }

    public void Reset() { Scroll = 0; _m.Forget(_k + " "); }
}
