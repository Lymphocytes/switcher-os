using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using LinkCore;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;

namespace LinkToSwitch;

/// <summary>The phone as this PC's touchpad, keyboard and controller.</summary>
internal static class Input_
{
    /// <summary>One phone's fingers. Packets carry running totals, so one that gets lost leaves no gap.</summary>
    sealed class Hand
    {
        public uint Seq, PadSeq; public int X, Y, Sx, Sy, Run = -1; public int Buttons; public long At, PadAt; public IXbox360Controller? Pad; public readonly object L = new(); public bool Neutral = true, Told;
    }
    static readonly Dictionary<Phone, Hand> _hands = new(); static ViGEmClient? _vig; static System.Threading.Timer? _guard;
    /// <summary>Whether the driver for virtual controllers is there. Null while unknown.</summary>
    public static bool? Driver { get; private set; }
    public static bool PadOn(Phone p) { lock (_hands) return _hands.TryGetValue(p, out var h) && h.Pad != null; }

    public static void Watch(Phone p, PhoneSession s)
    {
        var h = new Hand(); lock (_hands) _hands[p] = h;
        s.FastPacket += d => { if (!Settings.Now.PhonesControl) { if (d[0] == Fast.Touch) Refused(p); return; } try { if (d[0] == Fast.Touch) { Tell(h, s); Touch(h, d); } else if (d[0] == Fast.Pad) PadPacket(h, d); } catch (Exception e) { Program.Log("input: " + e.GetType().Name); } };
        _guard ??= new System.Threading.Timer(_ => Guard(), null, 200, 200);
    }
    static long _refused = -100_000;
    /// <summary>Phones may not control this PC, but one tries: say where that's turned on, now and then, instead of doing nothing.</summary>
    public static void Refused(Phone p)
    {
        long now = Environment.TickCount64, was = Interlocked.Read(ref _refused);
        if (now - was < 60_000 || Interlocked.CompareExchange(ref _refused, now, was) != was) return;
        Program.Ui(() => Hub.Tell(p.Name + " can't control this PC. Allow it under Play"));
    }
    public static void Gone(Phone p) { Hand? h; lock (_hands) if (!_hands.Remove(p, out h)) return; lock (h) Let(h); Unplug(h); }

    /// <summary>A phone that went quiet mustn't leave a button or stick pressed.</summary>
    static void Guard()
    {
        List<Hand> l; lock (_hands) l = _hands.Values.ToList(); long now = Environment.TickCount64;
        foreach (var h in l)
        {
            lock (h) if (h.Buttons != 0 && now - h.At > 700) Let(h);
            lock (h.L) if (h.Pad != null && !h.Neutral && now - h.PadAt > 500) { h.Neutral = true; try { h.Pad.ResetReport(); h.Pad.SubmitReport(); } catch { } }
        }
    }
    static void Let(Hand h) { for (int i = 0; i < 3; i++) if ((h.Buttons >> i & 1) != 0) Button(i, false); h.Buttons = 0; }

