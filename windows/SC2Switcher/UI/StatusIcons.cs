using System.Drawing.Drawing2D;

namespace SC2Switcher.UI;

/// <summary>Little drawn status pieces shared by Home and the controller menu: the controller-and-battery icon and the Steam profile picture.</summary>
internal static class StatusIcons
{
    public const float PadW = 70; // width of the controller + battery icon at scale 1

    /// <summary>A small controller with a battery next to it; empty and crossed out when no controller is connected.</summary>
    public static void Pad(Graphics g, float x, float y, float s, Engine e)
    {
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bool on = e.Connected;
        var col = on ? Color.FromArgb(235, 235, 235) : Color.FromArgb(140, 150, 160);
        using (var body = new GraphicsPath())
        {
            float w = 30 * s, h = 18 * s, r = 7 * s;
            body.AddArc(x, y, r * 2, r * 2, 180, 90);
            body.AddArc(x + w - r * 2, y, r * 2, r * 2, 270, 90);
            body.AddArc(x + w - 9 * s, y + h - 9 * s, 9 * s, 9 * s, 0, 180);
            body.AddLine(x + w - 9 * s, y + h - 4.5f * s, x + 9 * s, y + h - 4.5f * s);
            body.AddArc(x, y + h - 9 * s, 9 * s, 9 * s, 0, 180);
            body.CloseFigure();
            using var pen = new Pen(col, 2 * s);
            g.DrawPath(pen, body);
            using var dot = new SolidBrush(col);
            g.FillRectangle(dot, x + 6 * s, y + 7 * s, 6 * s, 2 * s); g.FillRectangle(dot, x + 8 * s, y + 5 * s, 2 * s, 6 * s);
            g.FillEllipse(dot, x + 20 * s, y + 5 * s, 3 * s, 3 * s); g.FillEllipse(dot, x + 23 * s, y + 8 * s, 3 * s, 3 * s);
        }
        float bx = x + 38 * s, by = y + 3 * s, bw = 24 * s, bh = 12 * s;
        using (var pen = new Pen(col, 1.6f * s)) g.DrawRectangle(pen, bx, by, bw, bh);
        using (var tip = new SolidBrush(col)) g.FillRectangle(tip, bx + bw + 0.5f * s, by + 3.5f * s, 2.5f * s, 5 * s);
        if (on && e.Battery >= 0)
        {
            int b = Math.Clamp(e.Battery, 0, 100);
            var fill = b <= 20 && !e.Charging ? Color.FromArgb(235, 80, 70) : Color.FromArgb(90, 220, 120);
            using var fb = new SolidBrush(fill);
            g.FillRectangle(fb, bx + 2 * s, by + 2 * s, (bw - 4 * s) * b / 100f, bh - 4 * s);
            if (e.Charging)
            {
                using var bolt = new SolidBrush(Color.White);
                float cx = bx + bw / 2, cy = by + bh / 2;
                g.FillPolygon(bolt, new[] { new PointF(cx + 1 * s, cy - 6 * s), new PointF(cx - 4 * s, cy + 1 * s), new PointF(cx, cy + 1 * s), new PointF(cx - 1 * s, cy + 6 * s), new PointF(cx + 4 * s, cy - 1 * s), new PointF(cx, cy - 1 * s) });
            }
        }
        else if (!on)
        {
            using var slash = new Pen(Color.FromArgb(235, 90, 80), 2.2f * s);
            g.DrawLine(slash, x - 2 * s, y + 20 * s, x + 32 * s, y - 2 * s);
        }
        g.SmoothingMode = old;
    }

    // ---- Steam account, shared

    static (string? Name, string? Avatar) _acct;
    static long _acctAt = -60000;
    static Image? _avatar; static string? _avatarPath;

    public static (string? Name, string? Avatar) Account
    {
        get
        {
            if (Environment.TickCount64 - _acctAt > 60000) { _acctAt = Environment.TickCount64; _acct = SC2Switcher.Shell.SteamScreen.Account(); }
            return _acct;
        }
    }

    /// <summary>The Steam profile picture, cut to a circle once.</summary>
    public static Image? Avatar()
    {
        var path = Account.Avatar;
        if (path == _avatarPath) return _avatar;
        _avatarPath = path; _avatar?.Dispose(); _avatar = null;
        try
        {
            if (path == null) return null;
            using var src = Image.FromFile(path);
            var bmp = new Bitmap(128, 128, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using var g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            using var clip = new GraphicsPath(); clip.AddEllipse(0, 0, 128, 128);
            g.SetClip(clip);
            g.DrawImage(src, 0, 0, 128, 128);
            _avatar = bmp;
        }
        catch { }
        return _avatar;
    }

    /// <summary>Avatar circle with a status ring, then the name and "Online on Steam" beside it. Returns the width used.</summary>
    public static float Profile(Graphics g, float x, float y, float d, float s, Font nameF, Font subF)
    {
        var (name, _) = Account;
        bool up = SC2Switcher.Shell.SteamScreen.SignedIn;
        if (Avatar() is { } av) g.DrawImage(av, x, y, d, d);
        else using (var ph = new SolidBrush(Color.FromArgb(70, 80, 90))) g.FillEllipse(ph, x, y, d, d);
        var old = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var ring = new Pen(up ? Color.FromArgb(90, 190, 240) : Color.FromArgb(110, 120, 130), 2.5f * s)) g.DrawEllipse(ring, x, y, d, d);
        g.SmoothingMode = old;
        string n = name ?? "Steam", sub = up ? "Online on Steam" : "Steam is closed";
        var ns = g.MeasureString(n, nameF); var ss = g.MeasureString(sub, subF);
        float tx = x + d + 12 * s;
        g.DrawString(n, nameF, Brushes.White, tx, y + d / 2 - ns.Height + 4 * s);
        using var ob = new SolidBrush(up ? Color.FromArgb(120, 200, 245) : Color.FromArgb(150, 160, 170));
        g.DrawString(sub, subF, ob, tx, y + d / 2 + 1 * s);
        return d + 12 * s + Math.Max(ns.Width, ss.Width);
    }
}
