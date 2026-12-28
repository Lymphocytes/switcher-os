namespace SC2Switcher.Mapping;

/// <summary>Everything a button can be told to do, in the groups the picker shows, with its name.</summary>
public static class Commands
{
    public static readonly string[] Pad = Enum.GetValues<PadButton>().Where(b => b != PadButton.None).Select(b => "Pad:" + b).ToArray();
    public static readonly string[] Sticks = { "Stick:LeftUp", "Stick:LeftDown", "Stick:LeftLeft", "Stick:LeftRight", "Stick:RightUp", "Stick:RightDown", "Stick:RightLeft", "Stick:RightRight" };
    public static readonly string[] Mouse = { "Key:MouseLeft", "Key:MouseRight", "Key:MouseMiddle", "Key:MouseBack", "Key:MouseForward", "Key:WheelUp", "Key:WheelDown" };
    /// <summary>The switcher's own, and the PC's. Screenshot and the two after it press AMD Software's shortcuts.</summary>
    public static readonly string[] System = { "Do:Menu", "Do:Home", "Do:Modes", "Do:Keyboard", "Do:Screenshot", "Do:Replay", "Do:SaveReplay", "Do:Record", "Do:Magnifier", "Do:Recenter", "Do:PadOff",
        "Do:CloseGame", "Do:BrightDown", "Do:BrightUp", "Do:Sleep", "Do:Restart", "Do:ShutDown" };
    /// <summary>Colours for the light of a controller that has one.</summary>
    public static readonly (string What, string Name)[] Lights =
    {
        ("Light:002850", "Light: blue"), ("Light:500000", "Light: red"), ("Light:004000", "Light: green"), ("Light:504000", "Light: yellow"), ("Light:380050", "Light: purple"), ("Light:404040", "Light: white"), ("Light:000000", "Light: off"),
    };
    /// <summary>Windows' screen reader, through its own shortcuts. Headings and landmarks only work in its scan mode.</summary>
    public static readonly (string What, string Name)[] Reader =
    {
        ("Key:Combo:LWin+LControlKey+Enter", "Narrator on or off"), ("Key:Combo:Capital+Space", "Narrator: scan mode"), ("Key:LControlKey", "Narrator: stop talking"),
        ("Key:Combo:Capital+Left", "Narrator: previous item"), ("Key:Combo:Capital+Right", "Narrator: next item"), ("Key:Combo:LControlKey+Capital+Left", "Narrator: previous word"), ("Key:Combo:LControlKey+Capital+Right", "Narrator: next word"),
        ("Key:Combo:LShiftKey+H", "Narrator: previous heading"), ("Key:H", "Narrator: next heading"), ("Key:Combo:LShiftKey+D", "Narrator: previous landmark"), ("Key:D", "Narrator: next landmark"),
    };
    /// <summary>For games that turn with the mouse, once the dots for a full turn are set. What comes after the comma is how long it takes, in milliseconds.</summary>
    public static readonly string[] Camera = { "Turn:360,1000", "Turn:180,150", "Turn:90,100", "Turn:-90,100", "Turn:45,80", "Turn:-45,80", "Face:LStick,100", "Face:RStick,100", "Face:Dpad,100", "Horizon:50,90" };

