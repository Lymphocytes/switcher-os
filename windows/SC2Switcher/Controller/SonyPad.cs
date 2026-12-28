using System.Buffers.Binary;
using SC2Switcher.Native;

namespace SC2Switcher.Controller;

/// <summary>
/// DualShock 4 and DualSense (incl. Edge), USB and Bluetooth. Report layouts follow Linux's hid-sony / hid-playstation.
/// PS button = Home, touchpad click = •••, touchpad = right trackpad, gyro works. Edge back paddles = L4 / R4.
/// </summary>
internal sealed class SonyPad : HidPadBase
{
    readonly bool _dualSense, _edge;
    byte _btSeq;
    public SonyPad(Hid.Info i) : base(i)
    {
        _dualSense = Pads.DualSensePids.Contains(i.ProductId);
        _edge = i.ProductId == 0x0DF2;
    }
    public override string Kind => _edge ? "DualSense Edge" : _dualSense ? "DualSense" : "DualShock 4";

    protected override void Init()
    {
        // Over Bluetooth both pads send a short report until a calibration feature report is read; then they send full ones (gyro, touchpad, battery).
        if (IsBluetooth) try { Dev.GetFeature(_dualSense ? (byte)0x05 : (byte)0x02, _dualSense ? 41 : 37); } catch { }
        SetLight(0, 40, 90);
    }

    protected override bool Parse(ReadOnlySpan<byte> r, out TritonState s)
    {
        s = default;
        if (r.Length < 10) return false;
        int o;                       // where the left stick X byte is
        bool full;
        if (r[0] == 0x01) { o = 1; full = !IsBluetooth; }          // USB, or Bluetooth short report
        else if (r[0] == 0x11 && !_dualSense) { o = 3; full = true; }   // DS4 Bluetooth full report
        else if (r[0] == 0x31 && _dualSense) { o = 2; full = true; }    // DualSense Bluetooth full report
        else return false;
        if (r.Length < o + 9) return false;

        s.LeftX = Axis8(r[o]); s.LeftY = Axis8(r[o + 1], invert: true);
        s.RightX = Axis8(r[o + 2]); s.RightY = Axis8(r[o + 3], invert: true);
        int b0, b1, b2, lt, rt;
        if (_dualSense && full) { lt = r[o + 4]; rt = r[o + 5]; b0 = r[o + 7]; b1 = r[o + 8]; b2 = r[o + 9]; }
        else { b0 = r[o + 4]; b1 = r[o + 5]; b2 = r[o + 6]; lt = r[o + 7]; rt = r[o + 8]; }

        var b = Hat(b0 & 0x0F);
        if ((b0 & 0x10) != 0) b |= TritonButtons.X;   // Square
        if ((b0 & 0x20) != 0) b |= TritonButtons.A;   // Cross
        if ((b0 & 0x40) != 0) b |= TritonButtons.B;   // Circle
        if ((b0 & 0x80) != 0) b |= TritonButtons.Y;   // Triangle
        if ((b1 & 0x01) != 0) b |= TritonButtons.LB;
        if ((b1 & 0x02) != 0) b |= TritonButtons.RB;
        if ((b1 & 0x10) != 0) b |= TritonButtons.Back;   // Share / Create
        if ((b1 & 0x20) != 0) b |= TritonButtons.Start;  // Options
        if ((b1 & 0x40) != 0) b |= TritonButtons.L3;
        if ((b1 & 0x80) != 0) b |= TritonButtons.R3;
        if ((b2 & 0x01) != 0) b |= TritonButtons.Steam;  // PS button
        if ((b2 & 0x02) != 0) b |= TritonButtons.QAM;   // touchpad click: only •••, not a mouse click as well
        if (_edge && full)
        {
            if ((b2 & 0x40) != 0) b |= TritonButtons.L4;
            if ((b2 & 0x80) != 0) b |= TritonButtons.R4;
            if ((b2 & 0x10) != 0) b |= TritonButtons.L5;   // Fn buttons
            if ((b2 & 0x20) != 0) b |= TritonButtons.R5;
        }
        s.LeftTrigger = lt * 128; s.RightTrigger = rt * 128;
        if (lt > 230) b |= TritonButtons.LeftTriggerClick;
        if (rt > 230) b |= TritonButtons.RightTriggerClick;

        if (full)
        {
            // Motion, touchpad and battery sit at fixed offsets from the stick bytes.
            int imu = _dualSense ? o + 15 : o + 12;
            int touch = _dualSense ? o + 32 : o + 34;
            int bat = _dualSense ? o + 52 : o + 29;
            if (r.Length >= imu + 12)
            {
                short gx = I16(r, imu), gy = I16(r, imu + 2), gz = I16(r, imu + 4);
                // Sony: X = pitch, Y = yaw, Z = roll. The app expects the Steam Controller's axes (yaw = -Z, roll = Y).
                s.GyroX = gx; s.GyroZ = (short)-gy; s.GyroY = gz;
                s.AccelX = I16(r, imu + 6); s.AccelY = I16(r, imu + 8); s.AccelZ = I16(r, imu + 10);
                s.HasImu = true;
            }
            if (r.Length >= touch + 4 && (r[touch] & 0x80) == 0)
            {
                int x = r[touch + 1] | ((r[touch + 2] & 0x0F) << 8);
                int y = (r[touch + 2] >> 4) | (r[touch + 3] << 4);
                double w = 1920, h = _dualSense ? 1080 : 942;
                s.RightPadX = (short)Math.Clamp((x / w * 2 - 1) * 32767, -32767, 32767);
                s.RightPadY = (short)Math.Clamp(-(y / h * 2 - 1) * 32767, -32767, 32767);
                b |= TritonButtons.RightPadTouch;
            }
            if (r.Length > bat)
            {
                if (_dualSense) { Battery = Math.Min(100, (r[bat] & 0x0F) * 10 + 5); Charging = (r[bat] >> 4) == 1; }
                else { bool cable = (r[bat] & 0x10) != 0; int lvl = r[bat] & 0x0F; Charging = cable && lvl <= 10; Battery = Math.Min(100, lvl * (cable ? 9 : 10)); }
            }
        }
        s.Buttons = b;
        return true;
    }

