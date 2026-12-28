using SC2Switcher.Mapping;
using SC2Switcher.Output;

/// <summary>Controller layouts: how presses become commands, and that turning one on changes nothing by itself.</summary>
static class LayoutTests
{
    /// <summary>A layout being played, on a clock of its own: 5 ms a step.</summary>
    internal sealed class Play
    {
        public readonly LayoutRun R = new(); public readonly PadLayout L; public long T = 1000; public TritonState S; public LayoutFrame O;
        public int Dx, Dy, Scroll; public readonly List<string> Did = new(), Log = new(); bool _was; public string Watch = "A"; public readonly List<string> Seen = new(); HashSet<string> _had = new(); /// <summary>The key pressed last since this was asked, or nothing.</summary>
        public string Last { get { var l = Seen.LastOrDefault() ?? ""; Seen.Clear(); return l; } }
        public Play(params (string Slot, Command[] C)[] inputs) { L = new PadLayout { Sets = { new ActionSet() } }; foreach (var (s, c) in inputs) L.Sets[0].Inputs[s] = c.ToList(); }
        public Source Part(string n, Source s) => L.Sets[0].Sources[n] = s;
        public Play For(int ms, TritonState? s = null)
        {
            if (s is { } n) S = n;
            for (int i = 0; i < ms; i += 5)
            {
                O = R.Step(S, L, 0.005, T); T += 5; Dx += O.Dx; Dy += O.Dy; Scroll += O.Scroll; Did.AddRange(O.Do); Seen.AddRange(O.Keys.Where(k => !_had.Contains(k))); _had = O.Keys;
                bool on = O.Keys.Contains(Watch); if (on != _was) { Log.Add((on ? "+" : "-") + (T - 1005)); _was = on; }
            }
            return this;
        }
        public Play Hold(TritonButtons b, int ms) => For(ms, new() { Buttons = b });
        public bool Key(string k) => O.Keys.Contains(k);
        public int Presses => Log.Count(x => x[0] == '+');
    }
    internal static Command C(string key, PressKind p = PressKind.Regular, Action<Command> more = null) { var c = Command.Of(key.Contains(':') ? key : "Key:" + key); c.Press = p; more?.Invoke(c); return c; }
    const TritonButtons L4 = TritonButtons.L4, L5 = TritonButtons.L5, R4 = TritonButtons.R4;

    public static void Presses()
    {
        var p = new Play(("L4", new[] { C("A"), C("B", PressKind.Long) }));
        p.Hold(L4, 100); Check.Is("long beside regular: the plain one waits", !p.Key("A"));
        p.Hold(0, 20); Check.Is("a short press gives the plain one", p.Key("A") && !p.Key("B")); p.For(200); Check.Is("and lets it go again", !p.Key("A"));
        p.Hold(L4, 600); Check.Is("a long press gives only the long one", p.Key("B") && p.Presses == 1); p.Hold(0, 100); Check.Is("nothing after it", !p.Key("B") && p.Presses == 1);

        p = new Play(("L4", new[] { C("A"), C("B", PressKind.Double) }));
        p.Hold(L4, 60).Hold(0, 60); p.Hold(L4, 60); Check.Is("a double press gives the double one", p.Key("B") && p.Presses == 0); p.Hold(0, 400); Check.Is("and never the plain one", p.Presses == 0 && !p.Key("B"));
        p.Hold(L4, 60).Hold(0, 400); Check.Is("a single one comes after the wait", p.Presses == 1);
        p.Hold(L4, 400); Check.Is("held: the plain one, held too", p.Key("A")); p.Hold(0, 10); Check.Is("until it's let go", !p.Key("A"));
        p = new Play(("L4", new[] { C("A"), C("C", PressKind.Long), C("B", PressKind.Double) }));
        p.Hold(L4, 60).Hold(0, 60).Hold(L4, 700); Check.Is("three kinds: held second press is the double one", p.Key("B") && !p.Key("C") && p.Presses == 0);

        p = new Play(("L4", new[] { C("A", PressKind.Regular, c => c.Interruptible = false), C("B", PressKind.Long) }));
        p.Hold(L4, 10); Check.Is("not interruptible: at once", p.Key("A")); p.For(600); Check.Is("and alongside the long one", p.Key("A") && p.Key("B"));

        p = new Play(("L4", new[] { C("A", PressKind.Start), C("B", PressKind.Release) }));
        p.Hold(L4, 20); Check.Is("start press: on at once", p.Key("A")); p.For(100); Check.Is("and off while still held", !p.Key("A") && !p.Key("B"));
        p.Hold(0, 10); Check.Is("release press", p.Key("B")); p.For(100); Check.Is("and off", !p.Key("B"));

        p = new Play(("L4", new[] { C("A"), C("B", PressKind.Chord, c => c.With = new() { "R4" }) }));
        p.Hold(L4 | R4, 20); Check.Is("chord instead of the plain one", p.Key("B") && !p.Key("A")); p.Hold(0, 100); p.Hold(L4, 20); Check.Is("without the other button: plain", p.Key("A") && !p.Key("B"));
    }

