using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SC2Switcher.Controller;

/// <summary>
/// Plays a voice clip through the controller's haptic actuators (they work as tiny speakers).
/// Stream protocol from the community reverse-engineering notes (iczero/steam-controller-stuff):
///   0x86 [op=2 setup][target][mode]   configure stream (mode 0 = 8 kHz signed 16-bit)
///   0x89 [len][target][pcm...]        push samples (length-prefixed form of 0x87, safe with Windows' fixed-size reports)
///   0x86 [op=1 cancel][target]        stop
/// Targets: 0 = left internal, 4 = right internal, 2 = both internal.
/// </summary>
public static class HapticAudio
{
    public const int SampleRate = 8000;

    /// <summary>Loads a WAV file (PCM 8/16/24/32-bit or float, any rate, any channels) as 8 kHz mono, normalized.</summary>
    public static short[]? LoadWav(string path)
    {
        try
        {
            var d = File.ReadAllBytes(path);
            if (d.Length < 44 || BinaryPrimitives.ReadUInt32BigEndian(d) != 0x52494646 /*RIFF*/) return null;
            int pos = 12, channels = 0, rate = 0, bits = 0, fmt = 0;
            ReadOnlySpan<byte> data = default;
            while (pos + 8 <= d.Length)
            {
                uint id = BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(pos));
                int size = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(pos + 4));
                int body = pos + 8;
                size = Math.Min(size, d.Length - body);
                if (id == 0x666D7420 /*fmt */)
                {
                    fmt = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(body));
                    channels = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(body + 2));
                    rate = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(body + 4));
                    bits = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(body + 14));
                    if (fmt == 0xFFFE && size >= 26) fmt = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(body + 24));
                }
                else if (id == 0x64617461 /*data*/) data = d.AsSpan(body, size);
                pos = body + size + (size & 1);
            }
            if (channels <= 0 || rate <= 0 || data.IsEmpty) return null;
            int bps = bits / 8, frame = bps * channels, frames = data.Length / frame;
            var mono = new float[frames];
            for (int i = 0; i < frames; i++)
            {
                float sum = 0;
                for (int c = 0; c < channels; c++)
                {
                    var s = data.Slice(i * frame + c * bps, bps);
                    sum += (fmt, bits) switch
                    {
                        (3, 32) => BinaryPrimitives.ReadSingleLittleEndian(s),
                        (_, 8) => (s[0] - 128) / 128f,
                        (_, 16) => BinaryPrimitives.ReadInt16LittleEndian(s) / 32768f,
                        (_, 24) => ((s[0] | s[1] << 8 | (sbyte)s[2] << 16)) / 8388608f,
                        (_, 32) => BinaryPrimitives.ReadInt32LittleEndian(s) / 2147483648f,
                        _ => 0,
                    };
                }
                mono[i] = sum / channels;
            }
            // Resample (linear) to 8 kHz, with a crude low-pass by averaging when downsampling.
            int outLen = (int)((long)frames * SampleRate / rate);
            var res = new float[outLen];
            double step = (double)rate / SampleRate;
            for (int i = 0; i < outLen; i++)
            {
                double src = i * step;
                int a = (int)src, span = Math.Max(1, (int)step);
                float acc = 0; int n = 0;
                for (int k = 0; k < span && a + k < frames; k++, n++) acc += mono[a + k];
                res[i] = n > 0 ? acc / n : 0;
            }
            float peak = res.Length == 0 ? 0 : res.Max(Math.Abs);
            float gain = peak > 1e-4 ? 0.95f / peak : 1;
            return res.Select(v => (short)Math.Clamp(v * gain * 32767, -32768, 32767)).ToArray();
        }
        catch { return null; }
    }

    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);

    /// <summary>Streams 8 kHz mono samples to both internal actuators, paced in real time.</summary>
    public static void Play(Func<byte[], bool> write, short[] samples)
    {
        const int chunkBytes = 60; // 30 samples = 3.75 ms per report, fits a 64-byte report with header
        timeBeginPeriod(1);
        try
        {
            write(new byte[] { 0x86, 0x02, 0x02, 0x00 });
            Thread.Sleep(120);
            var pcm = new byte[samples.Length * 2];
            for (int i = 0; i < samples.Length; i++) BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(i * 2), samples[i]);

            var sw = Stopwatch.StartNew();
            const double bytesPerMs = SampleRate * 2 / 1000.0; // 16 bytes per ms per actuator
            int sent = 0;
            double lead = 40 * bytesPerMs;                     // keep ~40 ms buffered on the controller
            while (sent < pcm.Length)
            {
                if (sent > sw.Elapsed.TotalMilliseconds * bytesPerMs + lead) { Thread.Sleep(1); continue; }
                int n = Math.Min(chunkBytes, pcm.Length - sent);
                foreach (byte target in new byte[] { 0, 4 })
                {
                    var r = new byte[3 + n];
                    r[0] = 0x89; r[1] = (byte)n; r[2] = target;
                    Buffer.BlockCopy(pcm, sent, r, 3, n);
                    write(r);
                }
                sent += n;
            }
            Thread.Sleep(80);
        }
        finally
        {
            write(new byte[] { 0x86, 0x01, 0x02 });
            timeEndPeriod(1);
        }
    }
}
