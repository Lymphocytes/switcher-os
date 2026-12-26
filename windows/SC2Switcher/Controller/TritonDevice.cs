using SC2Switcher.Native;

namespace SC2Switcher.Controller;

/// <summary>One open vendor HID interface of a Steam Controller (wired, Bluetooth, or one puck slot).</summary>
internal sealed class TritonDevice : IPad
{
    public const ushort Vid = 0x28DE;
    public const ushort PidWired = 0x1302, PidBle = 0x1303, PidPuck = 0x1304, PidPuck2 = 0x1305;

    readonly Hid.Device _dev;
    readonly Thread _thread;
    volatile bool _stop;
    long _lastLizardOff;
    public bool LizardSuppressed { get; set; } = true;

    public string Path => _dev.Info.Path;
    public string Connection => _dev.Info.ProductId switch { PidWired => "USB", PidBle => "Bluetooth", _ => "Wireless puck" };
    public bool IsPuck => _dev.Info.ProductId is PidPuck or PidPuck2;
    public bool WirelessConnected { get; private set; }
    public DateTime LastStateUtc { get; private set; }
    public int Battery { get; private set; } = -1;
    public bool Charging { get; private set; }

    public string Kind => "Steam Controller";
    public event Action<IPad, TritonState>? StateReceived;
    public event Action<IPad>? Lost;

    public TritonDevice(Hid.Info info)
    {
        _dev = new Hid.Device(info);
        WirelessConnected = !IsPuck;
        _thread = new Thread(ReadLoop) { IsBackground = true, Name = "SC2 reader", Priority = ThreadPriority.AboveNormal };
    }

    public void Start() => _thread.Start();

    public static bool IsCandidate(Hid.Info i)
    {
        if (i.VendorId != Vid || i.UsagePage < 0xFF00) return false;
        if (i.ProductId is PidWired or PidBle) return true;
        if (i.ProductId is PidPuck or PidPuck2)
        {
            var p = i.Path.ToLowerInvariant();
            return p.Contains("&mi_02") || p.Contains("&mi_03") || p.Contains("&mi_04") || p.Contains("&mi_05");
        }
        return false;
    }

    public static bool IsSteamController(ushort vid, ushort pid) =>
        vid == Vid && pid is PidWired or PidBle or PidPuck or PidPuck2;

    void ReadLoop()
    {
        var buf = new byte[128];
        try
        {
            Maintain(force: true);
            while (!_stop)
            {
                int n = _dev.Read(buf, 500);
                Maintain(force: false);
                if (n <= 0) continue;
                var r = buf.AsSpan(0, n);
                switch (r[0])
                {
                    case 0x42 or 0x45 or 0x47:
                        if (TritonState.TryParse(r, out var s))
                        {
                            WirelessConnected = true;
                            LastStateUtc = DateTime.UtcNow;
                            StateReceived?.Invoke(this, s);
                        }
                        break;
                    case 0x43 when n >= 3:
                        Charging = r[1] is 2 or 4;
                        Battery = r[2];
                        break;
                    case 0x46 or 0x79 when n >= 2:
                        if (r[1] == 1) WirelessConnected = false;
                        else if (r[1] == 2) { WirelessConnected = true; Maintain(force: true); }
                        break;
                }
            }
        }
        catch (Exception) { }
        if (!_stop) Lost?.Invoke(this);
    }

    /// <summary>
    /// Keeps "lizard mode" (the controller's built-in mouse/keyboard emulation) off and raw IMU on.
    /// The controller has a watchdog that turns lizard mode back on if nobody refreshes this, so resend every 2 s.
    /// </summary>
    void Maintain(bool force)
    {
        if (!LizardSuppressed) return;
        long now = Environment.TickCount64;
        if (!force && now - _lastLizardOff < 2000) return;
        _lastLizardOff = now;
        // Feature report 1: ID_SET_SETTINGS_VALUES (0x87), 2 settings × 3 bytes:
        //   SETTING_LIZARD_MODE (9) = OFF (0); SETTING_IMU_MODE (48) = raw accel|gyro (0x18)
        _dev.SetFeature(new byte[] { 0x01, 0x87, 0x06, 9, 0, 0, 48, 0x18, 0 });
    }

    /// <summary>Hands control back to the controller's own firmware behaviour (used by Off mode).</summary>
    public void RestoreLizard()
    {
        LizardSuppressed = false;
        try { _dev.SetFeature(new byte[] { 0x01, 0x87, 0x06, 9, 1, 0, 48, 0, 0 }); } catch { }
    }

