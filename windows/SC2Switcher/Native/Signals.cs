using System.Runtime.InteropServices;

namespace SC2Switcher.Native;

/// <summary>
/// Named events the "Game mode", "Controller menu", "Fix controller" and "Report a problem" shortcuts set (through SwitcherSignal.exe, which runs without
/// admin rights). The switcher runs as administrator, so the events are made settable from a normal app on purpose:
/// Everyone may set them, at low integrity, and they carry no data.
/// </summary>
internal sealed class Signals : IDisposable
{
    public const string GameModeName = @"Local\SC2Switcher.Signal.GameMode";
    public const string MenuName = @"Local\SC2Switcher.Signal.Menu";
    public const string FixName = @"Local\SC2Switcher.Signal.Fix";
    public const string ReportName = @"Local\SC2Switcher.Signal.Report";
    readonly IntPtr _stop;
    readonly Thread _thread;

    public Signals(Action gameMode, Action menu, Action fix, Action report)
    {
        var names = new[] { GameModeName, MenuName, FixName, ReportName };
        var actions = new[] { gameMode, menu, fix, report };
        _stop = CreateEvent(IntPtr.Zero, true, false, null);
        var handles = new[] { _stop }.Concat(names.Select(Create)).ToArray();
        _thread = new Thread(() =>
        {
            while (true)
            {
                uint r = WaitForMultipleObjects((uint)handles.Length, handles, false, 0xFFFFFFFF);
                if (r == 0 || r >= handles.Length) return;
                try { actions[r - 1](); } catch { }
            }
        }) { IsBackground = true, Name = "shortcut signals" };
        if (handles.All(h => h != IntPtr.Zero)) _thread.Start();
        else Program.Trace("signals: couldn't create the shortcut events");
    }

    static IntPtr Create(string name)
    {
        // Everyone: SYNCHRONIZE | EVENT_MODIFY_STATE. Mandatory label: low, no write-up, so a normal app may set it.
        if (!ConvertStringSecurityDescriptorToSecurityDescriptor("D:(A;;0x00100002;;;WD)S:(ML;;NW;;;LW)", 1, out var sd, out _)) return IntPtr.Zero;
        try
        {
            var sa = new SECURITY_ATTRIBUTES { nLength = Marshal.SizeOf<SECURITY_ATTRIBUTES>(), lpSecurityDescriptor = sd };
            return CreateEvent(ref sa, false, false, name);   // auto-reset: one press, one action
        }
        finally { LocalFree(sd); }
    }

    public void Dispose() { SetEvent(_stop); }

    [StructLayout(LayoutKind.Sequential)] struct SECURITY_ATTRIBUTES { public int nLength; public IntPtr lpSecurityDescriptor; public int bInheritHandle; }
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool ConvertStringSecurityDescriptorToSecurityDescriptor(string sddl, uint rev, out IntPtr sd, out uint size);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateEvent(ref SECURITY_ATTRIBUTES sa, bool manual, bool initial, string? name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateEvent(IntPtr sa, bool manual, bool initial, string? name);
    [DllImport("kernel32.dll")] static extern bool SetEvent(IntPtr h);
    [DllImport("kernel32.dll")] static extern uint WaitForMultipleObjects(uint n, IntPtr[] h, bool all, uint ms);
}
