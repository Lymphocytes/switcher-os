namespace SC2Switcher.Mapping;

/// <summary>Layouts to start from.</summary>
public static class Templates
{
    public static readonly (string Name, string About, Func<PadLayout> Make)[] ForPads =
    {
        ("Gamepad", "Every button is itself. The paddles do nothing until you set them.", () => Gamepad()),
        ("Gamepad with mouse aim", "The right trackpad and the gyro move the mouse. For games that take a controller and a mouse together.", () => MouseAim()),
        ("Gamepad with camera controls", "The gyro moves the right stick while you touch the right trackpad or pull the left trigger.", () => GyroStick()),
        ("Gamepad with a radial menu", "The left trackpad opens a ring of eight number keys. The rest is a normal gamepad.", () => WithRing()),
    };
    public static readonly (string Name, string About, Func<PadLayout> Make)[] ForKeys =
    {
        ("Keyboard and mouse", "WASD on the left stick, the mouse on the right stick and trackpad.", () => FromProfile(new Profile(), true)),
        ("Keyboard and mouse with gyro", "The same, and the gyro aims while you touch the right trackpad.", () => { var l = FromProfile(new Profile(), true); l.Sets[0].Sources["Gyro"] = new Source { Behavior = Behavior.GyroMouse }; return l; }),
        ("Web and desktop", "The left stick scrolls, the right side is the mouse, and the buttons are Enter, Esc and shortcuts.", () => Desktop()),
    };

    /// <summary>What the buttons do while Home is held, to start from. Home + Y turns the controller off, whatever is here.</summary>
    public static PadLayout HomeKeys()
    {
        var l = New("While Home is held", out var s);
        void Put(string slot, string what) => s.Inputs[slot] = One(what);
        Put("A", "Do:Modes"); Put("X", "Do:Keyboard"); Put("B", "Key:Combo:LMenu+F4"); Put("RB", "Do:Screenshot"); Put("LB", "Do:Magnifier"); Put("View", "Key:Combo:LMenu+Tab"); Put("Menu", "Key:Combo:LMenu+Enter");
        Put("RPad.Click", "Key:MouseLeft"); Put("LPad.Click", "Key:MouseRight"); Put("RT.Soft", "Key:MouseLeft"); Put("LT.Soft", "Key:MouseRight");
        Put("Dpad.Up", "Key:VolumeUp"); Put("Dpad.Down", "Key:VolumeDown"); Put("Dpad.Left", "Do:BrightDown"); Put("Dpad.Right", "Do:BrightUp"); Put("LStick.ScrollUp", "Key:WheelUp"); Put("LStick.ScrollDown", "Key:WheelDown");
        s.Sources["Dpad"] = new Source { Behavior = Behavior.Dpad, Deadzone = 0 }; s.Sources["LT"] = new Source { Behavior = Behavior.Trigger }; s.Sources["RT"] = new Source { Behavior = Behavior.Trigger };
        s.Sources["RPad"] = new Source { Behavior = Behavior.Mouse }; s.Sources["RStick"] = new Source { Behavior = Behavior.JoystickMouse, DeadInner = 10 }; s.Sources["LStick"] = new Source { Behavior = Behavior.Scroll };
        return l;
    }

    static PadLayout New(string name, out ActionSet set) { set = new ActionSet { Name = "Default" }; return new PadLayout { Name = name, Sets = { set } }; }
    static List<Command> One(params string[] what) => new() { Command.Of(what) };

