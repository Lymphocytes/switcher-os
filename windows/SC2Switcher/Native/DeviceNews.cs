using System.Runtime.InteropServices;

namespace SC2Switcher.Native;

/// <summary>Windows' own notice that a controller was plugged in or taken out, so nothing has to keep looking.</summary>
internal sealed class DeviceNews : IDisposable
{
    readonly List<IntPtr> _handles = new();
    readonly Callback _cb; // kept: Windows calls it for as long as this exists

    /// <summary>Calls back (on a system thread) when a HID or Xbox device comes or goes. Null when Windows wouldn't tell us.</summary>
    public static DeviceNews? Watch(Action changed)
    {
        try { var n = new DeviceNews(changed); if (n._handles.Count > 0) return n; } catch { }
        return null;
    }

    DeviceNews(Action changed)
    {
        _cb = (_, _, action, _, _) => { if (action is 0 or 1) changed(); return 0; }; // arrived, gone
        foreach (var id in new[] { new Guid("4D1E55B2-F16F-11CF-88CB-001111000030"), new Guid("EC87F1E3-C13B-4100-B5F7-8B84D54260CB") })
        {
            var f = new Filter { Size = 416, Class = id };
            if (CM_Register_Notification(ref f, IntPtr.Zero, _cb, out var h) == 0) _handles.Add(h);
        }
    }

    public void Dispose() { foreach (var h in _handles) CM_Unregister_Notification(h); _handles.Clear(); }

    delegate int Callback(IntPtr notify, IntPtr context, int action, IntPtr data, int size);
    [StructLayout(LayoutKind.Sequential, Size = 416)] struct Filter { public int Size, Flags, Type, Reserved; public Guid Class; }
    [DllImport("cfgmgr32.dll")] static extern int CM_Register_Notification(ref Filter filter, IntPtr context, Callback cb, out IntPtr handle);
    [DllImport("cfgmgr32.dll")] static extern int CM_Unregister_Notification(IntPtr handle);
}
