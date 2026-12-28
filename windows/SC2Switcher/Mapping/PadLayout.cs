using System.Text.Json;
using System.Text.Json.Serialization;
using SC2Switcher.Controller;

namespace SC2Switcher.Mapping;

/// <summary>How a button has to be pressed for its command.</summary>
public enum PressKind { Regular, Double, Long, Start, Release, Chord, Soft }
public enum HapticLevel { Off, Low, Medium, High }

/// <summary>
/// One command of a button: what it does, how the button has to be pressed for it, and its settings.
/// Do holds the command itself and any that go with it: they're sent together, or in turn with Cycle.
/// </summary>
public sealed class Command
{
    /// <summary>"Pad:A", "Stick:LeftUp", "Key:Space", "Set:id", "LayerHold:id", "Do:Menu"... (see <see cref="Commands"/>)</summary>
    public List<string> Do { get; set; } = new();
    public string? Name { get; set; }
    /// <summary>The picture shown for it in on-screen menus: a glyph, and the number of its colour.</summary>
    public string? Icon { get; set; }
    public int IconColor { get; set; }
    public PressKind Press { get; set; }
    /// <summary>Chord: the other buttons that have to be held (see <see cref="Slots.Gates"/>).</summary>
    public List<string> With { get; set; } = new() { "L4" };
    /// <summary>On while the button is up, off while it's down.</summary>
    public bool Invert { get; set; }
    public bool Toggle { get; set; }
    public bool Turbo { get; set; }
    public int RepeatMs { get; set; } = 100;
    public bool Cycle { get; set; }
    /// <summary>Regular and Release: a long, double or chorded press of the same button takes its place.</summary>
    public bool Interruptible { get; set; } = true;
    public int StartDelay { get; set; }
    public int EndDelay { get; set; }
    public int LongMs { get; set; } = 500;
    public int DoubleMs { get; set; } = 250;
    /// <summary>Soft: how far, in percent, and how it lets go.</summary>
    public double SoftAt { get; set; } = 25;
    public TriggerStyle SoftStyle { get; set; }
    public HapticLevel Haptics { get; set; }
    /// <summary>Changing sets and layers: say the name on the screen, and beep.</summary>
    public bool ShowName { get; set; }
    public bool Beep { get; set; }

    public static Command Of(params string[] what) => new() { Do = what.ToList() };
}

/// <summary>What a stick, trackpad, D-pad, trigger or the gyro works as.</summary>
public enum Behavior
{
    None, Joystick, JoystickMouse, JoystickCamera, Mouse, MouseJoystick, FlickStick, JoystickAngles, PadAngles, Dpad, Buttons, SingleButton,
    Scroll, Swipe, MouseRegion, Menu, Trigger, GyroMouse, GyroCamera, GyroDeflect,
}
public enum StickOut { Left, Right, Mouse }
public enum OutAxis { Both, Horizontal, Vertical }
public enum DeadFrom { Custom, Controller, None }
public enum DeadShape { Circle, Cross, Square }
public enum ResponseCurve { Linear, Aggressive, Relaxed, Wide, ExtraWide, Custom, Smooth }
public enum DpadShape { EightWay, FourWay, CrossGate, Analog }
public enum ScrollWay { Vertical, Horizontal, Circular }
public enum TriggerOut { Off, Left, Right }
public enum TriggerStyle { Simple, HairTrigger, HipFireAggressive, HipFireNormal, HipFireRelaxed, HipFireExclusive }
/// <summary>Which trigger slows the mouse: only on its half pull, or on any pull.</summary>
public enum Damping { Off, LeftSoft, RightSoft, BothSoft, LeftAny, RightAny, BothAny }
public enum FlickSnap { None, Forward, Half, Quarter, Sixths, Eighths }
public enum GyroWhen { Always, Hold, HoldOff, Toggle }
public enum GyroSpace { Yaw, Roll, YawAndRoll, Local, Player, World, Pointer }
public enum GyroTick { Off, Start, Stop, Both }
public enum CatchUp { Off, WhileOn, Always }
public enum MenuPick { Click, Release, TouchRelease, Always }
public enum MenuKind { Radial, Touch, Hotbar }

