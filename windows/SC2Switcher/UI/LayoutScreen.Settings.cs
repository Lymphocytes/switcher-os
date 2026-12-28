using SC2Switcher.Controller;
using SC2Switcher.Mapping;

namespace SC2Switcher.UI;

/// <summary>Settings: of one command, of a part of the controller, of on-screen menus, and of the controller itself.</summary>
internal sealed partial class LayoutScreen
{
    static string LevelName(HapticLevel h) => h.ToString();

    /// <summary>A page where any number of buttons can be switched on.</summary>
    void PushGates(string title, string help, Func<List<string>> look, Func<List<string>> own, string? not = null, int least = 0) => Push("gates", title, () => Slots.Gates.Where(g => g != not).Select((g, i) =>
    {
        var r = Flip(GateName(g), help, () => look().Contains(g), v => { var l = own(); if (v) { if (!l.Contains(g)) l.Add(g); } else if (l.Count > least) l.Remove(g); else Toast("At least one is needed"); }, Changed); r.Part = PartOf(g); return r;
    }).Concat(new[]
    {
        new Row { Kind = Kind.Line, Label = "Select all", Glyph = "\uE73E", Dim = true, Run = () => { var l = own(); l.Clear(); l.AddRange(Slots.Gates.Where(g => g != not)); Changed(); Toast("All of them"); } },
        new Row { Kind = Kind.Line, Label = "Select none", Glyph = "\uE711", Dim = true, Run = () => { var l = own(); if (l.Count > least) l.RemoveRange(least, l.Count - least); Changed(); Toast(least == 0 ? "None of them" : "Only the first one: at least one is needed"); } },
    }).ToList());

    /// <summary>Any colour, as red, green and blue. Lower ones all together make it dimmer.</summary>
    static void Colour(List<Row> rows, string now, Action<string> put, Action changed)
    {
        if (now.Length != 6 || !int.TryParse(now, System.Globalization.NumberStyles.HexNumber, null, out int c)) return;
        foreach (var (name, at) in new[] { ("Red", 16), ("Green", 8), ("Blue", 0) })
        {
            rows.Add(Slide(name, "Together they make any colour. All three lower is dimmer.", () => (c >> at & 255) / 2.55, v => { c = c & ~(255 << at) | (int)Math.Round(v * 2.55) << at; put(c.ToString("X6")); }, 0, 100, 2, "%", changed)); rows[^1].Indent = true;
        }
    }

    // ------------------------------------------------------------------ one command

    void PushCommand(string slot, int at) => Push("command", SlotTitle(slot), () =>
    {
        var rows = new List<Row>(); var look = Look(slot).Commands; if (at >= look.Count) return rows;
        var c = look[at]; Command Own1() => Own(slot)[at];
        rows.Add(Tag(Pick("Press", "How the button has to be pressed for this command.", () => c.Press, v => Own1().Press = v, Enum.GetValues<PressKind>(), PressName, Changed, k => k switch
        {
            PressKind.Regular => "On while the button is down.", PressKind.Double => "Pressed twice quickly.", PressKind.Long => "Held for a while.", PressKind.Start => "Once, as the button goes down.", PressKind.Release => "Once, as the button comes up.",
            PressKind.Chord => "While other buttons are held too.", _ => "For triggers and trackpads that feel how hard: before the click.",
        }), "Activation"));
        if (c.Press == PressKind.Chord) rows.Add(Line("Together with", "These have to be held as well, all of them.", () => GatesText(c.With, true), () => PushGates("Together with", "Has to be held as well.", () => at < Look(slot).Commands.Count ? Look(slot).Commands[at].With : new(), () => Own1().With, slot, 1)));
        if (c.Press == PressKind.Long) rows.Add(Slide("Long press time", "How long to hold it.", () => c.LongMs, v => Own1().LongMs = (int)v, 100, 5000, 50, " ms", Changed));
        if (c.Press == PressKind.Double) rows.Add(Slide("Double press time", "How quickly the second press has to come.", () => c.DoubleMs, v => Own1().DoubleMs = (int)v, 100, 1000, 25, " ms", Changed));
        if (c.Press == PressKind.Soft)
        {
            rows.Add(Slide("Soft press point", "How far, or how hard.", () => c.SoftAt, v => Own1().SoftAt = v, 1, 99, 1, "%", Changed));
            rows.Add(Pick("Soft press style", "", () => c.SoftStyle, v => Own1().SoftStyle = v, Enum.GetValues<TriggerStyle>(), StyleName, Changed, StyleHelp));
        }
        if (c.Press is PressKind.Regular or PressKind.Release) rows.Add(Flip("Interruptible", "On: a long, double or chord press of the same button takes its place. Off: it always happens as well.", () => c.Interruptible, v => Own1().Interruptible = v, Changed));
        if (c.Press is PressKind.Regular or PressKind.Chord or PressKind.Soft) rows.Add(Flip("Inverted", "On until the button is pressed, and off while it is.", () => c.Invert, v => Own1().Invert = v, Changed));
        rows.Add(Tag(Flip("Toggle", "Press once for on, again for off.", () => c.Toggle, v => Own1().Toggle = v, Changed), "Settings"));
        rows.Add(Flip("Hold to repeat (turbo)", "Presses again and again while it's held.", () => c.Turbo, v => Own1().Turbo = v, Changed));
        if (c.Turbo) rows.Add(Slide("Repeat speed", "Time from one press to the next.", () => c.RepeatMs, v => Own1().RepeatMs = (int)v, 30, 1000, 10, " ms", Changed));
        rows.Add(Slide("Start delay", "Waits this long before it starts.", () => c.StartDelay, v => Own1().StartDelay = (int)v, 0, 2000, 50, " ms", Changed));
        rows.Add(Slide("End delay", "Goes on this long after you let go.", () => c.EndDelay, v => Own1().EndDelay = (int)v, 0, 2000, 50, " ms", Changed));
        rows.Add(Flip("Cycle commands", "With sub commands: each press gives the next one, instead of all together.", () => c.Cycle, v => Own1().Cycle = v, Changed));
        rows.Add(Pick("Haptics", "A tick in your hands when it happens.", () => c.Haptics, v => Own1().Haptics = v, Enum.GetValues<HapticLevel>(), LevelName, Changed));
        if (c.Do.Any(d => d.StartsWith("Set:") || d.StartsWith("Layer"))) { rows.Add(Flip("Show its name", "The name of the set or layer shows for a moment as it comes on.", () => c.ShowName, v => Own1().ShowName = v, Changed)); rows.Add(Flip("Beep", "A short sound as it comes on.", () => c.Beep, v => Own1().Beep = v, Changed)); }
        for (int i = 0; i < c.Do.Count; i++)
        {
            int n = i; string w = c.Do[n];
            rows.Add(new Row { Kind = Kind.Line, Group = i == 0 ? "Commands" : "", Label = i == 0 ? "Command" : "Sub command", Value = () => Commands.NameOf(w, _l, Ps), Run = () => PickCommand(slot, at, n),
                Remove = () => { var o = Own1(); if (n < o.Do.Count) o.Do.RemoveAt(n); if (o.Do.Count == 0) { Own(slot).RemoveAt(at); Pop(); } Changed(); } });
            Numbers(rows, w, v => Own1().Do[n] = v);
        }
        rows.Add(new Row { Kind = Kind.Line, Label = "Add sub command", Glyph = "\uE710", Dim = true, Run = () => PickCommand(slot, at, c.Do.Count) });
        foreach (var r in rows) r.Part = PartOf(slot);
        return rows;
    });

