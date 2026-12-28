using SC2Switcher.Mapping;
using SC2Switcher.Output;
using static LayoutTests;

/// <summary>Every setting a part of the controller can have, one by one: that it does what it says, and that it does nothing when it's off.</summary>
static class LayoutItemTests
{
    const TritonButtons LTouch = TritonButtons.LeftPadTouch, RTouch = TritonButtons.RightPadTouch, L4 = TritonButtons.L4;
    static TritonState LPad(double x, double y, TritonButtons b = 0) => new() { Buttons = LTouch | b, LeftPadX = (short)(x * 26000), LeftPadY = (short)(y * 26000) };
    static TritonState LStick(double x, double y, TritonButtons b = 0) => new() { Buttons = b, LeftX = (short)(x * 32767), LeftY = (short)(y * 32767) };
    static Play With(string part, Source s, params (string, Command[])[] inputs) { var p = new Play(inputs); p.Part(part, s); return p; }
    static bool Near(double a, double b, double by = 0.02) => Math.Abs(a - b) <= by;
    static float Out(Source s, double x, double y = 0, bool vertical = false) { var p = With("LStick", s).For(5, LStick(x, y)); return vertical ? p.O.Pad.LY : p.O.Pad.LX; }
    /// <summary>A thumb that moves evenly over the left trackpad: how far, in raw units, in 100 ms.</summary>
    static Play Drag(Play p, int dx, int dy, int steps = 20, short x = 0, short y = 0) { for (int i = 0; i <= steps; i++) p.For(5, new() { Buttons = LTouch | p.S.Buttons & ~LTouch, LeftPadX = (short)(x + dx * i / steps), LeftPadY = (short)(y + dy * i / steps), LeftTrigger = p.S.LeftTrigger, RightTrigger = p.S.RightTrigger }); return p; }

    public static void StickDeadzones()
    {
        Source J(Action<Source> a = null) { var s = new Source { Behavior = Behavior.Joystick }; a?.Invoke(s); return s; }
        Check.Is("joystick: straight through", Near(Out(J(), 0.5), 0.5));
        Check.Is("inner dead zone", Out(J(s => s.DeadInner = 20), 0.15) == 0 && Near(Out(J(s => s.DeadInner = 20), 0.6), 0.5));
        Check.Is("outer dead zone", Near(Out(J(s => s.DeadOuter = 20), 0.8), 1) && Near(Out(J(s => s.DeadOuter = 20), 0.4), 0.5));
        Check.Is("no dead zone", Near(Out(J(s => { s.DeadInner = 30; s.DeadFrom = DeadFrom.None; }), 0.2), 0.2));
        var p = With("LStick", J(s => s.DeadFrom = DeadFrom.Controller)); var o = p.R.Step(LStick(0.2, 0), p.L, .005, 1, null, new PadNeeds { LeftDead = 30 }); Check.Is("dead zone from the controller's own settings", o.Pad.LX == 0 && Near(p.R.Step(LStick(0.65, 0), p.L, .005, 6, null, new PadNeeds { LeftDead = 30 }).Pad.LX, .5));
        Check.Is("dead zone shape: circle", Out(J(s => s.DeadInner = 20), 0.15, 0.5) > 0.1);
        Check.Is("dead zone shape: cross", Out(J(s => { s.DeadInner = 20; s.DeadShape = DeadShape.Cross; }), 0.15, 0.5) == 0);
        Check.Is("dead zone shape: square reaches both edges", Near(Out(J(s => s.DeadShape = DeadShape.Square), 0.7071, 0.7071), 1) && Near(Out(J(), 0.7071, 0.7071), 0.71));
        Check.Is("anti-dead zone", Near(Out(J(s => s.AntiDead = 30), 0.01), 0.307) && Near(Out(J(s => s.AntiDead = 30), 1), 1));
        Check.Is("anti-dead zone buffer", Out(J(s => { s.AntiDead = 30; s.AntiBuffer = 10; }), 0.05) == 0 && Out(J(s => { s.AntiDead = 30; s.AntiBuffer = 10; }), 0.15) > 0.3);
    }

