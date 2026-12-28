using SC2Switcher.Controller;
using SC2Switcher.Mapping;
using SC2Switcher.Shell;

namespace SC2Switcher.UI;

/// <summary>
/// The controller layout editor. First the whole controller with what everything does; from there Edit layout, with the parts of the
/// controller down the left and their inputs on the right. Every command has a gear: its settings, more commands, another name.
/// Also where the button that opens the controller menu is picked, and what the controller itself needs.
/// This file has the pages of the layout; .Settings.cs the settings of commands, parts and controllers, .Pick.cs the commands to pick from, .Draw.cs how it looks.
/// </summary>
internal sealed partial class LayoutScreen : ScreenForm, ITestsButtons, IRawKeys
{
    public static LayoutScreen? Instance;

    enum Kind { Line, Input, Slider, Choice, Toggle, Info }

    sealed class Row
    {
        public Kind Kind; public string Label = "", Help = "", Group = "", Glyph = "";
        public Func<string> Value = () => "";
        public Func<float>? Fraction; public Action<float>? SetFraction; public Func<bool>? On;
        public Action<int>? Adjust; public Action? Run, Gear, Remove;
        public List<string>? Options; public Func<int>? Index; public Action<int>? SetIndex; public Func<int, string>? OptionHelp;
        public string Part = "";       // lit on the drawing
        public string? Slot; public int At; // an input's command, and which of its commands
        public string Note = "";       // "Long press", "from Default"
        public bool Dim, Indent;
        public (double From, double To, double Most, string Text)[]? Bar; // timing: stretches of time, in milliseconds
    }

    /// <summary>One page. Pages open on top of each other, and B goes back one.</summary>
    sealed class PageAt { public string Id = ""; public string Title = ""; public Func<List<Row>> Make = () => new(); public List<Row> Rows = new(); public int Sel; public bool Gear; public ListMotion List = null!; }

    /// <summary>What the layout is for.</summary>
    public enum For { Pad, Keys, Desktop, Home }

    static readonly (string Name, string Glyph, Hue Hue)[] Sections =
    {
        ("Quick settings", "\uE9E9", Hue.Teal), ("Buttons", "\uE7FC", Hue.Blue), ("D-pad", "\uE7C2", Hue.Violet), ("Triggers", "\uF00D", Hue.Amber), ("Joysticks", "\uF026", Hue.Green),
        ("Trackpads", "\uF029", Hue.Pink), ("Gyro", "\uE72C", Hue.Teal), ("Virtual menus", "\uE71D", Hue.Amber), ("Action sets", "\uE8F1", Hue.Violet), ("Action layers", "\uE7C4", Hue.Green),
    };

    Profile _p = null!; For _for; PadLayout _l = null!; ActionSet _set = null!; string _before = "";
    bool _keys => _for != For.Pad; // no virtual controller to press buttons on
    readonly List<PageAt> _pages = new();
    int _section; Action? _onClose;
    readonly System.Windows.Forms.Timer _save = new() { Interval = 500 };
    readonly OnScreenKeyboard _kb; Action<string>? _kbDone;
    PageAt Top => _pages[^1];

    public LayoutScreen(Engine engine) : base(engine, "Controller layout")
    {
        _kb = new OnScreenKeyboard(Invalidate);
        _save.Tick += (_, _) => Commit();
        _listenEnds.Tick += (_, _) => { if (_listen != null) { StopListening(); Toast("Nothing was pressed"); } };
        _live.Tick += (_, _) => { if (Visible && Top.Id == "test") Invalidate(); else _live.Stop(); };
        Updater.Changed += UpdateChanged; Disposed += (_, _) => Updater.Changed -= UpdateChanged;
    }

    // ------------------------------------------------------------------ opening and saving

    /// <summary>The layout of a profile, for the modes it's used in: the Xbox and PlayStation ones, or keyboard and mouse.</summary>
    public void Open(Profile p, bool keys, Action? onClose = null) => Open(p, keys ? For.Keys : For.Pad, onClose);
    void Open(Profile p, For what, Action? onClose, string? exe = null, string name = "")
    {
        if (exe == null && !ReferenceEquals(p, Cfg.Default)) { exe = p.Executables.FirstOrDefault(); name = p.Name; }
        _exe = exe; _name = name; _leave = null; Use(p, what); _onClose = onClose; First();
        OpenScreen();
    }

    PadLayout? Kept { get => _for switch { For.Keys => _p.KeysLayout, For.Desktop => _engine.Config.DesktopLayout, For.Home => _engine.Config.HomeLayout, _ => _p.PadLayout }; set { switch (_for) { case For.Keys: _p.KeysLayout = value; break; case For.Desktop: _engine.Config.DesktopLayout = value; break; case For.Home: _engine.Config.HomeLayout = value; break; default: _p.PadLayout = value; break; } } }
    bool InUse
    {
        get => _for switch { For.Keys => _p.UseKeysLayout, For.Desktop => _engine.Config.UseDesktopLayout, For.Home => _engine.Config.UseHomeLayout, _ => _p.UsePadLayout };
        set { switch (_for) { case For.Keys: _p.UseKeysLayout = value; break; case For.Desktop: _engine.Config.UseDesktopLayout = value; break; case For.Home: _engine.Config.UseHomeLayout = value; break; default: _p.UsePadLayout = value; break; } }
    }
    bool _wasUsed;

    void Use(Profile p, For what)
    {
        _p = p; _for = what;
        _l = Kept?.Clone() ?? Usual(); _wasUsed = InUse;
        _set = _l.Sets[0]; _section = 0; _before = _l.ToText();
    }
    /// <summary>What it is before anything was changed.</summary>
    PadLayout Usual() => _for switch { For.Home => Templates.HomeKeys(), For.Desktop => Templates.ForKeys[2].Make(), _ => Templates.FromProfile(_p, _keys) };
    string ForText => _for switch
    {
        For.Keys => _p.Name + ", keyboard & mouse mode", For.Desktop => "Windows itself, in desktop mode", For.Home => "Every game, while Home is held", _ => _p.Name + ", Xbox and PlayStation modes",
    };

    /// <summary>Something in the layout was changed. The first change also puts the layout to use.</summary>
    void Changed()
    {
        Hand(); InUse = true;
        _save.Stop(); _save.Start(); Rebuild(); Invalidate();
    }
    /// <summary>The controller is read on another thread, so what it plays is a copy, never the layout being changed here.</summary>
    void Hand() => Kept = _l.Clone();
    void Commit() { _save.Stop(); _engine.ProfilesEdited(); }

