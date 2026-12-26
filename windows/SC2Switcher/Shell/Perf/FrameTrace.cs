using System.Runtime.InteropServices;

namespace SC2Switcher.Shell.Perf;

/// <summary>
/// Counts a game's frames from outside it. Windows itself notes every frame a program hands over (event tracing, the same way
/// Microsoft's PresentMon reads it), so nothing is put into the game, which anti-cheat programs wouldn't like.
/// Only those few events are asked for, and only while a game is in front with the overlay on.
/// </summary>
internal static unsafe class FrameTrace
{
    const string Name = "SwitcherOS-Frames";
    static readonly Guid Dxgi = new("ca11c036-0102-4a2d-a6ad-f03cfed5d3c9"), D3D9 = new("783aca0a-790e-4d7f-8451-aa850511c6b9"), Kernel = new("802ec45a-1e99-4b83-9920-87c98277ba9d");

    static readonly object _lock = new();
    static ulong _session, _reader; static bool _kernel; static long _startedAt;
    static volatile int _pid; static volatile int _gen;
    static readonly Dictionary<ulong, FrameTimes> _chains = new();
    static readonly RecordCallback _callback = OnEvent;
    delegate void RecordCallback(IntPtr record);

    /// <summary>Why there's no frame rate, for the log; null when all is well.</summary>
    public static string? Problem { get; private set; }

    static double Now => DateTime.UtcNow.ToFileTimeUtc() / 1e7;

    /// <summary>Counts this program's frames from now on; 0 stops. Returns at once.</summary>
    public static void Follow(int pid)
    {
        if (pid == _pid) { if (pid != 0) MaybeKernel(); return; }
        _pid = pid; int gen = ++_gen;
        lock (_chains) _chains.Clear();
        Task.Run(() => { lock (_lock) { if (gen != _gen) return; if (pid == 0) Stop(); else if (_session == 0) Start(); else { _startedAt = Environment.TickCount64; Ask(Kernel, false); _kernel = false; } } });
    }

    /// <summary>The game's main picture: the one with the most frames.</summary>
    public static FrameTimes? Best()
    {
        lock (_chains) { FrameTimes? b = null; double now = Now; int most = 0; foreach (var c in _chains.Values) if (now - c.Last < 3 && c.Recent is var n && n > most) { most = n; b = c; } return b; }
    }

    public static (double Fps, double Low, float[] Graph) Read(int graph)
    {
        double now = Now;
        return Best() is { } b ? (b.Fps(now), b.Low(now), graph > 0 ? b.Graph(graph) : Array.Empty<float>()) : (0, 0, Array.Empty<float>());
    }

    /// <summary>The switcher is closing.</summary>
    public static void StopNow() { _pid = 0; _gen++; try { lock (_lock) Stop(); } catch { } }

    /// <summary>A session left by a run that died is ended.</summary>
    public static void CleanUp() { try { lock (_lock) if (_session == 0) End(0); } catch { } }

    /// <summary>Vulkan and OpenGL games don't go through DirectX: after 3 s without frames the graphics driver's own events are asked for as well.</summary>
    static void MaybeKernel()
    {
        if (_kernel || _session == 0 || Environment.TickCount64 - _startedAt < 3000) return;
        lock (_chains) if (_chains.Count > 0) return;
        _kernel = true;
        Task.Run(() => { lock (_lock) if (_session != 0 && _kernel) Ask(Kernel, true); });
    }

    static void Start()
    {
        try
        {
            End(0);
            var p = stackalloc byte[PropSize]; Props(p);
            int r; fixed (char* n = Name) r = StartTraceW(out ulong s, n, p) is var e && e == 0 ? Set(s) : e;
            if (r != 0) { Say("couldn't start, error " + r); return; }
            Ask(Dxgi, true); Ask(D3D9, true);
            _startedAt = Environment.TickCount64; _kernel = false;
            var log = stackalloc byte[448]; new Span<byte>(log, 448).Clear();
            fixed (char* n = Name)
            {
                *(char**)(log + 8) = n;
                *(uint*)(log + 28) = 0x100 | 0x10000000; // live, with full event records
                *(IntPtr*)(log + 424) = Marshal.GetFunctionPointerForDelegate(_callback);
                _reader = OpenTraceW(log);
            }
            if (_reader == ulong.MaxValue) { int err = Marshal.GetLastWin32Error(); _reader = 0; Stop(); Say("couldn't read, error " + err); return; }
            ulong reader = _reader;
            new Thread(() => Pump(reader)) { IsBackground = true, Name = "frames", Priority = ThreadPriority.BelowNormal }.Start();
            Problem = null;
        }
        catch (Exception e) { Say(e.Message); }
        static int Set(ulong s) { _session = s; return 0; }
    }