    public static void Settings()
    {
        var p = new Play(("L4", new[] { C("A", PressKind.Regular, c => c.Toggle = true) }));
        p.Hold(L4, 50).Hold(0, 200); Check.Is("toggle: stays on", p.Key("A")); p.Hold(L4, 50).Hold(0, 50); Check.Is("toggle: off again", !p.Key("A"));

        p = new Play(("L4", new[] { C("A", PressKind.Regular, c => { c.Turbo = true; c.RepeatMs = 100; }) }));
        p.Hold(L4, 1000).Hold(0, 100); Check.Is("turbo: ten a second", p.Presses == 10 && !p.Key("A"));

        p = new Play(("L4", new[] { C("A", PressKind.Regular, c => { c.StartDelay = 200; }) }));
        p.Hold(L4, 100).Hold(0, 50); Check.Is("start delay: not yet", !p.Key("A")); p.For(100); Check.Is("start delay: later, also after a short press", p.Key("A")); p.For(100); Check.Is("start delay: as long as it was held", !p.Key("A"));
        p = new Play(("L4", new[] { C("A", PressKind.Regular, c => c.EndDelay = 200) }));
        p.Hold(L4, 50).Hold(0, 150); Check.Is("end delay: still on", p.Key("A")); p.For(100); Check.Is("end delay: off", !p.Key("A"));

        var cyc = Command.Of("Key:A", "Key:B", "Key:C"); cyc.Cycle = true; p = new Play(("L4", new[] { cyc })); var got = "";
        for (int i = 0; i < 4; i++) { p.Hold(L4, 30); got += string.Concat(p.O.Keys); p.Hold(0, 30); }
        Check.Is("cycle: one after the other, and round", got == "ABCA");
        p = new Play(("L4", new[] { Command.Of("Key:LControlKey", "Key:C") })); p.Hold(L4, 20); Check.Is("sub commands go together", p.Key("LControlKey") && p.Key("C"));
        p = new Play(("L4", new[] { C("A"), C("B") })); p.Hold(L4, 20); Check.Is("extra commands go together too", p.Key("A") && p.Key("B"));
        p.L.BackButtons = false; p.Hold(0, 20).Hold(L4, 20); Check.Is("back buttons off", p.O.Keys.Count == 0);
    }

    public static void SetsAndLayers()
    {
        var p = new Play(("A", new[] { C("A") }), ("B", new[] { C("B") }), ("L4", new[] { C("LayerHold:lay") }), ("L5", new[] { C("Set:two") }), ("R4", new[] { C("LayerAdd:lay") }), ("R5", new[] { C("LayerRemove:lay") }));
        p.L.Layers.Add(new ActionSet { Id = "lay", Parent = p.L.Sets[0].Id, Inputs = { ["A"] = new() { C("X") }, ["Y"] = new() { C("Y") }, ["B"] = new() } });
        p.L.Sets.Add(new ActionSet { Id = "two", Inputs = { ["A"] = new() { C("Z") }, ["L5"] = new() { C("Set:" + p.L.Sets[0].Id) } } });
        const TritonButtons A = TritonButtons.A;
        p.Hold(L4, 20).Hold(L4 | A, 20); Check.Is("held layer: its own command", p.Key("X") && !p.Key("A"));
        p.Hold(A, 20); Check.Is("a button held as the layer goes keeps its command", p.Key("X")); p.Hold(0, 20).Hold(A, 20); Check.Is("then the set's again", p.Key("A") && !p.Key("X"));
        p.Hold(0, 20).Hold(L4, 20).Hold(L4 | TritonButtons.B, 20); Check.Is("a layer can empty a button", p.O.Keys.Count == 0);
        p.Hold(0, 20).Hold(R4, 20).Hold(0, 20).Hold(A, 20); Check.Is("added layer stays", p.Key("X")); p.Hold(0, 20).Hold(TritonButtons.R5, 20).Hold(0, 20).Hold(A, 20); Check.Is("removed layer is gone", p.Key("A"));
        p.Hold(0, 20).Hold(L5, 20); Check.Is("another set, once per press", p.R.SetName == p.L.Sets[1].Name); p.For(200).Hold(0, 20).Hold(A, 20); Check.Is("its commands", p.Key("Z"));
        p.Hold(0, 20).Hold(L5, 20).Hold(0, 20).Hold(A, 20); Check.Is("and back", p.Key("A"));
    }

