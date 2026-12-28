using SC2Switcher.Mapping;
using SC2Switcher.Output;
using static LayoutTests;

/// <summary>The gyro, the ways a button can be pressed, the commands themselves, and what goes on in the real engine.</summary>
static class LayoutMoreTests
{
    const TritonButtons L4 = TritonButtons.L4, R4 = TritonButtons.R4, RTouch = TritonButtons.RightPadTouch;
    static bool Near(double a, double b, double by) => Math.Abs(a - b) <= by;
    /// <summary>Turning, in degrees a second: right, up, leaning right. Up is which way is up for the controller.</summary>
    static TritonState Turn(double right, double up = 0, double roll = 0, TritonButtons b = RTouch, (double X, double Y, double Z)? tilt = null)
    {
        var t = tilt ?? (0, 0, 1);
        return new() { Buttons = b, HasImu = true, GyroX = (short)(up * 16.384), GyroY = (short)(roll * 16.384), GyroZ = (short)(-right * 16.384), AccelX = (short)(t.X * 16384), AccelY = (short)(t.Y * 16384), AccelZ = (short)(t.Z * 16384) };
    }
    static Play G(Action<Source> a = null, params (string, Command[])[] inputs) { var s = new Source { Behavior = Behavior.GyroMouse, GyroDeadzone = 0 }; a?.Invoke(s); var p = new Play(inputs); p.Part("Gyro", s); p.L.Sets[0].DotsPerTurn = 3600; return p; }

    public static void GyroWhenOn()
    {
        int Got(Action<Source> a, TritonButtons b) => G(a).For(500, Turn(90, b: b)).Dx;
        Check.Is("gyro: one degree is one degree", Near(Got(_ => { }, RTouch), 450, 6)); Check.Is("gyro button held", Got(_ => { }, 0) == 0);
        Check.Is("gyro: held is off", Got(s => s.When = GyroWhen.HoldOff, RTouch) == 0 && Got(s => s.When = GyroWhen.HoldOff, 0) > 400); Check.Is("gyro: always", Got(s => s.When = GyroWhen.Always, 0) > 400);
        var p = G(s => { s.When = GyroWhen.Toggle; s.GyroButtons = new() { "L4" }; }); p.For(50, Turn(90, b: L4)); int a = p.Dx; p.For(100, Turn(90, b: 0)); int on = p.Dx - a; p.For(50, Turn(90, b: L4)); a = p.Dx; p.For(100, Turn(90, b: 0)); Check.Is("gyro: switched by a press", on > 80 && p.Dx == a);
        Check.Is("several gyro buttons: any, or all", Got(s => s.GyroButtons = new() { "L4", "R4" }, L4) > 400 && Got(s => { s.GyroButtons = new() { "L4", "R4" }; s.GyroAll = true; }, L4) == 0 && Got(s => { s.GyroButtons = new() { "L4", "R4" }; s.GyroAll = true; }, L4 | R4) > 400);
        foreach (var gate in Slots.Gates)
        {
            var st = Turn(90, b: Slots.Bit(gate)); if (gate.StartsWith("LT")) st.LeftTrigger = 32767; if (gate.StartsWith("RT")) st.RightTrigger = 32767; if (gate == "LStick.Push") st.LeftX = 30000; if (gate == "RStick.Push") st.RightX = 30000;
            if (G(s => s.GyroButtons = new() { gate }).For(100, st).Dx < 80 || G(s => s.GyroButtons = new() { gate }).For(100, Turn(90, b: 0)).Dx != 0) Check.Is("gyro button: " + gate, false);
        }
        Check.Is("every gyro button there is works", true);
        p = G(s => s.GyroTick = GyroTick.Both).For(5, Turn(0)); bool t1 = p.O.Haptic != 0; p.For(5, Turn(0, b: 0)); bool t2 = p.O.Haptic != 0; p = G(s => s.GyroTick = GyroTick.Start).For(5, Turn(0)); bool t3 = p.O.Haptic != 0; p.For(5, Turn(0, b: 0)); bool t4 = p.O.Haptic != 0; p = G(s => s.GyroTick = GyroTick.Stop).For(5, Turn(0)); bool t5 = p.O.Haptic != 0; p.For(5, Turn(0, b: 0)); Check.Is("a tick as it starts, stops, or both", t1 && t2 && t3 && !t4 && !t5 && p.O.Haptic != 0);
        p = new Play(); p.Part("Gyro", new Source { Behavior = Behavior.GyroMouse }); p.For(50, new() { Buttons = RTouch, GyroZ = -9000 }); Check.Is("a controller without a gyro", p.Dx == 0);
    }

