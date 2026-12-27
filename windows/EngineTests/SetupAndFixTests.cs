using System.Text;

static class SetupAndFixTests
{
    const string Model = "2DC8:6001";
    static string Of(string k, Rig r, string model = Model) => r.E.Config.PadMaps.TryGetValue(model, out var m) && m.TryGetValue(k, out var v) ? v : "-";
    static ControllerFix Fix(string what) => ControllerFix.FromBytes(Encoding.UTF8.GetBytes("{\"format\":1,\"controller\":\"" + Model + "\"," + what + "}"), out var why) ?? throw new Exception(why);
    static Rig Start()
    {
        ControllerFix.Folder = Path.Combine(Path.GetTempPath(), "fixtest-" + Guid.NewGuid());
        return new Rig(new Config { PadMaps = new() { [Model] = new() { ["A"] = "b1" } } });
    }

    public static void Setting_up_again_keeps_the_dead_zones()
    {
        var m = SetupInput.Saved(new() { ["A"] = "b2" }, new() { ["A"] = "b1", ["B"] = "b3", ["dz.LS"] = "0.120", ["range.LX"] = "0.800" });
        Check.Is("setup: the new buttons are saved, old ones are gone", m["A"] == "b2" && !m.ContainsKey("B"));
        Check.Is("setup: dead zones and ranges from a fix stay", m.GetValueOrDefault("dz.LS") == "0.120" && m.GetValueOrDefault("range.LX") == "0.800");
        Check.Is("setup: the first time there's nothing to keep", SetupInput.Saved(new() { ["A"] = "b2" }, null).Count == 1);
    }

    public static void An_analog_trigger_is_saved_as_one()
    {
        var s = new SetupInput();
        Check.Is("trigger: its button alone isn't enough yet", s.Take("LT", "b7", null, 1000) == null);
        Check.Is("trigger: the travel comes after it and is what's saved", s.Take("LT", "b7", "a50+", 1100) == "a50+");
        s = new SetupInput(); s.Take("LT", "b7", null, 1000);
        Check.Is("trigger: one that's only a button is saved when it's let go", s.Take("LT", null, null, 1100) == "b7");
        s = new SetupInput(); s.Take("RT", "b8", null, 1000);
        Check.Is("trigger: or after a moment", s.Take("RT", "b8", null, 1800) == "b8");
        Check.Is("buttons are taken at once", new SetupInput().Take("A", "b1", null, 1000) == "b1");
    }

    public static void Turning_down_a_fix_leaves_the_kept_one()
    {
        using var r = Start();
        Fix("\"deadzones\":{\"LS\":0.12}").Apply(r.E); ControllerFix.Keep();
        Fix("\"buttons\":{\"A\":\"b9\"}").Apply(r.E);
        Check.Is("fixes: the new one is on, alone", Of("A", r) == "b9" && Of("dz.LS", r) == "-");
        ControllerFix.UndoLast(r.E);
        Check.Is("fixes: turned down, the kept one is back", Of("A", r) == "b1" && Of("dz.LS", r) == "0.120");
        Check.Is("fixes: and can still be undone", ControllerFix.CanUndo);
        ControllerFix.UndoLast(r.E);
        Check.Is("fixes: undone, everything is as before both", Of("A", r) == "b1" && Of("dz.LS", r) == "-" && !ControllerFix.CanUndo);
    }

    public static void Closing_during_a_trial_puts_it_back()
    {
        using var r = Start();
        Fix("\"deadzones\":{\"LS\":0.12}").Apply(r.E); ControllerFix.Keep(); ControllerFix.EndLeftTrial(r.E);
        Check.Is("trial: a kept fix stays at the next start", Of("dz.LS", r) == "0.120");
        Fix("\"buttons\":{\"A\":\"b9\"}").Apply(r.E); ControllerFix.EndLeftTrial(r.E);
        Check.Is("trial: one that wasn't kept goes back at the next start", Of("A", r) == "b1" && Of("dz.LS", r) == "0.120");
    }

    public static void Undo_leaves_a_newer_button_setup()
    {
        using var r = Start();
        Fix("\"deadzones\":{\"LS\":0.12}").Apply(r.E); ControllerFix.Keep();
        var map = SetupInput.Saved(new() { ["A"] = "b5" }, r.E.Config.PadMaps[Model]);
        r.E.Config.PadMaps = new() { [Model] = map }; ControllerFix.ButtonsSetUp(Model, map);
        ControllerFix.UndoLast(r.E);
        Check.Is("undo: the fix is gone, the buttons set up since stay", Of("A", r) == "b5" && Of("dz.LS", r) == "-");
    }
}
