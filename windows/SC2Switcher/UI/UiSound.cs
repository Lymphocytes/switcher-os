using System.Media;

namespace SC2Switcher.UI;

/// <summary>
/// Soft console-style navigation sounds, synthesized at startup (no sound files from anyone else).
/// Move = short soft tick, Select = rising two-note blip, Back = falling blip.
/// </summary>
internal static class UiSound
{
    public static bool Enabled = true;
    public static double Volume = 0.35;

    static readonly Lazy<SoundPlayer> _move = new(() => Make(new[] { (1350.0, 0.028) }, 0.55));
    static readonly Lazy<SoundPlayer> _select = new(() => Make(new[] { (880.0, 0.045), (1320.0, 0.07) }, 0.8));
    static readonly Lazy<SoundPlayer> _back = new(() => Make(new[] { (990.0, 0.045), (660.0, 0.07) }, 0.7));
    static readonly Lazy<SoundPlayer> _open = new(() => Make(new[] { (660.0, 0.05), (990.0, 0.05), (1320.0, 0.08) }, 0.7));
    static long _lastMove;

    /// <summary>A layout asked for it, so it sounds even with the menus' sounds off.</summary>
    public static void Beep() { bool was = Enabled; Enabled = true; try { Play(_select); } finally { Enabled = was; } }

    public static void Move()
    {
        long now = Environment.TickCount64;
        if (now - _lastMove < 45) return; // fast key repeat: don't machine-gun
        _lastMove = now;
        Play(_move);
    }
    public static void Select() => Play(_select);
    public static void Back() => Play(_back);
    public static void Open() => Play(_open);

    /// <summary>A layout with sounds of its own: true when it takes care of this press itself.</summary>
    public static Func<bool>? Own;

    public static void ForKey(NavKey k)
    {
        if (Own?.Invoke() == true) return;
        switch (k)
        {
            case NavKey.A: Select(); break;
            case NavKey.B: Back(); break;
            case NavKey.Up: case NavKey.Down: case NavKey.Left: case NavKey.Right: case NavKey.LB: case NavKey.RB: Move(); break;
            default: Select(); break;
        }
    }

    static void Play(Lazy<SoundPlayer> p)
    {
        if (!Enabled || Volume <= 0) return;
        try { p.Value.Play(); } catch { }
    }

    /// <summary>Builds a tiny 16-bit mono WAV from a few notes, each with a soft attack and exponential decay.</summary>
    static SoundPlayer Make((double freq, double secs)[] notes, double gain)
    {
        const int rate = 44100;
        var samples = new List<short>();
        foreach (var (freq, secs) in notes)
        {
            int n = (int)(rate * secs);
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)rate;
                double env = Math.Min(1, i / (rate * 0.004)) * Math.Exp(-t / (secs * 0.35));
                // sine plus a little octave for a glassy, rounded tone
                double v = Math.Sin(2 * Math.PI * freq * t) * 0.8 + Math.Sin(4 * Math.PI * freq * t) * 0.2;
                samples.Add((short)(v * env * gain * Volume * short.MaxValue));
            }
        }
        for (int i = 0; i < rate * 0.01; i++) samples.Add(0);
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        int bytes = samples.Count * 2;
        w.Write("RIFF"u8.ToArray()); w.Write(36 + bytes); w.Write("WAVE"u8.ToArray());
        w.Write("fmt "u8.ToArray()); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8.ToArray()); w.Write(bytes);
        foreach (var s in samples) w.Write(s);
        ms.Position = 0;
        var p = new SoundPlayer(ms);
        p.Load();
        return p;
    }
}
