using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace SC2Switcher.Controller;

/// <summary>
/// Xbox controllers read straight from Microsoft's Xbox driver (the XUSB device interface that XInput itself uses),
/// one device at a time, and translated into the Steam Controller's input format like every other pad.
/// Reading the device directly (instead of XInput's numbered slots) means: our own virtual pad is told apart by
/// where it sits in the device tree, the Guide button comes with it, and HidHide's "allowed app" rule applies to
/// this app's own handle. Layout learnt from a ViGEm virtual pad: request {01 01 index}, reply with status at [2],
/// buttons at [11], triggers at [13]/[14], sticks at [15..22]. Rumble: {index 0 left right 2}.
/// </summary>
internal sealed class XusbPad : IPad
{
    public static readonly Guid Interface = new("EC87F1E3-C13B-4100-B5F7-8B84D54260CB");
    const uint IoctlInfo = 0x80006000, IoctlGetState = 0x8000E00C, IoctlSetState = 0x8000A010;

    readonly SafeFileHandle _h;
    readonly byte _index;
    readonly string _path;
    Chords.State _chord;
    public XusbPad(SafeFileHandle h, string path, byte index, ushort vid, ushort pid)
    {
        _h = h; _path = path; _index = index; Vid = vid; Pid = pid;
    }
    public ushort Vid { get; }
    public ushort Pid { get; }
    public string Path => _path + "#" + _index;
    public string Kind => "Xbox controller";
    public string Connection => _path.Contains("usb#", StringComparison.OrdinalIgnoreCase) ? "USB" : "Wireless";
    public bool WirelessConnected => true;
    public DateTime LastStateUtc { get; private set; }
    public int Battery => -1;
    public bool Charging => false;
    public bool LizardSuppressed { get; set; } = true;
    public event Action<IPad, TritonState>? StateReceived;
    public event Action<IPad>? Lost;

    public void Start() { }
    public void RestoreLizard() { }
    public bool PowerOff() => false;
    public void Tick(byte side = 1, ushort onUs = 1500) { }
    public Task PlayStartupChimeAsync(string? voiceClip = null) => Chords.BuzzTwice(this);
    public void Dispose() { }   // the handle belongs to XusbPads (one handle can serve four pads on a wireless adapter)

    public void Rumble(ushort left, ushort right)
    {
        try { DeviceIoControl(_h, IoctlSetState, new byte[] { _index, 0, (byte)(left >> 8), (byte)(right >> 8), 2 }, 5, Array.Empty<byte>(), 0, out _, IntPtr.Zero); } catch { }
    }

    internal void Drop() => Lost?.Invoke(this);

    /// <summary>One read. Null when the pad is gone (unplugged, or the adapter slot is empty).</summary>
    internal static byte[]? Read(SafeFileHandle h, byte index) => Read(h, index, out _);
    /// <param name="failed">The driver refused the request (handle gone stale, e.g. after sleep), as opposed to an empty slot.</param>
    internal static byte[]? Read(SafeFileHandle h, byte index, out bool failed)
    {
        var st = new byte[29];
        failed = !DeviceIoControl(h, IoctlGetState, new byte[] { 0x01, 0x01, index }, 3, st, st.Length, out int n, IntPtr.Zero) || n < 23;
        if (failed) return null;
        return (st[2] & 1) != 0 ? st : null;
    }