    public override void CloseScreen()
    {
        if (_save.Enabled) Commit();
        StopListening(); _kb.Close(); _kbDone = null; _side = null; _leave = null; _engine.CalibrateGyro(null); _live.Stop();
        base.CloseScreen();
        var after = _onClose; _onClose = null; after?.Invoke();
    }

    PageAt Push(string id, string title, Func<List<Row>> make)
    {
        var p = new PageAt { Id = id, Title = title, Make = make, List = new ListMotion(M, "l" + _pages.Count) };
        p.Rows = make(); p.List.Reset(); _pages.Add(p); Invalidate(); return p;
    }
    void Pop() { if (_pages.Count <= 1) { CloseScreen(); return; } _pages.RemoveAt(_pages.Count - 1); Rebuild(); Invalidate(); }
    void Rebuild() { foreach (var p in _pages) { p.Rows = p.Make(); p.Sel = Math.Clamp(p.Sel, 0, Math.Max(0, p.Rows.Count - 1)); } }

    // ------------------------------------------------------------------ rows

    static Row Slide(string label, string help, Func<double> get, Action<double> set, double min, double max, double step, string unit, Action changed) => new()
    {
        Kind = Kind.Slider, Label = label, Help = help, Value = () => $"{get():0.#}{unit}", Fraction = () => (float)((get() - min) / (max - min)),
        SetFraction = f => { set(Math.Round(Math.Clamp(min + Math.Round(f * (max - min) / step) * step, min, max), 2)); changed(); },
        Adjust = d => { set(Math.Round(Math.Clamp(get() + d * step, min, max), 2)); changed(); },
    };
    static Row Pick<T>(string label, string help, Func<T> get, Action<T> set, IReadOnlyList<T> options, Func<T, string> name, Action changed, Func<T, string>? about = null) => new()
    {
        Kind = Kind.Choice, Label = label, Help = help, Value = () => name(get()), Options = options.Select(name).ToList(), OptionHelp = about == null ? null : i => about(options[i]),
        Index = () => options.ToList().IndexOf(get()), SetIndex = i => { set(options[i]); changed(); },
        Adjust = d => { int i = Math.Max(0, options.ToList().IndexOf(get())); set(options[(i + d + options.Count) % options.Count]); changed(); },
    };
    static Row Flip(string label, string help, Func<bool> get, Action<bool> set, Action changed) => new()
    {
        Kind = Kind.Toggle, Label = label, Help = help, On = get, Adjust = _ => { set(!get()); changed(); }, Run = () => { set(!get()); changed(); },
    };
    static Row Line(string label, string help, Func<string> value, Action run, string glyph = "") => new() { Kind = Kind.Line, Label = label, Help = help, Value = value, Run = run, Glyph = glyph };
    static Row Tag(Row r, string group) { r.Group = group; return r; }

    static bool Ps => Theme.Pad == PadFamily.PlayStation;
    string Say(Command c) => Commands.NameOf(c, _l, Ps);

    static string PartOf(string slot) => slot switch
    {
        "LStick" => "L3", "RStick" => "R3", "LPad" => "LP", "RPad" => "RP", "Home" => "Steam", "LGrip" => "L4 L5", "RGrip" => "R4 R5", "Dpad" => "Up Down Left Right", "Gyro" or Slots.Always => "",
        "Dpad.Up" => "Up", "Dpad.Down" => "Down", "Dpad.Left" => "Left", "Dpad.Right" => "Right",
        _ when slot.StartsWith("menu:") => "", _ when slot.Contains('.') => PartOf(slot[..slot.IndexOf('.')]), _ => slot,
    };

    static string SourceName(string s) => s switch { "Dpad" => "D-pad", "LT" => "Left trigger", "RT" => "Right trigger", "LStick" => "Left joystick", "RStick" => "Right joystick", "LPad" => "Left trackpad", "RPad" => "Right trackpad", _ => "Gyro" };
    static string NameOfFace(string b) => Theme.Pad switch { PadFamily.PlayStation => PadArt.NameOf(b), PadFamily.Nintendo => (b switch { "A" => "B", "B" => "A", "X" => "Y", _ => "X" }) + " button", _ => b + " button" };

    static string SlotName(string slot)
    {
        int dot = slot.IndexOf('.');
        if (dot < 0) return slot switch
        {
            "Home" => PadArt.NameOf("Steam"), "QAM" => "\u2022\u2022\u2022 button", "L4" => "L4 (upper left paddle)", "L5" => "L5 (lower left paddle)", "R4" => "R4 (upper right paddle)", "R5" => "R5 (lower right paddle)",
            "LGrip" => "Left grip, held", "RGrip" => "Right grip, held", Slots.Always => "Always on", "A" or "B" or "X" or "Y" => NameOfFace(slot), _ => PadArt.NameOf(slot),
        };
        string sub = slot[(dot + 1)..]; bool stick = slot.Contains("Stick");
        return sub switch
        {
            "Click" => "Click", "Touch" => "Touch", "Soft" => "Soft pull", "Full" => "Full pull", "Ring" => "Outer ring", "ScrollUp" => "Scroll up", "ScrollDown" => "Scroll down", "DoubleTap" => "Double tap", "LeanLeft" => "Leaned to the left", "LeanRight" => "Leaned to the right", "Push" => "Pushed",
            _ when sub.StartsWith("List") => "Command " + sub[4..], _ => slot.StartsWith("Dpad") ? "D-pad " + sub.ToLowerInvariant() : slot.StartsWith("Gyro") ? "Tilt " + sub.ToLowerInvariant() : sub,
        };
    }
    /// <summary>With the part it belongs to: "Left trackpad: click".</summary>
    string SlotTitle(string slot)
    {
        if (MenuSlot(slot) is { } m) return m.At < 0 ? m.Menu.Name + ": middle" : $"{m.Menu.Name}: item {m.At + 1}";
        int d = slot.IndexOf('.'); return d < 0 || slot.StartsWith("Dpad") || slot.StartsWith("Gyro") ? SlotName(slot) : SourceName(slot[..d]) + ": " + SlotName(slot).ToLowerInvariant();
    }
    /// <summary>Something that can be held: a button, a touch, a trigger pull.</summary>
    static string GateName(string g)
    {
        int d = g.IndexOf('.'); if (g.StartsWith("Dpad") || d < 0) return SlotName(g).Split(" (")[0];
        return SourceName(g[..d]) + " " + g[(d + 1)..] switch { "Soft" => "soft pull", "Full" => "full pull", "Push" => "pushed", "Click" => "click", _ => "touch" };
    }
    static string GatesText(List<string> g, bool all = false) => g.Count == 0 ? "None" : g.Count > 3 ? g.Count + " buttons" : string.Join(all ? " + " : " or ", g.Select(GateName));
    static string ControlName(Control c) => GateName(Templates.SlotOf(c));