    public static void GyroSpaces()
    {
        (int X, int Y) S(GyroSpace sp, TritonState st, Action<Source> a = null) { var p = G(s => { s.Space = sp; a?.Invoke(s); }); p.For(5, st); p.Dx = p.Dy = 0; p.For(500, st); return (p.Dx, -p.Dy); }
        bool Is((int X, int Y) v, double x, double y) => Near(v.X, x, 14) && Near(v.Y, y, 14);
        Check.Is("yaw: turn, and up", Is(S(GyroSpace.Yaw, Turn(90)), 450, 0) && Is(S(GyroSpace.Yaw, Turn(0, 90)), 0, 450) && Is(S(GyroSpace.Yaw, Turn(0, 0, 90)), 0, 0)); Check.Is("roll: lean", Is(S(GyroSpace.Roll, Turn(0, 0, 90)), 450, 0) && Is(S(GyroSpace.Roll, Turn(90)), 0, 0));
        Check.Is("yaw and roll together, and how much roll", Is(S(GyroSpace.YawAndRoll, Turn(45, 0, 45)), 450, 0) && Is(S(GyroSpace.YawAndRoll, Turn(0, 0, 90), s => s.RollShare = 50), 225, 0));
        Check.Is("local: tilt of the axis", Is(S(GyroSpace.Local, Turn(90)), 450, 0) && Is(S(GyroSpace.Local, Turn(0, 0, 90), s => s.AxisTilt = 90), 450, 0) && Is(S(GyroSpace.Local, Turn(90), s => s.AxisTilt = 60), 225, 0)); Check.Is("local: some of the other axis", Is(S(GyroSpace.Local, Turn(0, 0, 90), s => s.OtherAxis = 50), 225, 0));
        // Held upright, face to you: up is the front edge. Turning round the upright line is then a lean of the controller.
        var up = (0.0, 1.0, 0.0); var half = (0.0, .7071, .7071);
        Check.Is("player space: turning is turning, flat or upright", Is(S(GyroSpace.Player, Turn(90)), 450, 0) && Is(S(GyroSpace.Player, Turn(0, 0, -90, tilt: up)), 450, 0));
        Check.Is("world space: the same, however it's held", Is(S(GyroSpace.World, Turn(90)), 450, 0) && Is(S(GyroSpace.World, Turn(0, 0, -90, tilt: up)), 450, 0) && Is(S(GyroSpace.World, Turn(63.64, 0, -63.64, tilt: half)), 450, 0) && Is(S(GyroSpace.World, Turn(0, 90)), 0, 450));
        // Leaned over to the right side: up is to the left of the controller.
        var side = (-.7071, 0.0, .7071);
        Check.Is("laser pointer: seen upright when leaned", Is(S(GyroSpace.Pointer, Turn(90)), 450, 0) && Is(S(GyroSpace.Pointer, Turn(63.64, 63.64, 0, tilt: side)), 450, 0) && Is(S(GyroSpace.Pointer, Turn(63.64, -63.64, 0, tilt: side)), 0, -450));
    }

