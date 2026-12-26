using System.Runtime.InteropServices;

namespace LinkToSwitch;

/// <summary>Sound in and out through Windows, always 48,000 times a second, stereo, 16 bits; Windows converts to what the device wants.</summary>
internal sealed unsafe class Wasapi : IDisposable
{
    [DllImport("ole32.dll")] static extern int CoCreateInstance(in Guid c, IntPtr o, uint ctx, in Guid i, out IntPtr p);
    [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr r, uint f);
    [DllImport("mmdevapi.dll", PreserveSig = true)] static extern int ActivateAudioInterfaceAsync([MarshalAs(UnmanagedType.LPWStr)] string path, in Guid iid, void* prop, IDone done, out IOperation op);
    [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDone { void ActivateCompleted(IOperation op); }
    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IOperation { void GetActivateResult(out int hr, out IntPtr unk); }
    [ComImport, Guid("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IAgile { }
    sealed class Done : IDone, IAgile { public readonly ManualResetEventSlim E = new(); public int Hr = -1; public IntPtr P; public void ActivateCompleted(IOperation op) { try { op.GetActivateResult(out Hr, out P); } catch (Exception e) { Hr = e.HResult; } E.Set(); } }

    static readonly Guid ClsEnum = new("BCDE0395-E52F-467C-8E3D-C4579291692E"), IidEnum = new("A95664D2-9614-4F35-A746-DE8DB63617E6"), IidClient = new("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), IidCap = new("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), IidRen = new("F294ACFC-3146-4483-A7BF-ADDCA7C260E2");
    [StructLayout(LayoutKind.Sequential, Pack = 2)] struct Format { public ushort Tag, Ch; public uint Rate, Bytes; public ushort Align, Bits, More; }
    static void** V(IntPtr p) => *(void***)p;
    static void Release(ref IntPtr p) { if (p != IntPtr.Zero) { ((delegate* unmanaged<IntPtr, uint>)V(p)[2])(p); p = IntPtr.Zero; } }
    static void Ok(int hr, string w) { if (hr < 0) throw new InvalidOperationException($"{w} 0x{hr:X8}"); }

    public enum Kind { Play, Listen, AllSound, AllButUs }
    IntPtr _c, _x; uint _size; readonly Kind _k; public string Id = "";

    /// <param name="id">The device, or "" for the one Windows uses.</param>
    public Wasapi(Kind k, string id = "")
    {
        _k = k; CoInitializeEx(IntPtr.Zero, 0);
        if (k == Kind.AllButUs) _c = Others(); else
        {
            Ok(CoCreateInstance(ClsEnum, IntPtr.Zero, 23, IidEnum, out var en), "sound"); IntPtr dev = IntPtr.Zero;
            try
            {
                int hr = -1; if (id.Length > 0) fixed (char* s = id) hr = ((delegate* unmanaged<IntPtr, char*, IntPtr*, int>)V(en)[5])(en, s, &dev);
                if (hr >= 0) { uint st; ((delegate* unmanaged<IntPtr, uint*, int>)V(dev)[6])(dev, &st); if (st != 1) { Release(ref dev); hr = -1; } } // unplugged: the usual one instead
                if (hr < 0) Ok(((delegate* unmanaged<IntPtr, int, int, IntPtr*, int>)V(en)[4])(en, k == Kind.Listen ? 1 : 0, 0, &dev), k == Kind.Listen ? "No microphone" : "No sound output");
                char* n; if (((delegate* unmanaged<IntPtr, char**, int>)V(dev)[5])(dev, &n) >= 0) { Id = new string(n); Marshal.FreeCoTaskMem((IntPtr)n); }
                IntPtr c; fixed (Guid* g = &IidClient) Ok(((delegate* unmanaged<IntPtr, Guid*, uint, void*, IntPtr*, int>)V(dev)[3])(dev, g, 23, null, &c), "sound device"); _c = c;
            }
            finally { Release(ref dev); Release(ref en); }
        }
        try
        {
            var f = new Format { Tag = 1, Ch = 2, Rate = 48000, Bytes = 192000, Align = 4, Bits = 16 }; uint flags = 0x88000000u | (k is Kind.AllSound or Kind.AllButUs ? 0x20000u : 0);
            Ok(((delegate* unmanaged<IntPtr, int, uint, long, long, Format*, Guid*, int>)V(_c)[3])(_c, 0, flags, k == Kind.Play ? 600_000 : 2_000_000, 0, &f, null), "sound start");
            uint size; Ok(((delegate* unmanaged<IntPtr, uint*, int>)V(_c)[4])(_c, &size), "sound size"); _size = size; IntPtr x; var iid = k == Kind.Play ? IidRen : IidCap; Ok(((delegate* unmanaged<IntPtr, Guid*, IntPtr*, int>)V(_c)[14])(_c, &iid, &x), "sound part"); _x = x;
            Ok(((delegate* unmanaged<IntPtr, int>)V(_c)[10])(_c), "sound go");
        }
        catch { Dispose(); throw; }
    }
    /// <summary>Everything this PC plays except what this app plays, so nobody hears their own voice come back.</summary>
    static IntPtr Others()
    {
        int* p = stackalloc int[3]; p[0] = 1; p[1] = Environment.ProcessId; p[2] = 1; byte* v = stackalloc byte[24]; new Span<byte>(v, 24).Clear(); *(ushort*)v = 65; *(uint*)(v + 8) = 12; *(void**)(v + 16) = p;
        var d = new Done(); Ok(ActivateAudioInterfaceAsync("VAD\\Process_Loopback", IidClient, v, d, out _), "sound of others"); if (!d.E.Wait(3000)) throw new InvalidOperationException("sound of others: no answer"); Ok(d.Hr, "sound of others");
        var g = IidClient; Ok(Marshal.QueryInterface(d.P, in g, out var c), "sound of others"); Marshal.Release(d.P); return c;
    }

    /// <summary>Reads what's there into b (left and right in turn) and returns how many samples that is. Throws when the device is gone.</summary>
    public int Read(short[] b)
    {
        int n = 0;
        while (n + 4 <= b.Length)
        {
            uint next; Ok(((delegate* unmanaged<IntPtr, uint*, int>)V(_x)[5])(_x, &next), "sound read"); if (next == 0 || n + next * 2 > b.Length) break;
            byte* d; uint fr, fl; int hr = ((delegate* unmanaged<IntPtr, byte**, uint*, uint*, ulong*, ulong*, int>)V(_x)[3])(_x, &d, &fr, &fl, null, null); Ok(hr, "sound read"); if (hr == 0x08890001 || fr == 0) break;
            var to = b.AsSpan(n, (int)fr * 2); if ((fl & 2) != 0) to.Clear(); else new Span<short>(d, (int)fr * 2).CopyTo(to); n += (int)fr * 2; ((delegate* unmanaged<IntPtr, uint, int>)V(_x)[4])(_x, fr);
        }
        return n;
    }
    /// <summary>How many frames are waiting to be heard.</summary>
    public int Waiting() { uint p; Ok(((delegate* unmanaged<IntPtr, uint*, int>)V(_c)[6])(_c, &p), "sound write"); return (int)p; }
    public void Write(ReadOnlySpan<short> s)
    {
        uint fr = (uint)Math.Min(s.Length / 2, _size - Waiting()); if (fr == 0) return; byte* d; Ok(((delegate* unmanaged<IntPtr, uint, byte**, int>)V(_x)[3])(_x, fr, &d), "sound write");
        s[..(int)(fr * 2)].CopyTo(new Span<short>(d, (int)fr * 2)); ((delegate* unmanaged<IntPtr, uint, uint, int>)V(_x)[4])(_x, fr, 0);
    }
    public void Dispose() { if (_c != IntPtr.Zero && _x != IntPtr.Zero) ((delegate* unmanaged<IntPtr, int>)V(_c)[11])(_c); Release(ref _x); Release(ref _c); }
}
