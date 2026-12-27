using System.Runtime.InteropServices;

namespace SC2Switcher.Shell.Settings;

/// <summary>Resolution, refresh rate, orientation, scale, HDR, brightness (DDC/CI) and multi-display mode.</summary>
internal static class DisplayApi
{
    public sealed class Monitor
    {
        public string Device = "";      // \\.\DISPLAY1
        public string Name = "";        // friendly monitor name
        public bool Primary;
        public LUID SrcAdapter, TgtAdapter; public uint SrcId, TgtId;
    }

    // ------------------------------------------------------------------ modes (resolution / refresh / orientation)

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields;
        public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string dev, int mode, ref DEVMODE dm);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string dev, ref DEVMODE dm, IntPtr hwnd, int flags, IntPtr param);

    static DEVMODE NewMode() => new() { dmSize = (short)Marshal.SizeOf<DEVMODE>(), dmDeviceName = "", dmFormName = "" };

    public static DEVMODE Current(string dev) { var m = NewMode(); EnumDisplaySettings(dev, -1 /*ENUM_CURRENT_SETTINGS*/, ref m); return m; }

    public static List<DEVMODE> Modes(string dev)
    {
        var list = new List<DEVMODE>();
        for (int i = 0; ; i++) { var m = NewMode(); if (!EnumDisplaySettings(dev, i, ref m)) break; if (m.dmBitsPerPel >= 32) list.Add(m); }
        return list;
    }

    /// <summary>Resolutions the screen supports, biggest first, in the screen's normal (landscape) orientation.</summary>
    public static List<(int W, int H)> Resolutions(string dev) =>
        Upright(dev).Select(m => (m.dmPelsWidth, m.dmPelsHeight)).Distinct().OrderByDescending(r => r.dmPelsWidth * r.dmPelsHeight).ThenByDescending(r => r.dmPelsWidth).ToList();

    /// <summary>The modes as if the screen weren't turned: Windows lists them turned along with it.</summary>
    static IEnumerable<DEVMODE> Upright(string dev)
    {
        bool turned = Current(dev).dmDisplayOrientation % 2 == 1;
        return Modes(dev).Select(m => { if (turned) (m.dmPelsWidth, m.dmPelsHeight) = (m.dmPelsHeight, m.dmPelsWidth); return m; });
    }

    /// <summary>The screen's own resolution, which it says itself. The biggest one isn't always it: many 4K TVs also take a wider one.</summary>
    public static (int W, int H)? Native(Monitor m)
    {
        var p = new PREFERRED_MODE { h = new HEADER { type = 3, size = Marshal.SizeOf<PREFERRED_MODE>(), adapterId = m.TgtAdapter, id = m.TgtId } };
        try { return DisplayConfigGetDeviceInfo(ref p) == 0 && p.width > 0 ? ((int)p.width, (int)p.height) : null; } catch { return null; }
    }

    public static List<int> RefreshRates(string dev, int w, int h) =>
        Upright(dev).Where(m => m.dmPelsWidth == w && m.dmPelsHeight == h).Select(m => m.dmDisplayFrequency).Distinct().OrderByDescending(f => f).ToList();

    /// <summary>Applies a mode; returns "" on success or the reason it failed.</summary>
    public static string Apply(string dev, int w, int h, int hz, int orientation)
    {
        var m = Current(dev);
        bool rotated = orientation % 2 == 1;
        m.dmPelsWidth = rotated ? h : w; m.dmPelsHeight = rotated ? w : h;
        m.dmDisplayFrequency = hz; m.dmDisplayOrientation = orientation;
        m.dmFields = 0x80000 | 0x100000 | 0x400000 | 0x80; // width, height, frequency, orientation
        int r = ChangeDisplaySettingsEx(dev, ref m, IntPtr.Zero, 1 /*CDS_UPDATEREGISTRY*/, IntPtr.Zero);
        return r switch { 0 => "", 1 => "Windows needs a restart for that", -2 => "The screen doesn't support that", _ => $"Windows refused it ({r})" };
    }

    /// <summary>Current width/height in the screen's normal orientation, refresh and orientation (0..3 = 0/90/180/270°).</summary>
    public static (int W, int H, int Hz, int Orient) State(string dev)
    {
        var m = Current(dev);
        bool rot = m.dmDisplayOrientation % 2 == 1;
        return (rot ? m.dmPelsHeight : m.dmPelsWidth, rot ? m.dmPelsWidth : m.dmPelsHeight, m.dmDisplayFrequency, m.dmDisplayOrientation);
    }

    // ------------------------------------------------------------------ DisplayConfig (names, scale, HDR, topology)

    [StructLayout(LayoutKind.Sequential)] public struct LUID { public uint Low; public int High; }

    [StructLayout(LayoutKind.Sequential)]
    struct PATH_SOURCE { public LUID adapterId; public uint id; public uint modeInfoIdx; public uint statusFlags; }
    [StructLayout(LayoutKind.Sequential)]
    struct PATH_TARGET
    {
        public LUID adapterId; public uint id; public uint modeInfoIdx; public int outputTechnology, rotation, scaling;
        public uint refreshNum, refreshDen; public int scanLineOrdering; public int targetAvailable; public uint statusFlags;
    }
    [StructLayout(LayoutKind.Sequential)] struct PATH_INFO { public PATH_SOURCE source; public PATH_TARGET target; public uint flags; }
    [StructLayout(LayoutKind.Sequential, Size = 64)] struct MODE_INFO { public int infoType; public uint id; public LUID adapterId; }

    [StructLayout(LayoutKind.Sequential)] struct HEADER { public int type; public int size; public LUID adapterId; public uint id; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SOURCE_NAME { public HEADER h; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string gdiName; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct TARGET_NAME
    {
        public HEADER h; public uint flags; public int outputTechnology; public ushort edidManufactureId, edidProductCodeId; public uint connectorInstance;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string friendlyName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string devicePath;
    }
    [StructLayout(LayoutKind.Sequential, Size = 80)] struct PREFERRED_MODE { public HEADER h; public uint width, height; } // the signal's timing follows
    [StructLayout(LayoutKind.Sequential)] struct DPI_GET { public HEADER h; public int min, cur, max; }
    [StructLayout(LayoutKind.Sequential)] struct DPI_SET { public HEADER h; public int scaleRel; }
    [StructLayout(LayoutKind.Sequential)] struct COLOR_INFO { public HEADER h; public uint value; public int colorEncoding; public uint bitsPerColorChannel; }
    [StructLayout(LayoutKind.Sequential)] struct COLOR_SET { public HEADER h; public uint enable; }

    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPaths, out uint numModes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint numPaths, [Out] PATH_INFO[] paths, ref uint numModes, [Out] MODE_INFO[] modes, IntPtr topology);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint numPaths, [Out] PATH_INFO[] paths, ref uint numModes, [Out] MODE_INFO[] modes, out int topology);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref SOURCE_NAME p);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref TARGET_NAME p);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref DPI_GET p);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref PREFERRED_MODE p);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref COLOR_INFO p);
    [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo(ref DPI_SET p);
    [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo(ref COLOR_SET p);
    [DllImport("user32.dll")] static extern int SetDisplayConfig(uint numPaths, IntPtr paths, uint numModes, IntPtr modes, uint flags);

    static PATH_INFO[] ActivePaths()
    {
        if (GetDisplayConfigBufferSizes(2 /*QDC_ONLY_ACTIVE_PATHS*/, out uint np, out uint nm) != 0) return Array.Empty<PATH_INFO>();
        var paths = new PATH_INFO[np]; var modes = new MODE_INFO[nm];
        if (QueryDisplayConfig(2, ref np, paths, ref nm, modes, IntPtr.Zero) != 0) return Array.Empty<PATH_INFO>();
        return paths.Take((int)np).ToArray();
    }

    public static List<Monitor> Monitors()
    {
        var list = new List<Monitor>();
        var primary = Screen.PrimaryScreen?.DeviceName;
        foreach (var p in ActivePaths())
        {
            var sn = new SOURCE_NAME { h = new HEADER { type = 1, size = Marshal.SizeOf<SOURCE_NAME>(), adapterId = p.source.adapterId, id = p.source.id } };
            DisplayConfigGetDeviceInfo(ref sn);
            var tn = new TARGET_NAME { h = new HEADER { type = 2, size = Marshal.SizeOf<TARGET_NAME>(), adapterId = p.target.adapterId, id = p.target.id } };
            DisplayConfigGetDeviceInfo(ref tn);
            string name = string.IsNullOrWhiteSpace(tn.friendlyName) ? (p.target.outputTechnology == 11 ? "Built-in screen" : "Display") : tn.friendlyName;
            if (list.Any(m => m.Device == sn.gdiName)) continue; // duplicated screens share a source
            list.Add(new Monitor { Device = sn.gdiName, Name = name, Primary = sn.gdiName == primary, SrcAdapter = p.source.adapterId, SrcId = p.source.id, TgtAdapter = p.target.adapterId, TgtId = p.target.id });
        }
        if (list.Count == 0 && primary != null) list.Add(new Monitor { Device = primary, Name = "Display", Primary = true });
        return list.OrderByDescending(m => m.Primary).ToList();
    }

    // Scale: Windows keeps it relative to the recommended value.
    public static readonly int[] Scales = { 100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500 };

    /// <summary>(current %, recommended %, the % values allowed). Null if Windows won't say.</summary>
    public static (int Cur, int Rec, int[] Allowed)? Scale(Monitor m)
    {
        var g = new DPI_GET { h = new HEADER { type = -3, size = Marshal.SizeOf<DPI_GET>(), adapterId = m.SrcAdapter, id = m.SrcId } };
        if (DisplayConfigGetDeviceInfo(ref g) != 0) return null;
        int rec = Math.Abs(g.min);
        int cur = Math.Clamp(rec + g.cur, 0, Scales.Length - 1);
        int hi = Math.Clamp(rec + g.max, 0, Scales.Length - 1);
        return (Scales[cur], Scales[Math.Clamp(rec, 0, Scales.Length - 1)], Scales[0..(hi + 1)]);
    }

    public static bool SetScale(Monitor m, int percent)
    {
        var g = new DPI_GET { h = new HEADER { type = -3, size = Marshal.SizeOf<DPI_GET>(), adapterId = m.SrcAdapter, id = m.SrcId } };
        if (DisplayConfigGetDeviceInfo(ref g) != 0) return false;
        int rec = Math.Abs(g.min), idx = Array.IndexOf(Scales, percent);
        if (idx < 0) return false;
        var s = new DPI_SET { h = new HEADER { type = -4, size = Marshal.SizeOf<DPI_SET>(), adapterId = m.SrcAdapter, id = m.SrcId }, scaleRel = idx - rec };
        return DisplayConfigSetDeviceInfo(ref s) == 0;
    }

    /// <summary>(supported, on)</summary>
    public static (bool Supported, bool On) Hdr(Monitor m)
    {
        var c = new COLOR_INFO { h = new HEADER { type = 9, size = Marshal.SizeOf<COLOR_INFO>(), adapterId = m.TgtAdapter, id = m.TgtId } };
        if (DisplayConfigGetDeviceInfo(ref c) != 0) return (false, false);
        return ((c.value & 1) != 0 && (c.value & 8) == 0, (c.value & 2) != 0);
    }

    public static bool SetHdr(Monitor m, bool on)
    {
        var c = new COLOR_SET { h = new HEADER { type = 10, size = Marshal.SizeOf<COLOR_SET>(), adapterId = m.TgtAdapter, id = m.TgtId }, enable = on ? 1u : 0u };
        return DisplayConfigSetDeviceInfo(ref c) == 0;
    }

    // Multiple displays: same choices as Win+P.
    public static readonly string[] TopologyNames = { "PC screen only", "Duplicate", "Extend", "Second screen only" };
    static readonly uint[] TopologyFlags = { 1, 2, 4, 8 };

    public static int Topology()
    {
        if (GetDisplayConfigBufferSizes(4 /*QDC_DATABASE_CURRENT*/, out uint np, out uint nm) != 0) return -1;
        var paths = new PATH_INFO[np]; var modes = new MODE_INFO[nm];
        if (QueryDisplayConfig(4, ref np, paths, ref nm, modes, out int topo) != 0) return -1;
        return Array.IndexOf(TopologyFlags, (uint)topo);
    }

    public static bool SetTopology(int index) => SetDisplayConfig(0, IntPtr.Zero, 0, IntPtr.Zero, 0x80 /*SDC_APPLY*/ | TopologyFlags[index]) == 0;

    /// <summary>How many screens are plugged in (on or off).</summary>
    public static int Connected()
    {
        if (GetDisplayConfigBufferSizes(1 /*QDC_ALL_PATHS*/, out uint np, out uint nm) != 0) return 1;
        var paths = new PATH_INFO[np]; var modes = new MODE_INFO[nm];
        if (QueryDisplayConfig(1, ref np, paths, ref nm, modes, IntPtr.Zero) != 0) return 1;
        return paths.Take((int)np).Where(p => p.target.targetAvailable != 0).Select(p => (p.target.adapterId.Low, p.target.id)).Distinct().Count();
    }

    // ------------------------------------------------------------------ brightness over DDC/CI (desktop monitors that allow it)

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PHYSICAL_MONITOR { public IntPtr h; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string desc; }
    delegate bool MonEnum(IntPtr hMon, IntPtr hdc, IntPtr rect, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonEnum cb, IntPtr data);
    [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMon, out uint n);
    [DllImport("dxva2.dll")] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMon, uint n, [Out] PHYSICAL_MONITOR[] a);
    [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitors(uint n, PHYSICAL_MONITOR[] a);
    [DllImport("dxva2.dll")] static extern bool GetMonitorBrightness(IntPtr h, out uint min, out uint cur, out uint max);
    [DllImport("dxva2.dll")] static extern bool SetMonitorBrightness(IntPtr h, uint v);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MONITORINFOEX { public int cbSize, l, t, r, b, wl, wt, wr, wb, flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string device; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr hMon, ref MONITORINFOEX mi);

    static void EachPhysical(string? dev, Func<IntPtr, bool> f)
    {
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (hm, _, _, _) =>
        {
            if (dev != null) { var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), device = "" }; if (!GetMonitorInfo(hm, ref mi) || mi.device != dev) return true; }
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hm, out uint n) || n == 0) return true;
            var a = new PHYSICAL_MONITOR[n];
            if (!GetPhysicalMonitorsFromHMONITOR(hm, n, a)) return true;
            bool go = true;
            try { foreach (var p in a) if (!f(p.h)) { go = false; break; } } finally { DestroyPhysicalMonitors(n, a); }
            return go;
        }, IntPtr.Zero);
    }

    /// <summary>0..1, or null if it isn't allowed. One screen (like \\.\DISPLAY1), or without a name the first that allows it.</summary>
    public static float? Brightness(string? dev = null)
    {
        float? r = null;
        try { EachPhysical(dev, h => { if (GetMonitorBrightness(h, out uint mn, out uint cur, out uint mx) && mx > mn) { r = (cur - mn) / (float)(mx - mn); return false; } return true; }); } catch { }
        return r;
    }

    /// <summary>One screen, or without a name all of them.</summary>
    public static void SetBrightness(float v, string? dev = null)
    {
        try { EachPhysical(dev, h => { if (GetMonitorBrightness(h, out uint mn, out _, out uint mx) && mx > mn) SetMonitorBrightness(h, (uint)(mn + Math.Clamp(v, 0, 1) * (mx - mn))); return true; }); } catch { }
    }
}
