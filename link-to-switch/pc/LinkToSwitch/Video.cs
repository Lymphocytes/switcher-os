using System.Runtime.InteropServices;

namespace LinkToSwitch;

/// <summary>Turns the phone's H.264 video into pictures with the decoder that's part of Windows.</summary>
internal sealed unsafe class Decoder : IDisposable
{
    [DllImport("mfplat.dll")] static extern int MFStartup(uint v, uint f);
    [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out IntPtr t);
    [DllImport("mfplat.dll")] static extern int MFCreateSample(out IntPtr s);
    [DllImport("mfplat.dll")] static extern int MFCreateMemoryBuffer(uint n, out IntPtr b);
    [DllImport("ole32.dll")] static extern int CoCreateInstance(in Guid c, IntPtr o, uint ctx, in Guid i, out IntPtr p);
    [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr r, uint f);

    static readonly Guid Clsid = new("62CE7E72-4C71-4D20-B15D-452831A87D9D"), IidTransform = new("bf94c121-5b05-4e6f-8000-ba598961414d");
    static readonly Guid Major = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Sub = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"), FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d"), Stride = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6"),
        Aperture = new("d7388766-18fe-48c6-a177-ee894867c8c4"), LowLatency = new("9c27891a-ed7a-40e1-88e8-b22727a024ee"), Interlace = new("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
    static readonly Guid Video = new("73646976-0000-0010-8000-00AA00389B71"), H264 = new("34363248-0000-0010-8000-00AA00389B71"), NV12 = new("3231564E-0000-0010-8000-00AA00389B71");
    const int NeedMore = unchecked((int)0xC00D6D72), Change = unchecked((int)0xC00D6D61), NotAccepting = unchecked((int)0xC00D36B5);
    [StructLayout(LayoutKind.Sequential)] struct OutBuf { public uint Stream; public IntPtr Sample; public uint Status; public IntPtr Events; }
    [StructLayout(LayoutKind.Sequential)] struct OutInfo { public uint Flags, Size, Align; }

    // The interfaces are called by their place in the table, which keeps this small and quick.
    static void** V(IntPtr p) => *(void***)p;
    static void Release(ref IntPtr p) { if (p != IntPtr.Zero) { ((delegate* unmanaged<IntPtr, uint>)V(p)[2])(p); p = IntPtr.Zero; } }
    static int SetU32(IntPtr p, in Guid k, uint v) { fixed (Guid* g = &k) return ((delegate* unmanaged<IntPtr, Guid*, uint, int>)V(p)[21])(p, g, v); }
    static int SetU64(IntPtr p, in Guid k, ulong v) { fixed (Guid* g = &k) return ((delegate* unmanaged<IntPtr, Guid*, ulong, int>)V(p)[22])(p, g, v); }
    static int SetGuid(IntPtr p, in Guid k, in Guid v) { fixed (Guid* g = &k, w = &v) return ((delegate* unmanaged<IntPtr, Guid*, Guid*, int>)V(p)[24])(p, g, w); }
    static int GetU32(IntPtr p, in Guid k, out uint v) { fixed (Guid* g = &k) fixed (uint* o = &v) return ((delegate* unmanaged<IntPtr, Guid*, uint*, int>)V(p)[7])(p, g, o); }
    static int GetU64(IntPtr p, in Guid k, out ulong v) { fixed (Guid* g = &k) fixed (ulong* o = &v) return ((delegate* unmanaged<IntPtr, Guid*, ulong*, int>)V(p)[8])(p, g, o); }
    static int GetGuid(IntPtr p, in Guid k, out Guid v) { fixed (Guid* g = &k, o = &v) return ((delegate* unmanaged<IntPtr, Guid*, Guid*, int>)V(p)[10])(p, g, o); }
    static void Ok(int hr, string what) { if (hr < 0) throw new InvalidOperationException($"{what} 0x{hr:X8}"); }

    IntPtr _t; IntPtr _out; bool _own; int _w, _h, _stride, _ax, _ay, _aw, _ah; long _time;
    /// <summary>A picture is ready: NV12 data, stride, coded height, and the part to show. Only valid during the call.</summary>
    public delegate void Frame(byte* nv12, int stride, int codedH, int x, int y, int w, int h);
    readonly Frame _frame;

    public Decoder(Frame frame)
    {
        _frame = frame; CoInitializeEx(IntPtr.Zero, 0); Ok(MFStartup(0x00020070, 1), "video start"); // this Windows' video part, light version
        Ok(CoCreateInstance(Clsid, IntPtr.Zero, 1, IidTransform, out _t), "video decoder");
        IntPtr a; if (((delegate* unmanaged<IntPtr, IntPtr*, int>)V(_t)[8])(_t, &a) >= 0) { SetU32(a, LowLatency, 1); Release(ref a); }
        Ok(MFCreateMediaType(out var ty), "type");
        SetGuid(ty, Major, Video); SetGuid(ty, Sub, H264); SetU32(ty, Interlace, 2);
        int hr = ((delegate* unmanaged<IntPtr, uint, IntPtr, uint, int>)V(_t)[15])(_t, 0, ty, 0); Release(ref ty); Ok(hr, "video input");
        PickOutput();
        Msg(0x10000000); Msg(0x10000003); // begin streaming
    }
    void Msg(uint m) => ((delegate* unmanaged<IntPtr, uint, IntPtr, int>)V(_t)[23])(_t, m, IntPtr.Zero);

    void PickOutput()
    {
        for (uint i = 0; ; i++)
        {
            IntPtr ty; Ok(((delegate* unmanaged<IntPtr, uint, uint, IntPtr*, int>)V(_t)[14])(_t, 0, i, &ty), "video output");
            GetGuid(ty, Sub, out var s); if (s != NV12) { Release(ref ty); continue; }
            Ok(((delegate* unmanaged<IntPtr, uint, IntPtr, uint, int>)V(_t)[16])(_t, 0, ty, 0), "video output type");
            if (GetU64(ty, FrameSize, out ulong fs) >= 0) { _w = (int)(fs >> 32); _h = (int)(uint)fs; }
            _stride = GetU32(ty, Stride, out uint st) >= 0 && (int)st > 0 ? (int)st : _w; _ax = _ay = 0; _aw = _w; _ah = _h;
            byte* ap = stackalloc byte[16]; uint n; fixed (Guid* k = &Aperture)
                if (((delegate* unmanaged<IntPtr, Guid*, byte*, uint, uint*, int>)V(ty)[15])(ty, k, ap, 16, &n) >= 0 && n == 16) { _ax = *(short*)(ap + 2); _ay = *(short*)(ap + 6); _aw = *(int*)(ap + 8); _ah = *(int*)(ap + 12); }
            Release(ref ty); break;
        }
        Release(ref _out); OutInfo oi; Ok(((delegate* unmanaged<IntPtr, uint, OutInfo*, int>)V(_t)[7])(_t, 0, &oi), "video info");
        _own = (oi.Flags & 0x100) == 0; // we give it the memory
        if (_own) { MFCreateSample(out _out); Ok(MFCreateMemoryBuffer(Math.Max(oi.Size, (uint)(_stride * _h * 3 / 2 + 64)), out var b), "video memory"); ((delegate* unmanaged<IntPtr, IntPtr, int>)V(_out)[42])(_out, b); Release(ref b); }
    }

    /// <summary>One piece of video in; zero or more pictures come out through the callback.</summary>
    public void Feed(ReadOnlySpan<byte> d)
    {
        Ok(MFCreateMemoryBuffer((uint)d.Length, out var b), "memory"); byte* p; ((delegate* unmanaged<IntPtr, byte**, uint*, uint*, int>)V(b)[3])(b, &p, null, null); d.CopyTo(new Span<byte>(p, d.Length)); ((delegate* unmanaged<IntPtr, int>)V(b)[4])(b); ((delegate* unmanaged<IntPtr, uint, int>)V(b)[6])(b, (uint)d.Length);
        MFCreateSample(out var s); ((delegate* unmanaged<IntPtr, IntPtr, int>)V(s)[42])(s, b); Release(ref b);
        ((delegate* unmanaged<IntPtr, long, int>)V(s)[36])(s, _time); ((delegate* unmanaged<IntPtr, long, int>)V(s)[38])(s, 166667); _time += 166667;
        try
        {
            int hr = ((delegate* unmanaged<IntPtr, uint, IntPtr, uint, int>)V(_t)[24])(_t, 0, s, 0);
            if (hr == NotAccepting) { Drain(); hr = ((delegate* unmanaged<IntPtr, uint, IntPtr, uint, int>)V(_t)[24])(_t, 0, s, 0); }
            Ok(hr, "video data");
        }
        finally { Release(ref s); }
        Drain();
    }

    void Drain()
    {
        for (int i = 0; i < 30; i++)
        {
            var o = new OutBuf { Sample = _own ? _out : IntPtr.Zero }; uint st;
            if (_own) { IntPtr bb; if (((delegate* unmanaged<IntPtr, uint, IntPtr*, int>)V(_out)[40])(_out, 0, &bb) >= 0) { ((delegate* unmanaged<IntPtr, uint, int>)V(bb)[6])(bb, 0); Release(ref bb); } }
            int hr = ((delegate* unmanaged<IntPtr, uint, uint, OutBuf*, uint*, int>)V(_t)[25])(_t, 0, 1, &o, &st);
            Release(ref o.Events);
            if (hr == NeedMore) return; if (hr == Change) { PickOutput(); continue; }
            Ok(hr, "video picture"); IntPtr b;
            if (((delegate* unmanaged<IntPtr, IntPtr*, int>)V(o.Sample)[41])(o.Sample, &b) >= 0)
            {
                byte* p; uint n; if (((delegate* unmanaged<IntPtr, byte**, uint*, uint*, int>)V(b)[3])(b, &p, null, &n) >= 0) { try { if (n >= _stride * _h * 3 / 2) _frame(p, _stride, _h, _ax, _ay, _aw, _ah); } finally { ((delegate* unmanaged<IntPtr, int>)V(b)[4])(b); } }
                Release(ref b);
            }
            if (!_own) Release(ref o.Sample);
        }
    }
    public void Dispose() { Release(ref _out); Release(ref _t); }

    /// <summary>NV12 to the screen's own colours (HD video colours, limited range).</summary>
    public static void ToBgra(byte* src, int stride, int codedH, int x0, int y0, int w, int h, byte* dst, int dstStride)
    {
        byte* uv0 = src + stride * codedH; bool sd = Math.Max(w, h) < 720;
        int rv = sd ? 409 : 459, gu = sd ? -100 : -55, gv = sd ? -208 : -136, bu = sd ? 516 : 541; const int Part = 64; nint s = (nint)src, uvp = (nint)uv0, dp = (nint)dst;
        Parallel.For(0, (h + Part - 1) / Part, part =>
        {
            for (int y = part * Part; y < Math.Min(h, (part + 1) * Part); y++)
            {
                byte* yl = (byte*)s + (y + y0) * stride + x0, uv = (byte*)uvp + (y + y0) / 2 * stride + (x0 & ~1), d = (byte*)dp + y * dstStride;
                for (int x = 0; x < w; x++, d += 4)
                {
                    int c = 298 * (yl[x] - 16) + 128, u = uv[x & ~1] - 128, v = uv[x | 1] - 128;
                    int r = c + rv * v >> 8, g = c + gu * u + gv * v >> 8, b = c + bu * u >> 8;
                    d[0] = (byte)((uint)b > 255 ? b < 0 ? 0 : 255 : b); d[1] = (byte)((uint)g > 255 ? g < 0 ? 0 : 255 : g); d[2] = (byte)((uint)r > 255 ? r < 0 ? 0 : 255 : r); d[3] = 255;
                }
            }
        });
    }
}

