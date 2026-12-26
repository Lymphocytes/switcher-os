using SC2Switcher.Native;
using Nefarius.Utilities.DeviceManagement.PnP;

namespace SC2Switcher.Controller;

/// <summary>
/// One physical controller. Every kind reports its input as a <see cref="TritonState"/> (the Steam Controller's layout),
/// so the rest of the app works the same with any of them: buttons it doesn't have simply never press.
/// </summary>
internal interface IPad : IDisposable
{
    /// <summary>Unique key (a HID path, or "xinput:N").</summary>
    string Path { get; }
    /// <summary>"Steam Controller", "Xbox controller", "DualSense", ...</summary>
    string Kind { get; }
    string Connection { get; }
    bool WirelessConnected { get; }
    DateTime LastStateUtc { get; }
    int Battery { get; }
    bool Charging { get; }
    bool LizardSuppressed { get; set; }
    event Action<IPad, TritonState>? StateReceived;
    event Action<IPad>? Lost;
    void Start();
    void RestoreLizard();
    bool PowerOff();
    void Rumble(ushort left, ushort right);
    void Tick(byte side = 1, ushort onUs = 1500);
    Task PlayStartupChimeAsync(string? voiceClip = null);
}

/// <summary>Finds every supported controller and tells which device nodes to hide from other apps.</summary>
internal static class Pads
{
    public const ushort Sony = 0x054C, Nintendo = 0x057E;
    public static readonly ushort[] Ds4Pids = { 0x05C4, 0x09CC, 0x0BA0 };
    public static readonly ushort[] DualSensePids = { 0x0CE6, 0x0DF2 };
    public const ushort SwitchProPid = 0x2009;

    public static bool IsSony(ushort v, ushort p) => v == Sony && (Ds4Pids.Contains(p) || DualSensePids.Contains(p));
    public static bool IsSwitchPro(ushort v, ushort p) => v == Nintendo && p == SwitchProPid;
    /// <summary>XInput-compatible devices carry "&amp;IG_" in their HID path.</summary>
    public static bool IsXInputPath(string path) => path.Contains("&ig_", StringComparison.OrdinalIgnoreCase);
    public static bool IsGamepadUsage(Hid.Info i) => i.UsagePage == 1 && (i.Usage == 4 || i.Usage == 5);

    static readonly Dictionary<string, bool> _virtualCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// True for the virtual pads ViGEmBus makes (ours, or another app's). They must never be read as input
    /// (that would feed our own output back in) and never be hidden (games need to see them).
    /// </summary>
    public static bool IsVirtual(string hidPath)
    {
        lock (_virtualCache)
            if (_virtualCache.TryGetValue(hidPath, out var v)) return v;
        bool result = false;
        try
        {
            var id = SteamCutoff.InstanceIdFromPath(hidPath);
            PnPDevice? d = id != null ? PnPDevice.GetDeviceByInstanceId(id, DeviceLocationFlags.Normal) : null;
            for (int depth = 0; d != null && depth < 8; depth++)
            {
                var hw = d.GetProperty<string[]>(DevicePropertyKey.Device_HardwareIds);
                if (hw != null && hw.Any(h => h.Contains("ViGEmBus", StringComparison.OrdinalIgnoreCase))) { result = true; break; }
                d = d.Parent as PnPDevice;
            }
        }
        catch { }
        lock (_virtualCache) _virtualCache[hidPath] = result;
        return result;
    }

    /// <summary>
    /// Device instances to hide from other apps (Steam, games) while a mode is on: every supported non-Steam controller.
    /// XInput pads are hidden at both their HID node and their USB node, because XInput opens the USB one.
    /// </summary>
    /// <summary>
    /// Whether Xbox pads are also hidden at their USB node. Turned off by the engine if that hides the pad from
    /// this app's own XInput too (HidHide's authors say Xbox pads are the unreliable case).
    /// </summary>
    public static volatile bool HideXInputUsbNode = true;
    /// <summary>The USB nodes of present Xbox pads, as found by the last <see cref="HideIds"/>.</summary>
    public static List<string> LastXInputUsbIds = new();

