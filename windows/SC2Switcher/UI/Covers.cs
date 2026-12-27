using System.Collections.Concurrent;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace SC2Switcher.UI;

/// <summary>
/// Game covers for every screen that shows them: read once, on a background thread, cut to the size they're shown at with
/// their corners already rounded, and shared. Home, Steam and the library used to each load their own copies.
/// </summary>
internal static class Covers
{
    public sealed class Cover { public Image Img = null!; public bool Art; public long Used = Environment.TickCount64; }
    static readonly ConcurrentDictionary<string, Cover?> _have = new(StringComparer.OrdinalIgnoreCase);
    static readonly BlockingCollection<Action> _work = new();
    /// <summary>Raised on a background thread when a cover is ready.</summary>
    public static event Action? Ready;
    const int W = 300, H = 450;

    static Covers()
    {
        // Pictures of programs come from Windows' shell, which wants a thread of its own kind.
        var t = new Thread(() => { foreach (var a in _work.GetConsumingEnumerable()) try { a(); } catch { } }) { IsBackground = true, Name = "Covers", Priority = ThreadPriority.BelowNormal };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    static string KeyOf(Game g) => $"{g.ImagePath}|{g.IconPath}|{g.ExePath ?? g.InstallDir}|{Theme.L.Corner}";

    /// <summary>The cover if it's loaded. Otherwise null, and it's fetched (Ready is raised when it's there).</summary>
    public static Cover? Get(Game g)
    {
        var key = KeyOf(g);
        if (_have.TryGetValue(key, out var c)) { if (c != null) c.Used = Environment.TickCount64; if (!Again(g, key, c)) return c; }
        else _have[key] = null;
        _tried[key] = Environment.TickCount64;
        float corner = Theme.L.Corner;
        void Queue() => _work.Add(() => { if (Load(g, corner) is { } n && (n.Art || c == null)) _have[key] = n; else if (c != null) return; Ready?.Invoke(); });
        if (Pictures.Far(g.ImagePath)) Task.Run(() => { Pictures.Have(g.ImagePath); Queue(); }); else Queue();
        return c;
    }

    static readonly ConcurrentDictionary<string, long> _tried = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>A cover that couldn't be had (the PC was offline, say) is tried again after a minute. Until then the program's own icon stands in.</summary>
    static bool Again(Game g, string key, Cover? c) => (c == null || !c.Art && g.ImagePath != null) && _tried.TryGetValue(key, out var at) && Environment.TickCount64 - at > 60_000;

    /// <summary>Keeps the covers shown last and lets the rest go (they're read again when they're needed).</summary>
    public static void Slim(int keep)
    {
        foreach (var kv in _have.Where(kv => kv.Value != null).OrderByDescending(kv => kv.Value!.Used).Skip(keep).ToList()) _have.TryRemove(kv.Key, out _);
    }

    public static Cover? GetNow(Game g) { var k = KeyOf(g); if (_have.TryGetValue(k, out var c) && c != null) return c; return _have[k] = Load(g, Theme.L.Corner); }

    static Cover? Load(Game g, float corner)
    {
        try
        {
            if (g.ImagePath != null && File.Exists(g.ImagePath)) try
            {
                using var fs = File.OpenRead(g.ImagePath);
                using var src = Image.FromStream(fs, false, false);
                return new Cover { Art = true, Img = Cut(src, W, H, 10 * corner) };
            } catch { }
            if (g.IconPath != null) try { using var fs = File.OpenRead(g.IconPath); using var src = Image.FromStream(fs, false, false); return new Cover { Img = new Bitmap(src, 256, 256) }; } catch { }
            if ((g.ExePath ?? (g.Source == "Steam" ? null : g.FindExe())) is { } exe)
            {
                Image? img = null;
                try { img = SC2Switcher.Shell.AppCatalog.ShellIcon(exe, 256); } catch { }
                if (img == null && File.Exists(exe)) using (var ic = Icon.ExtractAssociatedIcon(exe)) img = ic?.ToBitmap();
                if (img != null) return new Cover { Img = img };
            }
        }
        catch { }
        return null;
    }

    /// <summary>A picture cut to fill w by h with round corners.</summary>
    public static Bitmap Cut(Image src, int w, int h, float radius)
    {
        using var fit = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(fit))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float k = Math.Max(w / (float)src.Width, h / (float)src.Height);
            g.DrawImage(src, (w - src.Width * k) / 2, (h - src.Height * k) / 2, src.Width * k, src.Height * k);
        }
        var b = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(b))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using var br = new TextureBrush(fit, WrapMode.Clamp);
            using var p = Theme.Round(new RectangleF(0, 0, w, h), radius);
            g.FillPath(br, p);
        }
        return b;
    }

    /// <summary>Draws a cover (or, without one, a tile with its name). dim: 0 is full brightness.</summary>
    public static void Draw(Graphics g, Game game, Cover? c, RectangleF r, float u, float f, float dim = 0.22f)
    {
        Kit.CoverEdge(g, r, u, f);
        if (c is { Art: true }) { try { g.DrawImage(c.Img, r); } catch { } }
        else
        {
            Theme.Fill(g, r, 10 * u * Theme.L.Corner, Theme.Tile);
            if (c != null) { float d = r.Width * 0.44f; try { g.DrawImage(c.Img, r.X + (r.Width - d) / 2, r.Y + r.Height * 0.2f, d, d); } catch { } }
            else Theme.Pic(g, Theme.GlyphGame, r.Width * 0.4f, Theme.SubText, new RectangleF(r.X, r.Y + r.Height * .2f, r.Width, r.Width * .44f));
            Theme.Para(g, game.Name, Theme.T(25 * u, true), Theme.Text, new RectangleF(r.X + 14 * u, r.Y + r.Height * 0.6f, r.Width - 24 * u, r.Height * 0.36f));
        }
        if (f < 1) Theme.Fill(g, r, 10 * u * Theme.L.Corner, Color.FromArgb((int)(255 * dim * (1 - f)), 0, 0, 0));
    }
}