/// <summary>One part of the controller (a stick, a trackpad, the gyro...) and how it's set. Only what goes with its behaviour is used.</summary>
public sealed class Source
{
    public Behavior Behavior { get; set; }
    // where it goes
    public StickOut Out { get; set; }
    public OutAxis Axis { get; set; }
    public bool InvertX { get; set; }
    public bool InvertY { get; set; }
    /// <summary>Degrees, clockwise.</summary>
    public double Rotation { get; set; }
    public double Speed { get; set; } = 100;
    public double VerticalScale { get; set; } = 100;
    /// <summary>Ticks as you move on it, and for the menus as you pass an item.</summary>
    public HapticLevel Haptics { get; set; }
    // dead zones and response, of sticks and triggers
    public DeadFrom DeadFrom { get; set; }
    public double DeadInner { get; set; }
    public double DeadOuter { get; set; }
    public DeadShape DeadShape { get; set; }
    public ResponseCurve Curve { get; set; }
    /// <summary>Custom: 100 is linear, below is quicker at the start, above is slower.</summary>
    public double CurveCustom { get; set; } = 100;
    public bool PerAxis { get; set; }
    public double AntiDead { get; set; }
    public double AntiBuffer { get; set; }
    // a trackpad as a stick whose middle is where you touch first
    public bool Adaptive { get; set; }
    public double AdaptStart { get; set; } = 100;
    public double AdaptRange { get; set; } = 60;
    // the ring: a command for a full push, or for a small one
    public double RingAt { get; set; } = 90;
    public bool RingInside { get; set; }
    // mouse
    public double Smoothing { get; set; }
    public HapticLevel Acceleration { get; set; }
    public bool Trackball { get; set; }
    public double Friction { get; set; } = 50;
    public double VerticalFriction { get; set; } = 50;
    /// <summary>Movement is saved up until it's this many pixels.</summary>
    public double MoveThreshold { get; set; }
    public Damping Damping { get; set; }
    public double DampAmount { get; set; } = 90;
    public double EdgeSpin { get; set; }
    public double EdgeSpinAt { get; set; } = 90;
    public int DoubleTapMs { get; set; } = 250;
    public bool DoubleTapBeep { get; set; }
    // mouse-like joystick
    public double MinX { get; set; } = 12;
    public double MinY { get; set; } = 12;
    public bool Precise { get; set; }
    // joystick camera
    public int SwipeMs { get; set; }
    // flick stick
    public int FlickMs { get; set; } = 100;
    public double Sweep { get; set; } = 100;
    public double SweepSmoothing { get; set; }
    public FlickSnap Snap { get; set; }
    public double FrontAngle { get; set; }
    public double ReleaseDamping { get; set; }
    public HapticLevel TurnHaptics { get; set; }
    public double TurnHapticDegrees { get; set; } = 30;
    public bool FlickOnAwake { get; set; } = true;
    // turning by angles
    public double TurnSpeed { get; set; } = 360;
    public double SwipeDegrees { get; set; } = 180;
    // D-pad and buttons
    public DpadShape Shape { get; set; }
    public double Overlap { get; set; } = 50;
    public double Deadzone { get; set; } = 40;
    public bool NeedsClick { get; set; }
    public int PulseMs { get; set; } = 100;
    public double PulsePercent { get; set; } = 50;
    public bool Repeat { get; set; }
    public int RepeatMs { get; set; } = 100;
    public double ButtonSize { get; set; } = 50;
    public double ButtonDistance { get; set; } = 50;
    // scroll wheel and swipes
    public ScrollWay Way { get; set; }
    public bool Momentum { get; set; }
    /// <summary>Scroll wheel: this many commands in a row instead of one for each way. 0: up and down.</summary>
    public int ListItems { get; set; }
    public bool ListWrap { get; set; } = true;
    // part of the screen
    public double RegionSize { get; set; } = 50;
    public double HorizontalScale { get; set; } = 100;
    public double X { get; set; } = 50;
    public double Y { get; set; } = 50;
    public bool SnapStart { get; set; }
    public bool SnapBack { get; set; }
    // on-screen menu
    public string? Menu { get; set; }
    public MenuPick Pick { get; set; }
    /// <summary>These buttons use the item as well.</summary>
    public List<string> PickWith { get; set; } = new();
    // trigger
    public TriggerOut Analog { get; set; }
    public bool AnyPullIsFull { get; set; }
    public TriggerStyle Style { get; set; }
    public double Threshold { get; set; } = 25;
    // gyro: when it listens
    public GyroWhen When { get; set; } = GyroWhen.Hold;
    public List<string> GyroButtons { get; set; } = new() { "RPad.Touch" };
    public bool GyroAll { get; set; }
    public GyroTick GyroTick { get; set; }
    // gyro: how a turn becomes left and right
    public GyroSpace Space { get; set; }
    public double AxisTilt { get; set; }
    public double OtherAxis { get; set; }
    public double RollShare { get; set; } = 100;
    public double GyroDeadzone { get; set; } = 1.5;
    public double PreciseBelow { get; set; }
    /// <summary>-100 (no up and down) to 100 (no left and right).</summary>
    public double Mixer { get; set; }
    public bool GyroMomentum { get; set; }
    public double LeanAt { get; set; } = 30;
    // gyro to joystick camera
    public double MinTurn { get; set; }
    public double MaxTurn { get; set; } = 180;
    public double MinOut { get; set; } = 12;
    public double MaxOut { get; set; } = 100;
    public CatchUp CatchUp { get; set; }
    // gyro to joystick deflection, and to a D-pad or menu
    public double TiltMin { get; set; } = 1;
    public double TiltMax { get; set; } = 45;
    public bool FromHere { get; set; } = true;
    public bool RollFromHere { get; set; } = true;
    public double Horizon { get; set; } = 15;
    public bool DragCenter { get; set; }
    public bool LockEdges { get; set; } = true;
    /// <summary>What it works as while other buttons are held. The first one that's held wins.</summary>
    public List<Shift> Shifts { get; set; } = new();
}

