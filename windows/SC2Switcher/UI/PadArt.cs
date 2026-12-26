using System.Drawing.Drawing2D;
using SC2Switcher.Controller;

namespace SC2Switcher.UI;

/// <summary>The drawing of the controller that several screens show, with any of its buttons lit.</summary>
internal static class PadArt
{
    /// <summary>Where each part is, as a share of the drawing's width and height (the drawing is 1.7 times as wide as it's high).</summary>
    public static readonly Dictionary<string, (char Shape, float X, float Y, float W, float H)> Parts = new()
    {
        ["LT"] = ('r', .2f, .03f, .14f, .08f), ["RT"] = ('r', .8f, .03f, .14f, .08f), ["LB"] = ('r', .2f, .115f, .17f, .055f), ["RB"] = ('r', .8f, .115f, .17f, .055f),
        ["Up"] = ('r', .15f, .245f, .04f, .07f), ["Down"] = ('r', .15f, .355f, .04f, .07f), ["Left"] = ('r', .112f, .3f, .045f, .062f), ["Right"] = ('r', .188f, .3f, .045f, .062f),
        ["L3"] = ('c', .31f, .33f, .1f, 0), ["R3"] = ('c', .69f, .33f, .1f, 0),
        ["Y"] = ('c', .85f, .225f, .05f, 0), ["X"] = ('c', .8f, .3f, .05f, 0), ["B"] = ('c', .9f, .3f, .05f, 0), ["A"] = ('c', .85f, .375f, .05f, 0),
        ["View"] = ('c', .43f, .24f, .036f, 0), ["Menu"] = ('c', .57f, .24f, .036f, 0), ["Steam"] = ('c', .5f, .46f, .062f, 0), ["QAM"] = ('r', .5f, .58f, .06f, .035f),
        ["LP"] = ('r', .29f, .62f, .18f, .26f), ["RP"] = ('r', .71f, .62f, .18f, .26f),
        ["L4"] = ('r', .1f, .8f, .075f, .05f), ["L5"] = ('r', .15f, .89f, .075f, .05f), ["R4"] = ('r', .9f, .8f, .075f, .05f), ["R5"] = ('r', .85f, .89f, .075f, .05f),
    };

    public static PointF At(RectangleF r, string part) { var p = Parts[part]; return new(r.X + p.X * r.Width, r.Y + p.Y * r.Width / 1.7f); }
    public static RectangleF Box(float x, float y, float w) => new(x, y, w, w / 1.7f);

    static GraphicsPath Body(RectangleF r)
    {
        float k = r.Width / 1000; PointF P(float x, float y) => new(r.X + x * k, r.Y + y * k);
        var g = new GraphicsPath(); PointF at = P(150, 95);
        void Q(float cx, float cy, float x, float y) { var c = P(cx, cy); var e = P(x, y); g.AddBezier(at, new PointF(at.X + (c.X - at.X) * 2 / 3, at.Y + (c.Y - at.Y) * 2 / 3), new PointF(e.X + (c.X - e.X) * 2 / 3, e.Y + (c.Y - e.Y) * 2 / 3), e); at = e; }
        void C(float a, float b, float c, float d, float x, float y) { var e = P(x, y); g.AddBezier(at, P(a, b), P(c, d), e); at = e; }
        Q(500, 40, 850, 95); C(930, 105, 965, 190, 985, 330); C(1005, 470, 1000, 560, 930, 572); C(850, 585, 820, 500, 760, 478);
        Q(500, 440, 240, 478); C(180, 500, 150, 585, 70, 572); C(0, 560, -5, 470, 15, 330); C(35, 190, 70, 105, 150, 95);
        g.CloseFigure(); return g;
    }

    static GraphicsPath Top(RectangleF r)
    {
        float k = r.Width / 1000; PointF P(float x, float y) => new(r.X + x * k, r.Y + y * k);
        var g = new GraphicsPath(); PointF at = P(150, 95);
        void Q(float cx, float cy, float x, float y) { var c = P(cx, cy); var e = P(x, y); g.AddBezier(at, new PointF(at.X + (c.X - at.X) * 2 / 3, at.Y + (c.Y - at.Y) * 2 / 3), new PointF(e.X + (c.X - e.X) * 2 / 3, e.Y + (c.Y - e.Y) * 2 / 3), e); at = e; }
        void C(float a, float b, float c, float d, float x, float y) { var e = P(x, y); g.AddBezier(at, P(a, b), P(c, d), e); at = e; }
        Q(500, 40, 850, 95); C(900, 100, 935, 140, 955, 200); Q(500, 120, 45, 200); C(65, 140, 100, 100, 150, 95);
        g.CloseFigure(); return g;
    }

    /// <summary>What's printed on a part, in the words of the controller you're holding.</summary>
    static string Label(string k)
    {
        bool ps = Theme.Pad == PadFamily.PlayStation, n = Theme.Pad == PadFamily.Nintendo;
        return k switch
        {
            "L3" => "L", "R3" => "R", "L4" or "L5" or "R4" or "R5" => k,
            "LT" => ps ? "L2" : n ? "ZL" : "LT", "RT" => ps ? "R2" : n ? "ZR" : "RT",
            "A" or "B" or "X" or "Y" => n ? k switch { "A" => "B", "B" => "A", "X" => "Y", _ => "X" } : ps ? "" : k, _ => "",
        };
    }