    static short I16(ReadOnlySpan<byte> r, int at) => BinaryPrimitives.ReadInt16LittleEndian(r[at..]);

    public override void Rumble(ushort left, ushort right) => Send((byte)(left >> 8), (byte)(right >> 8), null);
    public void SetLight(byte r, byte g, byte b) => Send(0, 0, (r, g, b));

    /// <summary>Output report: rumble (left = strong motor, right = weak) and, optionally, the light bar colour.</summary>
    void Send(byte strong, byte weak, (byte r, byte g, byte b)? light)
    {
        try
        {
            if (!_dualSense)
            {
                if (!IsBluetooth)
                {
                    var p = new byte[32];
                    p[0] = 0x05; p[1] = (byte)(light != null ? 0x07 : 0x01); p[4] = weak; p[5] = strong;
                    if (light is { } l) { p[6] = l.r; p[7] = l.g; p[8] = l.b; }
                    Dev.Write(p);
                }
                else
                {
                    var p = new byte[78];
                    p[0] = 0x11; p[1] = 0xC0; p[3] = (byte)(light != null ? 0x07 : 0x01);
                    p[6] = weak; p[7] = strong;
                    if (light is { } l) { p[8] = l.r; p[9] = l.g; p[10] = l.b; }
                    Crc(p);
                    Dev.Write(p);
                }
            }
            else
            {
                // DualSense common block (USB from byte 1, Bluetooth from byte 3).
                var c = new byte[47];
                c[0] = 0x03;                                 // flags0: rumble (compatible vibration) + haptics select
                c[1] = (byte)(light != null ? 0x04 : 0x00);  // flags1: light bar colour
                c[2] = weak; c[3] = strong;
                if (light is { } l) { c[44] = l.r; c[45] = l.g; c[46] = l.b; }
                if (!IsBluetooth)
                {
                    var p = new byte[48]; p[0] = 0x02; c.CopyTo(p, 1); Dev.Write(p);
                }
                else
                {
                    var p = new byte[78]; p[0] = 0x31; p[1] = (byte)((_btSeq++ & 0x0F) << 4); p[2] = 0x10; c.CopyTo(p, 3); Crc(p); Dev.Write(p);
                }
            }
        }
        catch { }
    }

    /// <summary>Bluetooth output reports end in a CRC-32 of 0xA2 followed by the report.</summary>
    static void Crc(byte[] p)
    {
        uint crc = 0xFFFFFFFF;
        void Feed(byte x) { crc ^= x; for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1; }
        Feed(0xA2);
        for (int i = 0; i < p.Length - 4; i++) Feed(p[i]);
        crc = ~crc;
        BinaryPrimitives.WriteUInt32LittleEndian(p.AsSpan(p.Length - 4), crc);
    }
}