public sealed class Shift { public List<string> With { get; set; } = new(); public Source To { get; set; } = new(); }

/// <summary>An on-screen menu: a ring, a grid or a bar of commands. Any stick, trackpad, the D-pad or the gyro can open it.</summary>
public sealed class VirtualMenu
{
    public string Id { get; set; } = PadLayout.NewId();
    public string Name { get; set; } = "Menu";
    public MenuKind Kind { get; set; }
    public List<List<Command>> Items { get; set; } = new();
    /// <summary>Radial: the one in the middle.</summary>
    public List<Command> Center { get; set; } = new();
    public double X { get; set; } = 50;
    public double Y { get; set; } = 50;
    public double Size { get; set; } = 100;
    public double Opacity { get; set; } = 90;
    public bool Labels { get; set; } = true;
    // hotbar
    public bool CloseAfter { get; set; }
    public bool Recenter { get; set; }
    public bool Wrap { get; set; } = true;
    public double Deadzone { get; set; } = 30;

    public static VirtualMenu Of(MenuKind k, string name, params string[] what) => new() { Kind = k, Name = name, Items = what.Select(w => new List<Command> { Command.Of(w) }).ToList() };
}

/// <summary>An action set, or a layer on top of one. A layer only holds what it changes.</summary>
public sealed class ActionSet
{
    public string Id { get; set; } = PadLayout.NewId();
    public string Name { get; set; } = "Default";
    /// <summary>Layers: the set it belongs to.</summary>
    public string? Parent { get; set; }
    /// <summary>Mouse movement for turning once round in the game: the flick stick, the gyro and the camera commands share it.</summary>
    public int DotsPerTurn { get; set; } = 4000;
    /// <summary>What each input does. In a layer, an input that isn't here does what the set below says; an empty list means nothing.</summary>
    public Dictionary<string, List<Command>> Inputs { get; set; } = new();
    public Dictionary<string, Source> Sources { get; set; } = new();
}

/// <summary>A whole controller layout: action sets and their layers, and its on-screen menus.</summary>
public sealed class PadLayout
{
    public string Name { get; set; } = "Your layout";
    public string About { get; set; } = "";
    public List<ActionSet> Sets { get; set; } = new();
    public List<ActionSet> Layers { get; set; } = new();
    public List<VirtualMenu> Menus { get; set; } = new();
    /// <summary>The paddles and grips do something. Off: they're ignored, for a hand that squeezes them.</summary>
    public bool BackButtons { get; set; } = true;
    /// <summary>The set to change to when a game shows the mouse pointer, and when it hides it.</summary>
    public string? PointerShown { get; set; }
    public string? PointerHidden { get; set; }

