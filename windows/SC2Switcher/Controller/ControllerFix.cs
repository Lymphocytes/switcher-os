using System.Text.Json;
using System.Text.RegularExpressions;

namespace SC2Switcher.Controller;

/// <summary>
/// A controller fix: a small settings file, never program code. It may only set, for one controller model:
/// which input of the controller is each button, stick and trigger ("buttons"), whether controllers are hidden from
/// Steam and games ("hideFromSteam"), and how Xbox controllers are read ("xboxReader": "driver" or "xinput").
/// Anything else, anything unknown, or anything out of range and the whole file is refused: the switcher runs as
/// administrator and doesn't trust where the file came from.
///
/// Also, for that model (generic controllers): "deadzones" (LS, RS, LT, RT: 0 to 0.4 of the travel ignored at rest)
/// and "ranges" (LX, LY, RX, RY: 0.3 to 1, how far the stick goes for full deflection).
/// <code>
/// { "format": 1, "name": "8BitDo SN30 buttons", "controller": "2DC8:6001",
///   "buttons": { "A": "b2", "B": "b1", "LX": "a48+", "LY": "a49-", "Up": "h0", "LT": "a50+@-1.00" },
///   "deadzones": { "LS": 0.12 }, "ranges": { "LX": 0.8, "LY": 0.8 },
///   "hideFromSteam": true, "xboxReader": "driver" }
/// </code>
/// A fix arrives inside a signed answer (see <see cref="SignedFix"/>) and is checked again from its raw text here.
/// Trying one keeps what it changes in fixes\undo.json, so Fix controller > Undo puts the earlier settings back.
/// </summary>
internal sealed class ControllerFix
{
    public const int MaxBytes = 8 * 1024;
    static readonly HashSet<string> TopKeys = new() { "format", "name", "controller", "buttons", "deadzones", "ranges", "hideFromSteam", "xboxReader" };
    static readonly HashSet<string> DeadzoneKeys = new() { "LS", "RS", "LT", "RT" }, RangeKeys = new() { "LX", "LY", "RX", "RY" };
    public const double MaxDeadzone = 0.4, MinRange = 0.3;
    static readonly HashSet<string> Inputs = new() { "A", "B", "X", "Y", "Up", "Down", "Left", "Right", "LB", "RB", "LT", "RT", "Back", "Start", "Home", "L3", "R3", "LX", "LY", "RX", "RY" };
    static readonly Regex Source = new(@"\A(b\d{1,3}|h[0-7]|a\d{1,5}[+-](@-?[01](\.\d{1,3})?)?)\z", RegexOptions.CultureInvariant);
    static readonly Regex Model = new(@"\A[0-9A-F]{4}:[0-9A-F]{4}\z", RegexOptions.CultureInvariant);

    public string Name = "", Controller = "", File = "", Report = "", FixText = "", Signature = "";
    public Dictionary<string, string>? Buttons;
    public Dictionary<string, double>? Deadzones, Ranges;
    public bool? HideFromSteam;
    public bool? XInput;

    public static string Folder => Path.Combine(Config.Dir, "fixes");
    static string UndoFile => Path.Combine(Folder, "undo.json");

    /// <summary>Reads and checks a fix file. Null and a reason when it isn't one we accept.</summary>
    public static ControllerFix? Load(string file, out string why)
    {
        why = "";
        try
        {
            var info = new FileInfo(file);
            if (!info.Exists || info.Length > MaxBytes) { why = "it's bigger than 8 KB"; return null; }
            var fix = FromBytes(System.IO.File.ReadAllBytes(file), out why);
            if (fix != null) fix.File = file;
            return fix;
        }
        catch (Exception e) { why = "it can't be read (" + e.GetType().Name + ")"; return null; }
    }

    /// <summary>True when some object in the JSON has the same name twice (System.Text.Json would keep the last one).</summary>
    public static bool HasRepeats(byte[] json)
    {
        var r = new Utf8JsonReader(json, new JsonReaderOptions { MaxDepth = 8 });
        var stack = new Stack<HashSet<string>>();
        while (r.Read())
        {
            switch (r.TokenType)
            {
                case JsonTokenType.StartObject: stack.Push(new HashSet<string>()); break;
                case JsonTokenType.EndObject: stack.Pop(); break;
                case JsonTokenType.PropertyName: if (!stack.Peek().Add(r.GetString()!)) return true; break;
            }
        }
        return false;
    }

