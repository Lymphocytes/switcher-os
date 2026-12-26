using System.Runtime.InteropServices;

namespace SC2Switcher.Controller;

/// <summary>
/// The Share button of Xbox Series controllers. Microsoft's Xbox driver (what <see cref="XusbPad"/> reads) doesn't
/// pass it on, but Microsoft's GameInput does, as a "system button". GameInput's runtime is part of recent Windows
/// (GameInputRedist.dll, installed with Gaming Services and many games). When it isn't there, or is too old (the v0
/// GameInput.dll alone has no system buttons), this does nothing and View + Menu together stays the way to •••.
/// The interface layout follows GameInput.h v4 from Microsoft's Microsoft.GameInput NuGet package (MIT licensed header);
/// nothing from that package is shipped.
/// </summary>
internal static unsafe class GameInputShare
{
    /// <summary>Share is held down on some controller (read about every 10 ms).</summary>
    public static volatile bool Held;
    /// <summary>The Xbox controller used last: Share counts for that one.</summary>
    public static volatile IPad? LastUsed;
    public static string Status { get; private set; } = "not started";

    static Thread? _thread;
    static volatile bool _stop;

    static readonly Guid IID_IGameInput_v4 = new("F2DAAE4C-4D21-4250-8953-4F791E6279AB");
    const uint KindSystemButton = 0x00200000;
    const uint SystemButtonShare = 0x00000002;
    const int READING_NOT_FOUND = unchecked((int)0x838A0003);

    // vtable slots (IUnknown takes 0..2)
    const int IGameInput_GetCurrentReading = 4, IGameInput_EnableBackgroundInput = 13;
    const int IGameInputReading_GetSystemButtonState = 21;
    const int IUnknown_Release = 2;

    public static void Start()
    {
        if (_thread != null) return;
        _thread = new Thread(Run) { IsBackground = true, Name = "share button" };
        _thread.Start();
    }

    public static void Stop() => _stop = true;

    static void Run()
    {
        IntPtr gi = IntPtr.Zero;
        try
        {
            gi = Create();
            if (gi == IntPtr.Zero) { Program.Trace("share button: " + Status); return; }
            var vt = *(IntPtr**)gi;
            ((delegate* unmanaged[Stdcall]<IntPtr, byte, void>)vt[IGameInput_EnableBackgroundInput])(gi, 1);
            var getReading = (delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, IntPtr*, int>)vt[IGameInput_GetCurrentReading];
            Status = "reading Share through GameInput";
            Program.Trace("share button: " + Status);
            int errors = 0;
            while (!_stop)
            {
                IntPtr reading = IntPtr.Zero;
                int hr = getReading(gi, KindSystemButton, IntPtr.Zero, &reading);
                bool held = false;
                if (hr >= 0 && reading != IntPtr.Zero)
                {
                    var rvt = *(IntPtr**)reading;
                    uint buttons = 0;
                    if (((delegate* unmanaged[Stdcall]<IntPtr, uint*, byte>)rvt[IGameInputReading_GetSystemButtonState])(reading, &buttons) != 0)
                        held = (buttons & SystemButtonShare) != 0;
                    ((delegate* unmanaged[Stdcall]<IntPtr, uint>)rvt[IUnknown_Release])(reading);
                    errors = 0;
                }
                else if (hr != READING_NOT_FOUND && ++errors == 50) Program.Trace($"share button: GameInput reading failed 0x{hr:X8}");
                Held = held;
                Thread.Sleep(XusbPads.Readable > 0 || XInputPads.Any ? 10 : 500); // only Xbox controllers have this button
            }
        }
        catch (Exception e) { Status = "stopped: " + e.Message; Program.Trace("share button: " + Status); }
        finally
        {
            Held = false;
            if (gi != IntPtr.Zero) try { ((delegate* unmanaged[Stdcall]<IntPtr, uint>)(*(IntPtr**)gi)[IUnknown_Release])(gi); } catch { }
        }
    }

    /// <summary>The GameInput v4 object, or zero. Looks where Microsoft's own loader looks: System32, then Program Files.</summary>
    static IntPtr Create()
    {
        var sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        foreach (var path in new[] { Path.Combine(sys, "GameInputRedist.dll"), Path.Combine(pf, "Microsoft GameInput", "x64", "GameInputRedist.dll") })
        {
            if (!File.Exists(path)) continue;
            IntPtr dll = LoadLibraryExW(path, IntPtr.Zero, 0x00000100 /* LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR */ | 0x00000800 /* SEARCH_SYSTEM32 */);
            if (dll == IntPtr.Zero) continue;
            IntPtr init = GetProcAddress(dll, "GameInputInitialize");
            if (init == IntPtr.Zero) { Status = "GameInput there, but too old for the Share button"; continue; }
            var iid = IID_IGameInput_v4;
            IntPtr gi = IntPtr.Zero;
            int hr = ((delegate* unmanaged[Stdcall]<Guid*, IntPtr*, int>)init)(&iid, &gi);
            if (hr >= 0 && gi != IntPtr.Zero) return gi;
            Status = $"GameInput there, but it doesn't offer the v4 interface (0x{hr:X8}): too old for the Share button";
        }
        if (Status == "not started") Status = "GameInput isn't installed: View + Menu opens •••";
        return IntPtr.Zero;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryExW(string path, IntPtr file, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr module, string name);
}
