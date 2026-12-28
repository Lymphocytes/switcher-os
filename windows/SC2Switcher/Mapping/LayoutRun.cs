using SC2Switcher.Controller;
using SC2Switcher.Output;

namespace SC2Switcher.Mapping;

/// <summary>An on-screen menu as it should look right now. Picked: which item, -2 for the one in the middle, -1 for none.</summary>
public sealed record MenuLook(string Source, VirtualMenu Menu, int Picked);

/// <summary>What a layout makes of one report of the controller.</summary>
public sealed class LayoutFrame
{
    public GamepadFrame Pad;
    public int Dx, Dy, Scroll;
    /// <summary>Keys and mouse buttons that should be down.</summary>
    public readonly HashSet<string> Keys = new();
    /// <summary>The switcher's own commands that were just pressed.</summary>
    public readonly List<string> Do = new();
    /// <summary>Where the mouse should be, in shares of the screen.</summary>
    public (double X, double Y)? Point;
    /// <summary>Remember where the mouse is, before Point. Back: put it there again.</summary>
    public bool SavePoint, BackPoint;
    public MenuLook? Menu;
    /// <summary>A tick in the hand: how strong, and on which side (0 left, 1 right).</summary>
    public HapticLevel Haptic; public byte Side = 1;
    /// <summary>A name to show for a moment (an action set that came on), and whether to beep.</summary>
    public string? Say; public bool Beep;
    public void Tick(HapticLevel l, byte side) { if (l > Haptic) { Haptic = l; Side = side; } }
}

/// <summary>
/// Plays a controller layout: takes what the controller reports and works out which commands are on. Nothing here touches Windows or
/// a device, so all of it has tests. now is in milliseconds; Step has to be called every few milliseconds while Busy.
/// This file has the presses, sets and layers; LayoutRun.Parts.cs the sticks, trackpads and triggers, LayoutRun.Gyro.cs the gyro.
/// </summary>
public sealed partial class LayoutRun
{
    const int PulseMs = 60;           // long enough for a game that looks 30 times a second
    const float FullPull = 0.97f;

    /// <summary>A half press of something that can be pressed part of the way.</summary>
    struct SoftState
    {
        public bool On; bool _skip; long _since; float _high, _low; bool _seen;
        public readonly bool Waiting => _seen && !On && !_skip;
        /// <summary>v: how far, 0 to 1. True while the half press counts.</summary>
        public bool Step(float v, bool full, float at, TriggerStyle style, long now)
        {
            bool past = v >= at || full;
            if (style == TriggerStyle.HairTrigger)
            {
                // Lets go as soon as it starts back, and presses again as soon as it turns round.
                const float turn = 0.06f;
                if (On) { _high = Math.Max(_high, v); if (!past || v < _high - turn && !full) { On = false; _low = v; } }
                else { _low = past ? Math.Min(_low, v) : 0; if (past && (v > _low + turn || _low < at)) { On = true; _high = v; _low = 1; } }
                return On;
            }
            if (style == TriggerStyle.Simple) { _seen = false; return On = past; }
            // Hip fire: a quick full pull skips the half one.
            int wait = style switch { TriggerStyle.HipFireAggressive => 60, TriggerStyle.HipFireRelaxed => 200, _ => 120 };
            if (!past) { On = _skip = _seen = false; }
            else if (!On && !_skip)
            {
                if (!_seen) { _seen = true; _since = now; }
                if (full) { _skip = true; _seen = false; }
                else if (now - _since >= wait) { On = true; _seen = false; }
            }
            // Exclusive: whichever came first keeps the pull.
            return On;
        }
    }

    sealed class Act
    {
        public Command C = null!;
        public bool Want, On, Latched, Active;
        public long PulseUntil = long.MinValue, ActiveAt, Beat;
        public int Turn = -1;
        public SoftState Soft;
        public readonly List<(long At, bool On)> Edges = new();
        public bool Idle => !Want && !On && !Latched && !Active && Edges.Count == 0;
    }

