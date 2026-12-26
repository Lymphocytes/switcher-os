using System.Buffers.Binary;

namespace SC2Switcher.Controller;

/// <summary>Button bits of the 2026 Steam Controller ("Triton"), from SDL3's SDL_hidapi_steam_triton.c.</summary>
[Flags]
public enum TritonButtons : uint
{
    None = 0,
    A = 0x00000001, B = 0x00000002, X = 0x00000004, Y = 0x00000008,
    QAM = 0x00000010, R3 = 0x00000020, Start = 0x00000040, R4 = 0x00000080,
    R5 = 0x00000100, RB = 0x00000200, DpadDown = 0x00000400, DpadRight = 0x00000800,
    DpadLeft = 0x00001000, DpadUp = 0x00002000, Back = 0x00004000, L3 = 0x00008000,
    Steam = 0x00010000, L4 = 0x00020000, L5 = 0x00040000, LB = 0x00080000,
    RightStickTouch = 0x00100000, RightPadTouch = 0x00200000, RightPadClick = 0x00400000, RightTriggerClick = 0x00800000,
    LeftStickTouch = 0x01000000, LeftPadTouch = 0x02000000, LeftPadClick = 0x04000000, LeftTriggerClick = 0x08000000,
    RightGripTouch = 0x10000000, LeftGripTouch = 0x20000000,
}

public struct TritonState
{
    public TritonButtons Buttons;
    public int LeftTrigger, RightTrigger;          // 0..32767
    public short LeftX, LeftY, RightX, RightY;     // +Y is up
    public short LeftPadX, LeftPadY, RightPadX, RightPadY; // +Y is up
    public ushort LeftPadPressure, RightPadPressure;
    public short AccelX, AccelY, AccelZ, GyroX, GyroY, GyroZ;
    public bool HasImu;

    public readonly bool Has(TritonButtons b) => (Buttons & b) != 0;

    /// <summary>Parses input reports 0x42 / 0x45 (no trackpad timestamp) and 0x47 (with trackpad timestamp).</summary>
    public static bool TryParse(ReadOnlySpan<byte> r, out TritonState s)
    {
        s = default;
        if (r.Length < 46) return false;
        byte id = r[0];
        if (id is not (0x42 or 0x45 or 0x47)) return false;
        s.Buttons = (TritonButtons)BinaryPrimitives.ReadUInt32LittleEndian(r[2..]);
        s.LeftTrigger = Math.Max((short)0, S(r, 6));
        s.RightTrigger = Math.Max((short)0, S(r, 8));
        s.LeftX = S(r, 10); s.LeftY = S(r, 12); s.RightX = S(r, 14); s.RightY = S(r, 16);
        int o = id == 0x47 ? 20 : 18;
        s.LeftPadX = S(r, o); s.LeftPadY = S(r, o + 2); s.LeftPadPressure = (ushort)S(r, o + 4);
        s.RightPadX = S(r, o + 6); s.RightPadY = S(r, o + 8); s.RightPadPressure = (ushort)S(r, o + 10);
        int imu = id == 0x47 ? o + 12 + 2 : o + 12 + 4; // skip IMU timestamp (u16 for 0x47, u32 otherwise)
        if (r.Length >= imu + 12)
        {
            s.AccelX = S(r, imu); s.AccelY = S(r, imu + 2); s.AccelZ = S(r, imu + 4);
            s.GyroX = S(r, imu + 6); s.GyroY = S(r, imu + 8); s.GyroZ = S(r, imu + 10);
            s.HasImu = true;
        }
        return true;
    }

    static short S(ReadOnlySpan<byte> r, int at) => BinaryPrimitives.ReadInt16LittleEndian(r[at..]);
}