    public static void StickResponse()
    {
        float At(ResponseCurve c, double custom = 100, bool per = false, double y = 0) => Out(new Source { Behavior = Behavior.Joystick, Curve = c, CurveCustom = custom, PerAxis = per }, 0.5, y);
        Check.Is("curve: linear, aggressive, relaxed, wide, extra wide", Near(At(ResponseCurve.Linear), .5) && Near(At(ResponseCurve.Aggressive), .707) && Near(At(ResponseCurve.Relaxed), .354) && Near(At(ResponseCurve.Wide), .25) && Near(At(ResponseCurve.ExtraWide), .125));
        Check.Is("curve: custom", Near(At(ResponseCurve.Custom, 200), .25) && Near(At(ResponseCurve.Custom, 50), .707));
        Check.Is("curve for each axis by itself", Near(At(ResponseCurve.Wide, 100, true, 0.8), .25) && !Near(At(ResponseCurve.Wide, 100, false, 0.8), .25));
        Source S(Action<Source> a) { var s = new Source { Behavior = Behavior.Joystick }; a(s); return s; }
        Check.Is("sensitivity", Near(Out(S(s => s.Speed = 150), .5), .75)); Check.Is("vertical scale", Near(Out(S(s => s.VerticalScale = 50), 0, .8, true), .4));
        Check.Is("invert left and right, up and down", Near(Out(S(s => s.InvertX = true), .5), -.5) && Near(Out(S(s => s.InvertY = true), 0, .5, true), -.5));
        Check.Is("only one axis", Out(S(s => s.Axis = OutAxis.Vertical), .5, .5) == 0 && Out(S(s => s.Axis = OutAxis.Horizontal), .5, .5, true) == 0 && Near(Out(S(s => s.Axis = OutAxis.Vertical), .5, .5, true), .5));
        Check.Is("rotate output", Near(Out(S(s => s.Rotation = 90), 0, .5), .5));
        var p = With("LStick", S(s => s.Out = StickOut.Right)).For(5, LStick(.5, 0)); Check.Is("output joystick: right", Near(p.O.Pad.RX, .5) && p.O.Pad.LX == 0);
        p = With("LStick", S(s => s.Out = StickOut.Mouse)).For(200, LStick(1, 0)); Check.Is("output joystick: mouse", p.O.Pad.LX == 0 && Near(p.Dx, 300, 5));
        p = With("LStick", S(s => { s.RingAt = 80; }), ("LStick.Ring", new[] { C("A") })); bool lo = p.For(5, LStick(.7, 0)).Key("A"), hi = p.For(5, LStick(.9, 0)).Key("A"); Check.Is("outer ring: how far", !lo && hi);
        p.L.Sets[0].Sources["LStick"].RingInside = true; lo = p.For(60, LStick(.7, 0)).Key("A"); hi = p.For(60, LStick(.9, 0)).Key("A"); Check.Is("outer ring turned round: a small push", lo && !hi && !p.For(60, LStick(0, 0)).Key("A"));
        p = With("LStick", S(_ => { }), ("LStick.Click", new[] { C("A") }), ("LStick.Touch", new[] { C("B") })).For(5, LStick(0, 0, TritonButtons.L3 | TritonButtons.LeftStickTouch)); Check.Is("stick click and touch", p.Key("A") && p.Key("B"));
    }

    public static void StickMouse()
    {
        int Moved(Action<Source> a, double x = 1, int ms = 200) { var s = new Source { Behavior = Behavior.JoystickMouse }; a(s); return With("LStick", s).For(ms, LStick(x, 0)).Dx; }
        int plain = Moved(_ => { }); Check.Is("joystick mouse moves while it's held", plain is > 290 and < 310); Check.Is("joystick mouse: sensitivity", Near(Moved(s => s.Speed = 200), plain * 2, 4));
        var p = With("LStick", new Source { Behavior = Behavior.JoystickMouse }).For(100, LStick(0, 1)); Check.Is("joystick mouse: up is up", p.Dy < 0 && p.Dx == 0);
        p = With("LStick", new Source { Behavior = Behavior.JoystickMouse, Smoothing = 40 }).For(5, LStick(1, 0)); int soon = p.Dx; p.For(400); int fast = p.Dx; p.For(5, LStick(0, 0)); p.For(500); Check.Is($"joystick mouse: smoothing", soon <= 1 && fast is > 250 and < 590 && p.Dx > fast && !p.R.Busy);
        p = With("LStick", new Source { Behavior = Behavior.JoystickAngles, TurnSpeed = 360 }); p.L.Sets[0].DotsPerTurn = 3600; p.For(500, LStick(1, 0)); Check.Is("camera by angles: half a turn in half a second", Near(p.Dx, 1800, 20));
        p = With("LPad", new Source { Behavior = Behavior.PadAngles, SwipeDegrees = 180 }); p.L.Sets[0].DotsPerTurn = 3600; Drag(p, 26000, 0); Check.Is("trackpad by angles: half its width is a quarter turn", Near(p.Dx, 900, 20));
        p = With("LStick", new Source { Behavior = Behavior.MouseJoystick, Out = StickOut.Right, MinX = 20, MinY = 20 }).For(200, LStick(.02, 0)); Check.Is("mouse joystick on a stick: starts past the game's dead zone", p.O.Pad.RX is > .2f and < .3f);
    }