    /// <summary>The numbers a command has with it: where the mouse goes, how far the camera turns.</summary>
    void Numbers(List<Row> rows, string what, Action<string> put)
    {
        string kind = what[..Math.Max(0, what.IndexOf(':'))], v = what[(kind.Length + 1)..]; string? who = kind == "Face" ? v.Split(',')[0] : null; var n = Commands.Numbers(who != null ? v[Math.Min(v.Length, who.Length + 1)..] : v).ToList();
        void Of(int i, string label, string help, double min, double max, double step, string unit, double usual)
        {
            while (n.Count <= i) n.Add(usual);
            rows.Add(Slide(label, help, () => n[i], x => { n[i] = x; put(kind + ":" + (who != null ? who + "," : "") + string.Join(",", n.Select(y => y.ToString(System.Globalization.CultureInfo.InvariantCulture)))); }, min, max, step, unit, Changed)); rows[^1].Indent = true;
        }
        switch (kind)
        {
            case "Light": Colour(rows, v, x => put("Light:" + x), Changed); break;
            case "MouseTo": Of(0, "Left to right", "In percent of the screen.", 0, 100, 1, "%", 50); Of(1, "Top to bottom", "In percent of the screen.", 0, 100, 1, "%", 50); while (n.Count < 3) n.Add(0); rows.Add(Flip("Back afterwards", "When the button is let go, the mouse goes back to where it was.", () => n[2] > 0, x => { n[2] = x ? 1 : 0; put("MouseTo:" + string.Join(",", n.Select(y => y.ToString(System.Globalization.CultureInfo.InvariantCulture)))); }, Changed)); rows[^1].Indent = true; break;
            case "MouseBy": Of(0, "To the right", "In dots. Below zero is to the left.", -2000, 2000, 10, "", 0); Of(1, "Down", "In dots. Below zero is up.", -2000, 2000, 10, "", 0); break;
            case "Turn": Of(0, "How far", "Below zero is to the left.", -720, 720, 5, "\u00b0", 90); Of(1, "How long it takes", "", 5, 2000, 5, " ms", 100); break;
            case "Face": Of(0, "How long it takes", "", 5, 1000, 5, " ms", 100); while (n.Count < 2) n.Add(0); rows.Add(Flip("Use the last direction", "When the stick isn't pushed, it turns to where it pointed last.", () => n[1] > 0, x => { n[1] = x ? 1 : 0; put("Face:" + who + "," + string.Join(",", n.Select(y => y.ToString(System.Globalization.CultureInfo.InvariantCulture)))); }, Changed)); rows[^1].Indent = true; break;
            case "Horizon": Of(0, "Wait in between", "The camera goes all the way down first. How long before it comes up.", 0, 500, 10, " ms", 50); Of(1, "Up again by", "From straight down to straight ahead is 90\u00b0 in most games.", 0, 180, 1, "\u00b0", 90); break;
        }
    }

    /// <summary>All the times of an input's commands together, each as a bar.</summary>
    void PushTiming(string slot) => Push("timing", "Timing", () =>
    {
        var rows = new List<Row>(); var cmds = Look(slot).Commands;
        for (int i = 0; i < cmds.Count; i++)
        {
            int at = i; var c = cmds[i]; Command O() => Own(slot)[at]; int first = rows.Count;
            void S(string label, Func<int> get, Action<int> set, double min, double max, double step) => rows.Add(Slide(label, "", () => get(), v => set((int)v), min, max, step, " ms", Changed));
            if (c.Press == PressKind.Long) S("Long press time", () => c.LongMs, v => O().LongMs = v, 100, 5000, 50);
            if (c.Press == PressKind.Double) S("Double press time", () => c.DoubleMs, v => O().DoubleMs = v, 100, 1000, 25);
            S("Start delay", () => c.StartDelay, v => O().StartDelay = v, 0, 2000, 50); S("End delay", () => c.EndDelay, v => O().EndDelay = v, 0, 2000, 50);
            if (c.Turbo) S("Repeat speed", () => c.RepeatMs, v => O().RepeatMs = v, 30, 1000, 10);
            rows[first].Group = PressName(c.Press) + ": " + Say(c); foreach (var r in rows.Skip(first)) r.Part = PartOf(slot);
        }
        // The same picture beside every row: when each command is on, for a press of a second.
        const double press = 1000; var bars = new List<(double, double, double, string)> { (0, press, 2000, "Button held") };
        foreach (var c in cmds)
        {
            double from = c.Press switch { PressKind.Long => c.LongMs, PressKind.Release => press, _ => 0 } + c.StartDelay, to = c.Press switch { PressKind.Start => 60, PressKind.Release => press + 60, _ => Math.Max(press, from) } + c.EndDelay;
            bars.Add((from, to, 2000, Say(c)));
        }
        double most = Math.Max(1500, bars.Max(b => b.Item2) * 1.1); foreach (var r in rows) r.Bar = bars.Select(b => (b.Item1, b.Item2, most, b.Item4)).ToArray();
        return rows;
    });

    // ------------------------------------------------------------------ a part of the controller

    void PushSource(string src) => Push("source", SourceName(src), () => SourceRows(src, -1));

    static string StyleName(TriggerStyle v) => v switch { TriggerStyle.Simple => "Simple", TriggerStyle.HairTrigger => "Hair trigger", TriggerStyle.HipFireAggressive => "Hip fire, quick", TriggerStyle.HipFireNormal => "Hip fire", TriggerStyle.HipFireRelaxed => "Hip fire, relaxed", _ => "Hip fire, exclusive" };
    static string StyleHelp(TriggerStyle v) => v switch
    {
        TriggerStyle.Simple => "On past the point, off before it.", TriggerStyle.HairTrigger => "Off as soon as you ease up a little, on again as soon as you pull again.", TriggerStyle.HipFireAggressive => "A very quick full pull skips the soft one.", TriggerStyle.HipFireNormal => "A quick full pull skips the soft one.",
        TriggerStyle.HipFireRelaxed => "Also a slower full pull skips the soft one.", _ => "Either the soft or the full pull, never both.",
    };
    static string CurveName(ResponseCurve v) => v switch { ResponseCurve.ExtraWide => "Extra wide", _ => v.ToString() };
    static string CurveHelp(ResponseCurve v) => v switch { ResponseCurve.Linear => "One to one.", ResponseCurve.Aggressive => "Quick from the start.", ResponseCurve.Relaxed => "A little slower near the middle.", ResponseCurve.Wide => "Slow near the middle, for a fine aim.", ResponseCurve.ExtraWide => "Very slow near the middle.", ResponseCurve.Smooth => "Slow at both ends.", _ => "Your own, with a slider." };
    static string DampName(Damping d) => d switch { Damping.Off => "Off", Damping.LeftSoft => "Left soft pull", Damping.RightSoft => "Right soft pull", Damping.BothSoft => "Either soft pull", Damping.LeftAny => "Left, any pull", Damping.RightAny => "Right, any pull", _ => "Either, any pull" };
    static string WhenName(GyroWhen w) => w switch { GyroWhen.Always => "Always", GyroWhen.Hold => "While a gyro button is held", GyroWhen.HoldOff => "Except while one is held", _ => "Pressed on, pressed off" };

