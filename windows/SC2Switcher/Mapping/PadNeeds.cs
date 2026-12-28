using SC2Switcher.Controller;

namespace SC2Switcher.Mapping;

/// <summary>What one kind of controller itself needs, whatever the layout or profile. As it is here, nothing changes.</summary>
public sealed class PadNeeds
{
    /// <summary>Your own name for it.</summary>
    public string? Name { get; set; }
    /// <summary>Dead zones for worn sticks, for the parts of a layout that are set to the controller's own.</summary>
    public double LeftDead { get; set; } = 5;
    public double RightDead { get; set; } = 5;
    /// <summary>A trackpad does nothing while the stick beside it is in use.</summary>
    public bool LeftLock { get; set; }
    public bool RightLock { get; set; }
    /// <summary>How hard a trackpad counts as pressed, in percent of what it reports.</summary>
    public double LeftPress { get; set; } = 100;
    public double RightPress { get; set; } = 100;
    /// <summary>What the gyro says while the controller lies still.</summary>
    public double GyroX { get; set; }
    public double GyroY { get; set; }
    public double GyroZ { get; set; }
    /// <summary>Measure that again each time it lies still.</summary>
    public bool GyroByItself { get; set; }
    public double Rumble { get; set; } = 100;
    public bool Ticks { get; set; } = true;
    /// <summary>A and B, and X and Y, change places everywhere.</summary>
    public bool Nintendo { get; set; }
    /// <summary>"rrggbb", for a controller with a light. Null: the colour it always has.</summary>
    public string? Light { get; set; }
    /// <summary>Turn it off after this many minutes without a press. 0: never, or when the controller itself does.</summary>
    public int IdleMinutes { get; set; }

    /// <summary>What it reports, put right.</summary>
    public void Apply(ref TritonState s)
    {
        if (Nintendo)
        {
            const TritonButtons abxy = TritonButtons.A | TritonButtons.B | TritonButtons.X | TritonButtons.Y; var b = s.Buttons & ~abxy;
            if (s.Has(TritonButtons.A)) b |= TritonButtons.B; if (s.Has(TritonButtons.B)) b |= TritonButtons.A; if (s.Has(TritonButtons.X)) b |= TritonButtons.Y; if (s.Has(TritonButtons.Y)) b |= TritonButtons.X;
            s.Buttons = b;
        }
        if (s.HasImu && (GyroX != 0 || GyroY != 0 || GyroZ != 0)) { s.GyroX = Less(s.GyroX, GyroX); s.GyroY = Less(s.GyroY, GyroY); s.GyroZ = Less(s.GyroZ, GyroZ); }
    }
    static short Less(short v, double by) => (short)Math.Clamp(Math.Round(v - by), short.MinValue, short.MaxValue);

    /// <summary>
    /// The axes a layout counts in: x to the right, y to the front edge, z out of the face, and turns the way a right hand curls. PlayStation and
    /// Switch controllers report theirs differently (as SDL has them).
    /// </summary>
    internal static void Upright(IPad? pad, ref TritonState s)
    {
        static short Neg(short v) => v == short.MinValue ? short.MaxValue : (short)-v;
        if (pad is SonyPad) { s.GyroZ = Neg(s.GyroZ); s.GyroY = Neg(s.GyroY); (s.AccelY, s.AccelZ) = (Neg(s.AccelZ), s.AccelY); }
        else if (pad is SwitchProPad) { s.GyroX = Neg(s.GyroX); (s.AccelX, s.AccelY) = (Neg(s.AccelY), s.AccelX); }
    }
}

/// <summary>Finds what a gyro says at rest: the middle of a stretch in which it hardly changes.</summary>
public sealed class GyroRest
{
    const int Many = 200; const double Quiet = 60; // raw: less than four degrees a second between the ends
    readonly double[] _sum = new double[3], _low = new double[3], _high = new double[3]; int _n;
    /// <summary>0 to 1, for a bar.</summary>
    public double Done => (double)_n / Many;
    public void Reset() => _n = 0;

    /// <summary>True once it has lain still long enough; rest is then what it says. raw is before any correction.</summary>
    public bool Step(in TritonState raw, out (double X, double Y, double Z) rest)
    {
        rest = default; if (!raw.HasImu) { _n = 0; return false; }
        Span<double> v = stackalloc double[] { raw.GyroX, raw.GyroY, raw.GyroZ };
        // A gyro at rest is off by a few degrees a second at most. More than that is a hand turning it evenly.
        for (int i = 0; i < 3; i++) if (Math.Abs(v[i]) > 250) { _n = 0; return false; }
        for (int i = 0; i < 3; i++)
        {
            if (_n == 0) { _sum[i] = 0; _low[i] = _high[i] = v[i]; }
            _sum[i] += v[i]; _low[i] = Math.Min(_low[i], v[i]); _high[i] = Math.Max(_high[i], v[i]);
        }
        for (int i = 0; i < 3; i++) if (_high[i] - _low[i] > Quiet) { _n = 0; return false; }
        if (++_n < Many) return false;
        rest = (_sum[0] / _n, _sum[1] / _n, _sum[2] / _n); _n = 0; return true;
    }
}