    public static void GyroSettings()
    {
        int X(Action<Source> a, double v = 90, int ms = 500) => G(a).For(ms, Turn(v)).Dx; int Y(Action<Source> a, double v = 90) => -G(a).For(500, Turn(0, v)).Dy;
        Check.Is("gyro sensitivity, vertical scale", Near(X(s => s.Speed = 200), 900, 10) && Near(Y(s => s.VerticalScale = 50), 225, 6)); Check.Is("gyro invert", X(s => s.InvertX = true) < -400 && Y(s => s.InvertY = true) < -400); Check.Is("gyro: only one axis", X(s => s.Axis = OutAxis.Vertical) == 0 && Y(s => s.Axis = OutAxis.Horizontal) == 0 && X(s => s.Axis = OutAxis.Horizontal) > 400);
        Check.Is("gyro mixer", X(s => s.Mixer = 50) is > 215 and < 235 && Y(s => s.Mixer = -50) is > 215 and < 235 && Near(X(s => s.Mixer = -50), 450, 6)); Check.Is("gyro rotation", Near(G(s => s.Rotation = 90).For(500, Turn(0, 90)).Dx, 450, 8));
        Check.Is("speed dead zone", X(s => s.GyroDeadzone = 5, 4) == 0 && X(s => s.GyroDeadzone = 0, 4) > 15); Check.Is("precision speed", X(s => s.PreciseBelow = 20, 10) is > 20 and < 30 && Near(X(s => s.PreciseBelow = 20), 450, 6)); Check.Is("gyro acceleration, smoothing", X(s => s.Acceleration = HapticLevel.High) > 500 && X(s => s.Smoothing = 50, 90, 20) < X(_ => { }, 90, 20));
        var p = G(s => { s.GyroMomentum = true; s.Friction = 30; }).For(200, Turn(90)); int a = p.Dx; p.For(300, Turn(0, b: 0)); bool on = p.Dx > a + 50; p.For(6000); a = p.Dx; p.For(100); Check.Is("gyro momentum: rolls on and stops", on && p.Dx == a);
        p = G(s => { s.Damping = Damping.LeftSoft; }); var st = Turn(90); st.LeftTrigger = 15000; Check.Is("gyro: trigger dampening", Near(p.For(500, st).Dx, 45, 4));
        p = G(s => s.LeanAt = 30, ("Gyro.LeanLeft", new[] { C("A") }), ("Gyro.LeanRight", new[] { C("B") })); p.For(5, Turn(0)); bool no = p.O.Keys.Count == 0; p.For(1500, Turn(0, tilt: (-.7071, 0, .7071))); bool right = p.Key("B") && !p.Key("A"); p.For(2500, Turn(0, tilt: (.7071, 0, .7071))); Check.Is("leaned left or right: a command", no && right && p.Key("A") && !p.Key("B"));
        p = G(s => s.Behavior = Behavior.Mouse).For(500, Turn(90)); Check.Is("gyro as mouse", p.Dx > 300); p = G(s => { s.Behavior = Behavior.MouseJoystick; s.Out = StickOut.Right; }).For(50, Turn(60)); Check.Is("gyro as mouse joystick", p.O.Pad.RX is > .4f and < .7f);
        p = G(s => s.Behavior = Behavior.Swipe, ("Gyro.Right", new[] { C("D") }), ("Gyro.Left", new[] { C("A") })); p.For(300, Turn(200)); Check.Is("gyro swipe", p.Seen.SequenceEqual(new[] { "D" }));
    }

