using System.Runtime.InteropServices;

namespace LinkToSwitch.UI;

/// <summary>
/// A screen-sized picture kept in Windows' own drawing memory. Putting one on screen, or fading it in over another, is done by
/// Windows in one go and takes a fraction of the time GDI+ needs for the same thing.
/// </summary>
internal sealed class Layer : IDisposable
{
    public readonly int W, H;
    IntPtr _dc, _bmp, _old;

    public Layer(int w, int h, Action<Graphics> draw)
    {
        W = Math.Max(1, w); H = Math.Max(1, h);
        var bi = new BITMAPINFO { size = 40, width = W, height = -H, planes = 1, bits = 32 };
        _dc = CreateCompatibleDC(IntPtr.Zero);
        _bmp = CreateDIBSection(_dc, ref bi, 0, out _, IntPtr.Zero, 0);
        if (_dc == IntPtr.Zero || _bmp == IntPtr.Zero) { Dispose(); throw new OutOfMemoryException("screen layer"); }
        _old = SelectObject(_dc, _bmp);
        using (var g = Graphics.FromHdc(_dc)) { Theme.Setup(g); draw(g); }
        GdiFlush();
    }

    /// <summary>Copies it onto a drawing at x, y. alpha below 1 blends it with what's already there.</summary>
    public void Put(Graphics g, int x = 0, int y = 0, float alpha = 1)
    {
        if (_dc == IntPtr.Zero || alpha <= 0) return;
        var to = g.GetHdc();
        try
        {
            if (alpha >= 0.999f) BitBlt(to, x, y, W, H, _dc, 0, 0, 0x00CC0020);
            else AlphaBlend(to, x, y, W, H, _dc, 0, 0, W, H, new BLEND { alpha = (byte)(alpha * 255) });
        }
        finally { g.ReleaseHdc(to); }
    }

    public void Dispose()
    {
        if (_dc != IntPtr.Zero) { if (_old != IntPtr.Zero) SelectObject(_dc, _old); DeleteDC(_dc); _dc = IntPtr.Zero; }
        if (_bmp != IntPtr.Zero) { DeleteObject(_bmp); _bmp = IntPtr.Zero; }
        GC.SuppressFinalize(this);
    }
    ~Layer() => Dispose();

    [StructLayout(LayoutKind.Sequential)] struct BITMAPINFO { public int size, width, height; public short planes, bits; public int compression, sizeImage, xppm, yppm, used, important, colour; }
    [StructLayout(LayoutKind.Sequential)] struct BLEND { public byte op, flags, alpha, format; }
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO bi, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int sx, int sy, uint op);
    [DllImport("msimg32.dll")] static extern bool AlphaBlend(IntPtr to, int x, int y, int w, int h, IntPtr from, int sx, int sy, int sw, int sh, BLEND b);
}