    /// <summary>A layout that does exactly what the profile's simple settings do, to change from there.</summary>
    public static PadLayout FromProfile(Profile p, bool keys)
    {
        var l = New(p.Name == "Default" ? "Standard layout" : p.Name, out var s);
        void Put(string slot, string? what) { if (what != null) s.Inputs[slot] = One(what); }
        string? Of(Control c)
        {
            if (keys) return p.KeyMap.TryGetValue(c, out var k) && !string.IsNullOrEmpty(k) && k != "None" ? "Key:" + k : null;
            var b = p.ButtonMap.TryGetValue(c, out var m) ? m : PadButton.None;
            if (p.SwapABXY) b = b switch { PadButton.A => PadButton.B, PadButton.B => PadButton.A, PadButton.X => PadButton.Y, PadButton.Y => PadButton.X, _ => b };
            return b == PadButton.None ? null : "Pad:" + b;
        }
        foreach (var (slot, c) in Slots.Buttons) if (c != Control.Steam) Put(slot, Of(c));
        s.Sources["Dpad"] = new Source { Behavior = Behavior.Dpad, Deadzone = 0 };
        Put("Dpad.Up", Of(Control.DpadUp)); Put("Dpad.Down", Of(Control.DpadDown)); Put("Dpad.Left", Of(Control.DpadLeft)); Put("Dpad.Right", Of(Control.DpadRight));

        foreach (var left in new[] { true, false })
        {
            string t = left ? "LT" : "RT", st = left ? "LStick" : "RStick", pad = left ? "LPad" : "RPad";
            var trig = left ? p.LeftTrigger : p.RightTrigger; var stick = left ? p.LeftStick : p.RightStick;
            s.Sources[t] = new Source { Behavior = Behavior.Trigger, DeadInner = trig.InnerDeadzone, DeadOuter = trig.OuterDeadzone, AnyPullIsFull = trig.HairTrigger, Analog = keys ? TriggerOut.Off : left ? TriggerOut.Left : TriggerOut.Right, Threshold = keys && trig.HairTrigger ? Math.Max(1, trig.InnerDeadzone) : 25 };
            if (keys) Put(t + ".Soft", Of(left ? Control.LT : Control.RT));

            if (!keys) s.Sources[st] = Shaped(stick, Behavior.Joystick, left ? StickOut.Left : StickOut.Right);
            else if (left)
            {
                s.Sources[st] = new Source { Behavior = Behavior.Dpad, Deadzone = 49 };
                Put("LStick.Up", Of(Control.LeftStickUp)); Put("LStick.Down", Of(Control.LeftStickDown)); Put("LStick.Left", Of(Control.LeftStickLeft)); Put("LStick.Right", Of(Control.LeftStickRight));
            }
            else { var m = Shaped(stick, Behavior.JoystickMouse, StickOut.Right); m.Speed = Math.Round(p.StickMouseSpeed * stick.Sensitivity * stick.Sensitivity / 10000); s.Sources[st] = m; }

            var role = left ? p.LeftTrackpad : p.RightTrackpad;
            if (!keys && !left && role == TrackpadRole.Mouse && p.Mode == Mode.Xbox && !p.TrackpadMouseInXbox) role = TrackpadRole.None;
            if (keys && role is TrackpadRole.LeftStick or TrackpadRole.RightStick or TrackpadRole.Dpad) role = TrackpadRole.None;
            var src = new Source { Out = role == TrackpadRole.LeftStick ? StickOut.Left : StickOut.Right };
            s.Sources[pad] = src;
            switch (role)
            {
                case TrackpadRole.Mouse:
                    src.Behavior = Behavior.Mouse; src.Speed = p.TrackpadSensitivity;
                    if (!keys)
                    {
                        var also = s.Inputs.TryGetValue(pad + ".Click", out var had) ? had[0].Do : new();
                        s.Inputs[pad + ".Click"] = One(also.Append(left ? "Key:MouseRight" : "Key:MouseLeft").ToArray());
                    }
                    break;
                case TrackpadRole.Scroll: src.Behavior = Behavior.Scroll; src.Speed = p.ScrollSensitivity; break;
                case TrackpadRole.LeftStick or TrackpadRole.RightStick: src.Behavior = Behavior.Joystick; break;
                case TrackpadRole.Dpad:
                    src.Behavior = Behavior.Dpad; src.Shape = DpadShape.FourWay; src.NeedsClick = true; src.Deadzone = 0;
                    Put(pad + ".Up", "Pad:DpadUp"); Put(pad + ".Down", "Pad:DpadDown"); Put(pad + ".Left", "Pad:DpadLeft"); Put(pad + ".Right", "Pad:DpadRight");
                    break;
            }
        }
        // The wheel's own directions, for every part that can be made one.
        foreach (var x in new[] { "LPad", "RPad", "LStick", "RStick" }) { Put(x + ".ScrollUp", "Key:WheelUp"); Put(x + ".ScrollDown", "Key:WheelDown"); }

        var g = p.Gyro;
        s.Sources["Gyro"] = new Source
        {
            Behavior = g.Target == GyroTarget.Mouse ? Behavior.Mouse : g.Target == GyroTarget.Off || keys ? Behavior.None : Behavior.MouseJoystick,
            Out = g.Target == GyroTarget.LeftStick ? StickOut.Left : StickOut.Right, Speed = g.SensitivityX, VerticalScale = g.SensitivityX > 0 ? Math.Round(g.SensitivityY / g.SensitivityX * 100) : 100,
            InvertX = g.InvertX, InvertY = g.InvertY, Space = g.UseRoll ? GyroSpace.Roll : GyroSpace.Yaw, GyroDeadzone = g.Deadzone, GyroButtons = new() { SlotOf(g.ActivationButton) },
            When = g.Activation switch { GyroActivation.Always => GyroWhen.Always, GyroActivation.Toggle => GyroWhen.Toggle, _ => GyroWhen.Hold },
        };
        return l;
    }