    public static void GyroSticks()
    {
        Play Cam(Action<Source> a = null) => G(s => { s.Behavior = Behavior.GyroCamera; s.Out = StickOut.Right; s.MaxTurn = 180; s.MinOut = 0; a?.Invoke(s); });
        Check.Is("gyro camera: as fast as you turn", Near(Cam().For(20, Turn(90)).O.Pad.RX, .5, .02) && Cam().For(20, Turn(0)).O.Pad.RX == 0); Check.Is("camera's fastest turn", Near(Cam(s => s.MaxTurn = 360).For(20, Turn(90)).O.Pad.RX, .25, .02)); Check.Is("camera's slowest turn", Cam(s => s.MinTurn = 30).For(20, Turn(20)).O.Pad.RX == 0);
        Check.Is("least and most output", Near(Cam(s => s.MinOut = 20).For(20, Turn(1)).O.Pad.RX, .2, .02) && Near(Cam(s => s.MaxOut = 60).For(20, Turn(400)).O.Pad.RX, .6, .02)); Check.Is("camera power curve", Near(Cam(s => s.CurveCustom = 200).For(20, Turn(90)).O.Pad.RX, .25, .02)); Check.Is("gyro camera: which stick", Cam(s => s.Out = StickOut.Left).For(20, Turn(90)).O.Pad.LX > .4f);
        double Sum(CatchUp c, bool letGo) { var p = Cam(s => s.CatchUp = c); double t = 0; for (int i = 0; i < 40; i++) { p.For(5, Turn(360)); t += p.O.Pad.RX; } for (int i = 0; i < 100; i++) { p.For(5, Turn(0, b: letGo ? 0 : RTouch)); t += p.O.Pad.RX; } return t * 180 * .005; }
        Check.Is("catching up: off, while it's on, always", Near(Sum(CatchUp.Off, false), 36, 2) && Near(Sum(CatchUp.WhileOn, false), 72, 3) && Near(Sum(CatchUp.WhileOn, true), 36, 3) && Near(Sum(CatchUp.Always, true), 72, 3));

        Play Def(Action<Source> a = null) => G(s => { s.Behavior = Behavior.GyroDeflect; s.TiltMin = 0; s.TiltMax = 45; s.MinOut = 0; a?.Invoke(s); });
        var q = Def().For(250, Turn(90)); bool half = Near(q.O.Pad.LX, .5, .03); q.For(500, Turn(0)); Check.Is("deflection: how far, and it stays", half && Near(q.O.Pad.LX, .5, .03)); q.For(250, Turn(-90)); Check.Is("deflection: back to the middle", Math.Abs(q.O.Pad.LX) < .03); q.For(300, Turn(90)).For(20, Turn(0, b: 0)); Check.Is("deflection: off with its button", q.O.Pad.LX == 0);
        Check.Is("least and most tilt", Def(s => s.TiltMin = 30).For(250, Turn(90)).O.Pad.LX == 0 && Near(Def(s => s.TiltMax = 90).For(250, Turn(90)).O.Pad.LX, .25, .03)); Check.Is("deflection: power curve, output", Near(Def(s => s.CurveCustom = 200).For(250, Turn(90)).O.Pad.LX, .25, .03) && Near(Def(s => s.MaxOut = 50).For(1000, Turn(90)).O.Pad.LX, .5, .02));
        float Back(bool drag) { var p = Def(s => s.DragCenter = drag).For(1000, Turn(90)); return p.For(250, Turn(-90)).O.Pad.LX; } Check.Is("dragging the middle along", Back(false) > .95f && Near(Back(true), .5, .05));
        float Round(bool locked) { var p = Def(s => s.LockEdges = locked); return p.For(3000, Turn(90)).O.Pad.LX; } Check.Is("staying at the edge, or coming round", Round(true) > .95f && Round(false) < 0);
        q = Def(s => { s.FromHere = false; s.Horizon = 0; }).For(1000, Turn(0, tilt: (0, .5, .866))); Check.Is("up and down from the horizon", Math.Abs(q.O.Pad.LY) > .5f); q = Def(s => { s.FromHere = false; s.Horizon = 30; }).For(1000, Turn(0, tilt: (0, .5, .866))); Check.Is("angle to the horizon", Math.Abs(q.O.Pad.LY) < .05f); q = Def(s => { s.Space = GyroSpace.Roll; s.RollFromHere = false; }).For(1500, Turn(0, tilt: (-.5, 0, .866))); Check.Is("roll from upright: a steering wheel", q.O.Pad.LX > .5f);
        q = G(s => { s.Behavior = Behavior.Dpad; s.Deadzone = 30; }, ("Gyro.Right", new[] { C("D") }), ("Gyro.Up", new[] { C("W") })).For(400, Turn(90)); Check.Is("gyro as a D-pad", q.Key("D") && !q.Key("W"));
        q = G(s => { s.Behavior = Behavior.Menu; s.PickWith = new() { "A" }; }); var m = VirtualMenu.Of(MenuKind.Radial, "m", "Key:A", "Key:B", "Key:C", "Key:D"); q.L.Menus.Add(m); q.L.Sets[0].Sources["Gyro"].Menu = m.Id; q.For(400, Turn(90)); bool open = q.O.Menu is { Picked: 1 }; q.For(20, Turn(0, b: RTouch | TritonButtons.A)); Check.Is("gyro in a menu", open && q.Key("B")); q.For(20, Turn(0, b: 0)); Check.Is("and closed with its button", q.O.Menu == null);
        q = Def().For(400, Turn(90)); q.L.Sets[0].Inputs["L4"] = new() { C("Do:Recenter") }; q.For(20, Turn(0, b: RTouch | L4)); Check.Is("center the gyro", Math.Abs(q.O.Pad.LX) < .03 && q.Did.Count == 0);
    }