    Row WhenRow(Func<Source> look, Func<Source> own) => Pick("Gyro is on", "When it listens.", () => look().When, v => own().When = v, Enum.GetValues<GyroWhen>(), WhenName, Changed);
    Row GyroButtonsRow(Func<Source> look, Func<Source> own) => Line("Gyro buttons", "Touching a trackpad or a stick is a natural one.", () => look().When == GyroWhen.Always ? "Not needed" : GatesText(look().GyroButtons, look().GyroAll), () => PushGates("Gyro buttons", "Whether this one counts.", () => look().GyroButtons, () => own().GyroButtons));

    /// <summary>shift: which mode shift of the part, or -1 for the part itself.</summary>
    List<Row> SourceRows(string name, int shift)
    {
        var rows = new List<Row>(); string? group = null;
        Source Now() { var o = LookSource(name); return shift < 0 ? o : shift < o.Shifts.Count ? o.Shifts[shift].To : new Source { Behavior = Behavior.None }; }
        Source S() { var o = OwnSource(name); return shift < 0 ? o : shift < o.Shifts.Count ? o.Shifts[shift].To : new Source(); }
        var look = Now(); var b = look.Behavior;
        void G(string g) => group = g;
        Row Add(Row r) { if (group != null) { r.Group = group; group = null; } rows.Add(r); return r; }
        void N(string label, string help, Func<Source, double> get, Action<Source, double> set, double min, double max, double step, string unit = "%") => Add(Slide(label, help, () => get(Now()), v => set(S(), v), min, max, step, unit, Changed));
        void F(string label, string help, Func<Source, bool> get, Action<Source, bool> set) => Add(Flip(label, help, () => get(Now()), v => set(S(), v), Changed));
        void P<T>(string label, string help, Func<Source, T> get, Action<Source, T> set, IReadOnlyList<T> o, Func<T, string> say, Func<T, string>? about = null) => Add(Pick(label, help, () => get(Now()), v => set(S(), v), o, say, Changed, about));
        T[] All<T>() where T : struct, Enum => Enum.GetValues<T>();

        bool pad = name is "LPad" or "RPad", stick = name is "LStick" or "RStick", gyro = name == "Gyro", dpad = name == "Dpad";
        bool isStick = b is Behavior.Joystick or Behavior.JoystickMouse or Behavior.JoystickCamera or Behavior.JoystickAngles, toStick = b is Behavior.Joystick or Behavior.JoystickCamera or Behavior.MouseJoystick or Behavior.GyroCamera or Behavior.GyroDeflect;
        bool mouse = b is Behavior.Mouse or Behavior.GyroMouse, moves = mouse || b == Behavior.MouseJoystick || b == Behavior.PadAngles;

        G("Behavior");
        P("Behavior", BehaviorHelp(b), s => s.Behavior, (s, v) => { s.Behavior = v; Fill(name, v, s); }, BehaviorsFor(name), BehaviorName, BehaviorHelp);
        if (b == Behavior.Menu)
        {
            Add(Pick("Menu", "Which of the layout's virtual menus it opens.", () => _l.MenuOf(Now().Menu)?.Id ?? "", v => S().Menu = v, _l.Menus.Select(m => m.Id).ToArray(), v => _l.MenuOf(v)?.Name ?? "None", Changed));
            if (_l.MenuOf(look.Menu) is { } menu) Add(Line("Change the menu", "Its items, shape and place on the screen.", () => menu.Items.Count + " items", () => PushMenu(menu.Id)));
            P("An item is used by", "", s => s.Pick, (s, v) => s.Pick = v, All<MenuPick>(), v => v switch { MenuPick.Click => dpad ? "Pressing" : "Clicking", MenuPick.Release => "Letting go of the click", MenuPick.TouchRelease => "Letting go", _ => "Moving onto it" },
                v => v switch { MenuPick.Click => "Held for as long as the click.", MenuPick.Release => "Once, as the click ends.", MenuPick.TouchRelease => "Once, as the thumb leaves or the stick goes back.", _ => "For as long as you're on it." });
            Add(Line("Other buttons that use it", "They work like the click while the menu is open.", () => GatesText(Now().PickWith), () => PushGates("Use the item with", "Works like the click while the menu is open.", () => Now().PickWith, () => S().PickWith)));
        }
        if (gyro && b != Behavior.None)
        {
            G("Gyro buttons"); Add(WhenRow(Now, S));
            if (look.When != GyroWhen.Always) { Add(GyroButtonsRow(Now, S)); F("All of them together", "On: every gyro button has to be held. Off: any of them will do.", s => s.GyroAll, (s, v) => s.GyroAll = v); P("Tick when it turns on or off", "", s => s.GyroTick, (s, v) => s.GyroTick = v, All<GyroTick>(), v => v switch { GyroTick.Start => "On", GyroTick.Stop => "Off", GyroTick.Both => "On and off", _ => "No" }); }
        }

        G("Output");
        if (toStick) P("Moves", "What the game sees moving.", s => s.Out, (s, v) => s.Out = v, b == Behavior.Joystick ? All<StickOut>() : new[] { StickOut.Left, StickOut.Right }, v => v == StickOut.Mouse ? "The mouse" : v + " stick");
        if (b == Behavior.Trigger && !_keys) P("Game sees", "What the pull is for the game.", s => s.Analog, (s, v) => s.Analog = v, All<TriggerOut>(), v => v switch { TriggerOut.Off => "Nothing", TriggerOut.Left => "Left trigger", _ => "Right trigger" });
        if (isStick || moves || b is Behavior.GyroCamera or Behavior.GyroDeflect) P("Directions used", "", s => s.Axis, (s, v) => s.Axis = v, All<OutAxis>(), v => v switch { OutAxis.Both => "Both", OutAxis.Horizontal => "Only left and right", _ => "Only up and down" });
        if (isStick || moves || b is Behavior.MouseRegion or Behavior.GyroCamera or Behavior.GyroDeflect || Directional(b) && !dpad) { F("Invert left and right", "", s => s.InvertX, (s, v) => s.InvertX = v); F("Invert up and down", "", s => s.InvertY, (s, v) => s.InvertY = v); }
        if (b == Behavior.FlickStick) F("Invert", "", s => s.InvertX, (s, v) => s.InvertX = v); if (b == Behavior.Scroll) F("Invert", "", s => s.InvertY, (s, v) => s.InvertY = v);
        if (b is not (Behavior.None or Behavior.Trigger or Behavior.Scroll or Behavior.SingleButton or Behavior.FlickStick) && !dpad) N("Rotation", "Turns it, to match how your thumb or hands move.", s => s.Rotation, (s, v) => s.Rotation = v, -180, 180, 5, "\u00b0");

        // ---- sensitivity
        G("Sensitivity");
        if (b is Behavior.Joystick or Behavior.JoystickMouse or Behavior.JoystickCamera or Behavior.Mouse or Behavior.GyroMouse or Behavior.MouseJoystick or Behavior.GyroCamera or Behavior.Scroll or Behavior.Swipe || b == Behavior.Menu && !dpad)
            N(b == Behavior.GyroMouse ? "Turn in the game for one of yours" : b == Behavior.Scroll ? "Speed" : "Sensitivity", b == Behavior.GyroMouse ? "100 % is one to one, once the dots for a full turn are set." : "", s => s.Speed, (s, v) => s.Speed = v, 10, 1000, 10);
        if (isStick || moves || b is Behavior.GyroCamera or Behavior.Swipe) N("Up and down compared with sideways", "", s => s.VerticalScale, (s, v) => s.VerticalScale = v, 0, 300, 5);
        if (b == Behavior.JoystickAngles) N("Turn speed", "At a full push.", s => s.TurnSpeed, (s, v) => s.TurnSpeed = v, 30, 1440, 10, "\u00b0/s");
        if (b == Behavior.PadAngles) N("A swipe across is", "How far the camera turns.", s => s.SwipeDegrees, (s, v) => s.SwipeDegrees = v, 30, 720, 10, "\u00b0");
        if (moves || b == Behavior.GyroCamera) P("Acceleration", "Faster moves go further.", s => s.Acceleration, (s, v) => s.Acceleration = v, All<HapticLevel>(), LevelName);
        if (isStick || b == Behavior.MouseJoystick || b == Behavior.Trigger && !_keys)
        {
            P("Response curve", "", s => s.Curve, (s, v) => s.Curve = v, All<ResponseCurve>(), CurveName, CurveHelp);
            if (look.Curve == ResponseCurve.Custom) N("Your curve", "100 is one to one. Below: quicker at the start. Above: slower.", s => s.CurveCustom, (s, v) => s.CurveCustom = v, 25, 400, 5, "");
            if (isStick) F("Curve for each axis", "Off: for the whole push together.", s => s.PerAxis, (s, v) => s.PerAxis = v);
        }
        if (b == Behavior.MouseJoystick)
        {
            N("Least push, sideways", "Where the game's own dead zone ends.", s => s.MinX, (s, v) => s.MinX = v, 0, 60, 1); N("Least push, up and down", "", s => s.MinY, (s, v) => s.MinY = v, 0, 60, 1);
            F("Precise when slow", "The smallest moves stay below the least push, so you can stop dead.", s => s.Precise, (s, v) => s.Precise = v);
        }

        // ---- gyro
        if (gyro && b != Behavior.None)
        {
            N("More sideways or more up and down", "In the middle both are full.", s => s.Mixer, (s, v) => s.Mixer = v, -100, 100, 5, "");
            G("How you turn");
            P("Turning", "", s => s.Space, (s, v) => s.Space = v, All<GyroSpace>(), v => v switch { GyroSpace.Yaw => "Turn (yaw)", GyroSpace.Roll => "Lean (roll)", GyroSpace.YawAndRoll => "Turn and lean", GyroSpace.Local => "Local, your own axis", GyroSpace.Player => "Player", GyroSpace.World => "World", _ => "Laser pointer" }, v => v switch
            {
                GyroSpace.Yaw => "Turning the controller flat, like a plate on a table.", GyroSpace.Roll => "Leaning it to a side, like a steering wheel.", GyroSpace.YawAndRoll => "Both add up.", GyroSpace.Local => "An axis you tilt yourself, between turning and leaning.",
                GyroSpace.Player => "Turning works however far you hold the controller up. A good one to start with.", GyroSpace.World => "Left and right are always those of the room, however you hold it.", _ => "Aims where the front edge points, like a pointer in your hand.",
            });
            if (look.Space == GyroSpace.Local) { N("Tilt of the axis", "0 is only turning, 90 only leaning.", s => s.AxisTilt, (s, v) => s.AxisTilt = v, -90, 90, 5, "\u00b0"); N("Some of the other axis", "", s => s.OtherAxis, (s, v) => s.OtherAxis = v, -100, 100, 5); }
            if (look.Space == GyroSpace.YawAndRoll) N("How much leaning counts", "", s => s.RollShare, (s, v) => s.RollShare = v, -200, 200, 10);
            if (b is Behavior.GyroDeflect or Behavior.Dpad or Behavior.Menu)
            {
                N("Lean before it starts", "", s => s.TiltMin, (s, v) => s.TiltMin = v, 0, 45, 1, "\u00b0"); N("Lean for a full push", "", s => s.TiltMax, (s, v) => s.TiltMax = v, 5, 120, 5, "\u00b0");
                F("Up and down from where it was", "On: the middle is how you held it when the gyro came on. Off: it's the horizon.", s => s.FromHere, (s, v) => s.FromHere = v); if (!look.FromHere) N("Angle of the horizon", "How far up you hold it for the middle.", s => s.Horizon, (s, v) => s.Horizon = v, -45, 90, 5, "\u00b0");
                if (look.Space is GyroSpace.Roll or GyroSpace.YawAndRoll) F("Leaning from where it was", "Off: the middle is always upright, like a steering wheel.", s => s.RollFromHere, (s, v) => s.RollFromHere = v);
                F("Stay at the edge", "On: past the end it stays at a full push. Off: it can come round to the other side.", s => s.LockEdges, (s, v) => s.LockEdges = v); F("Drag the middle along", "Past the end the middle comes with you, so turning back works at once.", s => s.DragCenter, (s, v) => s.DragCenter = v);
            }
            else
            {
                N("Steadiness", "Ignores tiny hand shake.", s => s.GyroDeadzone, (s, v) => s.GyroDeadzone = v, 0, 20, 0.5, "\u00b0/s"); if (!(b is Behavior.Mouse or Behavior.MouseJoystick)) N("Precise below", "Slower turns than this move even less, for a fine aim.", s => s.PreciseBelow, (s, v) => s.PreciseBelow = v, 0, 60, 1, "\u00b0/s");
                N("Leaned at", "For the commands for leaning left and right.", s => s.LeanAt, (s, v) => s.LeanAt = v, 5, 80, 5, "\u00b0"); F("Momentum", "Turning goes on for a moment when the gyro goes off, like a flick of a trackball.", s => s.GyroMomentum, (s, v) => s.GyroMomentum = v);
                if (look.GyroMomentum) { N("Friction, sideways", "How soon it stops.", s => s.Friction, (s, v) => s.Friction = v, 0, 100, 5); N("Friction, up and down", "", s => s.VerticalFriction, (s, v) => s.VerticalFriction = v, 0, 100, 5); }
            }
            if (b is Behavior.GyroCamera)
            {
                G("The game's camera"); N("Fastest turn of the camera", "How fast the game turns at a full push. Set it right and one turn of yours is one in the game.", s => s.MaxTurn, (s, v) => s.MaxTurn = v, 30, 1000, 10, "\u00b0/s"); N("Slowest turn", "Turns slower than this don't count.", s => s.MinTurn, (s, v) => s.MinTurn = v, 0, 60, 1, "\u00b0/s");
                P("Catch up", "What the camera was too slow for is made up afterwards.", s => s.CatchUp, (s, v) => s.CatchUp = v, All<CatchUp>(), v => v switch { CatchUp.Off => "Off", CatchUp.WhileOn => "While the gyro is on", _ => "Also after it goes off" });
            }
            if (b is Behavior.GyroCamera or Behavior.GyroDeflect) { N("Least push", "Where the game's own dead zone ends.", s => s.MinOut, (s, v) => s.MinOut = v, 0, 60, 1); N("Most push", "", s => s.MaxOut, (s, v) => s.MaxOut = v, 20, 100, 5); N("Power curve", "100 is one to one. Above: slower at the start.", s => s.CurveCustom, (s, v) => s.CurveCustom = v, 25, 400, 5, ""); }
        }

        // ---- smoothing and rolling
        G("Smoothing");
        if (mouse || b is Behavior.JoystickMouse or Behavior.JoystickCamera or Behavior.JoystickAngles) N("Smoothing", "Evens out the movement, a little later.", s => s.Smoothing, (s, v) => s.Smoothing = v, 0, 100, 5, " ms");
        if (mouse || b is Behavior.JoystickMouse) N("Move only from", "The mouse waits until it has this far to go, in dots.", s => s.MoveThreshold, (s, v) => s.MoveThreshold = v, 0, 60, 1, "");
        if (pad && moves) { F("Trackball", "Flick, and it rolls on.", s => s.Trackball, (s, v) => s.Trackball = v); if (look.Trackball) { N("Friction", "How soon it stops rolling.", s => s.Friction, (s, v) => s.Friction = v, 0, 100, 5); N("Friction, up and down", "In the middle: the same as sideways.", s => s.VerticalFriction, (s, v) => s.VerticalFriction = v, 0, 100, 5); } }
        if (pad && b == Behavior.Mouse) { N("Keep going at the edge", "The mouse goes on while your thumb is at the edge. 0 is off.", s => s.EdgeSpin, (s, v) => s.EdgeSpin = v, 0, 200, 5); if (look.EdgeSpin > 0) N("Where the edge starts", "", s => s.EdgeSpinAt, (s, v) => s.EdgeSpinAt = v, 50, 100, 5); }
        if (b == Behavior.JoystickCamera) N("Swipe holds the stick for", "After a quick swipe. 0 is off.", s => s.SwipeMs, (s, v) => s.SwipeMs = (int)v, 0, 1000, 25, " ms");

        // ---- flick stick
        if (b == Behavior.FlickStick)
        {
            G("Flick stick"); N("Flick time", "How long the turn takes.", s => s.FlickMs, (s, v) => s.FlickMs = (int)v, 5, 1000, 5, " ms"); N("Turning sensitivity", "When you turn the stick round afterwards.", s => s.Sweep, (s, v) => s.Sweep = v, 0, 300, 5); N("Turning smoothing", "", s => s.SweepSmoothing, (s, v) => s.SweepSmoothing = v, 0, 200, 5, " ms");
            P("Flick snaps to", "", s => s.Snap, (s, v) => s.Snap = v, All<FlickSnap>(), v => v switch { FlickSnap.None => "Any direction", FlickSnap.Forward => "Straight ahead only", FlickSnap.Half => "Front and back", FlickSnap.Quarter => "Quarters", FlickSnap.Sixths => "Sixths", _ => "Eighths" });
            N("Straight ahead is this wide", "A flick within it doesn't turn.", s => s.FrontAngle, (s, v) => s.FrontAngle = v, 0, 90, 5, "\u00b0"); N("Calm on the way back", "Ignores the wobble as the stick goes back to the middle.", s => s.ReleaseDamping, (s, v) => s.ReleaseDamping = v, 0, 100, 5);
            N("Counts from", "How far the stick has to be pushed.", s => s.DeadInner > 0 ? s.DeadInner : 80, (s, v) => s.DeadInner = v, 20, 98, 2); F("Flick when it comes on pushed", "When a set or layer turns this on while the stick is pushed already.", s => s.FlickOnAwake, (s, v) => s.FlickOnAwake = v);
            P("Haptics while turning", "", s => s.TurnHaptics, (s, v) => s.TurnHaptics = v, All<HapticLevel>(), LevelName); if (look.TurnHaptics != HapticLevel.Off) N("A tick every", "", s => s.TurnHapticDegrees, (s, v) => s.TurnHapticDegrees = v, 5, 180, 5, "\u00b0");
        }

        // ---- dead zones
        G("Dead zone");
        if ((isStick || b == Behavior.MouseJoystick && stick) && !dpad)
        {
            if (stick) P("Dead zone", "", s => s.DeadFrom, (s, v) => s.DeadFrom = v, All<DeadFrom>(), v => v switch { DeadFrom.Custom => "Set here", DeadFrom.Controller => "The controller's own", _ => "None" });
            if (look.DeadFrom == DeadFrom.Custom || !stick) N("Inner dead zone", "Ignores small movements near the middle.", s => s.DeadInner, (s, v) => s.DeadInner = v, 0, 90, 1); if (look.DeadFrom != DeadFrom.None || !stick) N("Outer dead zone", "Reach a full push before the edge.", s => s.DeadOuter, (s, v) => s.DeadOuter = v, 0, 90, 1);
            P("Shape", "", s => s.DeadShape, (s, v) => s.DeadShape = v, All<DeadShape>(), v => v.ToString(), v => v switch { DeadShape.Circle => "The same in every direction.", DeadShape.Cross => "Left and right by itself, up and down by itself: easy to go straight.", _ => "Like the cross, and the corners reach the full push both ways." });
            N("Anti-dead zone", "Cancels a game's own dead zone.", s => s.AntiDead, (s, v) => s.AntiDead = v, 0, 60, 1); if (look.AntiDead > 0) N("Anti-dead zone buffer", "How much to push before that starts.", s => s.AntiBuffer, (s, v) => s.AntiBuffer = v, 0, 50, 1);
        }
        if (b == Behavior.Trigger && !_keys) { N("Range start", "How far you pull before anything registers.", s => s.DeadInner, (s, v) => s.DeadInner = v, 0, 90, 1); N("Range end", "Reach a full pull before the trigger bottoms out.", s => s.DeadOuter, (s, v) => s.DeadOuter = v, 0, 90, 1); F("Any pull is a full pull", "", s => s.AnyPullIsFull, (s, v) => s.AnyPullIsFull = v); }
        if (b is Behavior.Dpad or Behavior.Buttons && !(pad && b == Behavior.Buttons) || b == Behavior.Swipe && stick) if (!dpad) N("Dead zone", "How far before a direction counts.", s => s.Deadzone, (s, v) => s.Deadzone = v, 0, 95, 5);
        if (pad && b is Behavior.Joystick or Behavior.JoystickCamera or Behavior.JoystickMouse)
        {
            F("The middle is where you touch", "Off: the middle of the trackpad.", s => s.Adaptive, (s, v) => s.Adaptive = v);
            if (look.Adaptive) { N("Only this near the middle", "Touch further out and the real middle counts.", s => s.AdaptStart, (s, v) => s.AdaptStart = v, 0, 100, 5); N("Way to a full push", "", s => s.AdaptRange, (s, v) => s.AdaptRange = v, 10, 100, 5); }
        }

        // ---- directions
        if (b is Behavior.Dpad or Behavior.Buttons)
        {
            G("Directions");
            if (b == Behavior.Dpad || dpad) P("Layout", "", s => s.Shape, (s, v) => s.Shape = v, b == Behavior.Buttons ? All<DpadShape>().Where(x => x != DpadShape.Analog).ToArray() : All<DpadShape>(), v => v switch { DpadShape.EightWay => "8-way", DpadShape.FourWay => "4-way", DpadShape.CrossGate => "Cross gate", _ => "Analog emulation" },
                v => v switch { DpadShape.EightWay => "Two at a time at a corner.", DpadShape.FourWay => "One at a time.", DpadShape.CrossGate => "Two at a time, but only close to the corner.", _ => "Taps the keys faster the further you push, for games that only know keys." });
            if (b == Behavior.Dpad && look.Shape is DpadShape.EightWay or DpadShape.CrossGate && !dpad) N("Overlap", "How much of the way between two directions gives both.", s => s.Overlap, (s, v) => s.Overlap = v, 0, 100, 5);
            if (b == Behavior.Dpad && look.Shape == DpadShape.Analog) { N("Pulse time", "From one tap to the next.", s => s.PulseMs, (s, v) => s.PulseMs = (int)v, 20, 500, 10, " ms"); N("Pulse width", "How much of that time the key is down.", s => s.PulsePercent, (s, v) => s.PulsePercent = v, 5, 100, 5); }
            if (pad) F("Has to be clicked", "Off: touching is enough.", s => s.NeedsClick, (s, v) => s.NeedsClick = v);
            if (b == Behavior.Buttons && !dpad) { N("Button size", "Big ones overlap: a thumb between two presses both.", s => s.ButtonSize, (s, v) => s.ButtonSize = v, 0, 100, 5); N("Distance from the middle", "", s => s.ButtonDistance, (s, v) => s.ButtonDistance = v, 0, 100, 5); }
            F("Hold to repeat", "Every direction presses again and again while it's held.", s => s.Repeat, (s, v) => s.Repeat = v); if (look.Repeat) N("Repeat speed", "Time from one press to the next.", s => s.RepeatMs, (s, v) => s.RepeatMs = (int)v, 30, 1000, 10, " ms");
        }
        if (b == Behavior.Scroll)
        {
            G("Wheel"); P("Swipe", "", s => s.Way, (s, v) => s.Way = v, All<ScrollWay>(), v => v switch { ScrollWay.Vertical => "Up and down", ScrollWay.Horizontal => "Sideways", _ => "In circles" });
            if (pad) { F("Momentum", "Flick, and it scrolls on.", s => s.Momentum, (s, v) => s.Momentum = v); if (look.Momentum) N("Friction", "How soon it stops.", s => s.Friction, (s, v) => s.Friction = v, 0, 100, 5); }
            N("Row of commands", "Every notch gives the next of this many commands, instead of scroll up and down. 0 is off.", s => s.ListItems, (s, v) => s.ListItems = (int)v, 0, Slots.MaxList, 1, ""); if (look.ListItems > 0) F("Round and round", "After the last comes the first.", s => s.ListWrap, (s, v) => s.ListWrap = v);
        }
        if (b == Behavior.Swipe) { G("Swipes"); F("Momentum", stick ? "Held to a side, it goes on giving the command." : "A long or fast swipe gives the command more than once.", s => s.Momentum, (s, v) => s.Momentum = v); if (look.Momentum && !stick) N("Friction", "How soon it stops.", s => s.Friction, (s, v) => s.Friction = v, 0, 100, 5); }
        if (b == Behavior.MouseRegion)
        {
            G("Place on the screen"); N("Size", "How much of the height of the screen it covers.", s => s.RegionSize, (s, v) => s.RegionSize = v, 5, 100, 5); N("Width", "", s => s.HorizontalScale, (s, v) => s.HorizontalScale = v, 10, 400, 5); N("Height", "", s => s.VerticalScale, (s, v) => s.VerticalScale = v, 10, 400, 5);
            N("Position, left to right", "In percent of the screen.", s => s.X, (s, v) => s.X = v, 0, 100, 1); N("Position, top to bottom", "In percent of the screen.", s => s.Y, (s, v) => s.Y = v, 0, 100, 1);
            F("Start in its middle", "Each touch starts in the middle of the region.", s => s.SnapStart, (s, v) => s.SnapStart = v); F("Go back afterwards", "The mouse goes back to where it was when you let go.", s => s.SnapBack, (s, v) => s.SnapBack = v);
        }
        if (b == Behavior.Trigger) { G("Soft pull"); P("Style", "", s => s.Style, (s, v) => s.Style = v, All<TriggerStyle>(), StyleName, StyleHelp); N("Soft pull point", "", s => s.Threshold, (s, v) => s.Threshold = v, 1, 95, 1); }

        // ---- the rest
        if (!gyro && !dpad && HasRing(look)) { G("Outer ring"); N("Where the ring starts", "For its command, in percent of a full push.", s => s.RingAt, (s, v) => s.RingAt = v, 5, 100, 5); F("The inside instead", "The command is for a small push and not for a full one. For example to walk.", s => s.RingInside, (s, v) => s.RingInside = v); }
        if (mouse || b is Behavior.MouseJoystick or Behavior.JoystickMouse or Behavior.PadAngles or Behavior.GyroCamera or Behavior.JoystickAngles) { G("Slower while a trigger is pulled"); P("With", "For a steadier aim while you shoot.", s => s.Damping, (s, v) => s.Damping = v, All<Damping>(), DampName); if (look.Damping != Damping.Off) N("How much slower", "", s => s.DampAmount, (s, v) => s.DampAmount = v, 0, 100, 5); }
        if (pad && b != Behavior.None) { G("Double tap"); N("Double tap time", "How quickly the second tap has to come.", s => s.DoubleTapMs, (s, v) => s.DoubleTapMs = (int)v, 100, 600, 25, " ms"); F("Beep", "A short sound for a double tap.", s => s.DoubleTapBeep, (s, v) => s.DoubleTapBeep = v); }
        if (b is not (Behavior.None or Behavior.SingleButton) && !(stick && (isStick || b == Behavior.MouseJoystick))) { G("Haptics"); P("Haptics", gyro ? "How strong the tick is." : "Ticks in your hands as you use it.", s => s.Haptics, (s, v) => s.Haptics = v, All<HapticLevel>(), LevelName); }

        group = null;
        if (shift < 0)
        {
            G("Mode shifts");
            for (int i = 0; i < look.Shifts.Count; i++)
            {
                int n = i; var sh = look.Shifts[i];
                Add(new Row { Kind = Kind.Line, Label = "While holding " + GatesText(sh.With), Glyph = "\uE8AB", Value = () => BehaviorName(sh.To.Behavior), Help = "This part works as something else while the button is held.", Run = () => Push("source", SourceName(name) + ", shifted", () => SourceRows(name, n)),
                    Gear = () => Side("Mode shift", new() { ("Settings", "\uE713", () => Push("source", SourceName(name) + ", shifted", () => SourceRows(name, n))), ("Buttons", "\uE7FC", () => PushShiftButtons(name, n)), ("Remove", "\uE711", () => { OwnSource(name).Shifts.RemoveAt(n); Changed(); }) }), Remove = () => { OwnSource(name).Shifts.RemoveAt(n); Changed(); } });
            }
            Add(new Row { Kind = Kind.Line, Label = "Add a mode shift", Glyph = "\uE710", Dim = true, Help = "This part works as something else while a button is held. For example: the stick is a ring of weapons while you hold L4.", Run = () =>
            {
                var o = OwnSource(name); o.Shifts.Add(new Shift { With = { "L4" }, To = new Source { Behavior = Behavior.None } }); int n = o.Shifts.Count - 1; Changed(); Push("source", SourceName(name) + ", shifted", () => SourceRows(name, n));
            } });
        }
        else Add(Tag(Line("While holding", "Any of these buttons.", () => shift < LookSource(name).Shifts.Count ? GatesText(LookSource(name).Shifts[shift].With) : "", () => PushShiftButtons(name, shift)), "Mode shift"));
        Add(new Row { Kind = Kind.Line, Label = "Reset these settings", Glyph = "\uE777", Dim = true, Group = "", Help = "The behavior stays, everything on this page goes back to how it starts.", Run = () =>
        {
            var o = S(); var n = new Source { Behavior = o.Behavior, Out = o.Out, Analog = o.Analog, Menu = o.Menu, Shifts = o.Shifts };
            if (shift < 0) _set.Sources[name] = n; else OwnSource(name).Shifts[shift].To = n; Changed(); Toast("Back to how it starts");
        } });
        foreach (var r in rows) r.Part = PartOf(name);
        return rows;
    }
    void PushShiftButtons(string name, int n) => PushGates("While holding", "Any of the ones that are on.", () => n < LookSource(name).Shifts.Count ? LookSource(name).Shifts[n].With : new(), () => OwnSource(name).Shifts[n].With, null, 1);