    public static void Parts()
    {
        var p = new Play(("LT.Soft", new[] { C("A") }), ("LT.Full", new[] { C("B") }));
        var lt = p.Part("LT", new Source { Behavior = Behavior.Trigger, Threshold = 30, Analog = TriggerOut.Left });
        p.For(20, new() { LeftTrigger = 14000 }); Check.Is("trigger: half pull, and the game gets it", p.Key("A") && !p.Key("B") && p.O.Pad.LT is > .4f and < .5f);
        p.For(20, new() { LeftTrigger = 32767 }); Check.Is("trigger: full pull as well", p.Key("A") && p.Key("B")); p.For(20, new());
        lt.Style = TriggerStyle.HipFireNormal; p.For(50, new() { LeftTrigger = 14000 }); Check.Is("hip fire waits", !p.Key("A")); p.For(50, new() { LeftTrigger = 32767 }); Check.Is("hip fire: a quick full pull skips the half one", p.Key("B") && !p.Key("A"));
        p.For(20, new()); p.For(200, new() { LeftTrigger = 14000 }); Check.Is("hip fire: a slow one doesn't", p.Key("A")); p.For(20, new());
        lt.Style = TriggerStyle.HairTrigger; p.For(20, new() { LeftTrigger = 28000 }); bool on = p.Key("A"); p.For(20, new() { LeftTrigger = 24000 }); bool off = !p.Key("A"); p.For(20, new() { LeftTrigger = 28000 }); Check.Is("hair trigger: again on the way", on && off && p.Key("A"));

        p = new Play(("LStick.Up", new[] { C("W") }), ("LStick.Right", new[] { C("D") }), ("LStick.Ring", new[] { C("LShiftKey") }));
        var st = p.Part("LStick", new Source { Behavior = Behavior.Dpad, Deadzone = 40 });
        p.For(10, new() { LeftY = 20000 }); Check.Is("stick as D-pad", p.Key("W") && p.O.Keys.Count == 1); p.For(10, new() { LeftY = 22000, LeftX = 22000 }); Check.Is("both ways, and the outer ring", p.Key("W") && p.Key("D") && p.Key("LShiftKey"));
        st.Shape = DpadShape.FourWay; p.For(10, new() { LeftY = 22000, LeftX = 21000 }); Check.Is("four ways: one at a time", p.Key("W") && !p.Key("D"));

        p = new Play(); var pad = p.Part("RPad", new Source { Behavior = Behavior.Mouse, Trackball = true }); short x = 0;
        for (int i = 0; i < 20; i++) p.For(5, new() { Buttons = TritonButtons.RightPadTouch, RightPadX = x += 400 }); int moved = p.Dx; p.For(200, new()); Check.Is("trackpad mouse: 19 steps of 10, and it rolls on", moved == 190 && p.Dx > moved + 50);
        p.For(5000); int end = p.Dx; p.For(200); Check.Is("and comes to rest", p.Dx == end && !p.R.Busy);
        pad.Trackball = false; x = 0; p.Dx = 0; for (int i = 0; i < 5; i++) p.For(5, new() { Buttons = TritonButtons.RightPadTouch, RightPadX = x += 400 }); moved = p.Dx; p.For(200, new()); Check.Is("without trackball it stops", p.Dx == moved);

        p = new Play(("LPad.ScrollUp", new[] { C("WheelUp") }), ("LPad.ScrollDown", new[] { C("B") })); p.Part("LPad", new Source { Behavior = Behavior.Scroll, Way = ScrollWay.Circular });
        for (int a = 0; a >= -90; a -= 5) p.For(5, new() { Buttons = TritonButtons.LeftPadTouch, LeftPadX = (short)(Math.Sin(a * Math.PI / 180) * 20000), LeftPadY = (short)(Math.Cos(a * Math.PI / 180) * 20000) });
        Check.Is("a quarter turn back is six notches up", p.Scroll is 600 or 720);

        p = new Play(); p.Part("RStick", new Source { Behavior = Behavior.FlickStick }); p.L.Sets[0].DotsPerTurn = 3600; p.For(400, new() { RightX = 32767 }); Check.Is("flick stick: right is a quarter turn", Math.Abs(p.Dx - 900) <= 1); p.For(100); Check.Is("and only once", Math.Abs(p.Dx - 900) <= 1);
        p = new Play(); p.Part("LPad", new Source { Behavior = Behavior.MouseRegion, RegionSize = 100 }); p.For(5, new() { Buttons = TritonButtons.LeftPadTouch }); Check.Is("mouse region: the middle", p.O.Point == (0.5, 0.5));

        p = new Play(("LStick.Up", new[] { C("W") })); p.Part("LStick", new Source { Behavior = Behavior.Joystick, Shifts = { new Shift { With = { "L4" }, To = new Source { Behavior = Behavior.Dpad } } } });
        p.For(10, new() { LeftY = 32767 }); bool stick = p.O.Pad.LY > .9f && p.O.Keys.Count == 0; p.For(10, new() { LeftY = 32767, Buttons = L4 }); Check.Is("mode shift: something else while a button is held", stick && p.O.Pad.LY == 0 && p.Key("W"));
    }

