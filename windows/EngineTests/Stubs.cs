// The parts of Windows, the virtual pad driver and the controllers that Engine talks to, pretended.
namespace SC2Switcher
{
    /// <summary>The engine only asks it whether to stay silent after an update.</summary>
    internal static class Updater { public static bool JustUpdated => false; }
}
namespace System.Windows.Forms
{
    public enum Keys { None = 0, Back = 8, Tab = 9, Enter = 13, Escape = 27, Space = 32, Left = 37, Up = 38, Right = 39, Down = 40, A = 65, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z, D0 = 48, D1 = 49, D2, D3, D4, D5, D6, D7, D8, D9, PageUp = 33, PageDown, End, Home, Insert = 45, Delete, Capital = 20, F1 = 112, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12, LWin = 0x5B, LShiftKey = 0xA0, RShiftKey, LControlKey, RControlKey, LMenu }
}

namespace Nefarius.ViGEm.Client
{
    public class ViGEmClient
    {
        /// <summary>The driver isn't installed.</summary>
        public static bool Missing;
        public Targets.IXbox360Controller CreateXbox360Controller() => Missing ? throw new Exception("no driver") : new Targets.FakeXbox();
        public Targets.IDualShock4Controller CreateDualShock4Controller() => Missing ? throw new Exception("no driver") : new Targets.FakeDualShock();
    }
}

namespace Nefarius.ViGEm.Client.Targets
{
    using Xbox360;
    using DualShock4;

    public class Feedback : EventArgs { public byte LargeMotor, SmallMotor; }
    public interface IXbox360Controller
    {
        bool AutoSubmitReport { get; set; }
        event EventHandler<Feedback> FeedbackReceived;
        int UserIndex { get; }
        void Connect(); void Disconnect(); void SubmitReport();
        void SetButtonState(Xbox360Button b, bool v); void SetAxisValue(Xbox360Axis a, short v); void SetSliderValue(Xbox360Slider s, byte v);
    }
    public class FakeXbox : IXbox360Controller
    {
        /// <summary>The virtual pad plugged in last, and how many there have been.</summary>
        public static FakeXbox Last; public static int Made;
        public readonly HashSet<Xbox360Button> Down = new(); public readonly Dictionary<Xbox360Axis, short> Axes = new(); public bool On;
        public bool AutoSubmitReport { get; set; }
        public event EventHandler<Feedback> FeedbackReceived;
        public int UserIndex => 0;
        public void Connect() { On = true; Last = this; Made++; }
        public void Disconnect() => On = false;
        public void SubmitReport() { }
        public void SetButtonState(Xbox360Button b, bool v) { if (v) Down.Add(b); else Down.Remove(b); }
        public void SetAxisValue(Xbox360Axis a, short v) => Axes[a] = v;
        public void SetSliderValue(Xbox360Slider s, byte v) { }
        /// <summary>A game asks for rumble.</summary>
        public void Rumble(byte v) => FeedbackReceived?.Invoke(this, new() { LargeMotor = v, SmallMotor = v });
    }
    public interface IDualShock4Controller
    {
        bool AutoSubmitReport { get; set; }
        event EventHandler<Feedback> FeedbackReceived;
        void Connect(); void Disconnect(); void SubmitReport();
        void SetButtonState(DualShock4Button b, bool v); void SetButtonState(DualShock4SpecialButton b, bool v);
        void SetAxisValue(DualShock4Axis a, byte v); void SetSliderValue(DualShock4Slider s, byte v); void SetDPadDirection(DualShock4DPadDirection d);
    }
    public class FakeDualShock : IDualShock4Controller
    {
        public bool AutoSubmitReport { get; set; }
        public event EventHandler<Feedback> FeedbackReceived;
        public void Connect() { } public void Disconnect() { } public void SubmitReport() { }
        public void SetButtonState(DualShock4Button b, bool v) { } public void SetButtonState(DualShock4SpecialButton b, bool v) { }
        public void SetAxisValue(DualShock4Axis a, byte v) { } public void SetSliderValue(DualShock4Slider s, byte v) { } public void SetDPadDirection(DualShock4DPadDirection d) { }
    }
}

namespace Nefarius.ViGEm.Client.Targets.Xbox360
{
    public enum Xbox360Button { A, B, X, Y, LeftShoulder, RightShoulder, LeftThumb, RightThumb, Back, Start, Guide, Up, Down, Left, Right }
    public enum Xbox360Axis { LeftThumbX, LeftThumbY, RightThumbX, RightThumbY }
    public enum Xbox360Slider { LeftTrigger, RightTrigger }
}

namespace Nefarius.ViGEm.Client.Targets.DualShock4
{
    public enum DualShock4Button { Cross, Circle, Square, Triangle, ShoulderLeft, ShoulderRight, ThumbLeft, ThumbRight, Share, Options, TriggerLeft, TriggerRight }
    public enum DualShock4SpecialButton { Ps, Touchpad }
    public enum DualShock4Axis { LeftThumbX, LeftThumbY, RightThumbX, RightThumbY }
    public enum DualShock4Slider { LeftTrigger, RightTrigger }
    public enum DualShock4DPadDirection { Northwest, Northeast, Southwest, Southeast, North, South, West, East, None }
}

namespace SC2Switcher
{
    static class Program { public static void Trace(string s) { } }
    static class Simulator { public static bool Running; }
}