    public static List<string> HideIds()
    {
        var usb = new List<string>();
        var ids = new List<string>();
        void Add(string? id) { if (id != null && !ids.Contains(id, StringComparer.OrdinalIgnoreCase)) ids.Add(id); }
        foreach (var i in Hid.Enumerate((v, p) => !TritonDevice.IsSteamController(v, p)))
        {
            bool known = IsSony(i.VendorId, i.ProductId) || IsSwitchPro(i.VendorId, i.ProductId);
            bool xin = IsXInputPath(i.Path);
            if (!known && !xin && !IsGamepadUsage(i)) continue;
            if (IsVirtual(i.Path)) continue;
            var id = SteamCutoff.InstanceIdFromPath(i.Path);
            Add(id);
            if (xin && id != null)
            {
                try
                {
                    // HID\VID_045E&PID_02EA&IG_00\... -> USB\VID_045E&PID_02EA&IG_00\... -> USB\VID_045E&PID_02EA\serial
                    var d = PnPDevice.GetDeviceByInstanceId(id, DeviceLocationFlags.Normal).Parent;
                    for (int k = 0; d != null && k < 2; k++, d = d.Parent)
                        if (d.InstanceId.StartsWith("USB\\", StringComparison.OrdinalIgnoreCase)) { usb.Add(d.InstanceId); if (HideXInputUsbNode) Add(d.InstanceId); }
                }
                catch { }
            }
        }
        LastXInputUsbIds = usb;
        return ids;
    }

    /// <summary>Opens the non-Steam controllers that aren't open yet. XInput pads are handled by <see cref="XInputPads"/>.</summary>
    public static List<IPad> OpenNew(Func<string, bool> alreadyOpen)
    {
        var list = new List<IPad>();
        foreach (var i in Hid.Enumerate((v, p) => !TritonDevice.IsSteamController(v, p)))
        {
            if (alreadyOpen(i.Path) || IsXInputPath(i.Path)) continue;
            bool sony = IsSony(i.VendorId, i.ProductId), sw = IsSwitchPro(i.VendorId, i.ProductId);
            if (!sony && !sw && !IsGamepadUsage(i)) continue;
            if (sony && i.UsagePage != 1) continue;   // the Sony pads' gamepad collection
            if (IsVirtual(i.Path)) continue;
            try
            {
                IPad pad = sony ? new SonyPad(i) : sw ? new SwitchProPad(i) : new GenericHidPad(i);
                list.Add(pad);
            }
            catch (Exception e) { Program.Trace("pad open failed " + i.VendorId.ToString("X4") + ":" + i.ProductId.ToString("X4") + " " + e.Message); }
        }
        return list;
    }
}

/// <summary>
/// Shared plumbing for controllers read over HID: a reader thread, connection state and the Home / ••• chords
/// for pads without those buttons.
/// </summary>
internal abstract class HidPadBase : IPad
{
    protected readonly Hid.Device Dev;
    readonly Thread _thread;
    protected volatile bool Stopped;
    public string Path => Dev.Info.Path;
    public abstract string Kind { get; }
    public virtual string Connection => Dev.Info.Path.Contains("{00001124-0000-1000-8000-00805f9b34fb}", StringComparison.OrdinalIgnoreCase)
        || Dev.Info.Path.Contains("bth", StringComparison.OrdinalIgnoreCase) ? "Bluetooth" : "USB";
    public bool IsBluetooth => Connection == "Bluetooth";
    public bool WirelessConnected => true;
    public DateTime LastStateUtc { get; protected set; }
    public int Battery { get; protected set; } = -1;
    public bool Charging { get; protected set; }
    public bool LizardSuppressed { get; set; } = true;
    public event Action<IPad, TritonState>? StateReceived;
    public event Action<IPad>? Lost;