    // An item of an on-screen menu goes by "menu:id:3", its middle by "menu:id:-1".
    (VirtualMenu Menu, int At)? MenuSlot(string slot)
    {
        if (!slot.StartsWith("menu:")) return null;
        var s = slot.Split(':'); return _l.MenuOf(s[1]) is { } m ? (m, int.Parse(s[2])) : null;
    }
    /// <summary>What an input does in the set that's open, and whether that comes from the set below a layer.</summary>
    (List<Command> Commands, bool Below) Look(string slot)
    {
        if (slot.StartsWith("menu:")) return MenuSlot(slot) is { } m ? (m.At < 0 ? m.Menu.Center : m.At < m.Menu.Items.Count ? m.Menu.Items[m.At] : new(), false) : (new(), false);
        if (_set.Inputs.TryGetValue(slot, out var c)) return (c, false);
        if (_set.Parent is { } id && _l.Find(id)?.Inputs.TryGetValue(slot, out var b) == true) return (b!, true);
        return (new(), _set.Parent != null);
    }
    /// <summary>The input's commands to change: a layer gets its own copy first.</summary>
    List<Command> Own(string slot)
    {
        if (slot.StartsWith("menu:")) return Look(slot).Commands;
        return _set.Inputs.TryGetValue(slot, out var c) ? c : _set.Inputs[slot] = PadLayout.Copy(Look(slot).Commands);
    }
    Source LookSource(string name)
    {
        if (_set.Sources.TryGetValue(name, out var s)) return s;
        return _set.Parent is { } id && _l.Find(id)?.Sources.TryGetValue(name, out var b) == true ? b! : new Source { Behavior = Behavior.None };
    }
    Source OwnSource(string name) => _set.Sources.TryGetValue(name, out var s) ? s : _set.Sources[name] = PadLayout.Copy(LookSource(name));

    static string PressName(PressKind k) => k switch { PressKind.Regular => "Regular press", PressKind.Double => "Double press", PressKind.Long => "Long press", PressKind.Start => "Start press", PressKind.Release => "Release press", PressKind.Soft => "Soft press", _ => "Button chord" };

    void Input(List<Row> rows, string slot, string? group = null, string? name = null)
    {
        var (cmds, below) = Look(slot);
        for (int i = 0; i < Math.Max(1, cmds.Count); i++)
        {
            int at = i; var c = i < cmds.Count ? cmds[i] : null;
            rows.Add(new Row
            {
                Kind = Kind.Input, Slot = slot, At = at, Part = PartOf(slot), Group = i == 0 ? group ?? "" : "", Indent = i > 0,
                Label = i == 0 ? name ?? SlotName(slot) : "and", Value = () => c == null ? "Add command" : Say(c), Dim = c == null || c.Do.Count == 0 || below,
                Note = below && _set.Parent != null ? "from " + (_l.Find(_set.Parent)?.Name ?? "") : c == null ? "" : c.Press == PressKind.Chord ? "With " + GatesText(c.With, true) : (c.Press == PressKind.Regular ? "" : PressName(c.Press)) + (c.Invert ? c.Press == PressKind.Regular ? "Inverted" : ", inverted" : ""),
                Run = () => PickCommand(slot, at, 0), Gear = () => GearFor(slot, at), Remove = c == null || below ? null : () => { RemoveCommand(slot, at); },
                Help = c == null ? "Pick what it does." : c.Do.Count > 1 ? (c.Cycle ? "One after the other: " : "All together: ") + string.Join(", ", c.Do.Select(d => Commands.NameOf(d, _l, Ps))) : "",
            });
        }
    }

    // ------------------------------------------------------------------ the parts of the controller

    static string BehaviorName(Behavior b) => b switch
    {
        Behavior.None => "None", Behavior.Joystick => "Joystick", Behavior.JoystickMouse => "Joystick mouse", Behavior.JoystickCamera => "Joystick camera", Behavior.Mouse => "As mouse", Behavior.MouseJoystick => "Mouse-like joystick", Behavior.FlickStick => "Flick stick",
        Behavior.JoystickAngles or Behavior.PadAngles => "Camera by angles", Behavior.Dpad => "Directional pad", Behavior.Buttons => "Button pad", Behavior.SingleButton => "Single button", Behavior.Scroll => "Scroll wheel", Behavior.Swipe => "Directional swipe",
        Behavior.MouseRegion => "Mouse region", Behavior.Menu => "Virtual menu", Behavior.Trigger => "Trigger", Behavior.GyroMouse => "Gyro to mouse", Behavior.GyroCamera => "Gyro to joystick camera", _ => "Gyro to joystick deflection",
    };
    static string BehaviorHelp(Behavior b) => b switch
    {
        Behavior.Joystick => "Moves one of the game's two sticks, just as far as this is pushed.", Behavior.JoystickMouse => "Pushed to a side, the mouse goes on moving that way.", Behavior.JoystickCamera => "A stick for looking around. A quick swipe can hold it to that side for a moment.",
        Behavior.Mouse => "Moves the mouse.", Behavior.MouseJoystick => "Feels like a mouse, but moves a stick. For games that don't take a mouse and a controller together.",
        Behavior.FlickStick => "Push the stick and the camera turns to that direction at once; turn it round and the camera follows. Needs the dots for a full turn, under Action sets.", Behavior.JoystickAngles => "Turns the camera by so many degrees a second, with the mouse. Needs the dots for a full turn, under Action sets.",
        Behavior.PadAngles => "A swipe turns the camera by so many degrees, with the mouse. Needs the dots for a full turn, under Action sets.", Behavior.Dpad => "Four directions, each with its own command.", Behavior.Buttons => "Four buttons, side by side.", Behavior.SingleButton => "One big button: only its click and touch.",
        Behavior.Scroll => "Scrolls, or gives a command for every notch.", Behavior.Swipe => "A command for each way you swipe.", Behavior.MouseRegion => "Every spot is always the same spot on the screen, like a minimap.", Behavior.Menu => "Opens one of the layout's virtual menus on the screen: a ring, a grid or a bar of commands.",
        Behavior.Trigger => "Goes to the game as a trigger, with commands for a soft and a full pull.", Behavior.GyroMouse => "Turning the controller moves the mouse, so that one turn of your hands is always the same turn in the game. Needs the dots for a full turn, under Action sets.",
        Behavior.GyroCamera => "Turning the controller turns the camera with a stick, as fast as you turn.", Behavior.GyroDeflect => "Leaning the controller holds the stick to that side, as far as you lean. For steering.", _ => "Does nothing.",
    };
    Behavior[] BehaviorsFor(string src)
    {
        var all = src switch
        {
            "Dpad" => new[] { Behavior.Dpad, Behavior.Buttons, Behavior.Joystick, Behavior.JoystickMouse, Behavior.Menu, Behavior.None },
            "LT" or "RT" => new[] { Behavior.Trigger, Behavior.None },
            "LStick" or "RStick" => new[] { Behavior.Joystick, Behavior.Dpad, Behavior.Buttons, Behavior.JoystickMouse, Behavior.FlickStick, Behavior.JoystickAngles, Behavior.MouseJoystick, Behavior.Scroll, Behavior.Swipe, Behavior.MouseRegion, Behavior.Menu, Behavior.None },
            "Gyro" => new[] { Behavior.None, Behavior.GyroMouse, Behavior.GyroCamera, Behavior.GyroDeflect, Behavior.Mouse, Behavior.MouseJoystick, Behavior.Dpad, Behavior.Swipe, Behavior.Menu },
            _ => new[] { Behavior.Mouse, Behavior.Joystick, Behavior.JoystickCamera, Behavior.MouseJoystick, Behavior.JoystickMouse, Behavior.PadAngles, Behavior.Dpad, Behavior.Buttons, Behavior.SingleButton, Behavior.Scroll, Behavior.Swipe, Behavior.MouseRegion, Behavior.Menu, Behavior.None },
        };
        // With no controller for the game, there's no stick to move.
        return _keys ? all.Where(b => b is not (Behavior.Joystick or Behavior.JoystickCamera or Behavior.MouseJoystick or Behavior.GyroCamera or Behavior.GyroDeflect)).ToArray() : all;
    }
    static bool Directional(Behavior b) => b is Behavior.Dpad or Behavior.Buttons or Behavior.Swipe;