    public static string NewId() => Guid.NewGuid().ToString("N")[..8];
    public PadLayout Clone() => JsonSerializer.Deserialize<PadLayout>(JsonSerializer.Serialize(this, Json), Json)!;
    public static T Copy<T>(T x) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(x, Json), Json)!;

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    public string ToText() => JsonSerializer.Serialize(this, Json);

    /// <summary>A layout from a file, or null when it isn't one. What this version doesn't know is dropped.</summary>
    public static PadLayout? FromText(string text)
    {
        try { var l = JsonSerializer.Deserialize<PadLayout>(text, Json); return l != null && l.Tidy() ? l : null; }
        catch (Exception e) when (e is JsonException or NotSupportedException) { return null; }
    }

    static void Tidy(List<Command> c)
    {
        c.RemoveAll(x => x == null);
        foreach (var x in c)
        {
            x.Do ??= new(); x.Do.RemoveAll(string.IsNullOrEmpty); x.With ??= new(); x.With.RemoveAll(w => !Slots.IsGate(w));
            x.RepeatMs = Math.Clamp(x.RepeatMs, 10, 5000); x.StartDelay = Math.Clamp(x.StartDelay, 0, 10000); x.EndDelay = Math.Clamp(x.EndDelay, 0, 10000);
            x.LongMs = Math.Clamp(x.LongMs, 50, 10000); x.DoubleMs = Math.Clamp(x.DoubleMs, 50, 2000); x.SoftAt = Math.Clamp(x.SoftAt, 1, 99);
        }
    }

    /// <summary>Puts right what a hand-made or damaged file can have wrong. False when there's nothing to use.</summary>
    public bool Tidy()
    {
        if (Sets == null || Sets.Count == 0) return false;
        Layers ??= new(); Menus ??= new(); Name ??= "Layout"; About ??= "";
        var ids = new HashSet<string>();
        foreach (var s in Sets.Concat(Layers))
        {
            if (s == null) return false;
            if (string.IsNullOrEmpty(s.Id) || !ids.Add(s.Id)) { s.Id = NewId(); ids.Add(s.Id); }
            s.Name ??= "Set"; s.Inputs ??= new(); s.Sources ??= new(); s.DotsPerTurn = Math.Clamp(s.DotsPerTurn, 100, 200000);
            foreach (var k in s.Inputs.Keys.Where(k => s.Inputs[k] == null || !Slots.Known(k)).ToList()) s.Inputs.Remove(k);
            foreach (var k in s.Sources.Keys.Where(k => s.Sources[k] == null || !Slots.Sources.Contains(k)).ToList()) s.Sources.Remove(k);
            foreach (var c in s.Inputs.Values) Tidy(c);
            foreach (var src in s.Sources.Values)
            {
                src.Shifts ??= new(); src.Shifts.RemoveAll(x => x?.To == null);
                foreach (var x in src.Shifts.Select(x => x.To).Prepend(src))
                {
                    x.GyroButtons ??= new(); x.PickWith ??= new(); x.Shifts ??= new();
                    x.GyroButtons.RemoveAll(w => !Slots.IsGate(w)); x.PickWith.RemoveAll(w => !Slots.IsGate(w));
                    x.RepeatMs = Math.Clamp(x.RepeatMs, 10, 5000); x.PulseMs = Math.Clamp(x.PulseMs, 20, 5000); x.ListItems = Math.Clamp(x.ListItems, 0, Slots.MaxList); x.FlickMs = Math.Clamp(x.FlickMs, 1, 5000);
                }
                foreach (var x in src.Shifts) { x.To.Shifts.Clear(); x.With ??= new(); x.With.RemoveAll(w => !Slots.IsGate(w)); }
            }
        }
        Layers.RemoveAll(l => Sets.All(s => s.Id != l.Parent));
        Menus.RemoveAll(m => m == null);
        foreach (var m in Menus)
        {
            if (string.IsNullOrEmpty(m.Id) || !ids.Add(m.Id)) { m.Id = NewId(); ids.Add(m.Id); }
            m.Name ??= "Menu"; m.Items ??= new(); m.Center ??= new(); m.Items.RemoveAll(i => i == null);
            if (m.Items.Count > Slots.MaxItems) m.Items.RemoveRange(Slots.MaxItems, m.Items.Count - Slots.MaxItems);
            foreach (var i in m.Items) Tidy(i); Tidy(m.Center);
        }
        return true;
    }

    public ActionSet? Find(string? id) => id == null ? null : Sets.FirstOrDefault(s => s.Id == id) ?? Layers.FirstOrDefault(s => s.Id == id);
    public VirtualMenu? MenuOf(string? id) => id == null ? null : Menus.FirstOrDefault(m => m.Id == id);
}