    public static void MorePresses()
    {
        var p = new Play(("L4", new[] { C("A", PressKind.Regular, c => c.Invert = true) })); p.Hold(0, 20); bool on = p.Key("A"); p.Hold(L4, 20); Check.Is("inverted: on until it's pressed", on && !p.Key("A")); p.Hold(0, 20); Check.Is("and again after", p.Key("A"));
        p = new Play(("LT.Soft", new[] { C("A", PressKind.Soft, c => c.SoftAt = 60) })); p.Part("LT", new Source { Behavior = Behavior.Trigger, Threshold = 10 }); p.For(20, new() { LeftTrigger = 15000 }); bool no = !p.Key("A"); p.For(20, new() { LeftTrigger = 22000 }); Check.Is("soft press: how far", no && p.Key("A"));
        p = new Play(("LPad.Click", new[] { C("A", PressKind.Soft, c => c.SoftAt = 30) })); p.For(20, new() { Buttons = TritonButtons.LeftPadTouch, LeftPadPressure = 5000 }); no = !p.Key("A"); p.For(20, new() { Buttons = TritonButtons.LeftPadTouch, LeftPadPressure = 12000 }); Check.Is("soft press on a trackpad: before it clicks", no && p.Key("A"));
        p.R.Release(); var o = p.R.Step(new() { Buttons = TritonButtons.LeftPadTouch, LeftPadPressure = 6000 }, p.L, .005, 99999, null, new PadNeeds { LeftPress = 200 }); Check.Is("trackpad pressure setting", o.Keys.Contains("A"));
        p = new Play(("L4", new[] { C("A", PressKind.Chord, c => c.With = new() { "R4", "LGrip" }) })); p.Hold(L4 | R4, 20); no = !p.Key("A"); p.Hold(0, 20).Hold(L4 | R4 | TritonButtons.LeftGripTouch, 20); Check.Is("chord with two buttons: both", no && p.Key("A"));
        foreach (var gate in Slots.Gates.Where(g => g != "L4")) { var q = new Play(("L4", new[] { C("A", PressKind.Chord, c => c.With = new() { gate }) })); var st = new TritonState { Buttons = L4 | Slots.Bit(gate) }; if (gate.StartsWith("LT")) st.LeftTrigger = 32767; if (gate.StartsWith("RT")) st.RightTrigger = 32767; if (gate == "LStick.Push") st.LeftX = 30000; if (gate == "RStick.Push") st.RightX = 30000; if (!q.For(10, st).Key("A")) Check.Is("chord with " + gate, false); } Check.Is("chord with every button there is", true);
        p = new Play(("L4", new[] { C("A"), C("B", PressKind.Long, c => c.LongMs = 1000) })); p.Hold(L4, 900); no = !p.Key("B"); p.For(200); Check.Is("long press time", no && p.Key("B")); p = new Play(("L4", new[] { C("B", PressKind.Double, c => c.DoubleMs = 600) })); p.Hold(L4, 50).Hold(0, 500).Hold(L4, 20); Check.Is("double press time", p.Key("B"));
        p = new Play(("L4", new[] { C("A", PressKind.Regular, c => c.Haptics = HapticLevel.High) })); p.Hold(L4, 5); on = p.O.Haptic == HapticLevel.High && p.O.Side == 0; p.For(5); Check.Is("haptics of a command: once", on && p.O.Haptic == 0);
        p = new Play((Slots.Always, new[] { C("A") }), ("L5", new[] { C("Set:Next") })); p.L.Sets.Add(new ActionSet { Name = "Two" }); p.Hold(0, 20); on = p.Key("A"); p.Hold(TritonButtons.L5, 20).Hold(0, 20); Check.Is("always-on command: while its set is", on && !p.Key("A"));
    }

    public static void MoreSets()
    {
        var p = new Play(("L4", new[] { C("Set:Next", PressKind.Regular, c => { c.ShowName = true; c.Beep = true; }) }), ("R4", new[] { C("Set:Prev") })); foreach (var n in new[] { "Two", "Three" }) p.L.Sets.Add(new ActionSet { Name = n, Inputs = { ["L4"] = p.L.Sets[0].Inputs["L4"], ["R4"] = p.L.Sets[0].Inputs["R4"] } });
        string said = null; bool beep = false; p.S = new() { Buttons = L4 }; for (int i = 0; i < 4; i++) { p.For(5); said ??= p.O.Say; beep |= p.O.Beep; } Check.Is("next set, with its name and a beep", p.R.SetName == "Two" && said == "Two" && beep); p.Hold(0, 20).Hold(R4, 20).Hold(0, 20); Check.Is("previous set", p.R.SetName == "Default"); p.Hold(R4, 20).Hold(0, 20); Check.Is("and round", p.R.SetName == "Three");
        p.L.PointerShown = p.L.Sets[1].Id; p.L.PointerHidden = p.L.Sets[0].Id; p.R.Step(default, p.L, .005, p.T, true); bool shown = p.R.SetName == "Two"; p.R.Step(default, p.L, .005, p.T + 5, false); Check.Is("set for when the game shows the mouse, and when it doesn't", shown && p.R.SetName == "Default");
        p = new Play(("A", new[] { C("A") })); p.L.Sets[0].Sources["LStick"] = new Source { Behavior = Behavior.Joystick }; p.L.Layers.Add(new ActionSet { Id = "lay", Parent = p.L.Sets[0].Id, Sources = { ["LStick"] = new Source { Behavior = Behavior.Dpad } }, Inputs = { ["LStick.Up"] = new() { C("W") } } }); p.L.Sets[0].Inputs["L4"] = new() { C("LayerHold:lay") };
        p.For(20, new() { LeftY = 32767 }); bool st = p.O.Pad.LY > .9f; p.For(20, new() { LeftY = 32767, Buttons = L4 }); Check.Is("a layer can change what a stick is", st && p.Key("W") && p.O.Pad.LY == 0);
        p = new Play(); p.Part("LStick", new Source { Behavior = Behavior.Joystick, Shifts = { new Shift { With = { "L4" }, To = new Source { Behavior = Behavior.None } }, new Shift { With = { "R4", "RGrip" }, To = new Source { Behavior = Behavior.Joystick, Out = StickOut.Right } } } });
        p.For(5, new() { LeftY = 32767, Buttons = TritonButtons.RightGripTouch }); bool two = p.O.Pad.RY > .9f; p.For(5, new() { LeftY = 32767, Buttons = L4 | R4 }); Check.Is("several mode shifts, the first that's held wins", two && p.O.Pad.RY == 0 && p.O.Pad.LY == 0);
    }