    Row BehaviorRow(string src, string group = "", string? label = null)
    {
        var opts = BehaviorsFor(src);
        var r = Pick(label ?? SourceName(src) + " behavior", "", () => LookSource(src).Behavior, v => { OwnSource(src).Behavior = v; Fill(src, v, OwnSource(src)); }, opts, BehaviorName, Changed, BehaviorHelp);
        r.Group = group; r.Part = PartOf(src); r.Help = BehaviorHelp(LookSource(src).Behavior); r.Gear = () => PushSource(src);
        var with = LookSource(src).Shifts; if (with.Count > 0) r.Note = "Shifts with " + GatesText(with.SelectMany(s => s.With).Distinct().ToList());
        if (LookSource(src).Behavior == Behavior.Menu) r.Value = () => _l.MenuOf(LookSource(src).Menu)?.Name ?? "Virtual menu";
        if (_set.Parent != null && !_set.Sources.ContainsKey(src)) { r.Note = "from " + _l.Find(_set.Parent)?.Name; r.Dim = true; }
        r.Remove = _set.Parent != null && _set.Sources.ContainsKey(src) ? () => { _set.Sources.Remove(src); Changed(); } : null;
        return r;
    }

    /// <summary>A behaviour that was just picked works straight away: its directions get the usual commands if they have none, a menu gets a menu.</summary>
    void Fill(string src, Behavior b, Source s)
    {
        void Put(string slot, string what) { if (Look(slot).Commands.Count == 0) _set.Inputs[slot] = new() { Command.Of(what) }; }
        if (_for == For.Pad && s.Out == StickOut.Left && src is "RStick" or "RPad" or "Gyro" && b is Behavior.Joystick or Behavior.JoystickCamera or Behavior.MouseJoystick or Behavior.GyroCamera) s.Out = StickOut.Right;
        if (b == Behavior.Scroll) { Put(Slots.ScrollUp(src), "Key:WheelUp"); Put(Slots.ScrollDown(src), "Key:WheelDown"); }
        if (b == Behavior.Menu && _l.MenuOf(s.Menu) == null)
        {
            if (_l.Menus.Count == 0) _l.Menus.Add(NewMenu(src == "Dpad" ? MenuKind.Hotbar : MenuKind.Radial, "Menu 1"));
            s.Menu = _l.Menus[0].Id; if (src == "Gyro" && s.PickWith.Count == 0) s.PickWith = new() { "R4" };
        }
        if (!Directional(b)) return;
        var four = _keys ? src == "LStick" ? new[] { "Key:W", "Key:S", "Key:A", "Key:D" } : new[] { "Key:Up", "Key:Down", "Key:Left", "Key:Right" }
            : b == Behavior.Buttons ? new[] { "Pad:Y", "Pad:A", "Pad:X", "Pad:B" } : new[] { "Pad:DpadUp", "Pad:DpadDown", "Pad:DpadLeft", "Pad:DpadRight" };
        Put(Slots.Up(src), four[0]); Put(Slots.Down(src), four[1]); Put(Slots.Left(src), four[2]); Put(Slots.Right(src), four[3]);
    }

    /// <summary>The inputs a part has with what it's set to, now or while something is held.</summary>
    void Inputs(List<Row> rows, string src)
    {
        var s = LookSource(src); var all = s.Shifts.Select(x => x.To).Prepend(s).ToList(); bool Any(Func<Source, bool> f) => all.Any(f); bool pad = src is "LPad" or "RPad", stick = src is "LStick" or "RStick";
        if (src is "LT" or "RT") { if (Any(x => x.Behavior != Behavior.None)) { Input(rows, Slots.Soft(src)); Input(rows, Slots.Full(src)); } return; }
        if (Any(x => Directional(x.Behavior))) foreach (var d in new[] { Slots.Up(src), Slots.Down(src), Slots.Left(src), Slots.Right(src) }) Input(rows, d);
        if (Any(x => x.Behavior == Behavior.Scroll && x.ListItems == 0)) { Input(rows, Slots.ScrollUp(src)); Input(rows, Slots.ScrollDown(src)); }
        int row = all.Where(x => x.Behavior == Behavior.Scroll).Select(x => x.ListItems).DefaultIfEmpty(0).Max(); for (int i = 0; i < row; i++) Input(rows, Slots.List(src, i));
        if (pad || stick) Input(rows, src + ".Click");
        if (pad) Input(rows, Slots.DoubleTap(src));
        if (pad || stick) Input(rows, src + ".Touch");
        if (src != "Gyro" && src != "Dpad" && Any(HasRing) || src == "Gyro" && Any(x => x.Behavior == Behavior.Dpad)) Input(rows, Slots.Ring(src), null, s.RingInside ? "Inner ring" : "Outer ring");
        if (src == "Gyro" && Any(x => x.Behavior is not (Behavior.None or Behavior.Dpad or Behavior.Menu or Behavior.GyroDeflect))) { Input(rows, Slots.LeanLeft(src)); Input(rows, Slots.LeanRight(src)); }
    }
    static bool HasRing(Source s) => s.Behavior is Behavior.Joystick or Behavior.JoystickMouse or Behavior.JoystickCamera or Behavior.JoystickAngles or Behavior.FlickStick or Behavior.MouseRegion or Behavior.Dpad or Behavior.Mouse or Behavior.MouseJoystick;