    /// <summary>The keyboard as rows of keys: name on the key, command, width in keys.</summary>
    public static readonly (string Label, string Key, float W)[][] Keyboard =
    {
        new[] { K("Esc", "Escape"), K("F1"), K("F2"), K("F3"), K("F4"), K("F5"), K("F6"), K("F7"), K("F8"), K("F9"), K("F10"), K("F11"), K("F12"), K("PrtSc", "PrintScreen"), K("Pause", "Pause") },
        new[] { K("`", "Oemtilde"), K("1", "D1"), K("2", "D2"), K("3", "D3"), K("4", "D4"), K("5", "D5"), K("6", "D6"), K("7", "D7"), K("8", "D8"), K("9", "D9"), K("0", "D0"), K("-", "OemMinus"), K("=", "Oemplus"), K("Backspace", "Back", 2) },
        new[] { K("Tab", "Tab", 1.5f), K("Q"), K("W"), K("E"), K("R"), K("T"), K("Y"), K("U"), K("I"), K("O"), K("P"), K("[", "OemOpenBrackets"), K("]", "Oem6"), K("\\", "Oem5", 1.5f) },
        new[] { K("Caps", "Capital", 1.75f), K("A"), K("S"), K("D"), K("F"), K("G"), K("H"), K("J"), K("K"), K("L"), K(";", "Oem1"), K("'", "Oem7"), K("Enter", "Enter", 2.25f) },
        new[] { K("Shift", "LShiftKey", 2.25f), K("Z"), K("X"), K("C"), K("V"), K("B"), K("N"), K("M"), K(",", "Oemcomma"), K(".", "OemPeriod"), K("/", "OemQuestion"), K("Right Shift", "RShiftKey", 2.75f) },
        new[] { K("Ctrl", "LControlKey", 1.5f), K("Win", "LWin", 1.25f), K("Alt", "LMenu", 1.25f), K("Space", "Space", 6), K("Right Alt", "RMenu", 1.75f), K("Right Ctrl", "RControlKey", 1.75f), K("Menu", "Apps", 1.5f) },
        new[] { K("Up"), K("Down"), K("Left"), K("Right"), K("Ins", "Insert"), K("Del", "Delete"), K("Home"), K("End"), K("PgUp", "PageUp"), K("PgDn", "PageDown"), K("Num Lk", "NumLock", 1.6f), K("Vol -", "VolumeDown", 1.1f), K("Vol +", "VolumeUp", 1.1f), K("Mute", "VolumeMute", 1.2f) },
        new[] { K("Num 0", "NumPad0"), K("Num 1", "NumPad1"), K("Num 2", "NumPad2"), K("Num 3", "NumPad3"), K("Num 4", "NumPad4"), K("Num 5", "NumPad5"), K("Num 6", "NumPad6"), K("Num 7", "NumPad7"), K("Num 8", "NumPad8"), K("Num 9", "NumPad9"), K("Num +", "Add"), K("Num -", "Subtract"), K("Num *", "Multiply"), K("Num /", "Divide"), K("Num .", "Decimal") },
    };
    static (string, string, float) K(string label, string? key = null, float w = 1) => (label, "Key:" + (key ?? label), w);

    static readonly Dictionary<string, string> _keys = Keyboard.SelectMany(r => r).GroupBy(k => k.Key).ToDictionary(g => g.Key, g => g.First().Label);