    sealed class SlotRun
    {
        public List<Command> From = null!;
        public Act[] Acts = Array.Empty<Act>();
        public bool Down, Second, LongHit, ChordHit, Held, WasTap, Lasting;
        public long DownAt, UpAt = long.MinValue / 2, PulseAt = -1;
    }

    PadLayout? _layout;
    ActionSet? _set;
    readonly List<ActionSet> _added = new(), _held = new(), _stack = new();
    readonly Dictionary<string, SlotRun> _runs = new();
    readonly HashSet<string> _down = new();
    readonly Dictionary<string, long> _pulses = new();
    readonly List<string> _over = new();
    readonly Dictionary<Command, int> _turns = new(); // Cycle: where each one is
    readonly Dictionary<ActionSet, string[]> _lasting = new(); // inputs of a set that need a look also while they're up: inverted, or pressed softly
    readonly Dictionary<string, float> _press = new(); // how far the inputs that know it are pressed
    bool _spinning; bool? _pointer;
    TritonState _now; PadNeeds _needs = new();

    /// <summary>Something goes on by itself (a delay, turbo, a rolling ball), so it needs time also when the controller reports nothing.</summary>
    public bool Busy => _spinning || _pulses.Count > 0 || _jobs.Count > 0 || _runs.Values.Any(r => !r.Lasting || r.Acts.Any(a => !a.Idle)) || _parts.Values.Any(p => p.Soft.Waiting || p.FlickLeft != 0);
    public string? SetName => _set?.Name;
    public IEnumerable<string> LayerNames => _added.Concat(_held).Select(l => l.Name);

    /// <summary>Lets go of everything. The action set stays the one it was.</summary>
    public void Release()
    {
        _runs.Clear(); _pulses.Clear(); _held.Clear(); _down.Clear(); _jobs.Clear(); _spinning = false;
        foreach (var k in Slots.Sources) _parts[k] = new Part { Woke = true };
        ReleaseGyro();
    }

    void Use(PadLayout l)
    {
        if (ReferenceEquals(l, _layout)) return;
        // The same layout, edited: stay in the set you were in.
        var id = _set?.Id; Release(); _added.Clear(); _turns.Clear(); _lasting.Clear(); _gyroOn = _gyroPrev = false; _pointer = null;
        _layout = l; _set = l.Sets.FirstOrDefault(s => s.Id == id) ?? l.Sets[0];
    }

    // ------------------------------------------------------------------ what's set for an input now

    List<Command>? CommandsOf(string slot)
    {
        if (_menuSlots.TryGetValue(slot, out var m)) return m;
        for (int i = _stack.Count - 1; i >= 0; i--) if (_stack[i].Inputs.TryGetValue(slot, out var c)) return c;
        return null;
    }
    Source? SourceOf(string name)
    {
        Source? src = null;
        for (int i = _stack.Count - 1; i >= 0 && src == null; i--) _stack[i].Sources.TryGetValue(name, out src);
        if (src != null) foreach (var sh in src.Shifts) if (Slots.AnyHeld(_now, sh.With)) return sh.To;
        return src;
    }
    string[] Lasting(ActionSet s)
    {
        if (!_lasting.TryGetValue(s, out var l)) _lasting[s] = l = s.Inputs.Where(i => i.Value.Any(c => c.Invert || c.Press == PressKind.Soft)).Select(i => i.Key).ToArray();
        return l;
    }

    // ------------------------------------------------------------------ one report