    public static void Camera()
    {
        var p = With("LPad", new Source { Behavior = Behavior.JoystickCamera, Out = StickOut.Right, SwipeMs = 200 }); Drag(p, 20000, 0, 6); p.For(100, new()); bool on = p.O.Pad.RX > .9f; p.For(150); Check.Is("joystick camera: a swipe goes on for as long as set", on && p.O.Pad.RX == 0);
        p = With("LPad", new Source { Behavior = Behavior.Joystick, Adaptive = true, AdaptRange = 50 }).For(5, LPad(.5, 0)); bool mid = p.O.Pad.LX == 0; p.For(5, LPad(.75, 0)); Check.Is("adaptive middle: where the thumb comes down", mid && Near(p.O.Pad.LX, .5));
        p = With("LPad", new Source { Behavior = Behavior.Joystick, Adaptive = true, AdaptStart = 40 }).For(5, LPad(.8, 0)); Check.Is("adaptive middle: only near the real one", p.O.Pad.LX > .9f);
        p = With("LPad", new Source { Behavior = Behavior.Joystick }).For(5, new() { LeftPadX = 20000 }); Check.Is("a trackpad that isn't touched does nothing", p.O.Pad.LX == 0);
    }

    public static void PadMouse()
    {
        Play M(Action<Source> a = null) { var s = new Source { Behavior = Behavior.Mouse }; a?.Invoke(s); return With("LPad", s); }
        int plain = Drag(M(), 8000, 0).Dx; Check.Is("trackpad mouse", plain == 200); Check.Is("sensitivity", Drag(M(s => s.Speed = 50), 8000, 0).Dx == 100);
        Check.Is("vertical scale, invert", Drag(M(s => s.VerticalScale = 50), 0, 8000).Dy == -100 && Drag(M(s => s.InvertY = true), 0, 8000).Dy == 200 && Drag(M(s => s.InvertX = true), 8000, 0).Dx == -200);
        var p = Drag(M(s => s.Rotation = 90), 0, 8000); Check.Is("rotation", Near(p.Dx, 200, 2) && Math.Abs(p.Dy) <= 1);
        p = M(s => s.Smoothing = 60); Drag(p, 8000, 0); int then = p.Dx; p.For(600, new()); Check.Is("smoothing: spread out, nothing lost", then < 195 && Near(p.Dx, 200, 1));
        Check.Is("acceleration", Drag(M(s => s.Acceleration = HapticLevel.High), 16000, 0).Dx > 500 && Drag(M(s => s.Acceleration = HapticLevel.Low), 16000, 0).Dx is > 400 and < 1000);
        p = M(s => s.MoveThreshold = 30); int jumps = 0; for (int i = 0; i <= 40; i++) { int was = p.Dx; p.For(5, new() { Buttons = LTouch, LeftPadX = (short)(i * 200) }); if (p.Dx != was) jumps++; } Check.Is("movement threshold: in steps", p.Dx is > 150 and <= 200 && jumps < 8);
        int Roll(double f, double v, bool up) { var q = M(s => { s.Trackball = true; s.Friction = f; s.VerticalFriction = v; }); Drag(q, up ? 0 : 8000, up ? 8000 : 0); int a = q.Dx - q.Dy; q.For(5000, new()); return q.Dx - q.Dy - a; }
        Check.Is("trackball friction", Roll(10, 50, false) > 2 * Roll(90, 50, false)); Check.Is("trackball: more friction up and down", Roll(30, 100, true) < Roll(30, 50, true) / 2 && Near(Roll(30, 100, false), Roll(30, 50, false), 2));
        p = M(s => { s.Trackball = true; s.Friction = 0; }); Drag(p, 8000, 0); p.For(20, new()); p.For(20, LPad(.3, 0)); int d = p.Dx; p.For(200); Check.Is("trackball: a touch stops it", p.Dx == d);
        p = M(s => { s.EdgeSpin = 50; s.EdgeSpinAt = 80; }).For(5, LPad(.9, 0)); d = p.Dx; p.For(200); int mid = M(s => s.EdgeSpin = 50).For(200, LPad(.5, 0)).Dx; Check.Is("edge spin: goes on at the edge only", p.Dx > d + 50 && mid == 0);
        p = With("LPad", new Source { Behavior = Behavior.Mouse, DoubleTapMs = 250, DoubleTapBeep = true }, ("LPad.DoubleTap", new[] { C("A") })); p.For(5, new()).For(50, LPad(0, 0)).For(50, new()).For(20, LPad(0, 0)); Check.Is("double tap: a command, held with the thumb", p.Key("A")); p.For(50, new()); p.For(400).For(20, LPad(0, 0)); Check.Is("a single tap isn't one", !p.Key("A"));
        bool beep = false; p.For(400, new()).For(50, LPad(0, 0)).For(50, new()); p.For(5, LPad(0, 0)); beep = p.O.Beep; Check.Is("double tap beep", beep);
        p = M(s => { s.Damping = Damping.RightSoft; s.DampAmount = 90; }); p.S.RightTrigger = 15000; int soft = Drag(p, 8000, 0).Dx; p = M(s => { s.Damping = Damping.RightSoft; s.DampAmount = 90; }); p.S.RightTrigger = 32767; int full = Drag(p, 8000, 0).Dx; Check.Is("trigger dampening: soft pull only", soft is 19 or 20 && full == 200);
        foreach (var (k, left, any) in new[] { (Damping.LeftSoft, true, false), (Damping.BothSoft, true, false), (Damping.BothSoft, false, false), (Damping.LeftAny, true, true), (Damping.RightAny, false, true), (Damping.BothAny, true, true), (Damping.BothAny, false, true) })
        {
            int With2(int pull) { var q = M(s => s.Damping = k); if (left) q.S.LeftTrigger = pull; else q.S.RightTrigger = pull; return Drag(q, 8000, 0).Dx; }
            Check.Is($"trigger dampening: {k}, {(left ? "left" : "right")}", With2(15000) is 19 or 20 && (any ? With2(32767) is 19 or 20 : With2(32767) == 200) && With2(0) == 200);
        }
        p = M(s => s.Haptics = HapticLevel.Medium); int ticks = 0; for (int i = 0; i < 40; i++) { p.For(5, new() { Buttons = LTouch, LeftPadX = (short)(i * 500) }); if (p.O.Haptic != HapticLevel.Off) ticks++; } Check.Is("haptics while moving", ticks is >= 4 and <= 6 && p.O.Side is 0 or 1);
        p = With("LPad", new Source { Behavior = Behavior.MouseJoystick, Out = StickOut.Right }); Drag(p, 12000, 0); bool on = p.O.Pad.RX > .15f; p.For(50, new()); Check.Is("mouse joystick on a trackpad: speed is push, and it ends with the touch", on && p.O.Pad.RX == 0);
        p = With("LPad", new Source { Behavior = Behavior.MouseJoystick, Out = StickOut.Right, Trackball = true, Friction = 10 }); Drag(p, 12000, 0); p.For(50, new()); Check.Is("mouse joystick: trackball", p.O.Pad.RX > .15f);
        float Least(bool precise) { var q = With("LPad", new Source { Behavior = Behavior.MouseJoystick, Out = StickOut.Right, MinX = 30, MinY = 30, Precise = precise }); Drag(q, 60, 0); return q.O.Pad.RX; } Check.Is("mouse joystick: precise at small movements", Least(false) >= .3f && Least(true) is > 0 and < .3f);
    }

