using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SC2Switcher.Shell.Settings;

/// <summary>Windows Core Audio: devices, default device, volume/mute for output and microphone, and per-app volume.</summary>
internal static class AudioApi
{
    public sealed record Device(string Id, string Name, bool IsDefault);
    public sealed record AppVolume(uint Pid, string Name, float Volume, bool Muted);

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [StructLayout(LayoutKind.Sequential)] struct PROPERTYKEY { public Guid fmtid; public int pid; }
    [StructLayout(LayoutKind.Sequential)] struct PROPVARIANT { public ushort vt, r1, r2, r3; public IntPtr p, p2; }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint c);
        [PreserveSig] int GetAt(uint i, out PROPERTYKEY k);
        [PreserveSig] int GetValue(ref PROPERTYKEY k, out PROPVARIANT v);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IntPtr p);
        int UnregisterControlChangeNotify(IntPtr p);
        int GetChannelCount(out uint count);
        int SetMasterVolumeLevel(float db, ref Guid ctx);
        int SetMasterVolumeLevelScalar(float level, ref Guid ctx);
        int GetMasterVolumeLevel(out float db);
        int GetMasterVolumeLevelScalar(out float level);
        int SetChannelVolumeLevel(uint ch, float db, ref Guid ctx);
        int SetChannelVolumeLevelScalar(uint ch, float level, ref Guid ctx);
        int GetChannelVolumeLevel(uint ch, out float db);
        int GetChannelVolumeLevelScalar(uint ch, out float level);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    // Undocumented but long-stable interface Windows' own sound settings use to change the default device.
    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] class PolicyConfigClient { }
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat(IntPtr a, IntPtr b);
        [PreserveSig] int GetDeviceFormat(IntPtr a, int b, IntPtr c);
        [PreserveSig] int ResetDeviceFormat(IntPtr a);
        [PreserveSig] int SetDeviceFormat(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int GetProcessingPeriod(IntPtr a, int b, IntPtr c, IntPtr d);
        [PreserveSig] int SetProcessingPeriod(IntPtr a, IntPtr b);
        [PreserveSig] int GetShareMode(IntPtr a, IntPtr b);
        [PreserveSig] int SetShareMode(IntPtr a, IntPtr b);
        [PreserveSig] int GetPropertyValue(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int SetPropertyValue(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
        [PreserveSig] int SetEndpointVisibility(IntPtr a, int b);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr a, int b, out IntPtr c);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr a, int b, out IntPtr c);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator e);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int n);
        [PreserveSig] int GetSession(int i, out IAudioSessionControl2 s);
    }

    [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        [PreserveSig] int SetDisplayName(IntPtr a, IntPtr b);
        [PreserveSig] int GetIconPath(IntPtr a);
        [PreserveSig] int SetIconPath(IntPtr a, IntPtr b);
        [PreserveSig] int GetGroupingParam(IntPtr a);
        [PreserveSig] int SetGroupingParam(IntPtr a, IntPtr b);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr a);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr a);
        [PreserveSig] int GetSessionIdentifier(IntPtr a);
        [PreserveSig] int GetSessionInstanceIdentifier(IntPtr a);
        [PreserveSig] int GetProcessId(out uint pid);
        [PreserveSig] int IsSystemSoundsSession();
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6F7D73F2E2E8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float v, ref Guid ctx);
        [PreserveSig] int GetMasterVolume(out float v);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid ctx);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
    }

    static IMMDeviceEnumerator En() => (IMMDeviceEnumerator)new MMDeviceEnumerator();

    static string Name(IMMDevice d)
    {
        try
        {
            if (d.OpenPropertyStore(0, out var ps) != 0) return "Audio device";
            var key = new PROPERTYKEY { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 };
            if (ps.GetValue(ref key, out var v) == 0 && v.vt == 31 /*VT_LPWSTR*/) return Marshal.PtrToStringUni(v.p) ?? "Audio device";
        }
        catch { }
        return "Audio device";
    }

    /// <summary>Output (render=true) or microphone devices that are plugged in.</summary>
    public static List<Device> Devices(bool render)
    {
        var list = new List<Device>();
        try
        {
            var en = En();
            string? def = null;
            if (en.GetDefaultAudioEndpoint(render ? 0 : 1, 1, out var d0) == 0) d0.GetId(out def);
            if (en.EnumAudioEndpoints(render ? 0 : 1, 1 /*ACTIVE*/, out var col) != 0) return list;
            col.GetCount(out uint n);
            for (uint i = 0; i < n; i++)
            {
                if (col.Item(i, out var d) != 0) continue;
                d.GetId(out var id);
                list.Add(new Device(id, Name(d), id == def));
            }
        }
        catch { }
        return list;
    }

    public static bool SetDefault(string id)
    {
        try
        {
            var pc = (IPolicyConfig)new PolicyConfigClient();
            int r = 0;
            for (int role = 0; role < 3; role++) r |= pc.SetDefaultEndpoint(id, role);
            return r == 0;
        }
        catch { return false; }
    }

    static IAudioEndpointVolume? Endpoint(bool render)
    {
        try
        {
            if (En().GetDefaultAudioEndpoint(render ? 0 : 1, 1, out var dev) != 0) return null;
            var iid = typeof(IAudioEndpointVolume).GUID;
            dev.Activate(ref iid, 23, IntPtr.Zero, out var o);
            return o as IAudioEndpointVolume;
        }
        catch { return null; }
    }

    public static float GetVolume(bool render) { try { float v = 0; Endpoint(render)?.GetMasterVolumeLevelScalar(out v); return v; } catch { return 0; } }
    public static void SetVolume(bool render, float v) { try { var g = Guid.Empty; Endpoint(render)?.SetMasterVolumeLevelScalar(Math.Clamp(v, 0, 1), ref g); } catch { } }
    public static bool GetMute(bool render) { try { bool m = false; Endpoint(render)?.GetMute(out m); return m; } catch { return false; } }
    public static void SetMute(bool render, bool m) { try { var g = Guid.Empty; Endpoint(render)?.SetMute(m, ref g); } catch { } }
    public static bool HasDevice(bool render) => Endpoint(render) != null;

    // ------------------------------------------------------------------ per-app volume

    static List<(IAudioSessionControl2 Ctl, uint Pid)> Sessions()
    {
        var list = new List<(IAudioSessionControl2, uint)>();
        try
        {
            if (En().GetDefaultAudioEndpoint(0, 1, out var dev) != 0) return list;
            var iid = typeof(IAudioSessionManager2).GUID;
            dev.Activate(ref iid, 23, IntPtr.Zero, out var o);
            var mgr = (IAudioSessionManager2)o;
            if (mgr.GetSessionEnumerator(out var e) != 0) return list;
            e.GetCount(out int n);
            for (int i = 0; i < n; i++)
            {
                if (e.GetSession(i, out var s) != 0) continue;
                s.GetProcessId(out uint pid);
                s.GetState(out int st);
                if (st == 2 /*expired*/) continue;
                list.Add((s, pid));
            }
        }
        catch { }
        return list;
    }

    public static List<AppVolume> Apps()
    {
        var res = new Dictionary<uint, AppVolume>();
        foreach (var (ctl, pid) in Sessions())
        {
            try
            {
                var sv = (ISimpleAudioVolume)ctl;
                sv.GetMasterVolume(out float v); sv.GetMute(out bool m);
                string name;
                if (pid == 0) name = "System sounds";
                else
                {
                    try
                    {
                        using var p = Process.GetProcessById((int)pid);
                        name = p.MainWindowTitle.Length > 0 && p.MainWindowTitle.Length < 40 ? p.MainWindowTitle : (p.MainModule?.FileVersionInfo.FileDescription is { Length: > 0 } fd ? fd : p.ProcessName);
                    }
                    catch { continue; }
                }
                res.TryAdd(pid, new AppVolume(pid, name, v, m));
            }
            catch { }
        }
        return res.Values.OrderBy(a => a.Pid == 0 ? 1 : 0).ThenBy(a => a.Name).ToList();
    }

    public static float AppGet(uint pid) { foreach (var (c, p) in Sessions()) if (p == pid) try { ((ISimpleAudioVolume)c).GetMasterVolume(out float v); return v; } catch { } return 0; }

    public static void AppSet(uint pid, float v)
    {
        var g = Guid.Empty;
        foreach (var (c, p) in Sessions()) if (p == pid) try { ((ISimpleAudioVolume)c).SetMasterVolume(Math.Clamp(v, 0, 1), ref g); } catch { }
    }

    public static void AppMute(uint pid, bool m)
    {
        var g = Guid.Empty;
        foreach (var (c, p) in Sessions()) if (p == pid) try { ((ISimpleAudioVolume)c).SetMute(m, ref g); } catch { }
    }
}
