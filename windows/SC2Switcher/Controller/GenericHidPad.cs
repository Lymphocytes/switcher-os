using SC2Switcher.Native;

namespace SC2Switcher.Controller;

/// <summary>
/// Any other HID gamepad or joystick, read through Windows' own report parser (HidP) and translated into the
/// Steam Controller's layout like every other pad. With a button setup saved for its model (Controller layout > Settings >
/// App > Set up a controller) that setup is used. Without one, the most common order: 1 A, 2 B, 3 X, 4 Y, 5 LB, 6 RB,
/// 7 LT, 8 RT, 9 View, 10 Menu, 11 L3, 12 R3, 13 Home. Left stick = X/Y, right stick = Z/Rz (or Rx/Ry), hat = D-pad.
/// Until a 13th button is seen, View + Menu together is Home.
/// </summary>
internal sealed class GenericHidPad : HidPadBase
{
    /// <summary>The saved button setup for a model ("VVVV:PPPP"), or null.</summary>
    public static Func<string, Dictionary<string, string>?>? MapFor;

    readonly IntPtr _pp;
    readonly Dictionary<ushort, (int min, int max)> _axes = new();
    readonly ushort[] _usages = new ushort[64];
    bool _hasHome;   // becomes true the first time a 13th button is pressed
    readonly ushort _rx, _ry;
    public string ModelKey { get; }
    public string Name { get; }

    /// <summary>What the pad sends, before any translation: for the button setup screen.</summary>
    public sealed record Raw(HashSet<ushort> Buttons, Dictionary<ushort, double> Axes, int Hat);
    volatile Raw? _raw;
    public Raw? LastRaw => _raw;

    public GenericHidPad(Hid.Info i) : base(i)
    {
        ModelKey = $"{i.VendorId:X4}:{i.ProductId:X4}";
        Name = "Controller " + ModelKey;
        _pp = Dev.Preparsed;
        if (_pp == IntPtr.Zero) throw new InvalidOperationException("no report descriptor");
        var caps = Hid.GetCaps(_pp);
        ushort n = caps.NumberInputValueCaps;
        var vc = new Hid.ValueCaps[Math.Max((int)n, 1)];
        if (n > 0 && Hid.HidP_GetValueCaps(Hid.HidP_Input, vc, ref n, _pp) == Hid.HIDP_OK)
            for (int k = 0; k < n; k++)
                if (vc[k].UsagePage == 1)
                {
                    int lo = vc[k].UsageMin, hi = vc[k].IsRange != 0 ? vc[k].UsageMax : vc[k].UsageMin;
                    for (int u = lo; u <= hi; u++)
                    {
                        int min = vc[k].LogicalMin, max = vc[k].LogicalMax;
                        // Unsigned fields can come back with a negative max; fix that from the bit size.
                        if (max < min && vc[k].BitSize < 32) { min = 0; max = (1 << vc[k].BitSize) - 1; }
                        _axes[(ushort)u] = (min, max);
                    }
                }
        if (_axes.ContainsKey(0x32) && _axes.ContainsKey(0x35)) { _rx = 0x32; _ry = 0x35; } else { _rx = 0x33; _ry = 0x34; }
    }

    public override string Kind => "Controller";
    public override Task PlayStartupChimeAsync(string? voiceClip = null) => Task.CompletedTask;

    static readonly (string name, TritonButtons b)[] Targets =
    {
        ("A", TritonButtons.A), ("B", TritonButtons.B), ("X", TritonButtons.X), ("Y", TritonButtons.Y),
        ("LB", TritonButtons.LB), ("RB", TritonButtons.RB), ("Back", TritonButtons.Back), ("Start", TritonButtons.Start),
        ("L3", TritonButtons.L3), ("R3", TritonButtons.R3), ("Home", TritonButtons.Steam),
        ("Up", TritonButtons.DpadUp), ("Down", TritonButtons.DpadDown), ("Left", TritonButtons.DpadLeft), ("Right", TritonButtons.DpadRight),
    };