    public static void Draw(Graphics g, RectangleF r, Func<string, float>? lit = null, Color? with = null)
    {
        var L = Theme.L; var glow = with ?? L.Go;
        var body = Theme.Mix(L.Key, Color.White, 0.02f); var part = Theme.Mix(L.Panel, L.Ink, 0.2f);
        using (var p = Body(r)) using (var b = new SolidBrush(body)) g.FillPath(b, p);
        using (var p = Top(r)) using (var b = new SolidBrush(Theme.Mix(L.Key, Color.White, 0.1f))) g.FillPath(b, p);
        var f = Theme.T(Math.Max(12, 22 * r.Width / 1000), true);
        foreach (var (key, p) in Parts)
        {
            float v = Math.Clamp(lit?.Invoke(key) ?? 0, 0, 1);
            bool edge = key is "LT" or "RT" or "LB" or "RB";
            var c = Theme.Mix(edge ? Theme.Mix(L.Key, Color.White, 0.18f) : part, glow, v);
            float x = r.X + p.X * r.Width, y = r.Y + p.Y * r.Width / 1.7f, w = p.W * r.Width, h = p.Shape == 'c' ? w : p.H * r.Width / 1.7f;
            var pr = new RectangleF(x - w / 2, y - h / 2, w, h);
            if (p.Shape == 'c') { if (v > 0.05f) Theme.Dot_(g, x, y, w / 2 * (1 + 0.35f * v), Color.FromArgb((int)(70 * v), glow)); Theme.Dot_(g, x, y, w / 2, c); }
            else
            {
                float rad = (key is "LP" or "RP" ? 22 : 9) * r.Width / 1000;
                if (v > 0.05f) { float o = 7 * v * r.Width / 1000; Theme.Fill(g, RectangleF.Inflate(pr, o, o), rad + o, Color.FromArgb((int)(70 * v), glow)); }
                Theme.Fill(g, pr, rad, c);
            }
            var t = Label(key);
            if (t.Length > 0) Theme.Line(g, t, f, v > 0.5f ? Color.FromArgb(255, 10, 16, 48) : L.Mist, RectangleF.Inflate(pr, 20, 6), 0);
        }
    }

    /// <summary>How pressed each part is on the real controller right now.</summary>
    public static float Pressed(in TritonState s, string part)
    {
        float Stick(short x, short y) => Math.Clamp((MathF.Sqrt((float)x * x + (float)y * y) / 32767 - 0.2f) / 0.5f, 0, 1);
        bool H(TritonButtons b) => (s0 & b) != 0;
        s0 = s.Buttons;
        return part switch
        {
            "A" => H(TritonButtons.A) ? 1 : 0, "B" => H(TritonButtons.B) ? 1 : 0, "X" => H(TritonButtons.X) ? 1 : 0, "Y" => H(TritonButtons.Y) ? 1 : 0,
            "Up" => H(TritonButtons.DpadUp) ? 1 : 0, "Down" => H(TritonButtons.DpadDown) ? 1 : 0, "Left" => H(TritonButtons.DpadLeft) ? 1 : 0, "Right" => H(TritonButtons.DpadRight) ? 1 : 0,
            "LB" => H(TritonButtons.LB) ? 1 : 0, "RB" => H(TritonButtons.RB) ? 1 : 0, "LT" => Math.Clamp(s.LeftTrigger / 24000f, 0, 1), "RT" => Math.Clamp(s.RightTrigger / 24000f, 0, 1),
            "L3" => H(TritonButtons.L3) ? 1 : Stick(s.LeftX, s.LeftY), "R3" => H(TritonButtons.R3) ? 1 : Stick(s.RightX, s.RightY),
            "View" => H(TritonButtons.Back) ? 1 : 0, "Menu" => H(TritonButtons.Start) ? 1 : 0, "Steam" => H(TritonButtons.Steam) ? 1 : 0, "QAM" => H(TritonButtons.QAM) ? 1 : 0,
            "LP" => H(TritonButtons.LeftPadClick) ? 1 : H(TritonButtons.LeftPadTouch) ? 0.5f : 0, "RP" => H(TritonButtons.RightPadClick) ? 1 : H(TritonButtons.RightPadTouch) ? 0.5f : 0,
            "L4" => H(TritonButtons.L4) ? 1 : 0, "L5" => H(TritonButtons.L5) ? 1 : 0, "R4" => H(TritonButtons.R4) ? 1 : 0, "R5" => H(TritonButtons.R5) ? 1 : 0, _ => 0,
        };
    }
    [ThreadStatic] static TritonButtons s0;

    public static string NameOf(string part)
    {
        bool ps = Theme.Pad == PadFamily.PlayStation;
        return part switch
        {
            "L3" => "Left stick", "R3" => "Right stick", "LP" => "Left pad", "RP" => "Right pad", "Up" => "D-pad up", "Down" => "D-pad down", "Left" => "D-pad left", "Right" => "D-pad right",
            "Steam" => ps ? "PS button" : "Home", "QAM" => "\u2022\u2022\u2022", "View" => ps ? "Create" : Theme.Pad == PadFamily.Nintendo ? "Minus" : "View", "Menu" => ps ? "Options" : Theme.Pad == PadFamily.Nintendo ? "Plus" : "Menu",
            "A" when ps => "Cross", "B" when ps => "Circle", "X" when ps => "Square", "Y" when ps => "Triangle",
            "LB" => ps ? "L1" : "LB", "RB" => ps ? "R1" : "RB", "LT" => ps ? "L2" : "LT", "RT" => ps ? "R2" : "RT", _ => part,
        };
    }
}
