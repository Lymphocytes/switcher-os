using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace LinkToSwitch;

/// <summary>Pictures from the phone: asked for when a screen wants to draw them, kept for a while, let go when there are too many.</summary>
internal static class Pics
{
    sealed class Kept { public Bitmap? B; public long Used, Bytes, Retry; public bool Busy; }
    static readonly Dictionary<string, Kept> _all = new();
    static long _bytes; const long Max = 120_000_000;

    /// <summary>The picture, or null while it's on its way or when there is none. Interface thread only.</summary>
    public static Bitmap? Get(Phone? p, string what, string key, int size, bool round = false)
    {
        if (p == null) return null;
        var id = $"{p.Device.Id}|{what}|{key}|{size}";
        if (!_all.TryGetValue(id, out var k)) _all[id] = k = new Kept();
        k.Used = Environment.TickCount64;
        if (k.B != null || k.Busy || p.S is not { Alive: true } s || k.Used < k.Retry) return k.B;
        k.Busy = true;
        Task.Run(async () =>
        {
            Bitmap? b = null; bool none = false;
            try { var d = await s.Get(what, key, size); none = d.Length == 0; if (!none) b = Read(d, size, round); } catch { }
            Program.Ui(() =>
            {
                k.Busy = false; k.Retry = Environment.TickCount64 + (none ? 600_000 : 8000);
                if (b != null) { k.B = b; k.Bytes = b.Width * (long)b.Height * 4; _bytes += k.Bytes; Trim(); }
                Hub.Touch();
            });
        });
        return null;
    }

    static Bitmap Read(byte[] d, int size, bool round)
    {
        using var ms = new MemoryStream(d); using var img = Image.FromStream(ms, false, true);
        if (img.Width > 8000 || img.Height > 8000) throw new InvalidDataException();
        if (!round) { var b = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppPArgb); using var g = Graphics.FromImage(b); g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(img, new Rectangle(0, 0, img.Width, img.Height)); return b; }
        var o = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(o))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float k = Math.Max(size / (float)img.Width, size / (float)img.Height), w = img.Width * k, h = img.Height * k;
            using var full = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (var fg = Graphics.FromImage(full)) { fg.InterpolationMode = InterpolationMode.HighQualityBicubic; fg.DrawImage(img, (size - w) / 2, (size - h) / 2, w, h); }
            using var br = new TextureBrush(full); g.FillEllipse(br, 0.5f, 0.5f, size - 1, size - 1);
        }
        return o;
    }

    static void Trim()
    {
        if (_bytes < Max) return;
        long now = Environment.TickCount64;
        foreach (var (id, k) in _all.Where(x => x.Value.B != null && now - x.Value.Used > 3000).OrderBy(x => x.Value.Used).ToList())
        {
            if (_bytes < Max * 3 / 4) break;
            _bytes -= k.Bytes; k.B!.Dispose(); _all.Remove(id);
        }
    }
    /// <summary>Lets everything of one kind go (a contact got a new face).</summary>
    public static void Forget(string what) { foreach (var (id, k) in _all.Where(x => x.Key.Contains($"|{what}|") && !x.Value.Busy).ToList()) { if (k.B != null) { _bytes -= k.Bytes; k.B.Dispose(); } _all.Remove(id); } }
}
