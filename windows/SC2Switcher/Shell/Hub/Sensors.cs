using System.Runtime.InteropServices;

namespace SC2Switcher.Shell.Hub;

/// <summary>
/// Temperatures and power draw, read without installing anything:
/// CPU package power from Windows' own Intel energy meter (RAPL) counters, and the Radeon's temperature and power from
/// AMD's driver library (atiadlxx.dll), which comes with the graphics driver. CPU core temperature isn't readable on this
/// PC without a hardware-access driver, so it's left out.
/// </summary>
internal static class Sensors
{
    public static double? CpuWatts { get; private set; }
    public static double? GpuTemp { get; private set; }
    public static double? GpuWatts { get; private set; }
    /// <summary>How busy the graphics card is, 0 to 100, and its memory in use in GB. Only read for the performance overlay.</summary>
    public static double? GpuLoad { get; private set; }
    public static double? VideoMemory { get; private set; }
    public static string GpuName { get; private set; } = "GPU";
    public const int CpuTdp = 65; // i5-8500

    static readonly object _lock = new();
    static Thread? _thread;
    static long _until, _gameUntil; static readonly AutoResetEvent _wanted = new(false);

    /// <summary>Reads every 1.5 s on a background thread for the next 10 s; ask again to keep it going.</summary>
    public static void Start()
    {
        lock (_lock)
        {
            _until = Environment.TickCount64 + 10_000; _wanted.Set();
            if (_thread != null) return;
            _thread = new Thread(Loop) { IsBackground = true, Name = "sensors" };
            _thread.Start();
        }
    }

    /// <summary>The same, with how busy the graphics card is and its memory.</summary>
    public static void StartForGame() { Volatile.Write(ref _gameUntil, Environment.TickCount64 + 10_000); Start(); }

    static void Loop()
    {
        IntPtr q = IntPtr.Zero, cpu = IntPtr.Zero;
        try
        {
            if (PdhOpenQuery(null, IntPtr.Zero, out q) == 0)
                if (PdhAddEnglishCounter(q, @"\Energy Meter(rapl_package0_pkg)\Power", IntPtr.Zero, out cpu) != 0) cpu = IntPtr.Zero;
        }
        catch { }
        bool adl = false;
        try { adl = AdlInit(); } catch { }
        try { GpuName = Win32Gpu(); } catch { }
        while (true)
        {
            while (Environment.TickCount64 > Volatile.Read(ref _until)) _wanted.WaitOne(); // nobody is looking
            try
            {
                if (cpu != IntPtr.Zero && PdhCollectQueryData(q) == 0 && PdhGetFormattedCounterValue(cpu, 0x200 /*DOUBLE*/, IntPtr.Zero, out var v) == 0 && v.CStatus == 0)
                    CpuWatts = v.Value / 1000.0; // milliwatts
            }
            catch { CpuWatts = null; }
            if (adl)
            {
                try
                {
                    if (ADL2_OverdriveN_Temperature_Get(_ctx, _adapter, 1, out int t) == 0 && t > 0) GpuTemp = t / 1000.0;
                    if (ADL2_Overdrive6_CurrentPower_Get(_ctx, _adapter, 0, out int p) == 0 && p > 0) GpuWatts = p / 256.0;
                }
                catch { adl = false; }
            }
            if (Environment.TickCount64 < Volatile.Read(ref _gameUntil)) try { ReadGame(adl); } catch { }
            Thread.Sleep(1500);
        }
    }

    // ------------------------------------------------------------------ for the performance overlay
    static IntPtr _gq, _engines, _vram; static bool _gameReady, _adlLoad;

    static void ReadGame(bool adl)
    {
        if (!_gameReady)
        {
            _gameReady = true;
            _adlLoad = adl && AdlLoad() != null;
            if (PdhOpenQuery(null, IntPtr.Zero, out _gq) == 0)
            {
                // Radeon: one question to its driver. Others: Windows' own counters, one for every program and part of the card.
                if (!_adlLoad && PdhAddEnglishCounter(_gq, @"\GPU Engine(*engtype_3D)\Utilization Percentage", IntPtr.Zero, out _engines) != 0) _engines = IntPtr.Zero;
                if (PdhAddEnglishCounter(_gq, @"\GPU Adapter Memory(*)\Dedicated Usage", IntPtr.Zero, out _vram) != 0) _vram = IntPtr.Zero;
            }
        }
        bool got = _gq != IntPtr.Zero && PdhCollectQueryData(_gq) == 0;
        if (_adlLoad) GpuLoad = AdlLoad();
        else GpuLoad = got && _engines != IntPtr.Zero && Values(_engines) is { Count: > 0 } e
            // everyone's share of the same card added up; with two cards, the busier one
            ? Math.Clamp(e.GroupBy(x => x.Name[(x.Name.IndexOf("luid", StringComparison.Ordinal) is var i && i > 0 ? i : 0)..]).Max(x => x.Sum(y => y.Value)), 0, 100) : null;
        VideoMemory = got && _vram != IntPtr.Zero && Values(_vram) is { Count: > 0 } v ? v.Max(x => x.Value) / 1073741824.0 : null;
        if (!adl) GpuTemp = WindowsGpuTemp();
    }

    static double? AdlLoad()
    {
        try { var s = new int[18]; return ADL2_OverdriveN_PerformanceStatus_Get(_ctx, _adapter, s) == 0 && s[6] is >= 0 and <= 100 ? s[6] : null; } catch { return null; }
    }