    protected HidPadBase(Hid.Info info)
    {
        Dev = new Hid.Device(info);
        _thread = new Thread(ReadLoop) { IsBackground = true, Name = "pad reader", Priority = ThreadPriority.AboveNormal };
    }

    public void Start() => _thread.Start();
    protected virtual void Init() { }
    protected abstract bool Parse(ReadOnlySpan<byte> report, out TritonState s);

    void ReadLoop()
    {
        var buf = new byte[Math.Max(Dev.Info.InputLength, 128)];
        try
        {
            Init();
            while (!Stopped)
            {
                int n = Dev.Read(buf, 500);
                if (n <= 0) continue;
                if (Parse(buf.AsSpan(0, n), out var s))
                {
                    LastStateUtc = DateTime.UtcNow;
                    StateReceived?.Invoke(this, Chords.Apply(s, ref _chord));
                }
            }
        }
        catch (Exception) { }
        if (!Stopped) Lost?.Invoke(this);
    }
    Chords.State _chord;

    public void RestoreLizard() { }
    public virtual bool PowerOff() => false;
    public virtual void Rumble(ushort left, ushort right) { }
    public virtual void Tick(byte side = 1, ushort onUs = 1500) { }
    /// <summary>The Steam Controller plays a chime through its haptics; other pads just buzz twice.</summary>
    public virtual Task PlayStartupChimeAsync(string? voiceClip = null) => Chords.BuzzTwice(this);

    public void Dispose() { Stopped = true; Dev.Dispose(); }

    protected static short Axis8(byte v, bool invert = false)
    {
        int x = (v - 128) * 258;
        if (invert) x = -x;
        return (short)Math.Clamp(x, -32767, 32767);
    }
    protected static TritonButtons Hat(int h) => h switch
    {
        0 => TritonButtons.DpadUp,
        1 => TritonButtons.DpadUp | TritonButtons.DpadRight,
        2 => TritonButtons.DpadRight,
        3 => TritonButtons.DpadRight | TritonButtons.DpadDown,
        4 => TritonButtons.DpadDown,
        5 => TritonButtons.DpadDown | TritonButtons.DpadLeft,
        6 => TritonButtons.DpadLeft,
        7 => TritonButtons.DpadLeft | TritonButtons.DpadUp,
        _ => TritonButtons.None,
    };
}

/// <summary>
/// Button chords for controllers that lack a button the app needs:
/// View + Menu together = ••• (or Home, on pads with no Home button). The two buttons themselves are held back while chorded.
/// </summary>
internal static class Chords
{
    public struct State { public bool Active; }
    /// <summary>Set by a pad that has no Home button: the chord then means Home.</summary>
    public const TritonButtons NoHomeFlag = TritonButtons.RightGripTouch;   // never sent by non-Steam pads; used as a marker

    public static TritonState Apply(TritonState s, ref State st)
    {
        bool noHome = (s.Buttons & NoHomeFlag) != 0;
        s.Buttons &= ~NoHomeFlag;
        bool both = s.Has(TritonButtons.Back) && s.Has(TritonButtons.Start);
        if (both) st.Active = true;
        if (st.Active)
        {
            if (!s.Has(TritonButtons.Back) && !s.Has(TritonButtons.Start)) st.Active = false;
            s.Buttons &= ~(TritonButtons.Back | TritonButtons.Start);
            if (both) s.Buttons |= noHome ? TritonButtons.Steam : TritonButtons.QAM;
        }
        return s;
    }

    public static async Task BuzzTwice(IPad p)
    {
        try
        {
            for (int i = 0; i < 2; i++)
            {
                p.Rumble(20000, 30000); await Task.Delay(120);
                p.Rumble(0, 0); await Task.Delay(120);
            }
        }
        catch { }
    }
}
