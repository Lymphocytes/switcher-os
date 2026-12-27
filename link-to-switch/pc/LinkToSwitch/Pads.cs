using System.Runtime.InteropServices;

namespace LinkToSwitch;

/// <summary>Sticks and triggers right now, -1 to 1 (up is positive) and 0 to 1.</summary>
internal struct PadNow { public float LX, LY, RX, RY, LT, RT; public bool A, B, X, Y, LB, RB, Menu, View, L3, R3, Any; }

/// <summary>
/// Reads controllers while the app is in front: everything that speaks XInput, and PlayStation pads through Windows' older
/// joystick interface. Asleep the rest of the time.
/// </summary>
internal static class Pads
{
    [StructLayout(LayoutKind.Sequential)] struct XState { public uint Packet; public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] static extern uint XInputGetState(uint i, out XState s);
    [StructLayout(LayoutKind.Sequential)] struct JOYINFOEX { public int Size, Flags, X, Y, Z, R, U, V, Buttons, ButtonNumber, POV, R1, R2; }
    [DllImport("winmm.dll")] static extern int joyGetPosEx(int id, ref JOYINFOEX i);
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern int joyGetDevCapsW(IntPtr id, byte[] caps, int size);

    static readonly AutoResetEvent _wake = new(false);
    static volatile bool _on;
    /// <summary>True while the window is in front.</summary>
    public static bool Active { get => _on; set { _on = value; if (value) _wake.Set(); } }
    public static event Action<NavKey, bool>? Pressed;   // on the interface thread; true when it's a held direction repeating
    static PadNow _now; static readonly object _l = new();
    public static PadNow Now { get { lock (_l) return _now; } }
    /// <summary>The screen on show wants the sticks itself: they don't move the selection.</summary>
    public static volatile bool SticksTaken;
    public static bool Sony { get; private set; }

    public static void Start() => new Thread(Loop) { IsBackground = true, Name = "pads" }.Start();

