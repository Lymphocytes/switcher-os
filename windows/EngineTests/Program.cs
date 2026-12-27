// Every public static void method of a class named ...Tests is a test: it calls Check.Is. "dotnet run Name" runs only the ones with Name in them.
using System.Reflection;

Config.ReadOnly = true;
var only = args.FirstOrDefault();
foreach (var t in Assembly.GetExecutingAssembly().GetTypes().Where(t => t.Name.EndsWith("Tests")).OrderBy(t => t.Name))
    foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
        if (only == null || (t.Name + "." + m.Name).Contains(only, StringComparison.OrdinalIgnoreCase))
            try { m.Invoke(null, null); } catch (Exception e) { Check.Is(m.Name + " ran: " + (e.InnerException ?? e).Message, false); }
Console.WriteLine(Check.Failed == 0 ? "all passed" : Check.Failed + " failed");
Environment.Exit(Check.Failed == 0 ? 0 : 1);

static class Check
{
    public static int Failed;
    public static void Is(string what, bool ok) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + what); if (!ok) Failed++; }
}

/// <summary>An engine with one pretend controller, on a pretend Windows.</summary>
sealed class Rig : IDisposable
{
    public readonly Engine E;
    public readonly FakePad Pad = new() { Path = "pad1" };

    public Rig(Config c = null)
    {
        Win.Front = "explorer"; Win.Full = false; Input.Held.Clear(); Input.Log.Clear();
        E = new Engine(c ?? new Config(), new Here()); E.Start(); Settle();
        Plug(Pad); Pad.Send(default);
    }

    public void Plug(FakePad p) => XusbPads.Add(p);
    /// <summary>Brings a program to the front, as the once-a-second look would see it.</summary>
    public void Front(string exe, bool full = false) { Win.Front = exe; Win.Full = full; E.CheckForeground(); Settle(); }
    public void Pick(Mode m) { E.SetMode(m); Settle(); }
    public void Press(TritonButtons b, int ms = 30) { Pad.Send(new() { Buttons = b }); Thread.Sleep(ms); Pad.Send(default); }
    /// <summary>Mode changes happen on another thread.</summary>
    public static void Settle(int ms = 120) => Thread.Sleep(ms);
    public void Dispose() => E.Dispose();

    sealed class Here : SynchronizationContext { public override void Post(SendOrPostCallback d, object s) => d(s); }
}

/// <summary>A pop-up that has the controller and notes what it gets.</summary>
sealed class FakePopup : INavigable, IOverlayNav
{
    public readonly List<NavKey> Got = new();
    public bool NavOpen => true;
    public void Nav(NavKey k) => Got.Add(k);
}