    internal void Feed(byte[] st)
    {
        LastStateUtc = DateTime.UtcNow;
        ushort w = (ushort)(st[11] | st[12] << 8);
        var s = new TritonState
        {
            LeftTrigger = st[13] * 128, RightTrigger = st[14] * 128,
            LeftX = BitConverter.ToInt16(st, 15), LeftY = BitConverter.ToInt16(st, 17),
            RightX = BitConverter.ToInt16(st, 19), RightY = BitConverter.ToInt16(st, 21),
        };
        TritonButtons b = 0;
        if ((w & 0x0001) != 0) b |= TritonButtons.DpadUp;
        if ((w & 0x0002) != 0) b |= TritonButtons.DpadDown;
        if ((w & 0x0004) != 0) b |= TritonButtons.DpadLeft;
        if ((w & 0x0008) != 0) b |= TritonButtons.DpadRight;
        if ((w & 0x0010) != 0) b |= TritonButtons.Start;
        if ((w & 0x0020) != 0) b |= TritonButtons.Back;
        if ((w & 0x0040) != 0) b |= TritonButtons.L3;
        if ((w & 0x0080) != 0) b |= TritonButtons.R3;
        if ((w & 0x0100) != 0) b |= TritonButtons.LB;
        if ((w & 0x0200) != 0) b |= TritonButtons.RB;
        if ((w & 0x0400) != 0) b |= TritonButtons.Steam;   // Guide
        if ((w & 0x1000) != 0) b |= TritonButtons.A;
        if ((w & 0x2000) != 0) b |= TritonButtons.B;
        if ((w & 0x4000) != 0) b |= TritonButtons.X;
        if ((w & 0x8000) != 0) b |= TritonButtons.Y;
        if (st[13] > 230) b |= TritonButtons.LeftTriggerClick;
        if (st[14] > 230) b |= TritonButtons.RightTriggerClick;
        // Share (Xbox Series), read through GameInput: it goes to the Xbox controller used last, as •••.
        if (b != 0 || Math.Abs((int)s.LeftX) > 8000 || Math.Abs((int)s.LeftY) > 8000 || Math.Abs((int)s.RightX) > 8000 || Math.Abs((int)s.RightY) > 8000) GameInputShare.LastUsed = this;
        GameInputShare.LastUsed ??= this;
        if (GameInputShare.Held && ReferenceEquals(GameInputShare.LastUsed, this)) b |= TritonButtons.QAM;
        s.Buttons = b;
        StateReceived?.Invoke(this, Chords.Apply(s, ref _chord));
    }

    internal static (ushort vid, ushort pid, int count)? Info(SafeFileHandle h)
    {
        var info = new byte[12];
        if (!DeviceIoControl(h, IoctlInfo, null, 0, info, info.Length, out int n, IntPtr.Zero) || n < 12) return null;
        return (BitConverter.ToUInt16(info, 8), BitConverter.ToUInt16(info, 10), Math.Clamp(info[2] & 0x7F, 1, 4));
    }

    /// <summary>Paths of every Xbox driver device present (physical and virtual).</summary>
    internal static List<string> DevicePaths()
    {
        var list = new List<string>();
        var g = Interface;
        IntPtr set = SetupDiGetClassDevs(ref g, null, IntPtr.Zero, 0x12);
        if (set == new IntPtr(-1)) return list;
        try
        {
            var d = new SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
            for (uint i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref d); i++)
            {
                SetupDiGetDeviceInterfaceDetail(set, ref d, IntPtr.Zero, 0, out int need, IntPtr.Zero);
                if (need <= 0) continue;
                IntPtr b = Marshal.AllocHGlobal(need);
                try
                {
                    Marshal.WriteInt32(b, IntPtr.Size == 8 ? 8 : 6);
                    if (SetupDiGetDeviceInterfaceDetail(set, ref d, b, need, out _, IntPtr.Zero)) list.Add(Marshal.PtrToStringUni(b + 4)!);
                }
                finally { Marshal.FreeHGlobal(b); }
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
        return list;
    }

    internal static SafeFileHandle Open(string path, out int error)
    {
        var h = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        error = h.IsInvalid ? Marshal.GetLastWin32Error() : 0;
        return h;
    }

    [StructLayout(LayoutKind.Sequential)] struct SP_DEVICE_INTERFACE_DATA { public int cbSize; public Guid g; public int f; public IntPtr r; }
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevs(ref Guid g, string? e, IntPtr h, uint f);
    [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr s, IntPtr d, ref Guid g, uint i, ref SP_DEVICE_INTERFACE_DATA x);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr s, ref SP_DEVICE_INTERFACE_DATA d, IntPtr b, int sz, out int need, IntPtr i);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string n, uint a, uint s, IntPtr sec, uint d, uint f, IntPtr t);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[]? inb, int inl, byte[] outb, int outl, out int n, IntPtr ov);
}