    static unsafe List<(string Name, double Value)> Values(IntPtr counter)
    {
        var l = new List<(string, double)>(); int size = 0;
        PdhGetFormattedCounterArrayW(counter, 0x200, ref size, out _, null);
        if (size <= 0) return l;
        var buf = new byte[size];
        fixed (byte* p = buf)
        {
            if (PdhGetFormattedCounterArrayW(counter, 0x200, ref size, out int n, p) != 0) return l;
            for (int i = 0; i < n; i++) { var it = p + i * 24; if (*(uint*)(it + 8) <= 1) l.Add((new string(*(char**)it), *(double*)(it + 16))); }
        }
        return l;
    }

    /// <summary>The temperature Task Manager shows, for cards that aren't a Radeon.</summary>
    static unsafe double? WindowsGpuTemp()
    {
        try
        {
            var list = stackalloc byte[20 * 16]; var ask = stackalloc byte[16]; *(int*)ask = 16; *(byte**)(ask + 8) = list;
            if (D3DKMTEnumAdapters2(ask) != 0) return null;
            double best = 0; int n = *(int*)ask;
            for (int i = 0; i < n; i++)
            {
                uint h = *(uint*)(list + i * 20);
                var d = stackalloc byte[64]; new Span<byte>(d, 64).Clear();
                var q = stackalloc byte[24]; new Span<byte>(q, 24).Clear(); *(uint*)q = h; *(uint*)(q + 4) = 62; *(byte**)(q + 8) = d; *(uint*)(q + 16) = 64;
                if (D3DKMTQueryAdapterInfo(q) == 0) best = Math.Max(best, *(uint*)(d + 56) / 10.0);
                D3DKMTCloseAdapter(&h);
            }
            return best is > 0 and < 130 ? best : null;
        }
        catch { return null; }
    }

    [DllImport("gdi32.dll")] static extern unsafe int D3DKMTEnumAdapters2(byte* a);
    [DllImport("gdi32.dll")] static extern unsafe int D3DKMTQueryAdapterInfo(byte* q);
    [DllImport("gdi32.dll")] static extern unsafe int D3DKMTCloseAdapter(uint* h);
    [DllImport("pdh.dll")] static extern unsafe int PdhGetFormattedCounterArrayW(IntPtr c, uint fmt, ref int size, out int count, byte* items);
    [DllImport("atiadlxx.dll")] static extern int ADL2_OverdriveN_PerformanceStatus_Get(IntPtr ctx, int idx, [Out] int[] status);

    static string Win32Gpu()
    {
        // the Radeon's name from the registry (display class), for the label
        using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
        if (k == null) return "GPU";
        foreach (var n in k.GetSubKeyNames())
        {
            try
            {
                using var s = k.OpenSubKey(n);
                if (s?.GetValue("DriverDesc") is string d && d.Contains("Radeon", StringComparison.OrdinalIgnoreCase)) return d.Replace("Radeon ", "").Replace("(TM)", "").Trim();
            }
            catch { }
        }
        return "GPU";
    }

    // ------------------------------------------------------------------ AMD ADL
    static IntPtr _ctx;
    static int _adapter = -1;
    delegate IntPtr AdlMalloc(int size);
    static readonly AdlMalloc _malloc = size => Marshal.AllocCoTaskMem(size);

    static bool AdlInit()
    {
        if (!File.Exists(Path.Combine(Environment.SystemDirectory, "atiadlxx.dll"))) return false;
        if (ADL2_Main_Control_Create(_malloc, 1, out _ctx) != 0) return false;
        if (ADL2_Adapter_NumberOfAdapters_Get(_ctx, out int n) != 0 || n <= 0) return false;
        for (int i = 0; i < n; i++)
        {
            if (ADL2_Adapter_Active_Get(_ctx, i, out int active) != 0 || active == 0) continue;
            if (ADL2_OverdriveN_Temperature_Get(_ctx, i, 1, out int t) == 0 && t > 0) { _adapter = i; return true; }
        }
        return false;
    }

    [DllImport("atiadlxx.dll")] static extern int ADL2_Main_Control_Create(AdlMalloc cb, int enumConnected, out IntPtr ctx);
    [DllImport("atiadlxx.dll")] static extern int ADL2_Adapter_NumberOfAdapters_Get(IntPtr ctx, out int n);
    [DllImport("atiadlxx.dll")] static extern int ADL2_Adapter_Active_Get(IntPtr ctx, int idx, out int status);
    [DllImport("atiadlxx.dll")] static extern int ADL2_OverdriveN_Temperature_Get(IntPtr ctx, int idx, int type, out int temp);
    [DllImport("atiadlxx.dll")] static extern int ADL2_Overdrive6_CurrentPower_Get(IntPtr ctx, int idx, int type, out int power);

    // ------------------------------------------------------------------ PDH
    [StructLayout(LayoutKind.Sequential)] struct PDH_FMT_COUNTERVALUE_DOUBLE { public uint CStatus; public double Value; }
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhOpenQuery(string? src, IntPtr user, out IntPtr q);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhAddEnglishCounter(IntPtr q, string path, IntPtr user, out IntPtr c);
    [DllImport("pdh.dll")] static extern int PdhCollectQueryData(IntPtr q);
    [DllImport("pdh.dll")] static extern int PdhGetFormattedCounterValue(IntPtr c, uint fmt, IntPtr type, out PDH_FMT_COUNTERVALUE_DOUBLE v);
}