    /// <summary>pointer: whether the mouse pointer shows, when that's known.</summary>
    public LayoutFrame Step(in TritonState s, PadLayout layout, double dt, long now, bool? pointer = null, PadNeeds? needs = null)
    {
        Use(layout); _now = s; _needs = needs ?? Plain;
        if (pointer is { } show && show != _pointer) { _pointer = show; if (layout.Sets.FirstOrDefault(x => x.Id == (show ? layout.PointerShown : layout.PointerHidden)) is { } to && !ReferenceEquals(to, _set)) Change(to); }
        _stack.Clear(); _stack.Add(_set!); _stack.AddRange(_added); _stack.AddRange(_held);
        var o = new LayoutFrame { Pad = GamepadFrame.Neutral() };
        _down.Clear(); _spinning = false; _menuSlots.Clear();

        foreach (var (slot, _) in Slots.Buttons) if (s.Has(Slots.Bit(slot)) && (layout.BackButtons || Array.IndexOf(Slots.Back, slot) < 0)) _down.Add(slot);
        foreach (var (slot, b) in Slots.Touches) if (s.Has(b) && (layout.BackButtons || Array.IndexOf(Slots.Back, slot) < 0)) _down.Add(slot);
        _press["LPad.Click"] = Math.Min(1, s.LeftPadPressure / 32767f * (float)_needs.LeftPress / 100); _press["RPad.Click"] = Math.Min(1, s.RightPadPressure / 32767f * (float)_needs.RightPress / 100);
        _press["LT.Full"] = _press["LT.Soft"] = Math.Clamp(s.LeftTrigger / 32767f, 0, 1); _press["RT.Full"] = _press["RT.Soft"] = Math.Clamp(s.RightTrigger / 32767f, 0, 1);

        RunParts(s, o, dt, now);
        Gyro(s, o, dt, now);
        Jobs(o, dt, now);

        if (_pulses.Count > 0)
        {
            _over.Clear();
            foreach (var (slot, until) in _pulses) if (now < until) _down.Add(slot); else _over.Add(slot);
            foreach (var slot in _over) _pulses.Remove(slot);
        }
        if (CommandsOf(Slots.Always) is { Count: > 0 } always) { _down.Add(Slots.Always); if (_runs.TryGetValue(Slots.Always, out var r) && !ReferenceEquals(r.From, always)) _runs.Remove(Slots.Always); }

        RunSlots(s, o, now);
        return o;
    }
    static readonly PadNeeds Plain = new() { LeftDead = 0, RightDead = 0 };

    // ------------------------------------------------------------------ presses

    SlotRun? RunOf(string slot, SlotRun? old)
    {
        var cmds = CommandsOf(slot);
        if (cmds == null || cmds.Count == 0) { if (old != null) _runs.Remove(slot); return null; }
        if (old != null && ReferenceEquals(old.From, cmds)) return old;
        return _runs[slot] = new SlotRun { From = cmds, Lasting = cmds.Any(c => c.Invert || c.Press == PressKind.Soft), Acts = cmds.Select(c => old?.Acts.FirstOrDefault(a => ReferenceEquals(a.C, c)) ?? new Act { C = c }).ToArray() };
    }