    public static void Menus()
    {
        var p = new Play(); var ring = VirtualMenu.Of(MenuKind.Radial, "M", "Key:A", "Key:C", "Key:B", "Key:D"); p.L.Menus.Add(ring); var m = p.Part("LPad", new Source { Behavior = Behavior.Menu, Menu = ring.Id, Pick = MenuPick.Release });
        TritonState At(short x, short y, TritonButtons b = 0) => new() { Buttons = TritonButtons.LeftPadTouch | b, LeftPadX = x, LeftPadY = y };
        const TritonButtons click = TritonButtons.LeftPadClick;
        p.For(20, At(0, 20000)); Check.Is("radial menu: opens on touch, top first", p.O.Menu is { Picked: 0 } && p.O.Keys.Count == 0);
        p.For(20, At(0, -20000)); Check.Is("the bottom is the third", p.O.Menu.Picked == 2);
        p.For(20, At(0, -20000, click)); Check.Is("on release: not while it's pressed", p.O.Keys.Count == 0); p.For(20, At(0, -20000)); Check.Is("on release: then", p.Key("B")); p.For(100); Check.Is("once", p.O.Keys.Count == 0); p.For(50, new());
        m.Pick = MenuPick.Click; p.For(20, At(0, 20000)); Check.Is("by click: not yet", p.O.Keys.Count == 0); p.For(20, At(0, 20000, click)); Check.Is("by click: now", p.Key("A")); p.For(50, new());
        m.Pick = MenuPick.TouchRelease; p.For(20, At(20000, 0)); p.For(20, new()); Check.Is("let go of the trackpad: picked, and closed", p.Key("C") && p.O.Menu == null); p.For(100);
        m.Pick = MenuPick.Always; p.For(20, At(-20000, 0)); Check.Is("always: at once", p.Key("D")); p.For(50, new());
        m.Pick = MenuPick.Click; m.PickWith = new() { "R4" }; p.For(20, At(0, 20000, TritonButtons.R4)); Check.Is("another button uses it", p.Key("A")); p.For(50, new()); m.PickWith.Clear();
        ring.Center = new() { C("Q") }; p.For(20, At(0, 0, click)); Check.Is("the middle one", p.O.Menu.Picked == -2 && p.Key("Q")); p.For(50, new());
        ring.Kind = MenuKind.Touch; ring.Center.Clear(); p.For(20, At(-20000, -20000)); Check.Is("touch menu: bottom left of four", p.O.Menu.Picked == 2); p.For(50, new());
        var many = VirtualMenu.Of(MenuKind.Radial, "20", Enumerable.Range(0, 20).Select(i => "Key:F" + (i + 1)).ToArray()); p.L.Menus.Add(many); m.Menu = many.Id; p.For(20, At(-7000, 20000, click)); Check.Is("a ring of twenty: the last one", p.O.Menu.Picked == 19 && p.Key("F20")); p.For(50, new());
        Check.Is("a name nobody has is no menu", p.L.MenuOf("nope") == null);

        p = new Play(); var bar = VirtualMenu.Of(MenuKind.Hotbar, "Bar", "Key:A", "Key:B", "Key:C"); p.L.Menus.Add(bar); p.Part("Dpad", new Source { Behavior = Behavior.Menu, Menu = bar.Id });
        const TritonButtons R = TritonButtons.DpadRight, L = TritonButtons.DpadLeft, U = TritonButtons.DpadUp;
        p.Hold(R, 50); bool open = p.O.Menu is { Picked: 0 }; p.Hold(0, 50).Hold(R, 50); Check.Is("hotbar: opens, then moves", open && p.O.Menu.Picked == 1);
        p.Hold(0, 50).Hold(U, 50); Check.Is("hotbar: up uses it", p.Key("B")); p.Hold(0, 100); Check.Is("hotbar: stays for the next one", p.O.Menu != null); p.Hold(0, 2000); Check.Is("hotbar: closes by itself", p.O.Menu == null);
        p.Hold(R, 50).Hold(0, 50); Check.Is("hotbar: remembers where it was", p.O.Menu.Picked == 1); p.Hold(R, 50).Hold(0, 50).Hold(R, 50).Hold(0, 50); Check.Is("hotbar: goes round", p.O.Menu.Picked == 0);
        bar.Wrap = false; p.Hold(L, 50).Hold(0, 50); Check.Is("hotbar: or not", p.O.Menu.Picked == 0); p.Hold(0, 2000); bar.Recenter = true; p.Hold(R, 50); Check.Is("hotbar: from the middle each time", p.O.Menu.Picked == 1); p.Hold(0, 50);
        bar.CloseAfter = true; p.Hold(U, 50).Hold(0, 50); Check.Is("hotbar: closes after use", p.O.Menu == null);
    }