    static Source Shaped(StickSettings t, Behavior b, StickOut o) => new()
    {
        Behavior = b, Out = o, DeadInner = t.InnerDeadzone, DeadOuter = t.OuterDeadzone, AntiDead = t.AntiDeadzone, Speed = t.Sensitivity, InvertX = t.InvertX, InvertY = t.InvertY,
        Curve = t.Curve switch { StickCurve.Smooth => ResponseCurve.Smooth, StickCurve.Aggressive => ResponseCurve.Aggressive, StickCurve.Precise => ResponseCurve.Wide, _ => ResponseCurve.Linear },
    };
    /// <summary>What a button of the simple settings is called here.</summary>
    public static string SlotOf(Control c) => c switch
    {
        Control.LT => "LT.Soft", Control.RT => "RT.Soft", Control.DpadUp => "Dpad.Up", Control.DpadDown => "Dpad.Down", Control.DpadLeft => "Dpad.Left", Control.DpadRight => "Dpad.Right",
        _ => Slots.Buttons.FirstOrDefault(b => b.C == c).Slot ?? "L4",
    };

    static PadLayout Gamepad() { var l = FromProfile(new Profile { TrackpadMouseInXbox = false, LeftTrackpad = TrackpadRole.None }, false); l.Name = "Gamepad"; return l; }
    static PadLayout MouseAim()
    {
        var l = Gamepad(); l.Name = "Gamepad with mouse aim"; var s = l.Sets[0];
        s.Sources["RPad"] = new Source { Behavior = Behavior.Mouse, Trackball = true, Speed = 120 }; s.Inputs["RPad.Click"] = One("Pad:R3");
        s.Sources["Gyro"] = new Source { Behavior = Behavior.Mouse, GyroButtons = new() { "RPad.Touch", "LT.Soft" } };
        return l;
    }
    static PadLayout GyroStick()
    {
        var l = Gamepad(); l.Name = "Gamepad with camera controls";
        l.Sets[0].Sources["Gyro"] = new Source { Behavior = Behavior.GyroCamera, Out = StickOut.Right, GyroButtons = new() { "RPad.Touch", "LT.Soft" } };
        l.Sets[0].Sources["RPad"] = new Source { Behavior = Behavior.MouseJoystick, Out = StickOut.Right };
        return l;
    }
    static PadLayout WithRing()
    {
        var l = Gamepad(); l.Name = "Gamepad with a radial menu"; var s = l.Sets[0];
        var ring = VirtualMenu.Of(MenuKind.Radial, "Number keys", Enumerable.Range(1, 8).Select(i => "Key:D" + i).ToArray()); ring.X = 30; ring.Y = 60; l.Menus.Add(ring);
        s.Sources["LPad"] = new Source { Behavior = Behavior.Menu, Menu = ring.Id, Haptics = HapticLevel.Low };
        return l;
    }
    static PadLayout Desktop()
    {
        var l = FromProfile(new Profile().DesktopVariant(), true); l.Name = "Web and desktop"; var s = l.Sets[0];
        s.Sources["LStick"] = new Source { Behavior = Behavior.Scroll };
        s.Inputs["LStick.ScrollUp"] = One("Key:WheelUp"); s.Inputs["LStick.ScrollDown"] = One("Key:WheelDown");
        foreach (var k in new[] { "LStick.Up", "LStick.Down", "LStick.Left", "LStick.Right" }) s.Inputs.Remove(k);
        return l;
    }
}