    void RunSlots(in TritonState s, LayoutFrame o, long now)
    {
        foreach (var set in _stack) foreach (var slot in Lasting(set)) if (!_runs.TryGetValue(slot, out var had) || !had.Down) RunOf(slot, had);
        foreach (var slot in _down)
        {
            if (_runs.TryGetValue(slot, out var r) && r.Down) continue;
            r = RunOf(slot, r);
            if (r == null) continue;
            // Pressed.
            int dbl = r.From.Where(c => c.Press == PressKind.Double).Select(c => c.DoubleMs).DefaultIfEmpty(0).Max();
            r.Second = dbl > 0 && r.WasTap && now - r.UpAt <= dbl;
            r.Down = true; r.DownAt = now; r.LongHit = r.ChordHit = r.Held = false; r.PulseAt = -1;
            foreach (var a in r.Acts) if (a.C.Press == PressKind.Start) a.PulseUntil = now + PulseMs;
        }

        _held.Clear();
        _over.Clear();
        ActionSet? next = null;
        foreach (var (slot, r) in _runs)
        {
            int dbl = 0; bool hasLong = false;
            foreach (var c in r.From) { if (c.Press == PressKind.Double) dbl = Math.Max(dbl, c.DoubleMs); else if (c.Press == PressKind.Long) hasLong = true; }
            long t = now - r.DownAt;
            bool released = r.Down && !_down.Contains(slot);
            if (released) { r.Down = false; r.UpAt = now; r.WasTap = !r.Second && t <= Math.Max(dbl, 1) && !r.LongHit && !r.ChordHit; }

            foreach (var a in r.Acts)
            {
                if (a.C.Press == PressKind.Long && r.Down && !r.Second && t >= a.C.LongMs) r.LongHit = true;
                if (a.C.Press == PressKind.Chord && r.Down && !a.C.Invert && Slots.AllHeld(s, a.C.With)) r.ChordHit = true;
            }
            bool taken = r.Second || r.LongHit || r.ChordHit;
            // Held past the time for a double press, with no long press to wait for: it's a plain press after all.
            if (r.Down && !r.Held && !taken && !hasLong && t > dbl) r.Held = true;
            // A press with a long or double one beside it is only known to be plain once it's over.
            if (released && !taken && !r.Held && (hasLong || dbl > 0)) r.PulseAt = dbl > 0 && t <= dbl ? now + dbl : now;
            bool late = r.PulseAt >= 0 && now >= r.PulseAt;
            if (late) r.PulseAt = -1;

            bool idle = !r.Down && r.PulseAt < 0 && !(dbl > 0 && r.WasTap && now - r.UpAt <= dbl) && !r.Lasting;
            foreach (var a in r.Acts)
            {
                var c = a.C;
                if (late && c.Press == PressKind.Regular && c.Interruptible && !c.Invert) a.PulseUntil = now + PulseMs;
                if (released && c.Press == PressKind.Release && !(c.Interruptible && taken)) a.PulseUntil = now + PulseMs;
                bool want = now < a.PulseUntil || c.Press switch
                {
                    PressKind.Regular when c.Invert => !r.Down,
                    PressKind.Regular => r.Down && (!c.Interruptible || !taken && (r.Held || !hasLong && dbl == 0)),
                    PressKind.Double => r.Down && r.Second,
                    PressKind.Long => r.Down && !r.Second && t >= c.LongMs,
                    PressKind.Chord when c.Invert => !r.Down && !Slots.AnyHeld(s, c.With),
                    PressKind.Chord => r.Down && Slots.AllHeld(s, c.With),
                    PressKind.Soft => SoftOn(slot, a, r.Down, now) != c.Invert,
                    _ => false,
                };
                Drive(slot, a, want, o, now, ref next);
                if (!a.Idle || now < a.PulseUntil) idle = false;
            }
            if (idle) _over.Add(slot);
        }
        foreach (var slot in _over) _runs.Remove(slot);

        if (next != null && !ReferenceEquals(next, _set)) Change(next);
    }

    /// <summary>A button that only knows up and down counts as pressed all the way.</summary>
    bool SoftOn(string slot, Act a, bool down, long now)
    {
        bool knows = _press.TryGetValue(slot, out float v); bool click = slot.EndsWith(".Click") && down;
        if (!knows) v = down ? 1 : 0;
        bool full = click || v >= FullPull, on = a.Soft.Step(v, full, (float)a.C.SoftAt / 100, a.C.SoftStyle, now);
        if (a.Soft.Waiting) _spinning = true;
        return on;
    }

    void Change(ActionSet to)
    {
        _set = to; _added.Clear();
        // What was switched on with Toggle belonged to the set before, and what's on while a button is up too.
        foreach (var r in _runs.Values) foreach (var a in r.Acts) a.Latched = false;
        foreach (var slot in _runs.Where(r => r.Value.Lasting && !r.Value.Down).Select(r => r.Key).ToList()) _runs.Remove(slot);
        foreach (var p in _parts.Values) p.Woke = true;
    }

    static byte SideOf(string slot) => (byte)(slot.StartsWith('L') || slot.StartsWith("Dpad") || slot == "View" ? 0 : 1);