    protected override bool Parse(ReadOnlySpan<byte> r, out TritonState s)
    {
        s = default;
        var report = r.ToArray();
        // Raw input first.
        var pressed = new HashSet<ushort>();
        uint len = (uint)_usages.Length;
        if (Hid.HidP_GetUsages(Hid.HidP_Input, 9, 0, _usages, ref len, _pp, report, (uint)report.Length) == Hid.HIDP_OK)
            for (int k = 0; k < len; k++) pressed.Add(_usages[k]);
        var axes = new Dictionary<ushort, double>();
        foreach (var (u, range) in _axes)
        {
            if (u == 0x39 || range.max <= range.min) continue;
            if (Hid.HidP_GetUsageValue(Hid.HidP_Input, 1, 0, u, out uint v, _pp, report, (uint)report.Length) != Hid.HIDP_OK) continue;
            axes[u] = ((int)v - range.min) / (double)(range.max - range.min) * 2 - 1;
        }
        int hatDir = -1;   // 0 up, 1 up-right ... 7 up-left
        if (_axes.TryGetValue(0x39, out var hat) && Hid.HidP_GetUsageValue(Hid.HidP_Input, 1, 0, 0x39, out uint hv, _pp, report, (uint)report.Length) == Hid.HIDP_OK)
        {
            int h = (int)hv - hat.min, steps = hat.max - hat.min + 1;
            if (h >= 0 && h < steps) hatDir = steps == 4 ? h * 2 : h;
        }
        _raw = new Raw(pressed, axes, hatDir);

        TritonButtons b = 0;
        var map = MapFor?.Invoke(ModelKey);
        // Dead zones and stick ranges from a controller fix ("dz.LS", "range.LX"), with or without its own buttons.
        double Opt(string k, double def, double min, double max) =>
            map != null && map.TryGetValue(k, out var t) && double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) && d >= min && d <= max ? d : def;
        double dzL = Opt("dz.LS", 0.05, 0, 0.4), dzR = Opt("dz.RS", 0.05, 0, 0.4), dzLT = Opt("dz.LT", 0, 0, 0.4), dzRT = Opt("dz.RT", 0, 0, 0.4);
        double rLX = Opt("range.LX", 1, 0.3, 1), rLY = Opt("range.LY", 1, 0.3, 1), rRX = Opt("range.RX", 1, 0.3, 1), rRY = Opt("range.RY", 1, 0.3, 1);
        static double Trig(double v, double dz) => v <= dz ? 0 : (v - dz) / (1 - dz);
        if (map != null && map.Keys.Any(k => !k.Contains('.')))
        {
            foreach (var (name, tb) in Targets)
                if (map.TryGetValue(name, out var src) && Amount(src, pressed, axes, hatDir) > 0.5) b |= tb;
            double lt = map.TryGetValue("LT", out var l) ? Amount(l, pressed, axes, hatDir) : 0;
            double rt = map.TryGetValue("RT", out var rr) ? Amount(rr, pressed, axes, hatDir) : 0;
            lt = Trig(lt, dzLT); rt = Trig(rt, dzRT);
            s.LeftTrigger = (int)(lt * 32767); s.RightTrigger = (int)(rt * 32767);
            if (lt > 0.9) b |= TritonButtons.LeftTriggerClick;
            if (rt > 0.9) b |= TritonButtons.RightTriggerClick;
            s.LeftX = Stick(map, "LX", axes, dzL, rLX); s.LeftY = Stick(map, "LY", axes, dzL, rLY);
            s.RightX = Stick(map, "RX", axes, dzR, rRX); s.RightY = Stick(map, "RY", axes, dzR, rRY);
            if (!map.ContainsKey("Home")) b |= Chords.NoHomeFlag;
            s.Buttons = b;
            return true;
        }