    public static void FlickStick()
    {
        int F(double deg, Action<Source> a = null, int ms = 400) { var s = new Source { Behavior = Behavior.FlickStick }; a?.Invoke(s); var p = With("LStick", s); p.L.Sets[0].DotsPerTurn = 3600; double r = deg * Math.PI / 180; p.For(20, LStick(0, 0)); p.For(ms, LStick(Math.Sin(r), Math.Cos(r))); return p.Dx; }
        Check.Is("flick: to where it's pushed", Near(F(90), 900, 2) && Near(F(-90), -900, 2) && Near(F(180), 1800, 6) && F(0) == 0);
        Check.Is("flick time", F(90, s => s.FlickMs = 400, 200) is > 400 and < 500 && Near(F(90, s => s.FlickMs = 50, 80), 900, 2));
        Check.Is("flick snap: forward only, half, quarter, sixths, eighths", F(10, s => s.Snap = FlickSnap.Forward) == 0 && Near(F(40, s => s.Snap = FlickSnap.Forward), 400, 2) && Near(F(100, s => s.Snap = FlickSnap.Half), 1800, 2) && Near(F(60, s => s.Snap = FlickSnap.Quarter), 900, 2) && Near(F(50, s => s.Snap = FlickSnap.Sixths), 600, 2) && Near(F(50, s => s.Snap = FlickSnap.Eighths), 450, 2));
        Check.Is("forward dead zone angle", F(20, s => s.FrontAngle = 30) == 0 && Near(F(40, s => s.FrontAngle = 30), 400, 2)); Check.Is("flick: invert", Near(F(90, s => s.InvertX = true), -900, 2));
        int Turn(Action<Source> a, out int late) { var s = new Source { Behavior = Behavior.FlickStick }; a(s); var p = With("LStick", s); p.L.Sets[0].DotsPerTurn = 3600; p.For(20, LStick(0, 0)); p.For(100, LStick(0, 1)); for (int d = 0; d <= 90; d += 3) p.For(5, LStick(Math.Sin(d * Math.PI / 180), Math.Cos(d * Math.PI / 180))); int now = p.Dx; p.For(600); late = p.Dx; return now; }
        int t = Turn(_ => { }, out int l); Check.Is("sweep: turning the stick turns the camera", Near(l, 900, 4)); Turn(s => s.Sweep = 200, out l); Check.Is("sweep sensitivity", Near(l, 1800, 4)); t = Turn(s => s.SweepSmoothing = 100, out l); Check.Is("turn smoothing", t < 700 && Near(l, 900, 6));
        int Back(double damp) { var p = With("LStick", new Source { Behavior = Behavior.FlickStick, DeadInner = 50, ReleaseDamping = damp }); p.L.Sets[0].DotsPerTurn = 3600; p.For(20, LStick(0, 0)); p.For(100, LStick(0, 1)); for (int i = 0; i < 8; i++) p.For(5, LStick(.03 * i, 1 - .06 * i)); return p.For(200, LStick(0, 0)).Dx; } Check.Is("release dampening", Math.Abs(Back(100)) < Math.Abs(Back(0)) / 2);
        int Woke(bool yes) { var s = new Source { Behavior = Behavior.FlickStick, FlickOnAwake = yes }; var p = With("LStick", s); p.L.Sets[0].DotsPerTurn = 3600; return p.For(300, LStick(1, 0)).Dx; } Check.Is("flick when it comes on already pushed, or not", Near(Woke(true), 900, 2) && Woke(false) == 0);
        var h = With("LStick", new Source { Behavior = Behavior.FlickStick, TurnHaptics = HapticLevel.Low, TurnHapticDegrees = 30 }); int ticks = 0; h.For(100, LStick(0, 1)); for (int d = 0; d <= 180; d += 3) { h.For(5, LStick(Math.Sin(d * Math.PI / 180), Math.Cos(d * Math.PI / 180))); if (h.O.Haptic != 0) ticks++; } Check.Is("haptics while turning", ticks is 5 or 6);
    }

