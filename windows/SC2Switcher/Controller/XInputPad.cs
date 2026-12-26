using System.Runtime.InteropServices;

namespace SC2Switcher.Controller;

/// <summary>
/// Xbox controllers and everything else that speaks XInput, one per slot (0-3), polled at about 250 Hz.
/// Guide = Home, View + Menu together = •••. The slot our own virtual Xbox pad sits in is skipped.
/// </summary>
internal sealed class XInputPad : IPad
{
    readonly int _slot;
    public XInputPad(int slot) { _slot = slot; }
    public int Slot => _slot;
    public string Path => "xinput:" + _slot;
    public string Kind => "Xbox controller";
    public string Connection { get; private set; } = "";
    public bool WirelessConnected => true;
    public DateTime LastStateUtc { get; private set; }
    public int Battery { get; private set; } = -1;
    public bool Charging => false;
    public bool LizardSuppressed { get; set; } = true;
    public event Action<IPad, TritonState>? StateReceived;
    public event Action<IPad>? Lost;
    Chords.State _chord;
    long _lastBattery;

    public void Start() { }
    public void RestoreLizard() { }
    public void Tick(byte side = 1, ushort onUs = 1500) { }
    public Task PlayStartupChimeAsync(string? voiceClip = null) => Chords.BuzzTwice(this);
    public void Dispose() { }

    public void Rumble(ushort left, ushort right)
    {
        var v = new XINPUT_VIBRATION { Left = left, Right = right };
        try { XInputSetState((uint)_slot, ref v); } catch { }
    }

    /// <summary>Wireless pads only; wired ones can't be switched off by software.</summary>
    public bool PowerOff()
    {
        try { return XInputPowerOffController((uint)_slot) == 0; } catch { return false; }
    }

    /// <summary>Called by <see cref="XInputPads"/>. False when the pad is gone.</summary>
    internal bool Poll()
    {
        if (XInputGetStateEx((uint)_slot, out var st) != 0) { Lost?.Invoke(this); return false; }
        long now = Environment.TickCount64;
        if (now - _lastBattery > 30000)
        {
            _lastBattery = now;
            if (XInputGetBatteryInformation((uint)_slot, 0, out var bi) == 0)
            {
                Connection = bi.Type == 1 ? "USB" : "Wireless";
                Battery = bi.Type is 2 or 3 ? bi.Level switch { 0 => 5, 1 => 30, 2 => 65, _ => 100 } : -1;
            }
        }
        LastStateUtc = DateTime.UtcNow;
        var g = st.Gamepad;
        var s = new TritonState
        {
            LeftX = g.ThumbLX, LeftY = g.ThumbLY, RightX = g.ThumbRX, RightY = g.ThumbRY,
            LeftTrigger = g.LeftTrigger * 128, RightTrigger = g.RightTrigger * 128,
        };
        ushort w = g.Buttons;
        TritonButtons b = 0;
        if ((w & 0x0001) != 0) b |= TritonButtons.DpadUp;
        if ((w & 0x0002) != 0) b |= TritonButtons.DpadDown;
        if ((w & 0x0004) != 0) b |= TritonButtons.DpadLeft;
        if ((w & 0x0008) != 0) b |= TritonButtons.DpadRight;
        if ((w & 0x0010) != 0) b |= TritonButtons.Start;
        if ((w & 0x0020) != 0) b |= TritonButtons.Back;
        if ((w & 0x0040) != 0) b |= TritonButtons.L3;
        if ((w & 0x0080) != 0) b |= TritonButtons.R3;
        if ((w & 0x0100) != 0) b |= TritonButtons.LB;
        if ((w & 0x0200) != 0) b |= TritonButtons.RB;
        if ((w & 0x0400) != 0) b |= TritonButtons.Steam;   // Guide
        if ((w & 0x1000) != 0) b |= TritonButtons.A;
        if ((w & 0x2000) != 0) b |= TritonButtons.B;
        if ((w & 0x4000) != 0) b |= TritonButtons.X;
        if ((w & 0x8000) != 0) b |= TritonButtons.Y;
        if (g.LeftTrigger > 230) b |= TritonButtons.LeftTriggerClick;
        if (g.RightTrigger > 230) b |= TritonButtons.RightTriggerClick;
        // Share (Xbox Series), read through GameInput: it goes to the Xbox controller used last, as •••.
        if (b != 0 || Math.Abs((int)s.LeftX) > 8000 || Math.Abs((int)s.LeftY) > 8000 || Math.Abs((int)s.RightX) > 8000 || Math.Abs((int)s.RightY) > 8000) GameInputShare.LastUsed = this;
        GameInputShare.LastUsed ??= this;
        if (GameInputShare.Held && ReferenceEquals(GameInputShare.LastUsed, this)) b |= TritonButtons.QAM;
        s.Buttons = b;
        StateReceived?.Invoke(this, Chords.Apply(s, ref _chord));
        return true;
    }

    internal void Drop() => Lost?.Invoke(this);

