using System.Buffers.Binary;
using System.Text.Json.Nodes;
using LinkCore;
using LinkToSwitch.UI;

namespace LinkToSwitch;

/// <summary>A little store of sound that evens out a network's hiccups. One side puts in, the other takes out.</summary>
internal sealed class Ring
{
    readonly short[] _b; int _r, _n; bool _going; readonly int _start, _max; readonly object _l = new();
    /// <summary>start: samples to have before it begins. max: with more than this waiting the oldest goes, so it never lags behind.</summary>
    public Ring(int start, int max) { _start = start; _max = max; _b = new short[max * 4]; }
    public void Put(ReadOnlySpan<short> s) { lock (_l) { foreach (var v in s) { if (_n == _b.Length) { _r = (_r + 1) % _b.Length; _n--; } _b[(_r + _n++) % _b.Length] = v; } if (_n > _max) { int drop = (_n - (_start + s.Length)) & ~1; if (drop > 0) { _r = (_r + drop) % _b.Length; _n -= drop; } } if (_n >= _start) _going = true; } }
    /// <summary>Adds up to to.Length samples to what's in "to".</summary>
    public bool Mix(Span<int> to) { lock (_l) { if (!_going) return false; int k = Math.Min(_n, to.Length); for (int i = 0; i < k; i++) to[i] += _b[(_r + i) % _b.Length]; _r = (_r + k) % _b.Length; _n -= k; if (k < to.Length) _going = false; return k > 0; } }
    public void Clear() { lock (_l) { _n = 0; _going = false; } }
}

/// <summary>
/// The gaming sound: this PC's sound on a phone, and a voice chat between everyone who's linked and this PC's microphone.
/// One thread mixes every 5 milliseconds while anybody needs it; otherwise nothing runs.
/// </summary>
internal static class Sounds
{
    sealed class Ear { public Phone P = null!; public PhoneSession S = null!; public volatile bool Hear, Mic; public readonly Ring Voice = new(960 * 2, 960 * 6); public uint In, Out; public float Level; }
    static readonly List<Ear> _ears = new(); static readonly AutoResetEvent _wake = new(false); static Thread? _t; static volatile bool _again; public static string Trouble = ""; public static float PcLevel;
    const int N = 240 * 2; // 5 ms, left and right

    static List<Ear> All { get { lock (_ears) return _ears.ToList(); } }
    public static bool Hears(Phone p) => All.Any(e => e.P == p && e.Hear); public static bool Talks(Phone p) => All.Any(e => e.P == p && e.Mic);
    public static float Level(Phone p) => All.FirstOrDefault(e => e.P == p)?.Level ?? 0;
    public static bool InUse => Needed;
    static bool Needed => All.Any(e => e.Hear || e.Mic);
    public static bool InVoice => All.Any(e => e.Mic);