namespace SC2Switcher.Native
{
    static class Input
    {
        /// <summary>Keys and mouse buttons that are down now, and everything that was sent.</summary>
        public static readonly HashSet<string> Held = new(); public static readonly List<string> Log = new();
        static void Set(string k, bool down) { lock (Held) { if (down) Held.Add(k); else Held.Remove(k); Log.Add(k + (down ? " down" : " up")); } }
        public static void Key(ushort vk, bool down) => Set(((System.Windows.Forms.Keys)vk).ToString(), down);
        public static void MouseButton(int b, bool down) => Set("mouse" + b, down);
        public static (double X, double Y) At; public static void MouseTo(double x, double y) => At = (x, y); public static (double X, double Y) MouseAt() => At; public static bool Pointer = true; public static bool PointerShows() => Pointer;
        public static int Moves; public static void MouseMove(int x, int y) { if (x != 0 || y != 0) Moves++; }
        public static void Wheel(int a, bool horizontal = false) { }
    }
    static class Win
    {
        /// <summary>The program in front ("ours" is the switcher itself), and whether it fills the screen.</summary>
        public static string Front = "explorer"; public static bool Full;
        public static IntPtr GetForegroundWindow() => Front.GetHashCode() | 1;
        public static uint GetWindowThreadProcessId(IntPtr h, out uint pid) { pid = Front == "ours" ? (uint)Environment.ProcessId : 99999999; return 1; }
        public static bool ForegroundIsFullscreen() => Full;
        public static string ForegroundProcessName() => Front == "ours" ? Path.GetFileNameWithoutExtension(Environment.ProcessPath) : Front;
    }
    static class KeyboardNav { public static event Action RealMouseMoved; }
    static class PointerHider { public static void Hide() { } public static void Show() { } }
    class DeviceNews : IDisposable { public static DeviceNews Watch(Action a) => new(); public void Dispose() { } }
    static class Hid
    {
        public class Info { public string Path = ""; }
        public static List<Info> Enumerate(Func<ushort, ushort, bool> f) => new();
    }
}

namespace SC2Switcher.Controller
{
    internal interface IPad : IDisposable
    {
        string Path { get; } string Kind { get; } string Connection { get; } bool WirelessConnected { get; } DateTime LastStateUtc { get; } int Battery { get; } bool Charging { get; } bool LizardSuppressed { get; set; }
        event Action<IPad, TritonState> StateReceived; event Action<IPad> Lost;
        void Start(); void RestoreLizard(); bool PowerOff(); void Rumble(ushort l, ushort r); void Tick(byte side = 1, ushort onUs = 1500); Task PlayStartupChimeAsync(string v = null);
    }
    class FakePad : IPad
    {
        public string Path { get; set; } = "pad"; public string Kind => "Fake"; public string Connection => ""; public bool WirelessConnected { get; set; } = true;
        public DateTime LastStateUtc { get; set; } = DateTime.UtcNow; public int Battery => 1; public bool Charging => false; public bool LizardSuppressed { get; set; }
        public event Action<IPad, TritonState> StateReceived; public event Action<IPad> Lost;
        /// <summary>The rumble it was told last.</summary>
        public ushort Rumbling;
        public void Send(TritonState s) { LastStateUtc = DateTime.UtcNow; StateReceived(this, s); }
        public void Unplug() => Lost(this);
        public void Start() { } public void RestoreLizard() { } public bool TurnedOff; public bool PowerOff() => TurnedOff = true; public void Rumble(ushort l, ushort r) => Rumbling = l;
        public int Ticks; public void Tick(byte side = 1, ushort onUs = 1500) => Ticks++; public Task PlayStartupChimeAsync(string v = null) => Task.CompletedTask; public void Dispose() { }
    }
    class TritonDevice : FakePad { public bool IsPuck; public TritonDevice(Hid.Info i) { } public static bool IsSteamController(ushort a, ushort b) => true; public static bool IsCandidate(Hid.Info i) => true; }
    class SonyPad : FakePad { public string Light; public void SetLight(byte r, byte g, byte b) => Light = $"{r:x2}{g:x2}{b:x2}"; }
    class SwitchProPad : FakePad { }
    class XusbPad : FakePad { }
    class XInputPad : FakePad { }
    class GenericHidPad : FakePad { public static Func<string, Dictionary<string, string>> MapFor; public string ModelKey = ""; public static bool ParseAxis(string s, out ushort u, out int sign, out double rest) { u = 48; sign = 1; rest = 0; return true; } }
    class XInputPads : IDisposable { public static volatile int OwnSlot; public static volatile bool VirtualActive; public static long CreatingUntil; public XInputPads(Action<IPad> a) { } public void Dispose() { } }
    class XusbPads : IDisposable { public static Action<IPad> Add; public static int Unreadable, Readable; public static string LastError; public XusbPads(Action<IPad> a) { Add = a; } public void Dispose() { } }
    static class GameInputShare { public static void Start() { } public static void Stop() { } }
    static class Pads { public static bool HideXInputUsbNode; public static List<string> LastXInputUsbIds = new(); public static List<string> HideIds() => new(); public static List<IPad> OpenNew(Func<string, bool> f) => new(); }
    public class SteamCutoff
    {
        public SteamCutoff(Config c) { }
        public string Problem; public bool Available => false; public bool IsHiding => false;
        public List<string> Hide(List<string> l) => new(); public void Unhide() { } public void UnhideSome(IEnumerable<string> l) { }
        public static void RestartDevices(IEnumerable<string> l) { } public static string InstanceIdFromPath(string s) => s;
    }
}

namespace SC2Switcher.UI
{
    public enum KeyboardKind { TouchKeyboard, ClassicOnScreenKeyboard, Controller }
    interface IRawKeys { }
    interface IHome { }
    static class Kit { public static bool Keys, Mouse; }
    static class UiSound { public static void ForKey(NavKey k) { } }
}

namespace SC2Switcher.Shell
{
    static class Wallpaper { public const string FromTheme = "t"; }
    static class BraveMode { public static bool IsBrowser(string exe) => false; }
    static class Capture { public static void ToggleRecording(Config c) { } }
}