    static void Pump(ulong reader) { try { ProcessTrace(&reader, 1, null, null); } catch { } }

    static void Say(string why) { if (Problem != why) Program.Trace("frames: " + why); Problem = why; }

    static void Stop()
    {
        if (_session != 0) { End(_session); _session = 0; }
        if (_reader != 0) { CloseTrace(_reader); _reader = 0; }
        _kernel = false;
    }

    const int PropSize = 120 + 256;
    static void Props(byte* p)
    {
        new Span<byte>(p, PropSize).Clear();
        *(int*)p = PropSize;
        *(uint*)(p + 40) = 1;          // clock: performance counter
        *(uint*)(p + 44) = 0x00020000; // traced
        *(uint*)(p + 48) = 16;         // KB a buffer
        *(uint*)(p + 52) = 4; *(uint*)(p + 56) = 24;
        *(uint*)(p + 64) = 0x100;      // live, no file
        *(uint*)(p + 68) = 1;          // handed over every second
        *(uint*)(p + 116) = 120;       // where the name goes
    }

    static void End(ulong session) { var p = stackalloc byte[PropSize]; Props(p); fixed (char* n = Name) ControlTraceW(session, session == 0 ? n : null, p, 1); }

    /// <summary>Asks one source for its "here's a frame" events and nothing else, or stops asking.</summary>
    static void Ask(Guid source, bool on)
    {
        if (_session == 0) return;
        ushort[] ids = source == Dxgi ? new ushort[] { 42, 55 } : source == D3D9 ? new ushort[] { 1 } : new ushort[] { 184 };
        var f = stackalloc byte[4 + 2 * 4]; f[0] = 1; f[1] = 0; *(ushort*)(f + 2) = (ushort)ids.Length;
        for (int i = 0; i < ids.Length; i++) *(ushort*)(f + 4 + 2 * i) = ids[i];
        var d = stackalloc byte[16]; *(ulong*)d = (ulong)f; *(uint*)(d + 8) = (uint)(4 + 2 * ids.Length); *(uint*)(d + 12) = 0x80000200; // by event number
        var q = stackalloc byte[48]; new Span<byte>(q, 48).Clear();
        *(uint*)q = 2; *(byte**)(q + 32) = d; *(uint*)(q + 40) = 1;
        int r = EnableTraceEx2(_session, &source, on ? 1u : 0u, 4, on && source == Kernel ? 0x8000000ul : 0, 0, 0, on ? q : null);
        if (r != 0 && on) Say($"a source said no, error {r}");
    }

    static void OnEvent(IntPtr record)
    {
        var e = (byte*)record;
        int pid = _pid;
        if (pid == 0 || *(int*)(e + 12) != pid) return;
        ushort id = *(ushort*)(e + 40), len = *(ushort*)(e + 86); var data = *(byte**)(e + 96);
        var from = *(Guid*)(e + 24);
        ulong chain;
        if (from == Kernel) { if (id != 184) return; chain = 1; }
        else if ((from == Dxgi && id is 42 or 55) || (from == D3D9 && id == 1))
        {
            int ptr = (*(ushort*)(e + 4) & 0x20) != 0 ? 4 : 8; // a 32-bit game
            if (data == null || len < ptr + 4) return;
            chain = ptr == 4 ? *(uint*)data : *(ulong*)data;
            if (from == Dxgi && (*(uint*)(data + ptr) & 1) != 0) return; // only asking whether it could
        }
        else return;
        FrameTimes? t;
        lock (_chains)
        {
            if (chain != 1 && _kernel && _chains.Remove(1)) { } // DirectX after all: don't count it twice
            if (chain == 1 && _chains.Count > (_chains.ContainsKey(1) ? 1 : 0)) return;
            if (!_chains.TryGetValue(chain, out t)) { if (_chains.Count > 15) _chains.Clear(); _chains[chain] = t = new FrameTimes(); }
        }
        t.Add(*(long*)(e + 16) / 1e7);
    }

    [DllImport("advapi32.dll")] static extern int StartTraceW(out ulong session, char* name, byte* props);
    [DllImport("advapi32.dll")] static extern int ControlTraceW(ulong session, char* name, byte* props, uint what);
    [DllImport("advapi32.dll")] static extern int EnableTraceEx2(ulong session, Guid* source, uint on, byte level, ulong any, ulong all, uint timeout, byte* p);
    [DllImport("advapi32.dll", SetLastError = true)] static extern ulong OpenTraceW(byte* log);
    [DllImport("advapi32.dll")] static extern int ProcessTrace(ulong* h, uint n, void* from, void* to);
    [DllImport("advapi32.dll")] static extern int CloseTrace(ulong h);
}
