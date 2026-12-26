using System.Buffers.Binary;
using SC2Switcher.Native;

namespace SC2Switcher.Controller;

/// <summary>
/// Nintendo Switch Pro Controller (and pads that copy it, such as 8BitDo in Switch mode), USB and Bluetooth.
/// Protocol from dekuNukem's Nintendo_Switch_Reverse_Engineering notes. Buttons follow their position, Xbox style:
/// the bottom face button (Nintendo's B) is A. Home = Home, Capture = •••, gyro works. No rumble (its encoding isn't done yet).
/// </summary>
internal sealed class SwitchProPad : HidPadBase
{
    byte _counter;
    public SwitchProPad(Hid.Info i) : base(i) { }
    public override string Kind => "Switch Pro Controller";

    static readonly byte[] NeutralRumble = { 0x00, 0x01, 0x40, 0x40, 0x00, 0x01, 0x40, 0x40 };

    protected override void Init()
    {
        if (!IsBluetooth)
        {
            // USB: handshake, then tell it to talk over USB only (no Bluetooth timeout).
            Dev.Write(new byte[] { 0x80, 0x02 }); Thread.Sleep(50);
            Dev.Write(new byte[] { 0x80, 0x04 }); Thread.Sleep(50);
        }
        Sub(0x03, 0x30);   // standard full input report (0x30), 60 Hz on BT / 120 Hz on USB
        Sub(0x40, 0x01);   // IMU on
        Sub(0x30, 0x01);   // player 1 light
    }

    void Sub(byte cmd, byte arg)
    {
        var p = new byte[49];
        p[0] = 0x01; p[1] = (byte)(_counter++ & 0x0F);
        NeutralRumble.CopyTo(p, 2);
        p[10] = cmd; p[11] = arg;
        try { Dev.Write(p); } catch { }
        Thread.Sleep(40);
    }

    protected override bool Parse(ReadOnlySpan<byte> r, out TritonState s)
    {
        s = default;
        if (r.Length < 13 || r[0] != 0x30 && r[0] != 0x21) return false;
        byte br = r[3], bs = r[4], bl = r[5];
        TritonButtons b = 0;
        if ((br & 0x04) != 0) b |= TritonButtons.A;   // B (bottom)
        if ((br & 0x08) != 0) b |= TritonButtons.B;   // A (right)
        if ((br & 0x01) != 0) b |= TritonButtons.X;   // Y (left)
        if ((br & 0x02) != 0) b |= TritonButtons.Y;   // X (top)
        if ((br & 0x40) != 0) b |= TritonButtons.RB;
        if ((br & 0x80) != 0) { b |= TritonButtons.RightTriggerClick; s.RightTrigger = 32767; }
        if ((bl & 0x40) != 0) b |= TritonButtons.LB;
        if ((bl & 0x80) != 0) { b |= TritonButtons.LeftTriggerClick; s.LeftTrigger = 32767; }
        if ((bl & 0x01) != 0) b |= TritonButtons.DpadDown;
        if ((bl & 0x02) != 0) b |= TritonButtons.DpadUp;
        if ((bl & 0x04) != 0) b |= TritonButtons.DpadRight;
        if ((bl & 0x08) != 0) b |= TritonButtons.DpadLeft;
        if ((bs & 0x01) != 0) b |= TritonButtons.Back;    // Minus
        if ((bs & 0x02) != 0) b |= TritonButtons.Start;   // Plus
        if ((bs & 0x04) != 0) b |= TritonButtons.R3;
        if ((bs & 0x08) != 0) b |= TritonButtons.L3;
        if ((bs & 0x10) != 0) b |= TritonButtons.Steam;   // Home
        if ((bs & 0x20) != 0) b |= TritonButtons.QAM;     // Capture
        s.Buttons = b;

        s.LeftX = Stick(r[6] | ((r[7] & 0x0F) << 8)); s.LeftY = Stick((r[7] >> 4) | (r[8] << 4));
        s.RightX = Stick(r[9] | ((r[10] & 0x0F) << 8)); s.RightY = Stick((r[10] >> 4) | (r[11] << 4));
        int lvl = r[2] >> 4;
        Charging = (lvl & 1) != 0; Battery = Math.Min(100, (lvl >> 1) * 25);

        if (r[0] == 0x30 && r.Length >= 25)
        {
            // First of the three IMU samples: accel X/Y/Z then gyro X/Y/Z. Switch: X = roll, Y = pitch, Z = yaw.
            s.AccelX = I16(r, 13); s.AccelY = I16(r, 15); s.AccelZ = I16(r, 17);
            short gx = I16(r, 19), gy = I16(r, 21), gz = I16(r, 23);
            s.GyroX = gy; s.GyroZ = gz; s.GyroY = gx;
            s.HasImu = true;
        }
        return true;
    }

    /// <summary>12-bit stick value, centre ~2048. Uses a generic range rather than each pad's factory calibration.</summary>
    static short Stick(int raw) => (short)Math.Clamp((raw - 2048) * 32767 / 1500, -32767, 32767);
    static short I16(ReadOnlySpan<byte> r, int at) => BinaryPrimitives.ReadInt16LittleEndian(r[at..]);

    public override Task PlayStartupChimeAsync(string? voiceClip = null) => Task.CompletedTask;
}