    public static void Dpads()
    {
        (string, Command[])[] four = { ("LStick.Up", new[] { C("W") }), ("LStick.Down", new[] { C("S") }), ("LStick.Left", new[] { C("A") }), ("LStick.Right", new[] { C("D") }) };
        string Keys(Source s, double x, double y, int ms = 5) { var p = With("LStick", s, four); p.For(ms, LStick(x, y)); return string.Concat(p.O.Keys.OrderBy(k => k)); }
        Source D(Action<Source> a = null) { var s = new Source { Behavior = Behavior.Dpad }; a?.Invoke(s); return s; }
        Check.Is("D-pad: each way", Keys(D(), 0, 1) == "W" && Keys(D(), 0, -1) == "S" && Keys(D(), -1, 0) == "A" && Keys(D(), 1, 0) == "D" && Keys(D(), .7, .7) == "DW");
        Check.Is("D-pad dead zone", Keys(D(s => s.Deadzone = 60), .5, 0) == "" && Keys(D(s => s.Deadzone = 30), .5, 0) == "D");
        Check.Is("four ways", Keys(D(s => s.Shape = DpadShape.FourWay), .7, .69) == "D"); Check.Is("cross gate: a narrower corner", Keys(D(s => s.Shape = DpadShape.CrossGate), .9, .5) == "D" && Keys(D(), .9, .5) == "DW" && Keys(D(s => s.Shape = DpadShape.CrossGate), .7, .7) == "DW");
        Check.Is("overlap", Keys(D(s => s.Overlap = 0), .7, .69) == "D" && Keys(D(s => s.Overlap = 95), .95, .15) == "DW" && Keys(D(s => s.Overlap = 20), .9, .5) == "D");
        var p = With("LStick", D(s => { s.Shape = DpadShape.Analog; s.PulseMs = 100; s.Deadzone = 10; }), four); p.Watch = "D"; p.For(1000, LStick(.6, 0)); int n = p.Presses; p.For(300, LStick(1, 0)); bool held = true; for (int i = 0; i < 20; i++) { p.For(5); held &= p.Key("D"); } Check.Is("analog emulation: pulses, and held at a full push", n is 9 or 10 or 11 && held);
        int On(double percent) { var q = With("LStick", D(s => { s.Shape = DpadShape.Analog; s.PulsePercent = percent; }), four); int c = 0; for (int i = 0; i < 200; i++) { q.For(5, LStick(.5, 0)); if (q.Key("D")) c++; } return c; } Check.Is("analog emulation: pulse width", On(80) > On(20) * 2);
        Check.Is("D-pad: invert, rotate", Keys(D(s => s.InvertX = true), 1, 0) == "A" && Keys(D(s => s.InvertY = true), 0, 1) == "S" && Keys(D(s => s.Rotation = 90), 0, 1) == "D");
        p = With("LStick", D(s => { s.Repeat = true; s.RepeatMs = 100; }), four); p.Watch = "D"; p.For(1000, LStick(1, 0)); Check.Is("hold to repeat, for the whole D-pad", p.Presses == 10);
        p = With("LPad", new Source { Behavior = Behavior.Dpad, NeedsClick = true }, ("LPad.Up", new[] { C("W") }), ("LPad.Click", new[] { C("Q") })).For(20, LPad(0, 1)); bool before = p.O.Keys.Count == 0; p.For(20, LPad(0, 1, TritonButtons.LeftPadClick)); Check.Is("needs a click, and then that click is only that", before && p.Key("W") && !p.Key("Q"));
        p = With("LPad", new Source { Behavior = Behavior.Dpad }, ("LPad.Up", new[] { C("W") }), ("LPad.Ring", new[] { C("LShiftKey") })).For(20, LPad(0, 1)); Check.Is("D-pad: by touch, with an outer ring", p.Key("W") && p.Key("LShiftKey"));
        p = With("LStick", D(s => s.Haptics = HapticLevel.High), four).For(5, LStick(0, 1)); bool tick = p.O.Haptic == HapticLevel.High; p.For(5); Check.Is("D-pad haptics: once a press", tick && p.O.Haptic == 0);

        (string, Command[])[] pads = { ("LPad.Up", new[] { C("W") }), ("LPad.Down", new[] { C("S") }), ("LPad.Left", new[] { C("A") }), ("LPad.Right", new[] { C("D") }) };
        string Pad(double x, double y, Action<Source> a = null) { var s = new Source { Behavior = Behavior.Buttons }; a?.Invoke(s); var q = With("LPad", s, pads).For(5, LPad(x, y)); return string.Concat(q.O.Keys.OrderBy(k => k)); }
        Check.Is("button pad: four, and nothing in the middle", Pad(0, .6) == "W" && Pad(.6, 0) == "D" && Pad(0, 0) == "" && Pad(-.6, 0) == "A" && Pad(0, -.6) == "S");
        Check.Is("button size: two at once when they're big", Pad(.45, .45) == "DW" && Pad(.45, .45, s => s.ButtonSize = 10) == ""); Check.Is("button distance", Pad(0, .9, s => { s.ButtonSize = 10; s.ButtonDistance = 100; }) == "W" && Pad(0, .4, s => { s.ButtonSize = 10; s.ButtonDistance = 100; }) == "");
        p = With("LPad", new Source { Behavior = Behavior.SingleButton }, ("LPad.Click", new[] { C("Q") }), ("LPad.Touch", new[] { C("E") })).For(5, LPad(.5, .5, TritonButtons.LeftPadClick)); Check.Is("single button: click and touch only", p.O.Keys.SetEquals(new[] { "Q", "E" }) && p.O.Pad.LX == 0 && p.Dx == 0);
        p = new Play(("Dpad.Up", new[] { C("W") })); p.Part("Dpad", new Source { Behavior = Behavior.Joystick }); p.Hold(TritonButtons.DpadUp, 5); Check.Is("the D-pad as a stick", p.O.Pad.LY > .99f && p.O.Keys.Count == 0);
        p.Part("Dpad", new Source { Behavior = Behavior.JoystickMouse }); p.Hold(TritonButtons.DpadRight, 100); Check.Is("the D-pad as a mouse", p.Dx > 100);
        p = With("Dpad", new Source { Behavior = Behavior.None }, ("Dpad.Up", new[] { C("W") })).Hold(TritonButtons.DpadUp, 20); Check.Is("none: nothing", p.O.Keys.Count == 0);
    }