/// <summary>Finds Xbox driver devices, skips virtual ones, and polls every connected pad at about 250 Hz.</summary>
internal sealed class XusbPads : IDisposable
{
    sealed class Dev { public SafeFileHandle H = null!; public string Path = ""; public int Count; public XusbPad?[] Pads = new XusbPad?[4]; public int Misses; }
    readonly Dictionary<string, Dev> _devs = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> _skip = new(StringComparer.OrdinalIgnoreCase);
    readonly Action<IPad> _added;
    readonly Thread _thread;
    volatile bool _stop;
    /// <summary>Physical Xbox devices present that this app couldn't open or read (e.g. hidden from it).</summary>
    public static volatile int Unreadable;
    /// <summary>Physical Xbox devices this app is reading.</summary>
    public static volatile int Readable;
    public static string LastError = "";

    public XusbPads(Action<IPad> added)
    {
        _added = added;
        _thread = new Thread(Loop) { IsBackground = true, Name = "xusb", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    void Loop()
    {
        long lastScan = 0;
        while (!_stop)
        {
            long now = Environment.TickCount64;
            if (now - lastScan >= 1500) { lastScan = now; try { Scan(); } catch (Exception e) { LastError = e.Message; } }
            foreach (var d in _devs.Values.ToList())
            {
                bool allFailed = true;
                for (byte i = 0; i < d.Count; i++)
                {
                    var st = XusbPad.Read(d.H, i, out bool failed);
                    if (!failed) allFailed = false;
                    var p = d.Pads[i];
                    if (st == null)
                    {
                        if (p != null) { d.Pads[i] = null; p.Drop(); }
                        continue;
                    }
                    if (p == null)
                    {
                        var info = XusbPad.Info(d.H);
                        p = d.Pads[i] = new XusbPad(d.H, d.Path, i, info?.vid ?? 0, info?.pid ?? 0);
                        Program.Trace($"xbox: reading {(info?.vid ?? 0):X4}:{(info?.pid ?? 0):X4} pad {i} directly from the Xbox driver");
                        _added(p);
                    }
                    p.Feed(st);
                }
                // The handle stopped working (sleep, driver restart): close it, and the next scan opens the device again.
                d.Misses = allFailed ? d.Misses + 1 : 0;
                if (d.Misses > 250)
                {
                    foreach (var p in d.Pads) p?.Drop();
                    d.H.Dispose();
                    _devs.Remove(d.Path);
                    Program.Trace("xbox: driver stopped answering; opening the device again");
                }
            }
            Thread.Sleep(_devs.Count == 0 ? 100 : 4); // no Xbox controller: only look for one
        }
        foreach (var d in _devs.Values) d.H.Dispose();
    }

    void Scan()
    {
        var present = XusbPad.DevicePaths();
        int unreadable = 0, readable = 0;
        foreach (var path in present)
        {
            if (_devs.ContainsKey(path)) { readable++; continue; }
            if (_skip.Contains(path)) continue;
            if (Pads.IsVirtual(path)) { _skip.Add(path); continue; }   // ours, or another app's virtual pad
            var h = XusbPad.Open(path, out int err);
            if (h.IsInvalid) { unreadable++; LastError = "open failed, error " + err; continue; }
            var info = XusbPad.Info(h);
            if (info == null) { h.Dispose(); unreadable++; LastError = "the driver didn't answer"; continue; }
            _devs[path] = new Dev { H = h, Path = path, Count = info.Value.count };
            readable++;
        }
        // Devices that went away.
        foreach (var gone in _devs.Keys.Where(k => !present.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList())
        {
            var d = _devs[gone];
            foreach (var p in d.Pads) p?.Drop();
            d.H.Dispose();
            _devs.Remove(gone);
            readable--;
        }
        Unreadable = unreadable; Readable = Math.Max(0, readable);
    }

    public void Dispose() { _stop = true; }
}