    public static void Came(Phone p)
    {
        var e = new Ear { P = p, S = p.S! }; lock (_ears) { _ears.RemoveAll(x => x.P == p); _ears.Add(e); }
        p.S!.FastPacket += d =>
        {
            if (d[0] != Fast.Mic || !e.Mic || d.Length < 7) return; uint q = BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(1)); if ((int)(q - e.In) <= 0 && e.In != 0) return; e.In = q;
            int n = Math.Min((d.Length - 5) / 2, 960); Span<short> s = stackalloc short[n * 2]; int top = 0; for (int i = 0; i < n; i++) { short v = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(5 + i * 2)); s[i * 2] = s[i * 2 + 1] = v; top = Math.Max(top, Math.Abs((int)v)); }
            e.Level = Math.Max(e.Level * 0.9f, top / 32768f); e.Voice.Put(s);
        };
        Tell(p);
    }
    public static void Gone(Phone p) { lock (_ears) _ears.RemoveAll(e => e.P == p); Again(); }

    /// <summary>The phone turned its microphone or listening on or off, or picked where the PC's sound goes.</summary>
    public static void Got(Phone p, JsonObject m)
    {
        if (m.Str("t") == "output") { if (Settings.Now.PhonesControl) Output(m.Str("id")); else Input_.Refused(p); return; }
        var e = All.FirstOrDefault(x => x.P == p); if (e == null) return; e.Hear = m.Flag("hear"); bool was = e.Mic; e.Mic = m.Flag("mic"); if (!e.Mic) { e.Voice.Clear(); e.Level = 0; e.In = 0; }
        if (was != e.Mic) Hub.Tell(p.Name + (e.Mic ? " joined the voice chat" : " left the voice chat")); Again();
    }
    /// <summary>Asks the phone to start or stop playing this PC's sound.</summary>
    public static void Listen(Phone p, bool on) => p.Send("hear", ("on", on));

    // ------------------------------------------------------------------ the choice of output

    static List<AudioApi.Device> _outs = new(), _mics = new(); static long _seen; static int _looking;
    public static List<AudioApi.Device> Outputs { get { Look(); return _outs; } } public static List<AudioApi.Device> Mics { get { Look(); return _mics; } }
    /// <summary>Asks Windows again every few seconds, in the background, while a screen shows the list.</summary>
    static void Look(bool now = false)
    {
        if (!now && Environment.TickCount64 - _seen < 2500 || Interlocked.Exchange(ref _looking, 1) == 1) return; _seen = Environment.TickCount64;
        Task.Run(() => { var o = AudioApi.Devices(true); var m = AudioApi.Devices(false); Program.Ui(() => { _looking = 0; bool other = !o.SequenceEqual(_outs) || !m.SequenceEqual(_mics); _outs = o; _mics = m; if (other) { foreach (var p in Hub.Phones) Tell(p); Hub.Touch(); } }); });
    }
    public static void Output(string id) { Task.Run(() => { bool ok = AudioApi.Devices(true).Any(d => d.Id == id) && AudioApi.SetDefault(id); Program.Ui(() => { if (!ok) Hub.Tell("Windows couldn't switch the output"); _looking = 0; Look(true); Again(); }); }); }
    static void Tell(Phone p) { if (!p.On) return; if (_outs.Count == 0) Look(); p.Send("outputs", ("list", new JsonArray(_outs.Select(d => (JsonNode)new JsonObject { ["id"] = d.Id, ["name"] = d.Name, ["on"] = d.IsDefault }).ToArray()))); }

    // ------------------------------------------------------------------ mixing

    /// <summary>Something about who hears what changed.</summary>
    public static void Again()
    {
        _again = true; if (Needed && _t == null) { _t = new Thread(Loop) { IsBackground = true, Name = "sound", Priority = ThreadPriority.Highest }; _t.Start(); }
        _wake.Set(); Hub.Touch();
    }
    [System.Runtime.InteropServices.DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms); [System.Runtime.InteropServices.DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);

    static void Loop()
    {
        while (true)
        {
            if (!Needed) { Trouble = ""; _wake.WaitOne(); continue; }
            _again = false; Wasapi? pc = null, mic = null, outp = null; var ears = All; bool hear = ears.Any(e => e.Hear), voice = ears.Any(e => e.Mic); string bad = ""; timeBeginPeriod(1);
            Wasapi? Open(Wasapi.Kind k, string id) { try { return new Wasapi(k, id); } catch (Exception e) { Program.Log("sound: " + e.Message); return null; } }
            try
            {
                if (hear) { pc = Open(Wasapi.Kind.AllButUs, "") ?? Open(Wasapi.Kind.AllSound, ""); if (pc == null) bad = "Windows doesn't share this PC's sound"; }
                if (voice) { outp = Open(Wasapi.Kind.Play, Settings.Now.TalkTo); if (outp == null) bad = "No sound output for the voices"; }
                if (Settings.Now.PcMic) { mic = Open(Wasapi.Kind.Listen, ""); if (mic == null) bad = "No microphone on this PC, or Windows blocks it"; }
                if (bad != Trouble) { Trouble = bad; Program.Ui(Hub.Touch); }
                Mix(ears, pc, mic, outp);
            }
            catch (InvalidOperationException e) { Program.Log("sound: " + e.Message); _wake.WaitOne(400); } // a device was unplugged: start over with what's there
            catch (Exception e) { Program.Log("sound: " + e); _wake.WaitOne(1000); }
            finally { pc?.Dispose(); mic?.Dispose(); outp?.Dispose(); timeEndPeriod(1); }
        }
    }

    static void Mix(List<Ear> ears, Wasapi? pc, Wasapi? mic, Wasapi? outp)
    {
        var fromPc = new Ring(N * 3, N * 12); var fromMic = new Ring(N * 3, N * 12); var b = new short[48000]; var sum = new int[N]; var game = new int[N]; var me = new int[N]; var voices = ears.Select(_ => new int[N]).ToArray(); var o = new short[N]; var packet = new byte[5 + N * 2];
        var w = System.Diagnostics.Stopwatch.StartNew(); long step = System.Diagnostics.Stopwatch.Frequency / 200, due = w.ElapsedTicks; int silent = 0; long shown = 0;
        while (!_again)
        {
            int n; if (pc != null && (n = pc.Read(b)) > 0) fromPc.Put(b.AsSpan(0, n)); if (mic != null && (n = mic.Read(b)) > 0) fromMic.Put(b.AsSpan(0, n));
            if (w.ElapsedTicks < due) { Thread.Sleep(1); continue; }
            due += step; if (w.ElapsedTicks - due > step * 20) due = w.ElapsedTicks; // the PC was asleep or busy: don't rush to catch up
            Array.Clear(game); Array.Clear(me); bool any = fromPc.Mix(game) | fromMic.Mix(me);
            for (int i = 0; i < ears.Count; i++) { Array.Clear(voices[i]); if (ears[i].Mic) any |= ears[i].Voice.Mix(voices[i]); }
            if (outp != null)
            {
                Array.Clear(sum); foreach (var v in voices) for (int i = 0; i < N; i++) sum[i] += v[i]; Out(sum, o); int wait = outp.Waiting();
                if (wait < 480) { outp.Write(new short[480 * 2 - wait * 2 > 0 ? 480 : 0]); } if (wait < 2400) outp.Write(o);
            }
            silent = any ? 0 : silent + 1; if (silent > 40 && silent % 40 != 0) continue; // nothing to hear: hardly any packets
            for (int k = 0; k < ears.Count; k++)
            {
                var e = ears[k]; if (!e.Hear && !e.Mic) continue; Array.Clear(sum);
                if (e.Hear) for (int i = 0; i < N; i++) sum[i] += game[i]; for (int i = 0; i < N; i++) sum[i] += me[i]; for (int j = 0; j < ears.Count; j++) if (j != k) { var v = voices[j]; for (int i = 0; i < N; i++) sum[i] += v[i]; }
                Out(sum, o); packet[0] = Fast.PcSound; BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(1), ++e.Out); System.Runtime.InteropServices.MemoryMarshal.AsBytes(o.AsSpan()).CopyTo(packet.AsSpan(5)); e.S.SendFast((byte[])packet.Clone());
            }
            if (Environment.TickCount64 - shown > 120) { shown = Environment.TickCount64; int top = 0; foreach (var v in me) top = Math.Max(top, Math.Abs(v)); PcLevel = Math.Max(PcLevel * 0.7f, top / 32768f); foreach (var e in ears) e.Level *= 0.85f; Program.Ui(Hub.Touch); }
        }
    }
    /// <summary>Loud sums bend instead of crackling.</summary>
    static void Out(int[] s, short[] o) { for (int i = 0; i < o.Length; i++) { int v = s[i]; if (v > 24000) v = 24000 + (int)(8767 * (1 - Math.Exp(-(v - 24000) / 8767.0))); else if (v < -24000) v = -24000 - (int)(8767 * (1 - Math.Exp((v + 24000) / 8767.0))); o[i] = (short)v; } }
}