    // ------------------------------------------------------------------ on-screen menus

    static VirtualMenu NewMenu(MenuKind k, string name) => VirtualMenu.Of(k, name, Enumerable.Range(1, k == MenuKind.Touch ? 4 : 8).Select(i => "Key:D" + i).ToArray());
    static string KindName(MenuKind k) => k switch { MenuKind.Radial => "Radial menu", MenuKind.Touch => "Touch menu", _ => "Hotbar" };

    void MenuRows(List<Row> rows)
    {
        foreach (var m in _l.Menus)
        {
            var menu = m; var by = Slots.Sources.Where(s => LookSource(s) is { } x && (x.Behavior == Behavior.Menu && x.Menu == m.Id || x.Shifts.Any(h => h.To.Behavior == Behavior.Menu && h.To.Menu == m.Id))).ToList();
            rows.Add(new Row { Kind = Kind.Line, Label = m.Name, Glyph = "\uE71D", Value = () => $"{KindName(menu.Kind)}, {menu.Items.Count}", Note = by.Count > 0 ? "On the " + string.Join(" and ", by.Select(s => SourceName(s).ToLowerInvariant())) : "Not used yet", Part = string.Join(' ', by.Select(PartOf)), Help = by.Count > 0 ? "" : "Set a trackpad, stick, the D-pad or the gyro to Virtual menu to open it.", Run = () => PushMenu(menu.Id), Gear = () => GearForMenu(menu) });
        }
        rows.Add(new Row { Kind = Kind.Line, Label = "Add a virtual menu", Glyph = "\uE710", Dim = true, Help = "Commands on the screen: a ring, a grid or a bar. More than one part can open the same menu.", Run = () => Side("What kind", new()
        {
            ("Radial menu", "\uE8CB", () => AddMenu(MenuKind.Radial)), ("Touch menu", "\uE71D", () => AddMenu(MenuKind.Touch)), ("Hotbar", "\uE745", () => AddMenu(MenuKind.Hotbar)),
        }, -1, i => i switch { 0 => "A ring. Point at an item, with one in the middle if you like.", 1 => "A grid that covers the trackpad.", _ => "A bar. Left and right move along it." }) });
        rows[0].Group = "Virtual menus";
    }
    void AddMenu(MenuKind k) => Name("Name the menu", "Menu " + (_l.Menus.Count + 1), t => { var m = NewMenu(k, t); _l.Menus.Add(m); Changed(); PushMenu(m.Id); });
    void GearForMenu(VirtualMenu m) => Side(m.Name, new()
    {
        ("Open", "\uE7B3", () => PushMenu(m.Id)), ("Rename", "\uE8AC", () => Name("Name the menu", m.Name, t => { m.Name = t; Changed(); })), ("Duplicate", "\uE8C8", () => { var c = PadLayout.Copy(m); c.Id = PadLayout.NewId(); c.Name += " copy"; _l.Menus.Add(c); Changed(); }),
        ("Delete", "\uE74D", () => Ask($"Delete {m.Name}?", "The parts that open it will do nothing.", "Delete", () => { _l.Menus.Remove(m); Changed(); })),
    });