/// <summary>The names of everything on a controller that can have a command.</summary>
public static class Slots
{
    /// <summary>A ring can have 20 items, a grid or a bar 16.</summary>
    public const int MaxItems = 20, MaxList = 10;
    public static readonly string[] Sources = { "Dpad", "LT", "RT", "LStick", "RStick", "LPad", "RPad", "Gyro" };

    /// <summary>Buttons, and the control each one is on the controller.</summary>
    public static readonly (string Slot, Control C)[] Buttons =
    {
        ("A", Control.A), ("B", Control.B), ("X", Control.X), ("Y", Control.Y), ("LB", Control.LB), ("RB", Control.RB), ("View", Control.View), ("Menu", Control.Menu),
        ("Home", Control.Steam), ("QAM", Control.QAM), ("L4", Control.L4), ("R4", Control.R4), ("L5", Control.L5), ("R5", Control.R5),
        ("LStick.Click", Control.L3), ("RStick.Click", Control.R3), ("LPad.Click", Control.LeftPadClick), ("RPad.Click", Control.RightPadClick),
        ("LPad.Touch", Control.LeftPadTouch), ("RPad.Touch", Control.RightPadTouch),
    };
    /// <summary>What only feels a hand or a thumb.</summary>
    public static readonly (string Slot, TritonButtons B)[] Touches =
    {
        ("LStick.Touch", TritonButtons.LeftStickTouch), ("RStick.Touch", TritonButtons.RightStickTouch), ("LGrip", TritonButtons.LeftGripTouch), ("RGrip", TritonButtons.RightGripTouch),
    };
    public static readonly string[] Back = { "L4", "R4", "L5", "R5", "LGrip", "RGrip" };
    /// <summary>Commands that are on for as long as their set is.</summary>
    public const string Always = "Always";

    static readonly string[] Parts = { "Up", "Down", "Left", "Right", "Ring", "ScrollUp", "ScrollDown", "DoubleTap", "LeanLeft", "LeanRight", "Center" };
    // Made once: they're looked up for every report of the controller.
    static readonly Dictionary<string, string[]> _parts = Sources.ToDictionary(s => s, s => Parts.Select(p => s + "." + p).ToArray());
    static readonly Dictionary<string, string[]> _items = Sources.ToDictionary(s => s, s => Enumerable.Range(1, MaxItems).Select(i => s + ".Item" + i).ToArray());
    static readonly Dictionary<string, string[]> _list = Sources.ToDictionary(s => s, s => Enumerable.Range(1, MaxList).Select(i => s + ".List" + i).ToArray());
    public static string Up(string src) => _parts[src][0];
    public static string Down(string src) => _parts[src][1];
    public static string Left(string src) => _parts[src][2];
    public static string Right(string src) => _parts[src][3];
    public static string Ring(string src) => _parts[src][4];
    public static string ScrollUp(string src) => _parts[src][5];
    public static string ScrollDown(string src) => _parts[src][6];
    public static string DoubleTap(string src) => _parts[src][7];
    public static string LeanLeft(string src) => _parts[src][8];
    public static string LeanRight(string src) => _parts[src][9];
    /// <summary>The middle of a radial menu this part opens. These and Item get their commands from the menu.</summary>
    public static string Center(string src) => _parts[src][10];
    public static string Item(string src, int i) => _items[src][i];
    public static string List(string src, int i) => _list[src][i];
    public static string Soft(string trigger) => trigger == "LT" ? "LT.Soft" : "RT.Soft";
    public static string Full(string trigger) => trigger == "LT" ? "LT.Full" : "RT.Full";
    public static string Click(string src) => src switch { "LPad" => "LPad.Click", "RPad" => "RPad.Click", "LStick" => "LStick.Click", "RStick" => "RStick.Click", _ => "" };