        foreach (var u in pressed)
            b |= u switch
            {
                1 => TritonButtons.A, 2 => TritonButtons.B, 3 => TritonButtons.X, 4 => TritonButtons.Y,
                5 => TritonButtons.LB, 6 => TritonButtons.RB,
                7 => TritonButtons.LeftTriggerClick, 8 => TritonButtons.RightTriggerClick,
                9 => TritonButtons.Back, 10 => TritonButtons.Start, 11 => TritonButtons.L3, 12 => TritonButtons.R3,
                13 => TritonButtons.Steam, 14 => TritonButtons.QAM,
                _ => TritonButtons.None,
            };
        if ((b & TritonButtons.Steam) != 0) _hasHome = true;
        if ((b & TritonButtons.LeftTriggerClick) != 0) s.LeftTrigger = 32767;
        if ((b & TritonButtons.RightTriggerClick) != 0) s.RightTrigger = 32767;
        s.LeftX = Axis(axes, 0x30, false, dzL, rLX); s.LeftY = Axis(axes, 0x31, true, dzL, rLY);
        s.RightX = Axis(axes, _rx, false, dzR, rRX); s.RightY = Axis(axes, _ry, true, dzR, rRY);
        if (hatDir >= 0) b |= Hat(hatDir);
        if (!_hasHome) b |= Chords.NoHomeFlag;
        s.Buttons = b;
        return true;
    }

    static short Axis(Dictionary<ushort, double> axes, ushort usage, bool invert, double dz = 0.04, double range = 1)
    {
        if (!axes.TryGetValue(usage, out var t)) return 0;
        if (invert) t = -t;
        return Shape(t, dz, range);
    }

    /// <summary>Dead zone at rest (the rest of the travel stretched to fill), then the range: full deflection at that much travel.</summary>
    static short Shape(double t, double dz, double range)
    {
        double a = Math.Abs(t);
        if (a < dz) return 0;
        double v = (a - dz) / (range - dz <= 0.01 ? 0.01 : range - dz);
        return (short)Math.Clamp(Math.Sign(t) * Math.Min(1, v) * 32767, -32767, 32767);
    }

    /// <summary>Stick axis from a setup entry "a48+" (+: the raw value grows when pushed right/up).</summary>
    static short Stick(Dictionary<string, string> map, string key, Dictionary<ushort, double> axes, double dz, double range)
    {
        if (!map.TryGetValue(key, out var src) || !ParseAxis(src, out ushort u, out int sign, out _)) return 0;
        if (!axes.TryGetValue(u, out var t)) return 0;
        return Shape(t * sign, dz, range);
    }

    /// <summary>How far a setup source is pressed, 0..1.</summary>
    static double Amount(string src, HashSet<ushort> pressed, Dictionary<ushort, double> axes, int hat)
    {
        if (src.Length < 2) return 0;
        switch (src[0])
        {
            case 'b': return ushort.TryParse(src[1..], out var u) && pressed.Contains(u) ? 1 : 0;
            case 'h':
                if (hat < 0 || !int.TryParse(src[1..], out var d)) return 0;
                int diff = Math.Abs(hat - d) % 8; if (diff > 4) diff = 8 - diff;
                return diff <= 1 ? 1 : 0;   // diagonals count for both directions
            case 'a':
                if (!ParseAxis(src, out var au, out int sign, out double rest) || !axes.TryGetValue(au, out var v)) return 0;
                double from = rest * sign, to = 1;
                return to - from < 0.1 ? 0 : Math.Clamp((v * sign - from) / (to - from), 0, 1);
        }
        return 0;
    }

    /// <summary>"a48+", "a50-@1.00" → usage 48, sign, resting value.</summary>
    internal static bool ParseAxis(string src, out ushort usage, out int sign, out double rest)
    {
        usage = 0; sign = 1; rest = 0;
        if (src.Length < 3 || src[0] != 'a') return false;
        int at = src.IndexOf('@');
        var head = at < 0 ? src[1..] : src[1..at];
        if (head.Length < 2) return false;
        sign = head[^1] == '-' ? -1 : 1;
        if (at >= 0 && !double.TryParse(src[(at + 1)..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out rest)) return false;
        return ushort.TryParse(head[..^1], out usage);
    }
}