    void PushMenu(string id) => Push("menu", _l.MenuOf(id)?.Name ?? "Menu", () =>
    {
        var rows = new List<Row>(); if (_l.MenuOf(id) is not { } m) return rows; int max = m.Kind == MenuKind.Radial ? Slots.MaxItems : 16;
        for (int i = 0; i < Math.Min(m.Items.Count, max); i++)
        {
            int at = i; int from = rows.Count; Input(rows, $"menu:{id}:{i}", i == 0 ? "Items" : null, "Item " + (i + 1)); var gear = rows[from].Gear!;
            rows[from].Gear = () => { gear(); var s = _side!; if (at > 0) s.Items.Add(("Move up", "\uE74A", () => { (m.Items[at - 1], m.Items[at]) = (m.Items[at], m.Items[at - 1]); Changed(); })); if (at < m.Items.Count - 1) s.Items.Add(("Move down", "\uE74B", () => { (m.Items[at + 1], m.Items[at]) = (m.Items[at], m.Items[at + 1]); Changed(); })); if (m.Items.Count > 1) s.Items.Add(("Delete this item", "\uE74D", () => { m.Items.RemoveAt(at); Changed(); })); };
        }
        if (m.Items.Count < max) rows.Add(new Row { Kind = Kind.Line, Label = "Add an item", Glyph = "\uE710", Dim = true, Help = $"Up to {max}.", Run = () => { m.Items.Add(new()); Changed(); PickCommand($"menu:{id}:{m.Items.Count - 1}", 0, 0); } });
        if (m.Kind == MenuKind.Radial) { Input(rows, $"menu:{id}:-1", null, "In the middle"); rows[^1].Help = "For when you're not pointing anywhere."; }
        Row N(string label, string help, Func<double> get, Action<double> set, double min, double max, double step) { var r = Slide(label, help, get, set, min, max, step, "%", Changed); rows.Add(r); return r; }
        rows.Add(Tag(Pick("Kind", "", () => m.Kind, v => m.Kind = v, Enum.GetValues<MenuKind>(), KindName, Changed), "Looks"));
        rows.Add(Flip("Show names", "Off: only pictures.", () => m.Labels, v => m.Labels = v, Changed)); N("Size", "", () => m.Size, v => m.Size = v, 40, 250, 10); N("Opacity", "", () => m.Opacity, v => m.Opacity = v, 10, 100, 5);
        N("Position, left to right", "In percent of the screen.", () => m.X, v => m.X = v, 0, 100, 1); N("Position, top to bottom", "In percent of the screen.", () => m.Y, v => m.Y = v, 0, 100, 1);
        N("Dead zone", "For sticks and the gyro: how far before it opens.", () => m.Deadzone, v => m.Deadzone = v, 5, 95, 5).Group = "How it works"; rows.Add(Flip("Close after use", "Off: it stays open for the next one.", () => m.CloseAfter, v => m.CloseAfter = v, Changed));
        if (m.Kind == MenuKind.Hotbar) { rows.Add(Flip("Start in the middle", "Off: it opens where you were last.", () => m.Recenter, v => m.Recenter = v, Changed)); rows.Add(Flip("Round and round", "After the last item comes the first.", () => m.Wrap, v => m.Wrap = v, Changed)); }
        return rows;
    });