    /// <summary>Two parts change places, with their settings and commands.</summary>
    void SwapParts(string a, string b)
    {
        var (x, y) = (PadLayout.Copy(LookSource(a)), PadLayout.Copy(LookSource(b))); _set.Sources[a] = y; _set.Sources[b] = x;
        var from = _set.Inputs.Where(i => i.Key.StartsWith(a + ".") || i.Key.StartsWith(b + ".")).ToList(); foreach (var i in from) _set.Inputs.Remove(i.Key);
        foreach (var i in from) _set.Inputs[i.Key.StartsWith(a + ".") ? b + i.Key[a.Length..] : a + i.Key[b.Length..]] = i.Value;
        Changed(); Toast(SourceName(a) + " and " + SourceName(b).ToLowerInvariant() + " have changed places");
    }

    List<Row> SectionRows()
    {
        var rows = new List<Row>();
        switch (_section)
        {
            case 0:
                rows.Add(Tag(Flip(UseName, UseHelp, () => InUse, v => { Hand(); InUse = v; Commit(); }, () => { Rebuild(); Invalidate(); }), "This layout"));
                rows.Add(Flip("Back buttons", "Off: the paddles and grips do nothing in this layout.", () => _l.BackButtons, v => _l.BackButtons = v, Changed)); rows[^1].Part = "L4 L5 R4 R5";
                rows.Add(BehaviorRow("Gyro", "Behaviors")); if (LookSource("Gyro").Behavior != Behavior.None) rows.Add(WhenRow(() => LookSource("Gyro"), () => OwnSource("Gyro")));
                rows.Add(BehaviorRow("RPad")); rows.Add(BehaviorRow("LPad")); rows.Add(BehaviorRow("RStick")); rows.Add(BehaviorRow("LStick"));
                foreach (var (a, b, what) in new[] { ("LStick", "RStick", "joysticks"), ("LPad", "RPad", "trackpads"), ("LT", "RT", "triggers") }) { rows.Add(Line("Swap the " + what, "Left does what right did, and the other way round, with all settings and commands.", () => "", () => SwapParts(a, b), "\uE8AB")); rows[^1].Part = PartOf(a) + " " + PartOf(b); }
                rows[^3].Group = "Change places";
                if (_for == For.Pad) { rows.Add(Line("Swap A with B, and X with Y", "What the game gets: for games that expect a Nintendo controller. Once more swaps them back.", () => "", SwapFaces, "\uE8AB")); rows[^1].Part = "A B X Y"; }
                rows.Add(Tag(Line("Menu button", "What opens the controller menu. It's the same in every game.", MenuButtonText, PushMenuButton), "Every game")); rows[^1].Part = "Steam";
                rows.Add(Line("This controller", "Dead zones, gyro, vibration, light and more, for the controller itself.", () => _engine.ControllerKind, PushController));
                break;
            case 1:
                foreach (var b in new[] { "A", "B", "X", "Y" }) Input(rows, b, b == "A" ? "Face buttons" : null);
                Input(rows, "LB", "Bumpers"); Input(rows, "RB");
                Input(rows, "View", "Menu buttons"); Input(rows, "Menu"); Input(rows, "QAM");
                if (_for == For.Pad || _for == For.Keys) if (!_engine.MenuButtonNow.Button.HomeOpens) Input(rows, "Home");
                Input(rows, "L4", "Back buttons"); Input(rows, "R4"); Input(rows, "L5"); Input(rows, "R5"); Input(rows, "LGrip", "Grips (controllers that feel your hands)"); Input(rows, "RGrip");
                break;
            case 2: rows.Add(BehaviorRow("Dpad", "D-pad")); Inputs(rows, "Dpad"); break;
            case 3: foreach (var s in new[] { "LT", "RT" }) { rows.Add(BehaviorRow(s, SourceName(s))); Inputs(rows, s); } break;
            case 4: foreach (var s in new[] { "LStick", "RStick" }) { rows.Add(BehaviorRow(s, SourceName(s))); Inputs(rows, s); } break;
            case 5: foreach (var s in new[] { "LPad", "RPad" }) { rows.Add(BehaviorRow(s, SourceName(s))); Inputs(rows, s); } break;
            case 6: rows.Add(BehaviorRow("Gyro", "Gyro")); if (LookSource("Gyro").Behavior != Behavior.None) { rows.Add(WhenRow(() => LookSource("Gyro"), () => OwnSource("Gyro"))); rows.Add(GyroButtonsRow(() => LookSource("Gyro"), () => OwnSource("Gyro"))); } Inputs(rows, "Gyro"); break;
            case 7: MenuRows(rows); break;
            case 8: SetRows(rows); break;
            case 9: LayerRows(rows); break;
        }
        return rows;
    }

    // ------------------------------------------------------------------ action sets and layers