    static bool Fraction(JsonElement v, double min, double max, out double d)
    {
        d = 0;
        return v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out d) && !double.IsNaN(d) && d >= min && d <= max;
    }

    /// <summary>Checks a fix from its exact text (UTF-8 JSON, 8 KB at most).</summary>
    public static ControllerFix? FromBytes(byte[] json, out string why)
    {
        why = "";
        try
        {
            if (json.Length > MaxBytes) { why = "it's bigger than 8 KB"; return null; }
            if (HasRepeats(json)) { why = "a setting is in it twice"; return null; }
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 4 });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) { why = "it isn't a settings file"; return null; }
            var fix = new ControllerFix();
            foreach (var p in root.EnumerateObject())
            {
                if (!TopKeys.Contains(p.Name)) { why = "it has a setting a fix may not change (" + p.Name + ")"; return null; }
                var v = p.Value;
                switch (p.Name)
                {
                    case "format": if (v.ValueKind != JsonValueKind.Number || v.GetInt32() != 1) { why = "it's for a different version"; return null; } break;
                    case "name": if (v.ValueKind != JsonValueKind.String || v.GetString()!.Length > 80) { why = "its name is too long"; return null; } fix.Name = Clean(v.GetString()!); break;
                    case "controller": if (v.ValueKind != JsonValueKind.String || !Model.IsMatch(v.GetString()!)) { why = "the controller model isn't valid"; return null; } fix.Controller = v.GetString()!; break;
                    case "hideFromSteam": if (v.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) { why = "hideFromSteam isn't on or off"; return null; } fix.HideFromSteam = v.GetBoolean(); break;
                    case "xboxReader":
                        var r = v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                        if (r is not ("driver" or "xinput")) { why = "xboxReader isn't driver or xinput"; return null; }
                        fix.XInput = r == "xinput"; break;
                    case "buttons":
                        if (v.ValueKind != JsonValueKind.Object) { why = "buttons isn't a list"; return null; }
                        var map = new Dictionary<string, string>();
                        foreach (var b in v.EnumerateObject())
                        {
                            if (!Inputs.Contains(b.Name)) { why = "it names an unknown button (" + Clean(b.Name) + ")"; return null; }
                            if (b.Value.ValueKind != JsonValueKind.String || !Source.IsMatch(b.Value.GetString()!)) { why = "a button setting isn't valid (" + b.Name + ")"; return null; }
                            var bs = b.Value.GetString()!;
                            if (bs[0] == 'a' && (!GenericHidPad.ParseAxis(bs, out var usage, out _, out var rest) || rest < -1 || rest > 1 || usage == 0)) { why = "a button setting is out of range (" + b.Name + ")"; return null; }
                            if (bs[0] == 'b' && (!ushort.TryParse(bs[1..], out var bu) || bu == 0 || bu > 255)) { why = "a button number is out of range (" + b.Name + ")"; return null; }
                            if (!map.TryAdd(b.Name, b.Value.GetString()!)) { why = "a button is in it twice"; return null; }
                        }
                        fix.Buttons = map; break;
                    case "deadzones":
                    case "ranges":
                        if (v.ValueKind != JsonValueKind.Object) { why = p.Name + " isn't a list"; return null; }
                        bool dz = p.Name == "deadzones";
                        var vals = new Dictionary<string, double>();
                        foreach (var b in v.EnumerateObject())
                        {
                            if (!(dz ? DeadzoneKeys : RangeKeys).Contains(b.Name)) { why = p.Name + " names an unknown stick or trigger (" + Clean(b.Name) + ")"; return null; }
                            if (!Fraction(b.Value, dz ? 0 : MinRange, dz ? MaxDeadzone : 1, out var d)) { why = p.Name + " for " + b.Name + " is out of range"; return null; }
                            vals[b.Name] = Math.Round(d, 3);
                        }
                        if (dz) fix.Deadzones = vals; else fix.Ranges = vals;
                        break;
                }
            }
            if (!root.TryGetProperty("format", out _)) { why = "it doesn't say which format it is"; return null; }
            if ((fix.Buttons != null || fix.Deadzones != null || fix.Ranges != null) && fix.Controller == "") { why = "it changes a controller but doesn't say which model"; return null; }
            if (fix.Buttons == null && fix.Deadzones == null && fix.Ranges == null && fix.HideFromSteam == null && fix.XInput == null) { why = "it doesn't change anything"; return null; }
            if (fix.Name == "") fix.Name = "Controller fix";
            return fix;
        }
        catch (Exception e) { why = "it can't be read (" + e.GetType().Name + ")"; return null; }
    }

    static string Clean(string s) => new(s.Where(c => !char.IsControl(c)).Take(80).ToArray());

    /// <summary>What it changes, in plain words.</summary>
    public string Describe()
    {
        var l = new List<string>();
        if (Buttons != null) l.Add($"sets {Buttons.Count} button{(Buttons.Count == 1 ? "" : "s")} for controller {Controller}");
        if (Deadzones != null) l.Add("dead zones " + string.Join(", ", Deadzones.Select(d => $"{d.Key} {d.Value * 100:0}%")));
        if (Ranges != null) l.Add("stick ranges " + string.Join(", ", Ranges.Select(d => $"{d.Key} {d.Value * 100:0}%")));
        if (HideFromSteam is { } h) l.Add(h ? "hides controllers from Steam and games" : "stops hiding controllers from Steam and games");
        if (XInput is { } x) l.Add(x ? "reads Xbox controllers through XInput" : "reads Xbox controllers through the Xbox driver");
        return string.Join(", ", l);
    }

    sealed class Undo
    {
        public string Name { get; set; } = "";
        public string? Controller { get; set; }
        public Dictionary<string, string>? OldButtons { get; set; }
        public bool HadButtons { get; set; }
        public bool? OldHide { get; set; }
        public bool? OldXInput { get; set; }
    }

    public static bool CanUndo => System.IO.File.Exists(UndoFile);
    public static string? UndoName { get { try { return JsonSerializer.Deserialize<Undo>(System.IO.File.ReadAllText(UndoFile))?.Name; } catch { return null; } } }

    /// <summary>Saves what it will change, then changes it. Only one fix is on at a time: an earlier one is undone first.</summary>
    public void Apply(Engine engine)
    {
        if (CanUndo) UndoLast(engine);
        var c = engine.Config;
        bool model = Buttons != null || Deadzones != null || Ranges != null;
        var u = new Undo { Name = Name, Controller = model ? Controller : null };
        if (model) { u.HadButtons = c.PadMaps.TryGetValue(Controller, out var old); u.OldButtons = old == null ? null : new(old); }
        if (HideFromSteam != null) u.OldHide = c.CutOffSteam;
        if (XInput != null) u.OldXInput = c.XboxThroughXInput;
        Directory.CreateDirectory(Folder);
        System.IO.File.WriteAllText(UndoFile, JsonSerializer.Serialize(u));
        if (model)
        {
            // The model's entry: its buttons (from the fix, else the ones set up before), then dead zones and ranges as "dz.LS", "range.LX".
            c.PadMaps.TryGetValue(Controller, out var before);
            var m = new Dictionary<string, string>();
            foreach (var (k, v) in Buttons ?? before?.Where(x => !x.Key.Contains('.')).ToDictionary(x => x.Key, x => x.Value) ?? new()) m[k] = v;
            if (before != null) foreach (var (k, v) in before.Where(x => x.Key.Contains('.'))) m[k] = v;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var (k, v) in Deadzones ?? new()) m["dz." + k] = v.ToString("0.000", inv);
            foreach (var (k, v) in Ranges ?? new()) m["range." + k] = v.ToString("0.000", inv);
            c.PadMaps = new Dictionary<string, Dictionary<string, string>>(c.PadMaps) { [Controller] = m };
        }
        c.Save();
        Program.Trace("fix controller: tried fix \"" + Name + "\": " + Describe());
        if (HideFromSteam is { } h && h != c.CutOffSteam) engine.SetCutOffSteam(h);
        if (XInput is { } x && x != c.XboxThroughXInput) engine.SetXboxThroughXInput(x);
    }

    /// <summary>Puts back what the last fix changed.</summary>
    public static string? UndoLast(Engine engine)
    {
        Undo? u;
        try { u = JsonSerializer.Deserialize<Undo>(System.IO.File.ReadAllText(UndoFile)); } catch { u = null; }
        try { System.IO.File.Delete(UndoFile); } catch { }
        if (u == null) return null;
        var c = engine.Config;
        if (u.Controller != null && Model.IsMatch(u.Controller))
        {
            var maps = new Dictionary<string, Dictionary<string, string>>(c.PadMaps);
            if (u.HadButtons && u.OldButtons != null) maps[u.Controller] = u.OldButtons; else maps.Remove(u.Controller);
            c.PadMaps = maps;
            c.Save();
        }
        if (u.OldHide is { } h && h != c.CutOffSteam) engine.SetCutOffSteam(h);
        if (u.OldXInput is { } x && x != c.XboxThroughXInput) engine.SetXboxThroughXInput(x);
        Program.Trace("fix controller: undid \"" + u.Name + "\"");
        return u.Name;
    }
}