    // ------------------------------------------------------------------ the controller itself

    readonly System.Windows.Forms.Timer _live = new() { Interval = 33 };

    void PushController() => Push("controller", "This controller", () =>
    {
        var rows = new List<Row>(); var (key, n) = _engine.PadNeedsNow;
        if (key.Length == 0) { rows.Add(new Row { Kind = Kind.Info, Label = "No controller is connected", Help = "Turn on the controller you want to change. Every kind of controller has settings of its own." }); return rows; }
        void Set(Action<PadNeeds> f) { var c = _engine.PadNeedsNow.Needs; f(c); _engine.SetPadNeeds(key, c); }
        void Again() { Rebuild(); Invalidate(); }
        void S(string label, string help, Func<double> get, Action<PadNeeds, double> set, double min, double max, double step, string unit, string part = "") { rows.Add(Slide(label, help, get, v => Set(c => set(c, v)), min, max, step, unit, Again)); rows[^1].Part = part; }
        void F(string label, string help, Func<bool> get, Action<PadNeeds, bool> set, string part = "") { rows.Add(Flip(label, help, get, v => Set(c => set(c, v)), Again)); rows[^1].Part = part; }
        rows.Add(Tag(Line("Name", "Your own name for it.", () => n.Name ?? _engine.ControllerKind, () => Name("Name this controller", n.Name ?? _engine.ControllerKind, t => { Set(c => c.Name = t); Again(); })), _engine.ControllerKind));
        rows.Add(Line("Test it", "See every button, stick and trackpad as you use it.", () => "", () => { Push("test", "Test the controller", () => new()); _live.Start(); }));
        rows.Add(Line("Which one is it?", "It buzzes twice.", () => "", () => _engine.Identify()));
        rows.Add(Line("Menu button", "What opens the controller menu on this kind of controller.", MenuButtonText, PushMenuButton)); rows[^1].Part = "Steam";
        F("Nintendo button layout", "A and B change places, and X and Y. In menus and games.", () => n.Nintendo, (c, v) => c.Nintendo = v, "A B X Y");
        S("Left joystick dead zone", "For joysticks in layouts that use the controller's own dead zone.", () => n.LeftDead, (c, v) => c.LeftDead = v, 0, 60, 1, "%", "L3"); rows[^1].Group = "Joysticks"; S("Right joystick dead zone", "", () => n.RightDead, (c, v) => c.RightDead = v, 0, 60, 1, "%", "R3");
        F("Left trackpad waits for the joystick", "The left trackpad does nothing while the joystick beside it is used. In layouts.", () => n.LeftLock, (c, v) => c.LeftLock = v, "LP L3"); rows[^1].Group = "Trackpads"; F("Right trackpad waits for the joystick", "", () => n.RightLock, (c, v) => c.RightLock = v, "RP R3");
        S("Left trackpad pressure", "For soft presses: more than 100 % needs less force.", () => n.LeftPress, (c, v) => c.LeftPress = v, 25, 400, 25, "%", "LP"); S("Right trackpad pressure", "", () => n.RightPress, (c, v) => c.RightPress = v, 25, 400, 25, "%", "RP");
        bool cal = n.GyroX != 0 || n.GyroY != 0 || n.GyroZ != 0;
        rows.Add(Tag(Line("Calibrate the gyro", "For a gyro that drifts. Put the controller down on something steady first, and don't touch it.", () => _calibrating is { } d ? $"{d * 100:0} %" : cal ? "Done" : "", Calibrate), "Gyro"));
        if (cal) rows.Add(Line("Forget the calibration", "", () => "", () => { Set(c => c.GyroX = c.GyroY = c.GyroZ = 0); Again(); }));
        F("Calibrate by itself", "Whenever the controller lies still for a while.", () => n.GyroByItself, (c, v) => c.GyroByItself = v);
        S("Vibration", "On top of the strength set in the profile. 0 turns it off for this controller.", () => n.Rumble, (c, v) => c.Rumble = v, 0, 150, 10, "%"); rows[^1].Group = "Vibration, light and power"; F("Haptics in layouts", "The small ticks that commands and trackpads can give.", () => n.Ticks, (c, v) => c.Ticks = v);
        if (_engine.HasLight)
        {
            var colors = new string?[] { null }.Concat(Commands.Lights.Select(l => (string?)l.What[6..])).ToArray(); if (!colors.Contains(n.Light)) colors = colors.Append(n.Light).ToArray();
            rows.Add(Pick("Light", "The colour of the light bar.", () => n.Light, v => Set(c => c.Light = v), colors, v => v == null ? "As it comes" : Commands.NameOf("Light:" + v)[7..] is var t && t.StartsWith("#") ? "Your own" : t.Length > 0 ? char.ToUpperInvariant(t[0]) + t[1..] : v, Again));
            if (n.Light is { } own) Colour(rows, own, v => Set(c => c.Light = v), Again);
        }
        rows.Add(Pick("Turn off when unused", "After this long without a press. Only wireless controllers that can be turned off from the PC.", () => n.IdleMinutes, v => Set(c => c.IdleMinutes = v), new[] { 0, 5, 10, 15, 30, 60 }, v => v == 0 ? "Up to the controller" : $"After {v} minutes", Again));
        rows.Add(Line("Turn it off now", "", () => "", () => { Toast("Turning the controller off"); Task.Run(() => _engine.PowerOffController()); }));
        if (_engine.Config.PadNeeds.ContainsKey(key)) rows.Add(new Row { Kind = Kind.Line, Label = "Reset these settings", Glyph = "\uE777", Dim = true, Help = "As the controller came. The menu button stays.", Run = () => { _engine.SetPadNeeds(key, null); Again(); Toast("Back to how it came"); } });
        return rows;
    });

    double? _calibrating;
    void Calibrate()
    {
        if (!_engine.LastState.HasImu) { Toast("This controller doesn't report a gyro"); return; }
        _calibrating = 0; Toast("Put it down and leave it alone", 4000); Rebuild();
        long end = Environment.TickCount64 + 20000;
        _engine.CalibrateGyro((d, done) =>
        {
            _calibrating = done ? null : d; if (done) Toast("The gyro is calibrated");
            else if (Environment.TickCount64 > end) { _calibrating = null; _engine.CalibrateGyro(null); Toast("It didn't lie still long enough. Try again on a table", 4000); }
            if (Visible) { Rebuild(); Invalidate(); }
        });
    }
}