    void SetRows(List<Row> rows)
    {
        foreach (var s in _l.Sets)
        {
            var set = s;
            rows.Add(new Row { Kind = Kind.Line, Label = s.Name, Glyph = "\uE8F1", Value = () => ReferenceEquals(_set, set) ? "Open now" : ReferenceEquals(set, _l.Sets[0]) ? "Starts with this" : "", Help = "One whole set of commands. Only one is on at a time: give a button the command Change to... to switch.",
                Run = () => { _set = set; Section(1); }, Gear = () => GearForSet(set) });
        }
        rows[0].Group = "Action sets";
        rows.Add(new Row { Kind = Kind.Line, Label = "Add an action set", Glyph = "\uE710", Dim = true, Help = "For example: one for walking and one for driving. It can start as a copy of one you have.",
            Run = () => Side("Start from", _l.Sets.Select(f => ("Copy of " + f.Name, "\uE8C8", (Action)(() => AddSet(f)))).Append(("Nothing set", "\uE7C3", () => AddSet(null))).ToList()) });
        var at = _set.Parent is { } pid ? _l.Find(pid)! : _set;
        Input(rows, Slots.Always, "On all the time in " + _set.Name, "Always-on commands"); rows[^1].Help = "Commands that are pressed for as long as this set is on.";
        rows.Add(Tag(Slide("Dots for a full turn", "How far the mouse has to move for one full turn in the game. Give a button the command Turn the camera 360\u00b0 and change this until it ends where it began.", () => at.DotsPerTurn, v => at.DotsPerTurn = (int)v, 200, 60000, 100, "", Changed), "Camera, for " + at.Name));
        rows.Add(Line("Type the dots in", "When you know the number already, or to set it exactly.", () => at.DotsPerTurn.ToString(), () => Name("Dots for a full turn", at.DotsPerTurn.ToString(), t => { if (int.TryParse(t, out int n) && n is >= 100 and <= 200000) { at.DotsPerTurn = n; Changed(); } else Toast("A number from 100 to 200000"); })));
        var ids = new string?[] { null }.Concat(_l.Sets.Select(s => s.Id)).ToArray(); string Nm(string? id) => _l.Find(id)?.Name ?? "Don't change";
        rows.Add(Tag(Pick("While the game shows the mouse", "Menus of many games show the pointer. The layout can change to another set by itself then.", () => _l.PointerShown, v => _l.PointerShown = v, ids, Nm, Changed), "Change by itself"));
        rows.Add(Pick("While the game hides the mouse", "And back again when you play on.", () => _l.PointerHidden, v => _l.PointerHidden = v, ids, Nm, Changed));
    }
    void AddSet(ActionSet? from) => Name("Name the action set", "Set " + (_l.Sets.Count + 1), t =>
    {
        var c = from == null ? new ActionSet() : PadLayout.Copy(from); c.Id = PadLayout.NewId(); c.Name = t; _l.Sets.Add(c);
        // Its layers come along.
        if (from != null) foreach (var l in _l.Layers.Where(l => l.Parent == from.Id).ToList()) { var n = PadLayout.Copy(l); n.Id = PadLayout.NewId(); n.Parent = c.Id; _l.Layers.Add(n); foreach (var x in c.Inputs.Values.Concat(n.Inputs.Values).SelectMany(v => v)) for (int i = 0; i < x.Do.Count; i++) if (x.Do[i].StartsWith("Layer") && x.Do[i].EndsWith(":" + l.Id)) x.Do[i] = x.Do[i].Replace(l.Id, n.Id); }
        Changed();
    });

    void LayerRows(List<Row> rows)
    {
        foreach (var set in _l.Sets)
        {
            int first = rows.Count;
            foreach (var l in _l.Layers.Where(l => l.Parent == set.Id))
            {
                var lay = l;
                rows.Add(new Row { Kind = Kind.Line, Label = l.Name, Glyph = "\uE7C4", Value = () => ReferenceEquals(_set, lay) ? "Open now" : (lay.Inputs.Count + lay.Sources.Count) is var n && n == 1 ? "1 change" : n + " changes", Help = "A layer goes on top of its set and only changes what you set in it. Turn it on with Hold layer or Add layer.",
                    Run = () => { _set = lay; Section(1); }, Gear = () => GearForSet(lay) });
            }
            rows.Add(new Row { Kind = Kind.Line, Label = "Add a layer", Glyph = "\uE710", Dim = true, Help = "For example: other commands while you hold a paddle.", Run = () => Name("Name the layer", "Layer " + (_l.Layers.Count + 1), t => { _l.Layers.Add(new ActionSet { Name = t, Parent = set.Id }); Changed(); }) });
            rows[first].Group = "On top of " + set.Name;
        }
    }

    void Name(string title, string was, Action<string> done) { _kb.Open(title, was); _kbDone = t => { if (!string.IsNullOrWhiteSpace(t)) done(t.Trim()); }; Invalidate(); }

    void GearForSet(ActionSet s)
    {
        bool layer = s.Parent != null; var list = layer ? _l.Layers : _l.Sets; int at = list.IndexOf(s);
        var l = new List<(string, string, Action)>
        {
            ("Open", "\uE7B3", () => { _set = s; Section(1); }),
            ("Rename", "\uE8AC", () => Name(layer ? "Name the layer" : "Name the action set", s.Name, t => { s.Name = t; Changed(); })),
        };
        if (layer) l.Add(("Duplicate", "\uE8C8", () => { var c = PadLayout.Copy(s); c.Id = PadLayout.NewId(); c.Name += " copy"; list.Add(c); Changed(); }));
        else { l.Add(("Duplicate", "\uE8C8", () => AddSet(s))); if (at > 0) l.Add(("Start with this one", "\uE74A", () => { list.RemoveAt(at); list.Insert(0, s); Changed(); })); }
        if (layer || _l.Sets.Count > 1) l.Add(("Delete", "\uE74D", () => Ask($"Delete {s.Name}?", layer ? "Buttons that turn it on will do nothing." : "Its layers go too, and buttons that change to it will do nothing.", "Delete", () =>
        {
            list.Remove(s); if (!layer) _l.Layers.RemoveAll(x => x.Parent == s.Id);
            if (_l.PointerShown == s.Id) _l.PointerShown = null; if (_l.PointerHidden == s.Id) _l.PointerHidden = null;
            if (_l.Find(_set.Id) == null) _set = _l.Sets[0];
            Changed();
        })));
        Side(s.Name, l);
    }

    // ------------------------------------------------------------------ the gear of a command

    sealed class SideList { public string Title = ""; public List<(string Text, string Glyph, Action Run)> Items = new(); public Func<int, string>? Help; public int Sel, Now = -1; public ListMotion List = null!; }
    SideList? _side, _sideWas;
    void Side(string title, List<(string, string, Action)> items, int now = -1, Func<int, string>? help = null)
    {
        _side = new SideList { Title = title, Items = items, Sel = Math.Max(0, now), Now = now, Help = help, List = new ListMotion(M, "side") }; _side.List.Reset(); Invalidate();
    }