    /// <summary>From "this press counts" to "these commands are on": delays, toggle, turbo and cycle.</summary>
    void Drive(string slot, Act a, bool want, LayoutFrame o, long now, ref ActionSet? next)
    {
        var c = a.C;
        if (want != a.Want)
        {
            a.Want = want;
            long at = now + c.StartDelay + (want ? 0 : c.EndDelay);
            if (want && a.Edges.Count > 0 && !a.Edges[^1].On && a.Edges[^1].At > at) a.Edges.RemoveAt(a.Edges.Count - 1); // pressed again before it ended: it goes on
            else a.Edges.Add((at, want));
        }
        while (a.Edges.Count > 0 && now >= a.Edges[0].At)
        {
            bool on = a.Edges[0].On; a.Edges.RemoveAt(0);
            if (on && !a.On && c.Toggle) a.Latched = !a.Latched;
            a.On = on;
        }
        bool active = c.Toggle ? a.Latched : a.On, begin = false;
        if (active && !a.Active) { a.ActiveAt = now; a.Beat = 0; begin = true; }
        a.Active = active;
        // Hold to repeat, set for a whole D-pad or button pad, counts for its directions.
        bool turbo = c.Turbo; int ms = c.RepeatMs; HapticLevel ticks = c.Haptics;
        if (active && !turbo && _repeats.TryGetValue(slot, out int every)) { turbo = true; ms = every; }
        bool send = active;
        if (active && turbo)
        {
            long beat = (now - a.ActiveAt) / ms;
            if (beat != a.Beat) { a.Beat = beat; begin = true; }
            send = (now - a.ActiveAt) % ms < Math.Max(1, ms / 2);
        }
        if (begin) { if (c.Do.Count > 0) _turns[c] = a.Turn = (_turns.TryGetValue(c, out int last) ? last + 1 : 0) % c.Do.Count; o.Tick(ticks, SideOf(slot)); }
        if (!send && !begin) return;
        for (int i = 0; i < c.Do.Count; i++)
            if (!c.Cycle || i == a.Turn) Apply(c, c.Do[i], begin, o, now, ref next);
    }

    // Commands are taken apart once each.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string Kind, string Value, PadButton Pad)> _known = new();
    static (string Kind, string Value, PadButton Pad) Take(string what) => _known.GetOrAdd(what, w =>
    {
        int at = w.IndexOf(':'); if (at < 0) return ("", w, PadButton.None);
        string k = w[..at], v = w[(at + 1)..];
        return (k, v, k == "Pad" && Enum.TryParse<PadButton>(v, out var b) ? b : PadButton.None);
    });

    void Apply(Command c, string what, bool begin, LayoutFrame o, long now, ref ActionSet? next)
    {
        var (kind, v, pad) = Take(what);
        void Came(ActionSet s) { if (c.ShowName) o.Say = s.Name; if (c.Beep) o.Beep = true; }
        switch (kind)
        {
            case "Pad":
                if (pad == PadButton.None) break;
                o.Pad.Buttons.Add(pad); if (pad == PadButton.LT) o.Pad.LT = 1; else if (pad == PadButton.RT) o.Pad.RT = 1;
                break;
            case "Stick":
                switch (v)
                {
                    case "LeftUp": o.Pad.LY = 1; break; case "LeftDown": o.Pad.LY = -1; break; case "LeftLeft": o.Pad.LX = -1; break; case "LeftRight": o.Pad.LX = 1; break;
                    case "RightUp": o.Pad.RY = 1; break; case "RightDown": o.Pad.RY = -1; break; case "RightLeft": o.Pad.RX = -1; break; case "RightRight": o.Pad.RX = 1; break;
                }
                break;
            case "Key": o.Keys.Add(v); break;
            case "LayerHold": if (Layer(v) is { } h && !_held.Contains(h)) { _held.Add(h); if (begin) Came(h); } break;
            case "LayerAdd": if (begin && Layer(v) is { } l) { _added.Remove(l); _added.Add(l); Came(l); } break;
            case "LayerRemove": if (begin) _added.RemoveAll(x => x.Id == v); break;
            case "Set":
                if (!begin) break;
                var sets = _layout!.Sets; int at = sets.IndexOf(_set!);
                next = v switch { "Next" => sets[(at + 1) % sets.Count], "Prev" => sets[(at + sets.Count - 1) % sets.Count], _ => sets.FirstOrDefault(x => x.Id == v) ?? next };
                if (next != null && !ReferenceEquals(next, _set)) Came(next);
                break;
            case "MouseTo": case "MouseBy": case "Turn": case "Face": case "Horizon": Start(kind, v, what, begin, o, now); break;
            case "Light": if (begin) o.Do.Add(what); break;
            case "Do": if (begin) { if (v == "Recenter") ReleaseGyro(); else o.Do.Add(v); } break;
        }
    }
    ActionSet? Layer(string id) => _layout!.Layers.FirstOrDefault(l => l.Id == id && l.Parent == _set!.Id);