    public static void ScrollAndSwipe()
    {
        (string, Command[])[] wheel = { ("LPad.ScrollUp", new[] { C("WheelUp") }), ("LPad.ScrollDown", new[] { C("WheelDown") }) };
        int S(Action<Source> a, int dx, int dy) { var s = new Source { Behavior = Behavior.Scroll }; a(s); return Drag(With("LPad", s, wheel), dx, dy).Scroll; }
        int up = S(_ => { }, 0, 14500); Check.Is("wheel: up and down", up == 1200 && S(_ => { }, 0, -14500) == -1200); Check.Is("wheel: across", S(s => s.Way = ScrollWay.Horizontal, 14500, 0) == -1200 && S(s => s.Way = ScrollWay.Horizontal, 0, 14500) == 0);
        Check.Is("wheel: sensitivity, invert", S(s => s.Speed = 50, 0, 14500) == 600 && S(s => s.InvertY = true, 0, 14500) == -1200);
        int Mom(double f) { var p = With("LPad", new Source { Behavior = Behavior.Scroll, Momentum = true, Friction = f }, wheel); Drag(p, 0, 14500); int then = p.Scroll; p.For(3000, new()); return p.Scroll - then; } Check.Is("wheel: momentum and friction", Mom(20) > Mom(90) && Mom(90) > 0);
        var q = With("LStick", new Source { Behavior = Behavior.Scroll }, ("LStick.ScrollUp", new[] { C("WheelUp") }), ("LStick.ScrollDown", new[] { C("WheelDown") })).For(500, LStick(0, 1)); Check.Is("wheel on a stick: goes on while it's held", q.Scroll is >= 1200 and <= 1560);
        string Row(bool wrap, int notches) { var p = With("LPad", new Source { Behavior = Behavior.Scroll, ListItems = 3, ListWrap = wrap }, ("LPad.List1", new[] { C("A") }), ("LPad.List2", new[] { C("B") }), ("LPad.List3", new[] { C("C") })); string got = ""; double y = 0; p.For(5, new() { Buttons = LTouch }); for (int i = 0; i < notches; i++) { y -= 1450; p.For(100, new() { Buttons = LTouch, LeftPadY = (short)y }); p.For(5); got += p.Last; } return got; }
        Check.Is("list of commands: one after another, round and round", Row(true, 4) == "ABCA"); Check.Is("list: or stops at the end", Row(false, 4) == "ABC");
        q = With("LPad", new Source { Behavior = Behavior.Scroll, Haptics = HapticLevel.Low }, wheel); int ticks = 0; for (int i = 0; i <= 20; i++) { q.For(5, new() { Buttons = LTouch, LeftPadY = (short)(i * 725) }); if (q.O.Haptic != 0) ticks++; } Check.Is("wheel: a tick a notch", ticks is 9 or 10);

        (string, Command[])[] four = { ("LPad.Up", new[] { C("W") }), ("LPad.Down", new[] { C("S") }), ("LPad.Left", new[] { C("A") }), ("LPad.Right", new[] { C("D") }), ("LStick.Right", new[] { C("D") }) };
        string Sw(int dx, int dy, Action<Source> a = null) { var s = new Source { Behavior = Behavior.Swipe }; a?.Invoke(s); var p = With("LPad", s, four); Drag(p, dx, dy); p.For(100, new()); return string.Concat(p.Seen); }
        Check.Is("swipes: each way, once", Sw(20000, 0) == "D" && Sw(-20000, 0) == "A" && Sw(0, 20000) == "W" && Sw(0, -20000) == "S"); Check.Is("swipes: sensitivity, invert", Sw(5000, 0) == "" && Sw(5000, 0, s => s.Speed = 250) == "D" && Sw(20000, 0, s => s.InvertX = true) == "A");
        q = With("LPad", new Source { Behavior = Behavior.Swipe, Momentum = true, Friction = 0 }, four); q.Watch = "D"; Drag(q, 20000, 0, 10); q.For(1500, new()); Check.Is("swipes: momentum repeats", q.Presses > 3);
        q = With("LStick", new Source { Behavior = Behavior.Swipe, Momentum = true }, four); q.Watch = "D"; q.For(1000, LStick(1, 0)); int rep = q.Presses; q = With("LStick", new Source { Behavior = Behavior.Swipe }, four); q.Watch = "D"; q.For(1000, LStick(1, 0)); Check.Is("swipes on a stick: once, or repeating", q.Presses == 1 && rep is 3 or 4);
    }