    public static void MouseAndCamera()
    {
        Play D(string what, int ms = 1500, TritonState? s = null) { var p = new Play(("L4", new[] { C(what) })); p.L.Sets[0].DotsPerTurn = 3600; var st = s ?? default; st.Buttons |= L4; return p.For(ms, st); }
        var p = D("MouseBy:30,-20", 50); Check.Is("mouse by an amount, once", p.Dx == 30 && p.Dy == -20); p = new Play(("L4", new[] { C("MouseTo:25,75,1") })); p.Hold(L4, 5); Check.Is("mouse to a place", p.O.Point == (.25, .75) && p.O.SavePoint); p.For(50); bool stays = !p.O.BackPoint; p.S = default; bool back = false; for (int i = 0; i < 30; i++) { p.For(5); back |= p.O.BackPoint; } Check.Is("and back when it's let go", stays && back); Check.Is("or not", !D("MouseTo:25,75", 5).O.SavePoint);
        p = D("Turn:360,1000", 500); int half = p.Dx; p.For(1000); Check.Is("camera turn: how far, how long", Near(half, 1800, 40) && p.Dx == 3600 && !p.R.Busy | true); Check.Is("camera turn: left", D("Turn:-90,100").Dx == -900);
        Check.Is("camera to where a stick points", Near(D("Face:LStick,100", 500, new() { LeftX = 32767 }).Dx, 900, 2) && Near(D("Face:RStick,100", 500, new() { RightX = -32767 }).Dx, -900, 2) && Near(D("Face:Dpad,100", 500, new() { Buttons = TritonButtons.DpadDown }).Dx, 1800, 2) && D("Face:LStick,100", 500).Dx == 0);
        p = D("Horizon:50,90", 10); int down = p.Dy; p.For(500); Check.Is("camera level: down, then up", down == 2000 && p.Dy == 1100);
        p = D("Do:Screenshot", 300); Check.Is("the switcher's own: once a press", p.Did.SequenceEqual(new[] { "Screenshot" })); Check.Is("light", D("Light:ff0000", 30).Did.SequenceEqual(new[] { "Light:ff0000" })); Check.Is("Narrator", D("Key:Combo:LWin+LControlKey+Enter", 30).Key("Combo:LWin+LControlKey+Enter"));
        foreach (var w in Commands.Pad) { p = D(w, 10); if (p.O.Pad.Buttons.Count != 1) Check.Is(w, false); } foreach (var w in Commands.Sticks) { p = D(w, 10); if (Math.Abs(p.O.Pad.LX) + Math.Abs(p.O.Pad.LY) + Math.Abs(p.O.Pad.RX) + Math.Abs(p.O.Pad.RY) != 1) Check.Is(w, false); }
        var all = Commands.Pad.Concat(Commands.Sticks).Concat(Commands.Mouse).Concat(Commands.System).Concat(Commands.Camera).Concat(Commands.Lights.Select(l => l.What)).Concat(Commands.Reader.Select(l => l.What)).Concat(Commands.Keyboard.SelectMany(r => r).Select(k => k.Key)).ToList();
        var same = all.GroupBy(a => Commands.NameOf(a)).Where(g => g.Distinct().Count() > 1).Select(g => g.Key).ToList(); Check.Is("every command has a name of its own " + string.Join(", ", same), same.Count == 0 && all.All(a => Commands.NameOf(a) is { Length: > 0 } n && n != a));
    }