    static readonly HashSet<string> _all = Buttons.Select(b => b.Slot).Concat(Touches.Select(t => t.Slot)).Concat(_parts.Values.SelectMany(p => p)).Concat(_list.Values.SelectMany(p => p)).Concat(new[] { "LT.Soft", "LT.Full", "RT.Soft", "RT.Full", Always }).ToHashSet();
    public static bool Known(string slot) => _all.Contains(slot);

    // ------------------------------------------------------------------ what can be held for something else (a chord, the gyro, a mode shift)

    static readonly Dictionary<string, TritonButtons> _bits = new()
    {
        ["A"] = TritonButtons.A, ["B"] = TritonButtons.B, ["X"] = TritonButtons.X, ["Y"] = TritonButtons.Y, ["LB"] = TritonButtons.LB, ["RB"] = TritonButtons.RB,
        ["View"] = TritonButtons.Back, ["Menu"] = TritonButtons.Start, ["Home"] = TritonButtons.Steam, ["QAM"] = TritonButtons.QAM,
        ["L4"] = TritonButtons.L4, ["R4"] = TritonButtons.R4, ["L5"] = TritonButtons.L5, ["R5"] = TritonButtons.R5,
        ["LStick.Click"] = TritonButtons.L3, ["RStick.Click"] = TritonButtons.R3, ["LStick.Touch"] = TritonButtons.LeftStickTouch, ["RStick.Touch"] = TritonButtons.RightStickTouch,
        ["LPad.Click"] = TritonButtons.LeftPadClick, ["RPad.Click"] = TritonButtons.RightPadClick, ["LPad.Touch"] = TritonButtons.LeftPadTouch, ["RPad.Touch"] = TritonButtons.RightPadTouch,
        ["LGrip"] = TritonButtons.LeftGripTouch, ["RGrip"] = TritonButtons.RightGripTouch,
        ["Dpad.Up"] = TritonButtons.DpadUp, ["Dpad.Down"] = TritonButtons.DpadDown, ["Dpad.Left"] = TritonButtons.DpadLeft, ["Dpad.Right"] = TritonButtons.DpadRight,
    };
    /// <summary>Everything that can be held for something else, the likeliest first.</summary>
    public static readonly string[] Gates =
    {
        "RPad.Touch", "LPad.Touch", "RStick.Touch", "LStick.Touch", "RGrip", "LGrip", "LT.Soft", "RT.Soft", "LT.Full", "RT.Full", "RPad.Click", "LPad.Click", "RStick.Push", "LStick.Push", "RStick.Click", "LStick.Click",
        "L4", "R4", "L5", "R5", "LB", "RB", "A", "B", "X", "Y", "View", "Menu", "QAM", "Dpad.Up", "Dpad.Down", "Dpad.Left", "Dpad.Right",
    };
    public static bool IsGate(string? g) => g != null && (_bits.ContainsKey(g) || Array.IndexOf(Gates, g) >= 0);
    /// <summary>The bits of a button, or 0 for what isn't one.</summary>
    public static TritonButtons Bit(string slot) => _bits.TryGetValue(slot, out var b) ? b : 0;

    static bool Pushed(short x, short y) => (double)x * x + (double)y * y > 10000.0 * 10000.0;
    public static bool Held(in TritonState s, string gate)
    {
        if (_bits.TryGetValue(gate, out var b)) return s.Has(b);
        return gate switch
        {
            "LT.Soft" => s.LeftTrigger > 8000 || s.Has(TritonButtons.LeftTriggerClick), "RT.Soft" => s.RightTrigger > 8000 || s.Has(TritonButtons.RightTriggerClick),
            "LT.Full" => s.LeftTrigger > 31700 || s.Has(TritonButtons.LeftTriggerClick), "RT.Full" => s.RightTrigger > 31700 || s.Has(TritonButtons.RightTriggerClick),
            "LStick.Push" => Pushed(s.LeftX, s.LeftY), "RStick.Push" => Pushed(s.RightX, s.RightY), _ => false,
        };
    }
    public static bool AnyHeld(in TritonState s, List<string> gates) { foreach (var g in gates) if (Held(s, g)) return true; return false; }
    public static bool AllHeld(in TritonState s, List<string> gates) { foreach (var g in gates) if (!Held(s, g)) return false; return gates.Count > 0; }
}