    public static void Region()
    {
        LayoutFrame R(Action<Source> a, double x, double y, int ms = 10) { var s = new Source { Behavior = Behavior.MouseRegion, RegionSize = 50 }; a(s); return With("LPad", s).For(ms, LPad(x, y)).O; }
        bool At(LayoutFrame o, double x, double y) => o.Point is { } p && Near(p.X, x, .003) && Near(p.Y, y, .003);
        Check.Is("region: size", At(R(_ => { }, 1, 0), .5 + .25 * 9 / 16, .5) && At(R(_ => { }, 0, 1), .5, .25)); Check.Is("region: place", At(R(s => { s.X = 20; s.Y = 80; }, 0, 0), .2, .8));
        Check.Is("region: horizontal and vertical scale", At(R(s => s.HorizontalScale = 200, 1, 0), .5 + .5 * 9 / 16, .5) && At(R(s => s.VerticalScale = 50, 0, 1), .5, .375)); Check.Is("region: invert, rotate", At(R(s => s.InvertY = true, 0, 1), .5, .75) && At(R(s => s.Rotation = 90, 0, 1), .5 + .25 * 9 / 16, .5));
        var p = With("LPad", new Source { Behavior = Behavior.MouseRegion, SnapStart = true }).For(5, LPad(1, 0)); bool mid = At(p.O, .5, .5); p.For(5); Check.Is("region: starts in its middle", mid && !At(p.O, .5, .5));
        p = With("LPad", new Source { Behavior = Behavior.MouseRegion, SnapBack = true }).For(5, LPad(0, 0)); bool saved = p.O.SavePoint; p.For(5); bool once = !p.O.SavePoint; p.For(5, new()); Check.Is("region: and goes back where it was", saved && once && p.O.BackPoint);
        p = With("LStick", new Source { Behavior = Behavior.MouseRegion, RegionSize = 50 }).For(5, LStick(0, -1)); Check.Is("region on a stick", At(p.O, .5, .75)); p.For(5, LStick(0, 0)); Check.Is("back in the middle with it", At(p.O, .5, .5));
        p = With("LPad", new Source { Behavior = Behavior.MouseRegion }, ("LPad.Ring", new[] { C("A") }), ("LPad.Click", new[] { C("MouseLeft") })).For(5, LPad(1, 0, TritonButtons.LeftPadClick)); Check.Is("region: outer ring and click", p.Key("A") && p.Key("MouseLeft"));
    }

