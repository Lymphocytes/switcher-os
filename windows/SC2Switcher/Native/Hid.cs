using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace SC2Switcher.Native;

/// <summary>Minimal hid.dll / setupapi wrapper: enumerate HID interfaces and do overlapped I/O on them.</summary>
internal static unsafe class Hid
{
    public sealed record Info(string Path, ushort VendorId, ushort ProductId, ushort UsagePage, ushort Usage,
        int InputLength, int OutputLength, int FeatureLength);

    public static List<Info> Enumerate(Func<ushort, ushort, bool> vidPidFilter)
    {
        var result = new List<Info>();
        HidD_GetHidGuid(out var guid);
        IntPtr set = SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
        if (set == new IntPtr(-1)) return result;
        try
        {
            var ifData = new SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
            for (uint i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref ifData); i++)
            {
                SetupDiGetDeviceInterfaceDetail(set, ref ifData, IntPtr.Zero, 0, out int needed, IntPtr.Zero);
                if (needed <= 0) continue;
                IntPtr detail = Marshal.AllocHGlobal(needed);
                try
                {
                    Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                    if (!SetupDiGetDeviceInterfaceDetail(set, ref ifData, detail, needed, out _, IntPtr.Zero)) continue;
                    string path = Marshal.PtrToStringUni(detail + 4) ?? "";
                    var info = Query(path, vidPidFilter);
                    if (info != null) result.Add(info);
                }
                finally { Marshal.FreeHGlobal(detail); }
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
        return result;
    }

    static Info? Query(string path, Func<ushort, ushort, bool> filter)
    {
        // Open with no access rights: enough to read attributes even for keyboard/mouse collections.
        using var h = CreateFile(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
        if (h.IsInvalid) return null;
        var attr = new HIDD_ATTRIBUTES { Size = Marshal.SizeOf<HIDD_ATTRIBUTES>() };
        if (!HidD_GetAttributes(h, ref attr)) return null;
        if (!filter(attr.VendorID, attr.ProductID)) return null;
        ushort page = 0, usage = 0; int inLen = 0, outLen = 0, featLen = 0;
        if (HidD_GetPreparsedData(h, out IntPtr pp))
        {
            if (HidP_GetCaps(pp, out HIDP_CAPS caps) == HIDP_STATUS_SUCCESS)
            {
                page = caps.UsagePage; usage = caps.Usage;
                inLen = caps.InputReportByteLength; outLen = caps.OutputReportByteLength; featLen = caps.FeatureReportByteLength;
            }
            HidD_FreePreparsedData(pp);
        }
        return new Info(path, attr.VendorID, attr.ProductID, page, usage, inLen, outLen, featLen);
    }

    /// <summary>An open HID interface with overlapped read/write.</summary>
    public sealed class Device : IDisposable
    {
        readonly SafeFileHandle _h;
        public Info Info { get; }
        readonly byte[] _readBuf;
        readonly NativeOverlapped* _readOv;
        readonly EventWaitHandle _readEvt = new(false, EventResetMode.ManualReset);
        readonly object _writeLock = new();
        volatile bool _disposed;

        public Device(Info info)
        {
            Info = info;
            _h = CreateFile(info.Path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero,
                OPEN_EXISTING, FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            if (_h.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not open " + info.Path);
            _readBuf = GC.AllocateArray<byte>(Math.Max(info.InputLength, 65), pinned: true);
            _readOv = (NativeOverlapped*)NativeMemory.AllocZeroed((nuint)sizeof(NativeOverlapped));
            _readOv->EventHandle = _readEvt.SafeWaitHandle.DangerousGetHandle();
        }

        /// <summary>Blocks until a report arrives. Returns bytes read, 0 on timeout. Throws when the device is gone.</summary>
        public int Read(Span<byte> dest, int timeoutMs)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(Device));
            _readEvt.Reset();
            fixed (byte* p = _readBuf)
            {
                int read;
                if (!ReadFile(_h, p, _readBuf.Length, IntPtr.Zero, _readOv))
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err != ERROR_IO_PENDING) throw new Win32Exception(err);
                    if (!_readEvt.WaitOne(timeoutMs))
                    {
                        CancelIoEx(_h, _readOv);
                        GetOverlappedResult(_h, _readOv, out _, true);
                        return 0;
                    }
                }
                if (!GetOverlappedResult(_h, _readOv, out read, false))
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err == ERROR_OPERATION_ABORTED) return 0;
                    throw new Win32Exception(err);
                }
                int n = Math.Min(read, dest.Length);
                _readBuf.AsSpan(0, n).CopyTo(dest);
                return n;
            }
        }

        public bool Write(ReadOnlySpan<byte> report)
        {
            if (_disposed) return false;
            int len = Math.Max(Info.OutputLength, report.Length);
            var buf = new byte[len];
            report.CopyTo(buf);
            lock (_writeLock)
            {
                using var evt = new EventWaitHandle(false, EventResetMode.ManualReset);
                var ov = new NativeOverlapped { EventHandle = evt.SafeWaitHandle.DangerousGetHandle() };
                fixed (byte* p = buf)
                {
                    if (!WriteFile(_h, p, len, IntPtr.Zero, &ov))
                    {
                        if (Marshal.GetLastWin32Error() != ERROR_IO_PENDING) return false;
                        if (!evt.WaitOne(250)) { CancelIoEx(_h, &ov); GetOverlappedResult(_h, &ov, out _, true); return false; }
                    }
                    return GetOverlappedResult(_h, &ov, out _, false);
                }
            }
        }

        public bool SetFeature(ReadOnlySpan<byte> report)
        {
            if (_disposed) return false;
            int len = Math.Max(Info.FeatureLength, report.Length);
            var buf = new byte[len];
            report.CopyTo(buf);
            lock (_writeLock) return HidD_SetFeature(_h, buf, len);
        }

        /// <summary>Reads feature report <paramref name="id"/> (some controllers switch to full reports when asked for one).</summary>
        public byte[]? GetFeature(byte id, int length)
        {
            if (_disposed) return null;
            var buf = new byte[Math.Max(length, Info.FeatureLength)];
            buf[0] = id;
            lock (_writeLock) return HidD_GetFeature(_h, buf, buf.Length) ? buf : null;
        }

        IntPtr _pp;
        /// <summary>The report descriptor, parsed by Windows (for generic gamepads). Freed on Dispose.</summary>
        public IntPtr Preparsed
        {
            get
            {
                if (_pp == IntPtr.Zero && !_disposed && HidD_GetPreparsedData(_h, out var pp)) _pp = pp;
                return _pp;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_pp != IntPtr.Zero) { HidD_FreePreparsedData(_pp); _pp = IntPtr.Zero; }
            try { CancelIoEx(_h, null); } catch { }
            _h.Dispose();
            // Leak-safe: the overlapped block is tiny; free it only after the handle is closed.
            NativeMemory.Free(_readOv);
            _readEvt.Dispose();
        }
    }

    // ---- interop ----
    const uint DIGCF_PRESENT = 0x2, DIGCF_DEVICEINTERFACE = 0x10;
    const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000;
    const uint FILE_SHARE_READ = 1, FILE_SHARE_WRITE = 2, OPEN_EXISTING = 3, FILE_FLAG_OVERLAPPED = 0x40000000;
    const int ERROR_IO_PENDING = 997, ERROR_OPERATION_ABORTED = 995;
    const int HIDP_STATUS_SUCCESS = 0x00110000;

    [StructLayout(LayoutKind.Sequential)]
    struct SP_DEVICE_INTERFACE_DATA { public int cbSize; public Guid InterfaceClassGuid; public int Flags; public IntPtr Reserved; }
    [StructLayout(LayoutKind.Sequential)]
    struct HIDD_ATTRIBUTES { public int Size; public ushort VendorID; public ushort ProductID; public ushort VersionNumber; }
    [StructLayout(LayoutKind.Sequential)]
    public struct HIDP_CAPS
    {
        public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
        public ushort NumberLinkCollectionNodes, NumberInputButtonCaps, NumberInputValueCaps, NumberInputDataIndices,
            NumberOutputButtonCaps, NumberOutputValueCaps, NumberOutputDataIndices,
            NumberFeatureButtonCaps, NumberFeatureValueCaps, NumberFeatureDataIndices;
    }

    [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
    [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_GetAttributes(SafeFileHandle h, ref HIDD_ATTRIBUTES a);
    [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr pp);
    [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr pp);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr pp, out HIDP_CAPS caps);
    [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_SetFeature(SafeFileHandle h, byte[] buf, int len);
    [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_GetFeature(SafeFileHandle h, byte[] buf, int len);

    // ---- generic report parsing (HidP_*), used for gamepads we have no special code for ----
    public const int HidP_Input = 0;
    [StructLayout(LayoutKind.Sequential)]
    public struct ValueCaps
    {
        public ushort UsagePage; public byte ReportID; public byte IsAlias;
        public ushort BitField, LinkCollection, LinkUsage, LinkUsagePage;
        public byte IsRange, IsStringRange, IsDesignatorRange, IsAbsolute, HasNull, Reserved;
        public ushort BitSize, ReportCount;
        public ushort R1, R2, R3, R4, R5;
        public uint UnitsExp, Units;
        public int LogicalMin, LogicalMax, PhysicalMin, PhysicalMax;
        public ushort UsageMin, UsageMax, StringMin, StringMax, DesignatorMin, DesignatorMax, DataIndexMin, DataIndexMax;
    }
    public static HIDP_CAPS GetCaps(IntPtr pp) { HidP_GetCaps(pp, out var c); return c; }
    [DllImport("hid.dll")] public static extern int HidP_GetValueCaps(int type, [Out] ValueCaps[] caps, ref ushort len, IntPtr pp);
    [DllImport("hid.dll")] public static extern int HidP_GetUsages(int type, ushort page, ushort link, [Out] ushort[] usages, ref uint len, IntPtr pp, byte[] report, uint reportLen);
    [DllImport("hid.dll")] public static extern int HidP_GetUsageValue(int type, ushort page, ushort link, ushort usage, out uint value, IntPtr pp, byte[] report, uint reportLen);
    public const int HIDP_OK = HIDP_STATUS_SUCCESS;

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr SetupDiGetClassDevs(ref Guid g, string? enumerator, IntPtr hwnd, uint flags);
    [DllImport("setupapi.dll", SetLastError = true)]
    static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr devInfo, ref Guid g, uint idx, ref SP_DEVICE_INTERFACE_DATA d);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA d, IntPtr detail, int size, out int required, IntPtr devInfo);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool ReadFile(SafeFileHandle h, byte* buf, int len, IntPtr read, NativeOverlapped* ov);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool WriteFile(SafeFileHandle h, byte* buf, int len, IntPtr written, NativeOverlapped* ov);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetOverlappedResult(SafeFileHandle h, NativeOverlapped* ov, out int bytes, bool wait);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CancelIoEx(SafeFileHandle h, NativeOverlapped* ov);
}
