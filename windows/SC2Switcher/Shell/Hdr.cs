using System.Runtime.InteropServices;

namespace SC2Switcher.Shell;

/// <summary>
/// HDR on or off, and the brightness of normal (SDR) content while HDR is on: the two things in Windows'
/// Settings > Display > HDR, for every screen that can do HDR. Reads and switches through Windows' display
/// configuration API. The SDR brightness setter is the one Windows' own Settings app uses; it isn't in Microsoft's
/// public documentation, so if Windows ever refuses it, nothing changes and Settings > Display > HDR opens instead.
/// </summary>
internal static class Hdr
{
    // Windows' own slider: 0 to 100, which is 80 to 480 nits. The API counts in thousandths of 80 nits.
    const int MinNits = 80, MaxNits = 480;

    public static bool Supported() => Targets().Any(t => t.supported);
    public static bool On() => Targets().Any(t => t.supported && t.enabled);

    public static void Set(bool on)
    {
        foreach (var t in Targets().Where(t => t.supported))
        {
            var s = new SET_ADVANCED_COLOR { header = Header(10 /* SET_ADVANCED_COLOR_STATE */, Marshal.SizeOf<SET_ADVANCED_COLOR>(), t), value = on ? 1u : 0u };
            int e = DisplayConfigSetDeviceInfo(ref s);
            Program.Trace($"hdr: {(on ? "on" : "off")} for screen {t.id}: {(e == 0 ? "done" : "error " + e)}");
        }
        _cacheAt = 0;
    }

    /// <summary>Brightness of normal content, 0 to 100 as in Windows' Settings.</summary>
    public static int SdrPercent()
    {
        var t = Targets().FirstOrDefault(t => t.supported && t.enabled);
        if (t.id == 0 && t.adapter.Lo == 0) return 0;
        var g = new SDR_WHITE { header = Header(11 /* GET_SDR_WHITE_LEVEL */, Marshal.SizeOf<SDR_WHITE>(), t) };
        if (DisplayConfigGetDeviceInfo(ref g) != 0) return 0;
        int nits = (int)(g.level * 80 / 1000);
        return Math.Clamp((nits - MinNits) * 100 / (MaxNits - MinNits), 0, 100);
    }

    /// <summary>Brightness of normal content one step (5) brighter or dimmer.</summary>
    public static void StepSdr(int dir)
    {
        int pct = Math.Clamp(SdrPercent() + Math.Sign(dir) * 5, 0, 100);
        uint level = (uint)((MinNits + pct * (MaxNits - MinNits) / 100) * 1000 / 80);
        bool any = false, failed = false;
        foreach (var t in Targets().Where(t => t.supported && t.enabled))
        {
            any = true;
            var s = new SET_SDR_WHITE { header = Header(unchecked((int)0xFFFFFFEE) /* SET_SDR_WHITE_LEVEL */, Marshal.SizeOf<SET_SDR_WHITE>(), t), level = level, final = 1 };
            int e = DisplayConfigSetDeviceInfo(ref s);
            if (e != 0) failed = true;
            Program.Trace($"hdr: normal content brightness {pct} on screen {t.id}: {(e == 0 ? "done" : "error " + e)}");
        }
        if (any && failed) ShellMode.Launch("ms-settings:display-advancedcolor");
    }

    // ---------------------------------------------------------------- screens

    static (LUID adapter, uint id, bool supported, bool enabled)[] _cache = Array.Empty<(LUID, uint, bool, bool)>();
    static long _cacheAt;

    static (LUID adapter, uint id, bool supported, bool enabled)[] Targets()
    {
        long now = Environment.TickCount64;
        if (now - _cacheAt < 1500) return _cache;
        var list = new List<(LUID, uint, bool, bool)>();
        try
        {
            if (GetDisplayConfigBufferSizes(2 /* QDC_ONLY_ACTIVE_PATHS */, out uint np, out uint nm) == 0)
            {
                var paths = new PATH[np]; var modes = new MODE[nm];
                if (QueryDisplayConfig(2, ref np, paths, ref nm, modes, IntPtr.Zero) == 0)
                    for (int i = 0; i < np; i++)
                    {
                        var t = paths[i].target;
                        var h = new ADVANCED_COLOR { header = new HEADER { type = 9 /* GET_ADVANCED_COLOR_INFO */, size = Marshal.SizeOf<ADVANCED_COLOR>(), adapter = t.adapter, id = t.id } };
                        if (DisplayConfigGetDeviceInfo(ref h) != 0) continue;
                        bool supported = (h.value & 1) != 0 && (h.value & 4) == 0;   // supported, and not forced off
                        list.Add((t.adapter, t.id, supported, (h.value & 2) != 0));
                    }
            }
        }
        catch { }
        _cache = list.ToArray(); _cacheAt = now;
        return _cache;
    }

    static HEADER Header(int type, int size, (LUID adapter, uint id, bool supported, bool enabled) t) => new() { type = type, size = size, adapter = t.adapter, id = t.id };

    // ---------------------------------------------------------------- interop
    [StructLayout(LayoutKind.Sequential)] internal struct LUID { public uint Lo; public int Hi; }
    [StructLayout(LayoutKind.Sequential)] struct PATH_SOURCE { public LUID adapter; public uint id, mode, flags; }
    [StructLayout(LayoutKind.Sequential)] struct RATIONAL { public uint n, d; }
    [StructLayout(LayoutKind.Sequential)] struct PATH_TARGET { public LUID adapter; public uint id, mode; public int tech, rotation, scaling; public RATIONAL refresh; public int scanline; public int available; public uint flags; }
    [StructLayout(LayoutKind.Sequential)] struct PATH { public PATH_SOURCE source; public PATH_TARGET target; public uint flags; }
    [StructLayout(LayoutKind.Sequential, Size = 64)] struct MODE { public int type; public uint id; public LUID adapter; }
    [StructLayout(LayoutKind.Sequential)] struct HEADER { public int type, size; public LUID adapter; public uint id; }
    [StructLayout(LayoutKind.Sequential)] struct ADVANCED_COLOR { public HEADER header; public uint value; public int encoding; public uint bitsPerColor; }
    [StructLayout(LayoutKind.Sequential)] struct SET_ADVANCED_COLOR { public HEADER header; public uint value; }
    [StructLayout(LayoutKind.Sequential)] struct SDR_WHITE { public HEADER header; public uint level; }
    [StructLayout(LayoutKind.Sequential)] struct SET_SDR_WHITE { public HEADER header; public uint level; public byte final; }
    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint np, [Out] PATH[] paths, ref uint nm, [Out] MODE[] modes, IntPtr topology);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref ADVANCED_COLOR info);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref SDR_WHITE info);
    [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo(ref SET_ADVANCED_COLOR info);
    [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo(ref SET_SDR_WHITE info);
}