    static void Loop()
    {
        var gone = new long[4]; uint was = 0; long next = 0; int dir = -1; bool first = true; var sony = new int[] { -1 }; long looked = 0;
        while (true)
        {
            if (!_on) { lock (_l) _now = default; was = 0xFFFFFFFF; dir = -1; first = true; _wake.WaitOne(); }
            Thread.Sleep(8);
            long t = Environment.TickCount64; uint b = 0; var p = new PadNow(); bool any = false;
            for (uint i = 0; i < 4; i++)
            {
                if (t < gone[i]) continue;
                uint r; XState s; try { r = XInputGetState(i, out s); } catch (DllNotFoundException) { return; }
                if (r != 0) { gone[i] = t + 2000; continue; } // asking for a missing pad is slow
                any = true; b |= s.Buttons;
                Mix(ref p, Axis(s.LX), Axis(s.LY), Axis(s.RX), Axis(s.RY), s.LT / 255f, s.RT / 255f);
            }
            if (!any)
            {
                if (t - looked > 3000) { looked = t; sony[0] = FindSony(); }
                if (sony[0] >= 0) any = ReadSony(sony[0], ref p, ref b);
            }
            Sony = sony[0] >= 0 && any && b >> 16 == 0 && Array.TrueForAll(gone, g => g > t);
            if (p.LT > 0.5f) b |= 1u << 16; if (p.RT > 0.5f) b |= 1u << 17;
            bool H(int m) => (b & m) != 0;
            p.A = H(0x1000); p.B = H(0x2000); p.X = H(0x4000); p.Y = H(0x8000); p.LB = H(0x100); p.RB = H(0x200); p.Menu = H(0x10); p.View = H(0x20); p.L3 = H(0x40); p.R3 = H(0x80); p.Any = any;
            lock (_l) _now = p;
            if (first) { was = b; first = false; continue; } // buttons already down when the window came up don't count
            uint down = b & ~was; was = b;
            Go(down, 0x1000, NavKey.A); Go(down, 0x2000, NavKey.B); Go(down, 0x4000, NavKey.X); Go(down, 0x8000, NavKey.Y); Go(down, 0x100, NavKey.LB); Go(down, 0x200, NavKey.RB);
            Go(down, 0x10, NavKey.Menu); Go(down, 0x20, NavKey.View);
            int d = H(1) ? 0 : H(2) ? 1 : H(4) ? 2 : H(8) ? 3 : -1;
            if (d < 0 && !SticksTaken) { float need = dir >= 0 ? 0.42f : 0.58f; if (Math.Max(Math.Abs(p.LX), Math.Abs(p.LY)) > need) d = Math.Abs(p.LX) > Math.Abs(p.LY) ? p.LX < 0 ? 2 : 3 : p.LY > 0 ? 0 : 1; }
            if (d < 0) d = H(1 << 16) ? (int)NavKey.LT : H(1 << 17) ? (int)NavKey.RT : -1; // held triggers go on by themselves too
            if (d != dir) { dir = d; if (d >= 0) { next = t + 380; Send((NavKey)d, false); } }
            else if (d >= 0 && t >= next) { next = t + 85; Send((NavKey)d, true); }
        }
    }
    static void Go(uint down, uint m, NavKey k) { if ((down & m) != 0) Send(k, false); }
    static void Send(NavKey k, bool again) => Program.Ui(() => { if (_on) Pressed?.Invoke(k, again); });
    static float Axis(short v) { float f = v / 32767f, a = Math.Abs(f); return a < 0.16f ? 0 : Math.Sign(f) * Math.Min(1, (a - 0.16f) / 0.82f); }
    static void Mix(ref PadNow p, float lx, float ly, float rx, float ry, float lt, float rt)
    {
        if (Math.Abs(lx) > Math.Abs(p.LX)) p.LX = lx; if (Math.Abs(ly) > Math.Abs(p.LY)) p.LY = ly; if (Math.Abs(rx) > Math.Abs(p.RX)) p.RX = rx; if (Math.Abs(ry) > Math.Abs(p.RY)) p.RY = ry;
        p.LT = Math.Max(p.LT, lt); p.RT = Math.Max(p.RT, rt);
    }

    static int FindSony()
    {
        var c = new byte[728];
        for (int i = 0; i < 16; i++) try { var j = new JOYINFOEX { Size = 52, Flags = 0xFF }; if (joyGetPosEx(i, ref j) == 0 && joyGetDevCapsW(i, c, c.Length) == 0 && BitConverter.ToUInt16(c, 0) == 0x054C) return i; } catch { return -1; }
        return -1;
    }
    static bool ReadSony(int id, ref PadNow p, ref uint b)
    {
        var j = new JOYINFOEX { Size = 52, Flags = 0xFF };
        if (joyGetPosEx(id, ref j) != 0) return false;
        static float F(int v) { float f = v / 32767.5f - 1, a = Math.Abs(f); return a < 0.12f ? 0 : Math.Sign(f) * Math.Min(1, (a - 0.12f) / 0.86f); }
        Mix(ref p, F(j.X), -F(j.Y), F(j.Z), -F(j.R), j.V / 65535f, j.U / 65535f);
        uint o = 0; var map = new uint[] { 0x4000, 0x1000, 0x2000, 0x8000, 0x100, 0x200, 0, 0, 0x20, 0x10, 0x40, 0x80 };
        for (int i = 0; i < map.Length; i++) if ((j.Buttons >> i & 1) != 0) o |= map[i];
        if (j.POV is >= 0 and < 36000) { if (j.POV >= 31500 || j.POV <= 4500) o |= 1; if (j.POV is >= 4500 and <= 13500) o |= 8; if (j.POV is >= 13500 and <= 22500) o |= 2; if (j.POV is >= 22500 and <= 31500) o |= 4; }
        b |= o; return true;
    }
}