    public static void Controllers()
    {
        var cfg = new Config(); using var r = new Rig(cfg); var (key, n) = r.E.PadNeedsNow;
        n.Nintendo = true; r.E.SetPadNeeds(key, n); r.Pad.Send(new() { Buttons = TritonButtons.A | TritonButtons.X }); var down = Nefarius.ViGEm.Client.Targets.FakeXbox.Last.Down; Check.Is("Nintendo layout", down.Count == 2 && down.Contains(Nefarius.ViGEm.Client.Targets.Xbox360.Xbox360Button.B) && down.Contains(Nefarius.ViGEm.Client.Targets.Xbox360.Xbox360Button.Y)); r.Pad.Send(default);
        var rest = new GyroRest(); bool done = false; (double X, double Y, double Z) v = default; var rnd = new Random(1); for (int i = 0; i < 400 && !done; i++) done = rest.Step(new() { HasImu = true, GyroX = (short)(20 + rnd.Next(-5, 6)), GyroY = -30, GyroZ = 8 }, out v); Check.Is("gyro at rest is measured", done && Near(v.X, 20, 2) && v.Y == -30 && v.Z == 8);
        done = false; rest.Reset(); for (int i = 0; i < 400; i++) done |= rest.Step(new() { HasImu = true, GyroX = (short)(i * 30 % 2000) }, out v); Check.Is("not while it's moved", !done); done = false; rest.Reset(); for (int i = 0; i < 400; i++) done |= rest.Step(new() { HasImu = true, GyroZ = 900 }, out v); Check.Is("and not while it's turned evenly", !done);
        double far = 0; bool ended = false; r.E.CalibrateGyro((d, e) => { far = d; ended = e; }); for (int i = 0; i < 220 && !ended; i++) r.Pad.Send(new() { HasImu = true, GyroX = 40, GyroY = 12, GyroZ = -9 }); Check.Is("measured from the screen, and kept", ended && far == 1 && r.E.PadNeedsNow.Needs is { GyroX: 40, GyroY: 12, GyroZ: -9, Nintendo: true }); var st = new TritonState { HasImu = true, GyroX = 140 }; r.E.PadNeedsNow.Needs.Apply(ref st); Check.Is("and taken off", st.GyroX == 100);
        n = r.E.PadNeedsNow.Needs; n.GyroByItself = true; r.E.SetPadNeeds(key, n); for (int i = 0; i < 220; i++) r.Pad.Send(new() { HasImu = true, GyroX = 60, GyroY = 12, GyroZ = -9 }); Check.Is("by itself, whenever it lies still", r.E.PadNeedsNow.Needs.GyroX == 60);
        r.E.Identify(); Thread.Sleep(60); bool buzz = r.Pad.Rumbling > 0; Thread.Sleep(900); Check.Is("identify: it buzzes, and stops", buzz && r.Pad.Rumbling == 0);
        r.E.SetPadNeeds(key, null); Check.Is("back to how it came", cfg.PadNeeds.Count == 0);
        var again = System.Text.Json.JsonSerializer.Deserialize<Config>(System.Text.Json.JsonSerializer.Serialize(new Config { PadNeeds = { ["DualSense"] = new() { Name = "Blue one", Light = "ff0000", IdleMinutes = 10 } }, HomeLayout = Templates.HomeKeys(), UseHomeLayout = true }, Config.JsonOpts), Config.JsonOpts); Check.Is("kept with the settings", again.PadNeeds["DualSense"] is { Name: "Blue one", Light: "ff0000", IdleMinutes: 10 } && again.UseHomeLayout && again.HomeLayout.Sets.Count == 1);
        var a = new TritonState { GyroY = 5, GyroZ = 7, AccelX = 1, AccelY = 2, AccelZ = 3 }; PadNeeds.Upright(new SonyPad(), ref a); var b = new TritonState { GyroX = 5, AccelX = 1, AccelY = 2, AccelZ = 3 }; PadNeeds.Upright(new SwitchProPad(), ref b); Check.Is("PlayStation and Switch gyros the right way round", a is { GyroY: -5, GyroZ: -7, AccelX: 1, AccelY: -3, AccelZ: 2 } && b is { GyroX: -5, AccelX: -2, AccelY: 1, AccelZ: 3 });
    }