    // [3][seq u32][run i32][x i32][y i32][scroll x i32][scroll y i32][buttons u8], big end first
    static void Touch(Hand h, byte[] d)
    {
        if (d.Length < 26) return; var s = d.AsSpan(1); uint q = BinaryPrimitives.ReadUInt32BigEndian(s); int I(int o) => BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(1 + o)); int run = I(4), x = I(8), y = I(12), sx = I(16), sy = I(20), b = d[25] & 7;
        lock (h)
        {
            if (run != h.Run) { Let(h); h.Run = run; h.Seq = q; h.X = x; h.Y = y; h.Sx = sx; h.Sy = sy; }
            else { if ((int)(q - h.Seq) <= 0) return; h.Seq = q; }
            h.At = Environment.TickCount64;
            int dx = Math.Clamp(x - h.X, -3000, 3000), dy = Math.Clamp(y - h.Y, -3000, 3000), wx = Math.Clamp(sx - h.Sx, -2400, 2400), wy = Math.Clamp(sy - h.Sy, -2400, 2400); h.X = x; h.Y = y; h.Sx = sx; h.Sy = sy;
            if (dx != 0 || dy != 0) Send(new INPUT { type = 0, u = new() { mi = new() { dx = dx, dy = dy, dwFlags = 1 } } });
            if (wy != 0) Send(new INPUT { type = 0, u = new() { mi = new() { mouseData = (uint)wy, dwFlags = 0x800 } } }); if (wx != 0) Send(new INPUT { type = 0, u = new() { mi = new() { mouseData = (uint)wx, dwFlags = 0x1000 } } });
            for (int i = 0; i < 3; i++) if (((h.Buttons ^ b) >> i & 1) != 0) Button(i, (b >> i & 1) != 0); h.Buttons = b;
        }
    }
    static void Button(int i, bool down) => Send(new INPUT { type = 0, u = new() { mi = new() { dwFlags = i switch { 0 => down ? 2u : 4u, 1 => down ? 8u : 16u, _ => down ? 32u : 64u } } } });

    // [4][seq u32][buttons u16][lx ly rx ry i16][lt rt u8]
    static void PadPacket(Hand h, byte[] d)
    {
        if (d.Length < 17) return; uint q = BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(1)); int b = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(5)); short A(int i) => BinaryPrimitives.ReadInt16BigEndian(d.AsSpan(7 + i * 2));
        lock (h.L)
        {
            if (h.Pad == null || (int)(q - h.PadSeq) <= 0 && h.PadSeq != 0) return; h.PadSeq = q; h.PadAt = Environment.TickCount64; h.Neutral = false;
            for (int i = 0; i < Order.Length; i++) h.Pad.SetButtonState(Order[i], (b >> i & 1) != 0);
            h.Pad.SetAxisValue(Xbox360Axis.LeftThumbX, A(0)); h.Pad.SetAxisValue(Xbox360Axis.LeftThumbY, A(1)); h.Pad.SetAxisValue(Xbox360Axis.RightThumbX, A(2)); h.Pad.SetAxisValue(Xbox360Axis.RightThumbY, A(3));
            h.Pad.SetSliderValue(Xbox360Slider.LeftTrigger, d[15]); h.Pad.SetSliderValue(Xbox360Slider.RightTrigger, d[16]); h.Pad.SubmitReport();
        }
    }
    static readonly Xbox360Button[] Order = { Xbox360Button.A, Xbox360Button.B, Xbox360Button.X, Xbox360Button.Y, Xbox360Button.LeftShoulder, Xbox360Button.RightShoulder, Xbox360Button.Back, Xbox360Button.Start, Xbox360Button.LeftThumb, Xbox360Button.RightThumb, Xbox360Button.Up, Xbox360Button.Down, Xbox360Button.Left, Xbox360Button.Right, Xbox360Button.Guide };

    /// <summary>The phone opened or closed its controller: a real one is plugged in for games, or taken out.</summary>
    public static void Pad(Phone p, bool on)
    {
        Hand? h; lock (_hands) if (!_hands.TryGetValue(p, out h)) return; var s = p.S;
        Task.Run(() =>
        {
            if (!on) { Unplug(h); Program.Ui(Hub.Touch); return; }
            if (!Settings.Now.PhonesControl) { s?.Send("padis", ("on", false), ("why", "Turned off on the PC, under Play")); return; }
            lock (h.L)
            {
                if (h.Pad != null) { s?.Send("padis", ("on", true)); return; }
                try
                {
                    _vig ??= new ViGEmClient(); Driver = true; var c = _vig.CreateXbox360Controller(); c.AutoSubmitReport = false;
#pragma warning disable CS0618
                    c.FeedbackReceived += (_, e) => s?.Send("rumble", ("l", (int)e.LargeMotor), ("s", (int)e.SmallMotor));
#pragma warning restore CS0618
                    c.Connect(); h.Pad = c; h.PadSeq = 0; h.Neutral = true; s?.Send("padis", ("on", true));
                }
                catch (Exception e)
                {
                    Driver = e is Nefarius.ViGEm.Client.Exceptions.VigemBusNotFoundException ? false : Driver; Program.Log("controller: " + e.GetType().Name);
                    s?.Send("padis", ("on", false), ("why", Driver == false ? "The PC needs the ViGEmBus driver for this. Switcher OS brings it" : "The PC couldn't add a controller"));
                }
            }
            lock (_hands) if (!_hands.ContainsValue(h)) Unplug(h);
            Program.Ui(Hub.Touch);
        });
    }
    // for the self-check
    internal static void Nudge(int dx, int dy) => Send(new INPUT { type = 0, u = new() { mi = new() { dx = dx, dy = dy, dwFlags = 1 } } });
    internal static string TryPad()
    {
        using var v = new ViGEmClient(); var c = v.CreateXbox360Controller(); c.AutoSubmitReport = false; c.Connect();
        try
        {
            int slot = -1; for (int i = 0; i < 60 && slot < 0; i++) { Thread.Sleep(100); try { slot = c.UserIndex; } catch { } }
            if (slot < 0) return "connected, but Windows gave it no number"; c.SetAxisValue(Xbox360Axis.RightThumbX, 12345); c.SubmitReport(); Thread.Sleep(150);
            return "slot " + slot + ", right stick reads " + (XInputGetState((uint)slot, out var s) == 0 ? s.Rx : "nothing");
        }
        finally { c.Disconnect(); }
    }
    [StructLayout(LayoutKind.Sequential)] struct XS { public uint Packet; public ushort Buttons; public byte Lt, Rt; public short Lx, Ly, Rx, Ry; }
    [DllImport("xinput1_4.dll")] static extern uint XInputGetState(uint i, out XS s);
    static void Unplug(Hand h) { lock (h.L) { var c = h.Pad; h.Pad = null; if (c != null) try { c.Disconnect(); } catch { } } }

    static readonly Dictionary<string, ushort> Named = new() { ["enter"] = 0x0D, ["back"] = 8, ["tab"] = 9, ["esc"] = 0x1B, ["space"] = 0x20, ["up"] = 0x26, ["down"] = 0x28, ["left"] = 0x25, ["right"] = 0x27, ["del"] = 0x2E, ["home"] = 0x24, ["end"] = 0x23, ["pgup"] = 0x21, ["pgdn"] = 0x22, ["win"] = 0x5B, ["volup"] = 0xAF, ["voldown"] = 0xAE, ["mute"] = 0xAD, ["play"] = 0xB3, ["next"] = 0xB0, ["prev"] = 0xB1,
        ["f1"] = 0x70, ["f2"] = 0x71, ["f3"] = 0x72, ["f4"] = 0x73, ["f5"] = 0x74, ["f6"] = 0x75, ["f7"] = 0x76, ["f8"] = 0x77, ["f9"] = 0x78, ["f10"] = 0x79, ["f11"] = 0x7A, ["f12"] = 0x7B };
    /// <summary>Text, or one named key, with Ctrl, Alt, Shift or the Windows key held.</summary>
    public static void Keys(Phone p, JsonObject m)
    {
        if (!Settings.Now.PhonesControl) { Refused(p); return; } Hand? h; lock (_hands) _hands.TryGetValue(p, out h); if (h != null) Tell(h, p.S); var mods = new List<ushort>(); foreach (var x in m.Strings("with")) mods.Add(x switch { "ctrl" => 0x11, "alt" => 0x12, "shift" => 0x10, "win" => 0x5B, _ => 0 }); mods.RemoveAll(x => x == 0);
        for (int i = 0; i < Math.Min(m.Num("erase"), 200); i++) { Vk(8, true); Vk(8, false); }
        var t = m.Str("text"); if (t.Length > 5000) t = t[..5000]; ushort k = 0; if (m.Str("key") is { Length: > 0 } n && !Named.TryGetValue(n, out k)) return;
        if (mods.Count > 0 && t.Length == 1) { var v = VkKeyScanW(t[0]); if (v != -1) { k = (ushort)(v & 255); t = ""; } }
        foreach (var x in mods) Vk(x, true); try { if (k != 0) { Vk(k, true); Vk(k, false); } if (mods.Count == 0) foreach (var c in t) if (c == '\n') { Vk(0x0D, true); Vk(0x0D, false); } else { Uni(c, 4); Uni(c, 6); } } finally { mods.Reverse(); foreach (var x in mods) Vk(x, false); }
    }
    static void Uni(char c, uint f) => Send(new INPUT { type = 1, u = new() { ki = new() { wScan = c, dwFlags = f } } });
    static void Vk(ushort v, bool down)
    {
        ushort scan = (ushort)MapVirtualKey(v, 0); bool media = v >= 0xAD; uint f = (down ? 0u : 2u) | (scan != 0 && !media ? 8u : 0) | (v is >= 0x21 and <= 0x28 or 0x2D or 0x2E or 0x5B || media ? 1u : 0);
        Send(new INPUT { type = 1, u = new() { ki = new() { wVk = v, wScan = scan, dwFlags = f } } });
    }
    static void Send(INPUT i) { if (!Hands.Press(MemoryMarshal.AsBytes(new ReadOnlySpan<INPUT>(in i)))) SendInput(1, new[] { i }, Marshal.SizeOf<INPUT>()); }
    /// <summary>Tells the phone when Windows is ignoring it, and when that's over.</summary>
    static void Tell(Hand h, PhoneSession? s) { bool b = Hands.Blocked; if (h.Told == b) return; h.Told = b; s?.Send("guarded", ("on", b)); }
    [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public Un u; }
    [StructLayout(LayoutKind.Explicit)] struct Un { [FieldOffset(0)] public MOUSE mi; [FieldOffset(0)] public KEYB ki; }
    [StructLayout(LayoutKind.Sequential)] struct MOUSE { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] struct KEYB { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr extra; }
    [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] i, int size);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern short VkKeyScanW(char c);
}