    void GearFor(string slot, int at)
    {
        var (cmds, below) = Look(slot); var c = at < cmds.Count ? cmds[at] : null;
        var l = new List<(string, string, Action)>();
        if (c == null) l.Add(("Add command", "\uE710", () => PickCommand(slot, at, 0)));
        else
        {
            l.Add(("Settings", "\uE713", () => PushCommand(slot, at)));
            l.Add(("Add extra command", "\uE710", () => PickCommand(slot, Look(slot).Commands.Count, 0)));
            l.Add(("Add sub command", "\uE710", () => PickCommand(slot, at, c.Do.Count)));
            l.Add(("Rename command", "\uE8AC", () => Name("Name this command", Say(c), t => { Own(slot)[at].Name = t; Changed(); })));
            if (!string.IsNullOrEmpty(c.Name)) l.Add(("Use its own name", "\uE7A7", () => { Own(slot)[at].Name = null; Changed(); }));
            l.Add(("Picture in menus", "\uE771", () => PushIcon(slot, at)));
            l.Add(("Timing", "\uE823", () => PushTiming(slot)));
            if (!IsPlain(c)) l.Add(("Reset its settings", "\uE777", () => { var o = Own(slot); o[at] = new Command { Do = o[at].Do, Name = o[at].Name, Icon = o[at].Icon, IconColor = o[at].IconColor }; Changed(); Toast("A regular press again"); }));
            l.Add((below ? "Nothing in this layer" : "Remove command", "\uE711", () => { if (below) { _set.Inputs[slot] = new(); Changed(); } else RemoveCommand(slot, at); }));
            if (cmds.Count > 1 && !below) l.Add(("Remove all commands", "\uE74D", () => { Own(slot).Clear(); if (_set.Parent == null && !slot.StartsWith("menu:")) _set.Inputs.Remove(slot); Changed(); }));
        }
        if (_set.Parent != null && !below && !slot.StartsWith("menu:")) l.Add(("Same as " + _l.Find(_set.Parent)?.Name, "\uE72B", () => { _set.Inputs.Remove(slot); Changed(); }));
        Side(SlotTitle(slot), l);
    }
    static bool IsPlain(Command c) { var x = PadLayout.Copy(c); x.Do = new(); x.Name = x.Icon = null; x.IconColor = 0; return System.Text.Json.JsonSerializer.Serialize(x) == System.Text.Json.JsonSerializer.Serialize(new Command()); }

    void RemoveCommand(string slot, int at)
    {
        var own = Own(slot); if (at < own.Count) own.RemoveAt(at);
        // In a set, no commands is nothing set. In a layer it means: does nothing here.
        if (own.Count == 0 && _set.Parent == null && !slot.StartsWith("menu:")) _set.Inputs.Remove(slot);
        Changed();
    }

    // ------------------------------------------------------------------ moving around

    protected override OnScreenKeyboard? Typing => _kb;
    void Tick() => _engine.Haptic();
    int _over = -1; // on the first page: -1 Edit layout, -2 Layouts, or the part that's picked

    public override void Nav(NavKey k)
    {
        if (_listen != null) { if (k == NavKey.B) StopListening(); return; } // only the mouse and a real Esc get here
        if (AskNav(k)) return;
        if (_kb.IsOpen)
        {
            var t = _kb.Nav(k);
            if (t != null) { var d = _kbDone; _kbDone = null; _kb.Close(); d?.Invoke(t); }
            Invalidate(); return;
        }
        if (_side != null) { SideNav(k); Invalidate(); return; }
        if (Top.Id == "view") { ViewNav(k); Invalidate(); return; }
        if (Top.Id == "pick") { PickNav(k); Invalidate(); return; }
        if (Top.Id == "icon") { IconNav(k); Invalidate(); return; }
        if (Top.Id == "test") { if (k == NavKey.B) Pop(); return; }
        var p = Top; var r = p.Sel < p.Rows.Count ? p.Rows[p.Sel] : null;
        switch (k)
        {
            case NavKey.LB: case NavKey.RB: if (p.Id == "edit") { Section(_section + (k == NavKey.RB ? 1 : -1)); Tick(); } break;
            case NavKey.Up: case NavKey.Down: { int n = Kit.Step(p.Sel, k == NavKey.Down ? 1 : -1, p.Rows.Count); if (n != p.Sel) { p.Sel = n; Tick(); } if (p.Rows.Count > 0 && p.Rows[n].Gear == null) p.Gear = false; break; }
            case NavKey.Left: case NavKey.Right:
                if (r == null) break;
                if (r.Gear != null) { bool g = k == NavKey.Right; if (g != p.Gear) { p.Gear = g; Tick(); } }
                else if (r.Kind == Kind.Toggle && r.On != null) { if (r.On() != (k == NavKey.Right)) { Tick(); r.Adjust!(1); } }
                else if (r.Adjust != null) { Tick(); r.Adjust(k == NavKey.Right ? 1 : -1); }
                break;
            case NavKey.A:
                if (r == null) break;
                Tick();
                if (p.Gear && r.Gear != null) r.Gear();
                else if (r.Options is { } o) { if (o.Count == 2 && r.OptionHelp == null) r.Adjust!(1); else Side(r.Label, o.Select((x, i) => (x, "", (Action)(() => r.SetIndex!(i)))).ToList(), r.Index!(), r.OptionHelp); }
                else r.Run?.Invoke();
                break;
            case NavKey.X: if (r?.Remove != null) { Tick(); r.Remove(); } break;
            case NavKey.Y: if (p.Id == "edit" && _l.Sets.Count + _l.Layers.Count > 1) { var all = AllSets(); Side("Open", all.Select(s => ((s.Parent != null ? "Layer: " : "") + s.Name, s.Parent != null ? "\uE7C4" : "\uE8F1", (Action)(() => { _set = s; Rebuild(); }))).ToList(), all.IndexOf(_set)); } else if (p.Id == "edit") { Section(8); Tick(); } break;
            case NavKey.B: Pop(); return;
        }
        Invalidate();
    }
    List<ActionSet> AllSets() => _l.Sets.SelectMany(s => new[] { s }.Concat(_l.Layers.Where(x => x.Parent == s.Id))).ToList();

    void Section(int s) { _section = (s + Sections.Length) % Sections.Length; Top.Sel = 0; Top.Gear = false; Top.List.Reset(); Rebuild(); Invalidate(); }