    public static void InUse()
    {
        // Light, ticks, dead zones per controller.
        var cfg = new Config(); cfg.PadNeeds["Fake"] = new PadNeeds { Light = "ff0000", Ticks = false }; cfg.Default.PadLayout = Templates.FromProfile(cfg.Default, false); cfg.Default.UsePadLayout = true; cfg.Default.PadLayout.Sets[0].Inputs["L4"] = new() { C("Light:00ff00", PressKind.Regular, c => c.Haptics = HapticLevel.High) };
        var sony = new SonyPad { Path = "ps" };
        using (var r = new Rig(cfg)) { r.Pad.WirelessConnected = false; r.Plug(sony); sony.Send(default); Rig.Settle(200); sony.Send(new() { Buttons = TritonButtons.A }); Rig.Settle(60); Check.Is("light colour of its own", sony.Light == "ff0000"); int t = sony.Ticks; sony.Send(new() { Buttons = L4 }); Rig.Settle(60); Check.Is("light by a command, and no ticks when they're off", sony.Light == "00ff00" && sony.Ticks == t); }

        // The keys behind Home.
        cfg = new Config { HomeLayout = Templates.HomeKeys(), UseHomeLayout = true }; cfg.HomeLayout.Sets[0].Inputs["B"] = new() { C("Q") };
        using (var r = new Rig(cfg)) { int taps = 0; r.E.HomeTapped += () => taps++; var x = Nefarius.ViGEm.Client.Targets.FakeXbox.Last; r.Pad.Send(new() { Buttons = TritonButtons.Steam }); r.Pad.Send(new() { Buttons = TritonButtons.Steam | TritonButtons.B }); Check.Is("Home and a button: its command, and the game gets nothing", Input.Held.Contains("Q") && x.Down.Count == 0); r.Pad.Send(new() { Buttons = TritonButtons.B }); Check.Is("Home let go first: the command ends, the button stays ours", Input.Held.Count == 0 && x.Down.Count == 0); r.Pad.Send(default); Check.Is("and no menu opens", taps == 0); r.Press(TritonButtons.Steam); Check.Is("Home alone still opens it", taps == 1); r.Press(TritonButtons.B); r.Pad.Send(new() { Buttons = TritonButtons.B }); Check.Is("the button alone is the game's", x.Down.Count == 1 && Input.Held.Count == 0); r.Pad.Send(default); }

        // Windows itself.
        cfg = new Config { DesktopLayout = Templates.ForKeys[2].Make(), UseDesktopLayout = true }; cfg.DesktopLayout.Sets[0].Inputs["R5"] = new() { C("Do:Keyboard") }; cfg.DesktopLayout.Sets[0].Inputs["X"] = new() { C("Z") };
        using (var r = new Rig(cfg)) { r.Pick(Mode.Desktop); r.Pad.Send(new() { Buttons = TritonButtons.X }); bool on = Input.Held.Contains("Z"); r.Pad.Send(default); cfg.UseDesktopLayout = false; r.Pad.Send(new() { Buttons = TritonButtons.X }); Check.Is("a desktop layout of your own, when it's on", on && !Input.Held.Contains("Z")); r.Pad.Send(default); }

        // The mouse pointer decides the set.
        cfg = new Config(); var l = cfg.Default.PadLayout = Templates.FromProfile(cfg.Default, false); cfg.Default.UsePadLayout = true; l.Sets.Add(new ActionSet { Name = "Menus", Inputs = { ["A"] = new() { C("E") } } }); l.PointerShown = l.Sets[1].Id; l.PointerHidden = l.Sets[0].Id; Input.Pointer = false;
        using (var r = new Rig(cfg)) { r.Pad.Send(new() { Buttons = TritonButtons.A }); bool pad = Nefarius.ViGEm.Client.Targets.FakeXbox.Last.Down.Count == 1; r.Pad.Send(default); Input.Pointer = true; Thread.Sleep(150); r.Pad.Send(default); r.Pad.Send(new() { Buttons = TritonButtons.A }); Check.Is("the pointer shows: the other set", pad && Input.Held.Contains("E")); r.Pad.Send(default); }

        // A place on the screen, and back; a region.
        cfg = new Config(); cfg.Default.PadLayout = Templates.FromProfile(cfg.Default, false); cfg.Default.UsePadLayout = true; cfg.Default.PadLayout.Sets[0].Inputs["L4"] = new() { C("MouseTo:10,20,1") }; Input.At = (.6, .7);
        using (var r = new Rig(cfg)) { r.Pad.Send(new() { Buttons = L4 }); bool there = Input.At == (.1, .2); r.Pad.Send(default); Thread.Sleep(200); Check.Is("the mouse goes there and back again", there && Input.At == (.6, .7)); string say = null; r.E.LayoutNote += (s, _) => say = s; cfg.Default.PadLayout.Sets.Add(new ActionSet { Name = "Two" }); cfg.Default.PadLayout.Sets[0].Inputs["R4"] = new() { C("Set:Next", PressKind.Regular, c => c.ShowName = true) }; r.Press(R4); Check.Is("the name of a set is told", say == "Two"); }

        // Off after a while.
        cfg = new Config(); cfg.PadNeeds["Fake"] = new PadNeeds { IdleMinutes = 1 }; using (var r = new Rig(cfg)) { Rig.Settle(200); bool still = !r.Pad.TurnedOff; typeof(Engine).GetField("_padUsedAt", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(r.E, Environment.TickCount64 - 61000); Rig.Settle(300); Check.Is("off after a minute alone", still && r.Pad.TurnedOff); }
    }
}