    /// <summary>VID:PID of the pad in a slot (undocumented XInputGetCapabilitiesEx), or null.</summary>
    internal static (ushort vid, ushort pid)? Ids(uint slot)
    {
        try { return XInputGetCapabilitiesEx(1, slot, 0, out var c) == 0 ? (c.VendorId, c.ProductId) : null; }
        catch { return null; }
    }
    /// <summary>The virtual pads ViGEmBus makes report as a wired Xbox 360 controller.</summary>
    internal static bool LooksVirtual(uint slot) => Ids(slot) is { vid: 0x045E, pid: 0x028E };
    internal static bool Present(uint slot) => XInputGetStateEx(slot, out _) == 0;

    [StructLayout(LayoutKind.Sequential)]
    struct XINPUT_GAMEPAD { public ushort Buttons; public byte LeftTrigger, RightTrigger; public short ThumbLX, ThumbLY, ThumbRX, ThumbRY; }
    [StructLayout(LayoutKind.Sequential)]
    struct XINPUT_STATE { public uint PacketNumber; public XINPUT_GAMEPAD Gamepad; }
    [StructLayout(LayoutKind.Sequential)]
    struct XINPUT_VIBRATION { public ushort Left, Right; }
    [StructLayout(LayoutKind.Sequential)]
    struct XINPUT_CAPABILITIES_EX
    {
        public byte Type, SubType; public ushort Flags; public XINPUT_GAMEPAD Gamepad; public XINPUT_VIBRATION Vibration;
        public ushort VendorId, ProductId, VersionNumber, Unknown1; public uint Unknown2;
    }
    [DllImport("xinput1_4.dll", EntryPoint = "#108")] static extern int XInputGetCapabilitiesEx(uint one, uint slot, uint flags, out XINPUT_CAPABILITIES_EX caps);
    [StructLayout(LayoutKind.Sequential)]
    struct XINPUT_BATTERY_INFORMATION { public byte Type, Level; }

    // Ordinal 100 is XInputGetState with the Guide button included; 103 turns a wireless pad off.
    [DllImport("xinput1_4.dll", EntryPoint = "#100")] static extern int XInputGetStateEx(uint slot, out XINPUT_STATE state);
    [DllImport("xinput1_4.dll", EntryPoint = "#103")] static extern int XInputPowerOffController(uint slot);
    [DllImport("xinput1_4.dll")] static extern int XInputSetState(uint slot, ref XINPUT_VIBRATION v);
    [DllImport("xinput1_4.dll")] static extern int XInputGetBatteryInformation(uint slot, byte devType, out XINPUT_BATTERY_INFORMATION info);
}

/// <summary>Watches the four XInput slots and runs the polling thread.</summary>
internal sealed class XInputPads : IDisposable
{
    /// <summary>XInput slot of the virtual Xbox pad this app made, or -1. Never read as input.</summary>
    public static volatile int OwnSlot = -1;
    /// <summary>True while this app's virtual Xbox pad exists.</summary>
    public static volatile bool VirtualActive;
    /// <summary>Set while the app is creating its virtual pad, whose slot isn't known yet.</summary>
    public static long CreatingUntil;

    readonly XInputPad?[] _pads = new XInputPad?[4];
    readonly long[] _seenAt = new long[4];
    /// <summary>A controller is being read here.</summary>
    public static volatile bool Any;
    readonly Action<IPad> _added;
    readonly Thread _thread;
    volatile bool _stop;

    public XInputPads(Action<IPad> added)
    {
        _added = added;
        _thread = new Thread(Loop) { IsBackground = true, Name = "xinput", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    void Loop()
    {
        long lastScan = 0;
        while (!_stop)
        {
            long now = Environment.TickCount64;
            for (int i = 0; i < 4; i++)
            {
                var p = _pads[i];
                if (p != null)
                {
                    if (i == OwnSlot) { _pads[i] = null; p.Drop(); }
                    else if (!p.Poll()) _pads[i] = null;
                    continue;
                }
                if (now - lastScan < 1000) continue;
                // A pad must be present for a moment before it's used, so our own virtual pad's slot is known by then.
                if (i == OwnSlot || now < CreatingUntil || !XInputPad.Present((uint)i)) { _seenAt[i] = 0; continue; }
                if (_seenAt[i] == 0) { _seenAt[i] = now; continue; }
                if (now - _seenAt[i] < 1500) continue;
                if (i == OwnSlot) continue;
                // Slot of our virtual pad not known: skip pads that look exactly like it (a real wired Xbox 360 pad then
                // only works while the virtual pad is off, which is better than reading our own output back in).
                if (VirtualActive && OwnSlot < 0 && XInputPad.LooksVirtual((uint)i)) { _seenAt[i] = 0; continue; }
                _seenAt[i] = 0;
                var pad = new XInputPad(i);
                _pads[i] = pad;
                _added(pad);
            }
            if (now - lastScan >= 1000) lastScan = now;
            Any = Array.Exists(_pads, p => p != null);
            Thread.Sleep(Any ? 4 : 100); // no Xbox controller: only look for one
        }
    }

    public void Dispose() { _stop = true; Any = false; }
}