    void SideNav(NavKey k)
    {
        var s = _side!;
        switch (k)
        {
            case NavKey.Up: case NavKey.Down: { int n = Kit.Step(s.Sel, k == NavKey.Down ? 1 : -1, s.Items.Count); if (n != s.Sel) { s.Sel = n; Tick(); } break; }
            case NavKey.A: Tick(); _side = null; s.Items[s.Sel].Run(); break;
            case NavKey.B: case NavKey.Left: _side = null; break;
        }
    }

    // ------------------------------------------------------------------ the first page

    /// <summary>The parts named around the drawing on the first page.</summary>
    static readonly (string Slot, bool Left)[] Callouts =
    {
        ("LT", true), ("LB", true), ("View", true), ("Dpad", true), ("LStick", true), ("LPad", true), ("Gyro", true), ("L4", true), ("L5", true),
        ("RT", false), ("RB", false), ("Menu", false), ("Y", false), ("X", false), ("B", false), ("A", false), ("RStick", false), ("RPad", false), ("R4", false), ("R5", false),
    };

    /// <summary>What a part does, in one line for the overview.</summary>
    string Does(string slot) => Does(slot, _l, s => Look(s).Commands, LookSource);
    /// <summary>The same, for a layout as it starts.</summary>
    public static string Does(string slot, PadLayout l) => Does(slot, l, s => l.Sets[0].Inputs.TryGetValue(s, out var c) ? c : new(), s => l.Sets[0].Sources.TryGetValue(s, out var x) ? x : new Source { Behavior = Behavior.None });
    static string Does(string slot, PadLayout _l, Func<string, List<Command>> look, Func<string, Source> LookSource)
    {
        string Say(Command c) => Commands.NameOf(c, _l, Ps);
        string One(string s) { var c = look(s); return c.Count == 0 ? "" : string.Join(", ", c.Select(x => (x.Press == PressKind.Regular ? "" : PressName(x.Press).ToLowerInvariant() + ": ") + Say(x))); }
        if (!Slots.Sources.Contains(slot)) return One(slot) is { Length: > 0 } t ? t : "\u2014";
        var src = LookSource(slot); string b = src.Behavior switch
        {
            Behavior.None => "", Behavior.Joystick => src.Out == StickOut.Mouse ? "Mouse" : src.Out + " stick", Behavior.Trigger => src.Analog == TriggerOut.Off ? "" : src.Analog + " trigger", Behavior.Menu => _l.MenuOf(src.Menu)?.Name ?? "",
            Behavior.Dpad or Behavior.Buttons => new[] { Slots.Up(slot), Slots.Left(slot), Slots.Down(slot), Slots.Right(slot) }.Select(One).ToArray() is var d && d.SequenceEqual(new[] { "D-pad up", "D-pad left", "D-pad down", "D-pad right" }) ? "D-pad" : d.All(x => x.EndsWith(" arrow")) ? "Arrow keys" : string.Join(d.All(x => x.Length < 9) ? " " : ", ", d.Select(x => x.Replace(" key", "").Replace(" button", "")).Where(x => x.Length > 0)),
            Behavior.Mouse or Behavior.JoystickMouse => "Mouse", var x => BehaviorName(x),
        };
        string more = One(slot is "LT" or "RT" ? slot + ".Soft" : slot is "Dpad" or "Gyro" ? "" : slot + ".Click"); if (slot is "LT" or "RT" && One(slot + ".Full") is { Length: > 0 } full) more = more.Length > 0 ? more + ", " + full : full;
        return b.Length == 0 && more.Length == 0 ? "\u2014" : b.Length == 0 ? more : more.Length == 0 ? b : more == b + " click" ? b + ", click" : b + ", " + more;
    }

    void ViewNav(NavKey k)
    {
        int left = Callouts.Count(c => c.Left), n = Callouts.Length;
        switch (k)
        {
            case NavKey.LB: case NavKey.RB: if (_for is For.Pad or For.Keys) { Turn(_for == For.Pad ? For.Keys : For.Pad); Tick(); } break;
            case NavKey.Up: _over = _over < 0 ? Games ? -4 : _over : _over == 0 ? -1 : _over == left ? -2 : _over - 1; Tick(); break;
            case NavKey.Down: _over = _over == -4 ? -1 : _over == -1 ? 0 : _over is -2 or -3 ? left : _over == left - 1 || _over == n - 1 ? _over : _over + 1; Tick(); break;
            case NavKey.Left: if (_over == -4) { if (_exe != null && Only) OnlyHere(false); Tick(); break; } _over = _over is -2 or -3 ? _over + 1 : _over >= left ? Math.Min(_over - left, left - 1) : _over; Tick(); break;
            case NavKey.Right: if (_over == -4) { if (_exe != null && !Only) OnlyHere(true); Tick(); break; } _over = _over == -1 ? -2 : _over == -2 && Games ? -3 : _over >= 0 && _over < left ? Math.Min(_over + left, n - 1) : _over; Tick(); break;
            case NavKey.A: Tick(); if (_over == -4) OnlyHere(!Only); else if (_over == -3) PushSettings(); else if (_over == -1) Edit(0); else if (_over == -2) PushLayouts(); else EditAt(Callouts[_over].Slot); break;
            case NavKey.X: PushLayouts(); break;
            case NavKey.Y: if (_l.Sets.Count + _l.Layers.Count > 1) { var all = AllSets(); Side("Show", all.Select(s => ((s.Parent != null ? "Layer: " : "") + s.Name, s.Parent != null ? "\uE7C4" : "\uE8F1", (Action)(() => _set = s))).ToList(), all.IndexOf(_set)); } break;
            case NavKey.Menu: if (Games) { Tick(); PushSettings(); } break;
            case NavKey.B: if (_leave is { } l) { _leave = null; l(); } else CloseScreen(); break;
        }
    }
    /// <summary>A game's layout, or every game's. Not the desktop's or the one for Home, which are always for everything.</summary>
    bool Games => _for is For.Pad or For.Keys;
    /// <summary>The same profile's layout for the other kind of mode.</summary>
    void Turn(For to) { if (to == _for) return; if (_save.Enabled) Commit(); Use(_p, to); Rebuild(); Invalidate(); }
    void Edit(int section) { _section = section; Push("edit", "Edit layout", SectionRows); }
    void EditAt(string slot)
    {
        Edit(slot switch { "Dpad" => 2, "LT" or "RT" => 3, "LStick" or "RStick" => 4, "LPad" or "RPad" => 5, "Gyro" => 6, _ => 1 });
        Top.Sel = Math.Max(0, Top.Rows.FindIndex(r => r.Slot == slot || r.Group == SourceName(slot) && Slots.Sources.Contains(slot)));
    }
}
