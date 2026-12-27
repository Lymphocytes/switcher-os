using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;

static class SecondControllerTests
{
    public static void One_with_stick_drift_does_not_take_over()
    {
        var c = new Config(); c.Default.Mode = Mode.Xbox;
        using var r = new Rig(c); r.Front("game"); var drifting = new FakePad { Path = "pad2" }; r.Plug(drifting);
        r.Pad.Send(default);
        foreach (short x in new short[] { 8800, 9200, 7900, 8900 }) { drifting.Send(new() { LeftX = x }); r.Pad.Send(default); }
        drifting.Send(new() { LeftX = 8800 }); r.E.PowerOffController();
        Check.Is("second controller: one with stick drift doesn't take over", r.Pad.TurnedOff && !drifting.TurnedOff);
        drifting.Send(new() { LeftX = 8800, Buttons = TritonButtons.A }); r.Pad.TurnedOff = false; r.E.PowerOffController();
        Check.Is("second controller: pressing something on it does", drifting.TurnedOff && !r.Pad.TurnedOff);
    }

    public static void One_that_was_held_all_along_does_not_take_over()
    {
        using var r = new Rig(); var other = new FakePad { Path = "pad2" }; r.Plug(other);
        r.Pad.Send(default); other.Send(new() { LeftX = 30000 }); // e.g. lying on its stick as it's plugged in
        r.Pad.Send(new() { Buttons = TritonButtons.A }); r.Pad.Send(default);
        other.Send(new() { LeftX = 30000 }); r.E.PowerOffController();
        Check.Is("second controller: one lying on its stick doesn't take over again and again", r.Pad.TurnedOff && !other.TurnedOff);
    }

    public static void The_virtual_controller_is_tried_again()
    {
        ViGEmClient.Missing = true;
        try
        {
            var c = new Config(); c.Default.Mode = Mode.Xbox;
            using var r = new Rig(c); r.Front("game");
            Check.Is("driver missing: it's said", r.E.OutputProblem != null);
            ViGEmClient.Missing = false; int made = FakeXbox.Made; r.Pick(Mode.Xbox);
            Check.Is("driver installed: picking the same mode again tries again", r.E.OutputProblem == null && FakeXbox.Made == made + 1);
            r.Pick(Mode.Xbox);
            Check.Is("when it works, picking it again leaves it alone", FakeXbox.Made == made + 1);
        }
        finally { ViGEmClient.Missing = false; }
    }
}