    /// <summary>What a command is called. ps: the PlayStation words for the buttons.</summary>
    public static string NameOf(string what, PadLayout? layout = null, bool ps = false)
    {
        int at = what.IndexOf(':');
        if (at < 0) return what;
        string kind = what[..at], v = what[(at + 1)..];
        string Set() => layout?.Find(v)?.Name ?? "a set that's gone";
        switch (kind)
        {
            case "Pad":
                return v switch
                {
                    "A" => ps ? "Cross" : "A button", "B" => ps ? "Circle" : "B button", "X" => ps ? "Square" : "X button", "Y" => ps ? "Triangle" : "Y button",
                    "LB" => ps ? "L1" : "Left bumper", "RB" => ps ? "R1" : "Right bumper", "LT" => ps ? "L2" : "Left trigger", "RT" => ps ? "R2" : "Right trigger",
                    "L3" => "Left stick click", "R3" => "Right stick click", "Back" => ps ? "Create" : "View", "Start" => ps ? "Options" : "Menu", "Guide" => ps ? "PS button" : "Xbox button",
                    "DpadUp" => "D-pad up", "DpadDown" => "D-pad down", "DpadLeft" => "D-pad left", "DpadRight" => "D-pad right", "Touchpad" => "PlayStation touchpad click", _ => v,
                };
            case "Stick": return (v.StartsWith("Left") ? "Left stick " + v[4..] : "Right stick " + v[5..]).ToLowerInvariant() is var s ? char.ToUpperInvariant(s[0]) + s[1..] : v;
            case "Key":
                if (v.StartsWith("Combo:")) return Array.Find(Reader, r => r.What == what).Name ?? string.Join(" + ", v[6..].Split('+').Select(k => NameOf("Key:" + k)));
                return v switch
                {
                    "MouseLeft" => "Left click", "MouseRight" => "Right click", "MouseMiddle" => "Middle click", "MouseBack" => "Mouse back", "MouseForward" => "Mouse forward",
                    "WheelUp" => "Scroll up", "WheelDown" => "Scroll down",
                    "Up" => "Up arrow", "Down" => "Down arrow", "Left" => "Left arrow", "Right" => "Right arrow", "Home" => "Home key", "Apps" => "Menu key", "LWin" => "Windows key",
                    _ when _keys.TryGetValue(what, out var n) => n.Length == 1 && char.IsLetter(n[0]) ? n + " key" : n, _ => v,
                };
            case "Set": return v switch { "Next" => "Next action set", "Prev" => "Previous action set", _ => "Change to " + Set() };
            case "LayerHold": return "Hold layer " + Set();
            case "LayerAdd": return "Add layer " + Set();
            case "LayerRemove": return "Remove layer " + Set();
            case "MouseTo": { var n = Numbers(v); return n.Length >= 2 ? $"Mouse to {n[0]:0.#} %, {n[1]:0.#} %" : "Move the mouse"; }
            case "MouseBy": { var n = Numbers(v); return n.Length >= 2 ? $"Mouse by {n[0]:0}, {n[1]:0}" : "Move the mouse"; }
            case "Turn": { var n = Numbers(v); return n.Length < 1 ? "Turn the camera" : $"Turn the camera {Math.Abs(n[0]):0.#}\u00b0 " + (n[0] < 0 ? "left" : "right"); }
            case "Face": return "Turn the camera to where the " + (v.StartsWith("Dpad") ? "D-pad" : v.StartsWith("L") ? "left stick" : "right stick") + " points";
            case "Horizon": return "Level the camera";
            case "Light": return Lights.FirstOrDefault(l => l.What == what).Name ?? "Light: #" + v;
            case "Do":
                return v switch
                {
                    "Menu" => "Open the controller menu", "Modes" => "Controller mode pop-up", "Keyboard" => "On-screen keyboard", "Screenshot" => "Take a screenshot", "Replay" => "Instant Replay menu", "SaveReplay" => "Save instant replay",
                    "Record" => "Start or stop recording", "Magnifier" => "Turn magnifier on or off", "Recenter" => "Center the gyro", "PadOff" => "Turn controller off",
                    "Home" => "Home screen", "CloseGame" => "Close the game", "BrightDown" => "Screen darker", "BrightUp" => "Screen brighter", "Sleep" => "PC to sleep", "Restart" => "Restart the PC", "ShutDown" => "Shut the PC down", _ => v,
                };
            default: return what;
        }
    }

    /// <summary>The numbers after a command: "50,50,1".</summary>
    public static double[] Numbers(string v) => v.Split(',').Select(x => double.TryParse(x, global::System.Globalization.NumberStyles.Float, global::System.Globalization.CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? d : double.NaN).Where(d => !double.IsNaN(d)).ToArray();

    public static string NameOf(Command c, PadLayout? l, bool ps = false) => !string.IsNullOrEmpty(c.Name) ? c.Name! : c.Do.Count == 0 ? "Nothing" : string.Join(c.Cycle ? ", then " : " + ", c.Do.Select(d => NameOf(d, l, ps)));
}
