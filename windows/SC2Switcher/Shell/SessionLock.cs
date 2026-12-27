using System.Runtime.InteropServices;

namespace SC2Switcher.Shell;

/// <summary>Asks Windows whether this sign-in is locked or another user is on the screen.</summary>
internal static class SessionLock
{
    public static bool Now => AwayRule.Away(State());

    static (int, int)? State()
    {
        IntPtr p = IntPtr.Zero;
        try
        {
            if (!WTSQuerySessionInformationW(IntPtr.Zero, -1 /* this session */, 25 /* WTSSessionInfoEx */, out p, out int size) || size < 20 || Marshal.ReadInt32(p) != 1) return null;
            return (Marshal.ReadInt32(p, 12), Marshal.ReadInt32(p, 16)); // WTSINFOEX_LEVEL1: SessionId at 8, SessionState, SessionFlags
        }
        catch { return null; }
        finally { if (p != IntPtr.Zero) WTSFreeMemory(p); }
    }

    [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode)] static extern bool WTSQuerySessionInformationW(IntPtr server, int session, int info, out IntPtr buffer, out int size);
    [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr p);
}
