namespace SC2Switcher.Shell.Perf;

/// <summary>When one game window put its last frames on screen, and what that says about how smoothly it runs. Times in seconds.</summary>
public sealed class FrameTimes
{
    const int Keep = 2048;
    readonly double[] _at = new double[Keep];
    int _n; long _count;

    public double Last { get; private set; } = double.NegativeInfinity;

    public void Add(double at)
    {
        if (at <= Last) return; // events from two processor cores can arrive slightly out of order
        lock (_at) { _at[(int)(_count++ % Keep)] = at; _n = Math.Min(_n + 1, Keep); Last = at; }
    }

    /// <summary>Frames kept from the second before the last one.</summary>
    public int Recent { get { lock (_at) { int n = 0; while (n < _n && At(n) > Last - 1) n++; return n; } } }

    double At(int back) => _at[(int)((_count - 1 - back) % Keep)];

    /// <summary>Frames a second over the last second that had frames; 0 when the picture has stood still for 3 seconds.</summary>
    public double Fps(double now)
    {
        lock (_at)
        {
            if (_n < 2 || now - Last > 3) return 0;
            int n = 1; while (n < _n && At(n) >= Last - 1) n++;
            if (n == 1) n = 2; // slower than one a second
            return (n - 1) / (Last - At(n - 1));
        }
    }

    /// <summary>The rate that 99 of 100 frames of the last half minute kept up; 0 until there are enough of them.</summary>
    public double Low(double now)
    {
        double[] d;
        lock (_at)
        {
            if (now - Last > 3) return 0;
            var l = new List<double>(_n);
            for (int i = 0; i + 1 < _n && At(i) > Last - 30; i++) l.Add(At(i) - At(i + 1));
            if (l.Count < 100) return 0;
            d = l.ToArray();
        }
        Array.Sort(d);
        return 1 / d[Math.Min(d.Length - 1, (int)Math.Ceiling(d.Length * 0.99) - 1)];
    }

    /// <summary>How long the last frames took, oldest first, in milliseconds.</summary>
    public float[] Graph(int frames)
    {
        lock (_at)
        {
            int n = Math.Max(0, Math.Min(frames, _n - 1)); var r = new float[n];
            for (int i = 0; i < n; i++) r[n - 1 - i] = (float)((At(i) - At(i + 1)) * 1000);
            return r;
        }
    }
}