    public static void Triggers()
    {
        float T(Action<Source> a, double v) { var s = new Source { Behavior = Behavior.Trigger, Analog = TriggerOut.Left }; a(s); return With("LT", s).For(5, new() { LeftTrigger = (int)(v * 32767) }).O.Pad.LT; }
        Check.Is("trigger: straight through", Near(T(_ => { }, .5), .5)); Check.Is("trigger dead zones", T(s => s.DeadInner = 20, .1) == 0 && Near(T(s => s.DeadInner = 20, .6), .5) && Near(T(s => s.DeadOuter = 50, .5), 1)); Check.Is("trigger curve", Near(T(s => s.Curve = ResponseCurve.Wide, .5), .25)); Check.Is("any pull is a full one", T(s => { s.AnyPullIsFull = true; s.DeadInner = 10; }, .2) == 1);
        var p = With("LT", new Source { Behavior = Behavior.Trigger, Analog = TriggerOut.Right }).For(5, new() { LeftTrigger = 32767 }); Check.Is("output trigger: the other one, or none", p.O.Pad.RT == 1 && p.O.Pad.LT == 0 && T(s => s.Analog = TriggerOut.Off, 1) == 0);
        string Pull(TriggerStyle st, params (int Ms, double V)[] steps) { var q = With("LT", new Source { Behavior = Behavior.Trigger, Style = st, Threshold = 25 }, ("LT.Soft", new[] { C("A") }), ("LT.Full", new[] { C("B") })); var seen = new List<string>(); foreach (var (ms, v) in steps) for (int i = 0; i < ms; i += 5) { q.For(5, new() { LeftTrigger = (int)(v * 32767) }); var k = string.Concat(q.O.Keys.OrderBy(x => x)); if (seen.Count == 0 || seen[^1] != k) seen.Add(k); } return string.Join(',', seen); }
        Check.Is("threshold style: simple", Pull(TriggerStyle.Simple, (50, .1), (50, .4), (50, 1), (50, .4), (50, 0)) == ",A,AB,A,");
        Check.Is("hip fire, aggressive: 60 ms", Pull(TriggerStyle.HipFireAggressive, (40, .5), (50, 1)) == ",B" && Pull(TriggerStyle.HipFireAggressive, (80, .5), (50, 1)) == ",A,AB"); Check.Is("hip fire, normal: 120 ms", Pull(TriggerStyle.HipFireNormal, (100, .5), (50, 1)) == ",B" && Pull(TriggerStyle.HipFireNormal, (150, .5), (50, 1)) == ",A,AB"); Check.Is("hip fire, relaxed: 200 ms", Pull(TriggerStyle.HipFireRelaxed, (180, .5), (50, 1)) == ",B" && Pull(TriggerStyle.HipFireRelaxed, (230, .5), (50, 1)) == ",A,AB");
        Check.Is("hip fire, exclusive: only one of them", Pull(TriggerStyle.HipFireExclusive, (50, .5), (50, 1)) == ",B" && Pull(TriggerStyle.HipFireExclusive, (300, .5), (50, 1), (50, .5), (20, 0)) == ",A,"); Check.Is("hair trigger", Pull(TriggerStyle.HairTrigger, (20, .5), (20, .4), (20, .5), (20, 0)) == "A,,A,");
        p = With("LT", new Source { Behavior = Behavior.Trigger, Threshold = 60, Haptics = HapticLevel.Medium }, ("LT.Soft", new[] { C("A") })).For(5, new() { LeftTrigger = 16000 }); bool no = !p.Key("A"); p.For(5, new() { LeftTrigger = 22000 }); Check.Is("threshold, and a tick at it", no && p.Key("A") && p.O.Haptic == HapticLevel.Medium);
    }
}