    /// <summary>A layout made from the simple settings does what they do: every button, both kinds of mode.</summary>
    public static void SameAsBefore()
    {
        var prof = new Profile { SwapABXY = true }; prof.ButtonMap[Control.L4] = PadButton.RT; prof.LeftStick.InnerDeadzone = 12; prof.LeftStick.Curve = StickCurve.Precise;
        var l = Templates.FromProfile(prof, false); var run = new LayoutRun(); long t = 0; var bad = "";
        foreach (var (slot, c) in Slots.Buttons.Where(b => b.C is not (Control.Steam or Control.LeftPadTouch or Control.RightPadTouch or Control.RightPadClick)))
        {
            var s = new TritonState { Buttons = MenuButton.Mask(new[] { c }), LeftX = 15000, LeftY = -9000, RightX = 32000, LeftTrigger = 9000, RightTrigger = 32767 };
            var a = new Processor().BuildGamepad(s, prof, .005, false, out _, out _, out _); run.Release(); var b = run.Step(s, l, .005, t += 1000).Pad;
            if (!a.Buttons.SetEquals(b.Buttons) || a.LX != b.LX || a.LY != b.LY || a.RX != b.RX || a.LT != b.LT || a.RT != b.RT) bad += $" {c}: {string.Join('+', a.Buttons)} / {string.Join('+', b.Buttons)}";
        }
        Check.Is("made from the simple settings: every button and stick the same" + bad, bad == "");
        var k = Templates.FromProfile(new Profile(), true); run = new LayoutRun(); bad = "";
        foreach (var (c, key) in Profile.DefaultKeyMap())
        {
            if (key == "None") continue;
            var s = new TritonState { Buttons = MenuButton.Mask(new[] { c }) };
            if (c == Control.LT) s.LeftTrigger = 9000; if (c == Control.RT) s.RightTrigger = 9000; if (c == Control.LeftStickUp) s.LeftY = 20000; if (c == Control.LeftStickDown) s.LeftY = -20000; if (c == Control.LeftStickLeft) s.LeftX = -20000; if (c == Control.LeftStickRight) s.LeftX = 20000;
            run.Release(); var o = run.Step(s, k, .005, t += 1000); if (!o.Keys.SetEquals(new[] { key })) bad += $" {c}: {key} / {string.Join('+', o.Keys)}";
        }
        Check.Is("and every key" + bad, bad == "");
    }