/// <summary>The newest picture of the phone's screen, in memory Windows can put on screen quickly.</summary>
internal sealed unsafe class Picture : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] struct BITMAPINFO { public int size, width, height; public short planes, bits; public int compression, sizeImage, xppm, yppm, used, important, colour; }
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO bi, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
    [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int m);
    [DllImport("gdi32.dll")] static extern bool SetBrushOrgEx(IntPtr dc, int x, int y, IntPtr old);
    [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int sx, int sy, int sw, int sh, uint op);
    readonly object _l = new(); IntPtr _dc, _bmp, _old, _bits; public int W, H; public bool Any;

    public void Take(byte* nv12, int stride, int codedH, int x, int y, int w, int h)
    {
        lock (_l)
        {
            if (w != W || h != H || _dc == IntPtr.Zero)
            {
                Free(); var bi = new BITMAPINFO { size = 40, width = w, height = -h, planes = 1, bits = 32 }; _dc = CreateCompatibleDC(IntPtr.Zero); _bmp = CreateDIBSection(_dc, ref bi, 0, out _bits, IntPtr.Zero, 0);
                if (_bmp == IntPtr.Zero) { Free(); return; } _old = SelectObject(_dc, _bmp); W = w; H = h;
            }
            GdiFlush(); Decoder.ToBgra(nv12, stride, codedH, x, y, w, h, (byte*)_bits, w * 4); Any = true;
        }
    }
    public void Put(Graphics g, Rectangle r)
    {
        lock (_l)
        {
            if (!Any || _dc == IntPtr.Zero) return; var to = g.GetHdc();
            try { SetStretchBltMode(to, r.Width == W && r.Height == H ? 3 : 4); SetBrushOrgEx(to, 0, 0, IntPtr.Zero); StretchBlt(to, r.X, r.Y, r.Width, r.Height, _dc, 0, 0, W, H, 0x00CC0020); } finally { g.ReleaseHdc(to); }
        }
    }
    void Free() { if (_dc != IntPtr.Zero) { if (_old != IntPtr.Zero) SelectObject(_dc, _old); DeleteDC(_dc); _dc = IntPtr.Zero; } if (_bmp != IntPtr.Zero) { DeleteObject(_bmp); _bmp = IntPtr.Zero; } _old = IntPtr.Zero; Any = false; W = H = 0; }
    public void Dispose() { lock (_l) Free(); }
}