    // ------------------------------------------------------------------ moving the mouse by a command

    /// <summary>A turn that takes a while, or a place to go back from.</summary>
    sealed class Job { public string What = ""; public double Dx, Dy, Ms, Wait; public bool Back; public long Seen; }
    readonly List<Job> _jobs = new();
    double _jobX, _jobY, _faced = double.NaN;

    void Start(string kind, string v, string what, bool begin, LayoutFrame o, long now)
    {
        var n = Commands.Numbers(kind == "Face" ? v[(v.IndexOf(',') + 1)..] : v); double dot = _set!.DotsPerTurn / 360.0;
        if (!begin) { foreach (var j in _jobs) if (j.Back && j.What == what) j.Seen = now; return; }
        switch (kind)
        {
            case "MouseBy" when n.Length >= 2: o.Dx += (int)n[0]; o.Dy += (int)n[1]; break;
            case "MouseTo" when n.Length >= 2:
                o.Point = (Math.Clamp(n[0] / 100, 0, 1), Math.Clamp(n[1] / 100, 0, 1));
                if (n.Length > 2 && n[2] > 0) { o.SavePoint = true; _jobs.RemoveAll(j => j.Back); _jobs.Add(new Job { What = what, Back = true, Seen = now }); }
                break;
            case "Turn" when n.Length >= 1: _jobs.Add(new Job { Dx = n[0] * dot, Ms = n.Length > 1 ? n[1] : 100 }); break;
            case "Horizon":
            {
                // All the way down, a moment, and up again by what it takes to look straight ahead.
                double wait = n.Length > 0 ? n[0] : 50, up = n.Length > 1 ? n[1] : 90;
                _jobs.Add(new Job { Dy = 200 * dot, Ms = 1 }); _jobs.Add(new Job { Dy = -up * dot, Ms = 1, Wait = wait });
                break;
            }
            case "Face":
            {
                bool l = v.StartsWith("LStick"); double x, y;
                if (v.StartsWith("Dpad")) { x = (_now.Has(TritonButtons.DpadRight) ? 1 : 0) - (_now.Has(TritonButtons.DpadLeft) ? 1 : 0); y = (_now.Has(TritonButtons.DpadUp) ? 1 : 0) - (_now.Has(TritonButtons.DpadDown) ? 1 : 0); }
                else { x = (l ? _now.LeftX : _now.RightX) / 32767.0; y = (l ? _now.LeftY : _now.RightY) / 32767.0; }
                double to = x * x + y * y > 0.09 ? Math.Atan2(x, y) * 180 / Math.PI : n.Length > 1 && n[1] > 0 ? _faced : double.NaN;
                if (double.IsNaN(to)) break;
                _faced = to; _jobs.Add(new Job { Dx = to * dot, Ms = n.Length > 0 ? n[0] : 100 });
                break;
            }
        }
    }

    void Jobs(LayoutFrame o, double dt, long now)
    {
        for (int i = 0; i < _jobs.Count; i++)
        {
            var j = _jobs[i];
            if (j.Back) { if (now - j.Seen > 60) { o.BackPoint = true; _jobs.RemoveAt(i--); } continue; }
            if (j.Wait > 0) { j.Wait -= dt * 1000; continue; }
            double k = j.Ms <= dt * 1000 ? 1 : dt * 1000 / j.Ms;
            _jobX += j.Dx * k; _jobY += j.Dy * k; j.Dx -= j.Dx * k; j.Dy -= j.Dy * k; j.Ms -= dt * 1000;
            if (k == 1) _jobs.RemoveAt(i--);
        }
        int x = (int)Math.Round(_jobX), y = (int)Math.Round(_jobY); _jobX -= x; _jobY -= y; o.Dx += x; o.Dy += y;
    }
}