    public static void Files()
    {
        var l = Templates.ForPads[3].Make(); var b = PadLayout.FromText(l.ToText()); Check.Is("a layout comes back from its file the same", b != null && b.ToText() == l.ToText());
        Check.Is("not a layout", PadLayout.FromText("hello") == null && PadLayout.FromText("{}") == null && PadLayout.FromText("null") == null && PadLayout.FromText("{\"Sets\":[null]}") == null);
        var odd = PadLayout.FromText("{\"Sets\":[{\"Inputs\":{\"A\":[null,{\"Do\":[\"Key:Q\"],\"RepeatMs\":0,\"Turbo\":true}],\"Nonsense\":[]},\"Sources\":{\"LPad\":{\"Behavior\":\"Scroll\",\"ListItems\":9000}}}]}");
        Check.Is("a damaged one is put right", odd != null && odd.Sets[0].Inputs.Count == 1 && odd.Sets[0].Inputs["A"][0].RepeatMs == 10 && odd.Sets[0].Sources["LPad"].ListItems == Slots.MaxList);
        var c = new Config(); c.Default.PadLayout = l; c.Default.UsePadLayout = true; c.MenuButtons["DualSense"] = new MenuButton { Buttons = { Control.L4 } };
        var again = System.Text.Json.JsonSerializer.Deserialize<Config>(System.Text.Json.JsonSerializer.Serialize(c, Config.JsonOpts), Config.JsonOpts);
        Check.Is("kept with the settings", again.Default.LayoutFor(Mode.PlayStation)?.ToText() == l.ToText() && again.Default.LayoutFor(Mode.KeyboardMouse) == null && again.MenuButtons["DualSense"].Buttons.SequenceEqual(new[] { Control.Steam, Control.L4 }) );
    }

    /// <summary>With the real engine: a menu and another app get nothing of what a layout holds.</summary>
    public static void InTheEngine()
    {
        var cfg = new Config(); var p = cfg.Default; p.PadLayout = Templates.FromProfile(p, false); p.UsePadLayout = true;
        p.PadLayout.Sets[0].Inputs["L4"] = new() { C("D") }; p.PadLayout.Sets[0].Inputs["R4"] = new() { C("Do:Keyboard") }; p.PadLayout.Sets[0].Inputs["L5"] = new() { C("E", PressKind.Long, c => c.LongMs = 100) };
        using var r = new Rig(cfg); var said = new List<string>(); r.E.LayoutCommand += said.Add;
        r.Pad.Send(new() { Buttons = TritonButtons.A | L4 }); Check.Is("Xbox mode: the pad and a key together", Nefarius.ViGEm.Client.Targets.FakeXbox.Last.Down.Contains(Nefarius.ViGEm.Client.Targets.Xbox360.Xbox360Button.A) && Input.Held.Contains("D"));
        var menu = new FakePopup(); r.E.PushNav(menu); r.Pad.Send(new() { Buttons = TritonButtons.A | L4 }); Check.Is("a menu opens: all let go", Input.Held.Count == 0 && Nefarius.ViGEm.Client.Targets.FakeXbox.Last.Down.Count == 0);
        r.E.PopNav(menu); r.Pad.Send(new() { Buttons = TritonButtons.A | L4 }); Check.Is("still held after it: stays off", Input.Held.Count == 0); r.Pad.Send(default); r.Pad.Send(new() { Buttons = L4 }); Check.Is("pressed again: works", Input.Held.Contains("D"));
        r.Pad.WirelessConnected = false; Rig.Settle(); Check.Is("the controller goes: let go", Input.Held.Count == 0); r.Pad.WirelessConnected = true;
        r.Pad.Send(default); r.Press(TritonButtons.R4); Check.Is("a command of the switcher's own, once", said.SequenceEqual(new[] { "Keyboard" }));
        r.Pad.Send(new() { Buttons = L5 }); Thread.Sleep(250); Check.Is("a long press counts though the controller reports nothing new", Input.Held.Contains("E")); r.Pad.Send(default); Thread.Sleep(40); Check.Is("and ends", Input.Held.Count == 0);
        p.UsePadLayout = false; r.Pad.Send(new() { Buttons = L4 }); Check.Is("switched off: the simple settings again", Input.Held.Count == 0);
    }
}