    /// <summary>
    /// Feature report 1: ID_TURN_OFF_CONTROLLER (0x9F), with the "off!" guard bytes Valve's controllers expect.
    /// Returns false if the controller (or its dongle) refused the request.
    /// </summary>
    public bool PowerOff()
    {
        try { return _dev.SetFeature(new byte[] { 0x01, 0x9F, 0x04, (byte)'o', (byte)'f', (byte)'f', (byte)'!' }); } catch { return false; }
    }

    /// <summary>Report 0x80: rumble. Speeds 0..65535 for the left (low) and right (high) motors.</summary>
    public void Rumble(ushort left, ushort right)
    {
        var b = new byte[10];
        b[0] = 0x80;
        b[4] = (byte)left; b[5] = (byte)(left >> 8);
        b[7] = (byte)right; b[8] = (byte)(right >> 8);
        try { _dev.Write(b); } catch { }
    }

    /// <summary>Report 0x81: short haptic tick on one trackpad (0 = left, 1 = right). Used for menu feedback.</summary>
    public void Tick(byte side = 1, ushort onUs = 1500)
    {
        var b = new byte[8];
        b[0] = 0x81; b[1] = side; b[2] = (byte)onUs; b[3] = (byte)(onUs >> 8); b[6] = 1;
        try { _dev.Write(b); } catch { }
    }

    // Actuator "side" ids (from reverse-engineering notes): 0/1 = left/right trackpad, 3/4 = left/right internal.
    void Sweep(byte side, sbyte gainDb, ushort ms, ushort fromHz, ushort toHz)
    {
        var b = new byte[9];
        b[0] = 0x84; b[1] = side; b[2] = (byte)gainDb;
        b[3] = (byte)ms; b[4] = (byte)(ms >> 8);
        b[5] = (byte)fromHz; b[6] = (byte)(fromHz >> 8);
        b[7] = (byte)toHz; b[8] = (byte)(toHz >> 8);
        try { _dev.Write(b); } catch { }
    }

    void Tone(byte side, sbyte gainDb, ushort hz, ushort ms)
    {
        var b = new byte[10];
        b[0] = 0x83; b[1] = side; b[2] = (byte)gainDb;
        b[3] = (byte)hz; b[4] = (byte)(hz >> 8);
        b[5] = (byte)ms; b[6] = (byte)(ms >> 8);
        try { _dev.Write(b); } catch { }
    }

    void StrongClick(byte side, sbyte gainDb)
    {
        try { _dev.Write(new byte[] { 0x82, side, 1, (byte)gainDb }); } catch { }
    }

    /// <summary>
    /// Startup "machine" chime played through the haptics: a motor spinning up (rising log sweep),
    /// a heavy chunk when it locks in, then beep-beep-beep.
    /// </summary>
    public async Task PlayStartupChimeAsync(string? voiceClip = null)
    {
        try
        {
            // Spin-up: ~25 s wind-up on an accelerating curve, like a motor's RPM building.
            // Chained segments: slow at first, climbing faster and louder toward the end.
            (ushort ms, ushort from, ushort to, sbyte gain)[] curve =
            {
                (1500, 8, 30, -10),                         // quick initial spin-up as the motor catches
                (4500, 30, 36, -10), (4100, 36, 44, -9), (3700, 44, 55, -7), (3300, 55, 70, -5),
                (2900, 70, 100, -3), (2500, 100, 150, 0), (2000, 150, 330, 6),
            };
            foreach (var (ms, from, to, gain) in curve)
            {
                Sweep(3, gain, ms, from, to);
                Sweep(4, gain, ms, from, to);
                Sweep(0, (sbyte)(gain - 6), ms, (ushort)(from * 2), (ushort)(to * 2));
                Sweep(1, (sbyte)(gain - 6), ms, (ushort)(from * 2), (ushort)(to * 2));
                await Task.Delay(ms - 10);
            }
            // Chunk: strong clicks everywhere plus a short low thud.
            Tone(3, 12, 45, 90); Tone(4, 12, 45, 90);
            StrongClick(0, 12); StrongClick(1, 12); StrongClick(3, 12); StrongClick(4, 12);
            await Task.Delay(420);
            // Beep beep beep on the trackpads (they sound the clearest).
            for (int i = 0; i < 3; i++)
            {
                Tone(0, 6, 1250, 110); Tone(1, 6, 1250, 110);
                await Task.Delay(220);
            }
            // Optional voice clip after the beeps (e.g. a recorded word), streamed as audio to the actuators.
            if (voiceClip != null && File.Exists(voiceClip) && HapticAudio.LoadWav(voiceClip) is { Length: > 0 } pcm)
            {
                await Task.Delay(150);
                await Task.Run(() => HapticAudio.Play(b => { try { return _dev.Write(b); } catch { return false; } }, pcm));
            }
        }
        catch { }
    }

    public void Dispose()
    {
        _stop = true;
        _dev.Dispose();
    }
}
