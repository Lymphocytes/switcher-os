#pragma warning disable CS0618
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.DualShock4;
using Nefarius.ViGEm.Client.Targets.Xbox360;
using SC2Switcher.Controller;
using SC2Switcher.Native;

namespace SC2Switcher.Output;

public interface IOutput : IDisposable
{
    void Update(in TritonState s, Profile p, Processor proc, double dt, bool guideHeld);
    void Neutral();
    /// <summary>What a controller layout worked out, as it is.</summary>
    void Send(in GamepadFrame f);
    /// <summary>Raised with (low, high) motor speeds 0..255 when the game asks for rumble.</summary>
    event Action<byte, byte>? Rumble;
}

internal static class ViGEm
{
    static ViGEmClient? _client;
    public static ViGEmClient Client => _client ??= new ViGEmClient();
}

/// <summary>Shared mouse/scroll output used by every mode (trackpad mouse, gyro-to-mouse).</summary>
internal static class Pointer
{
    public static void Send(int dx, int dy, int scroll)
    {
        Input.MouseMove(dx, dy);
        if (scroll != 0) Input.Wheel(scroll);
    }
}

public sealed class XboxOutput : IOutput
{
    readonly IXbox360Controller _pad;
    public event Action<byte, byte>? Rumble;

    public XboxOutput()
    {
        _pad = ViGEm.Client.CreateXbox360Controller();
        _pad.AutoSubmitReport = false;
        _pad.FeedbackReceived += (_, e) => Rumble?.Invoke(e.LargeMotor, e.SmallMotor);
        // Our own virtual pad shows up in XInput too; the slot is skipped so it isn't read back as input.
        Controller.XInputPads.OwnSlot = -1;
        Controller.XInputPads.VirtualActive = true;
        Controller.XInputPads.CreatingUntil = Environment.TickCount64 + 3000;
        _pad.Connect();
        // XInput gives the virtual pad a slot once Windows has set it up, which on a new PC (first-time driver setup)
        // can take many seconds. Until then new XInput pads aren't taken on, so ours can't be mistaken for a real one.
        var pad = _pad;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            long until = Environment.TickCount64 + 30000;
            while (!_disposed && Environment.TickCount64 < until)
            {
                Controller.XInputPads.CreatingUntil = Environment.TickCount64 + 1500;
                try { Controller.XInputPads.OwnSlot = pad.UserIndex; Program.Trace("virtual Xbox pad is XInput slot " + Controller.XInputPads.OwnSlot); return; }
                catch { Thread.Sleep(100); }
            }
            if (!_disposed) Program.Trace("virtual Xbox pad: XInput slot unknown; slots that look like it are skipped");
        });
    }
    volatile bool _disposed;

    public void Update(in TritonState s, Profile p, Processor proc, double dt, bool guideHeld)
    {
        proc.PadClicksAsMouse = true;
        proc.RightPadMouse = p.TrackpadMouseInXbox;
        var f = proc.BuildGamepad(s, p, dt, guideHeld, out int mdx, out int mdy, out int scroll);
        Pointer.Send(mdx, mdy, scroll);
        Submit(f);
    }

    public void Send(in GamepadFrame f) => Submit(f);

    void Submit(GamepadFrame f)
    {
        bool B(PadButton b) => f.Buttons.Contains(b);
        _pad.SetButtonState(Xbox360Button.A, B(PadButton.A));
        _pad.SetButtonState(Xbox360Button.B, B(PadButton.B));
        _pad.SetButtonState(Xbox360Button.X, B(PadButton.X));
        _pad.SetButtonState(Xbox360Button.Y, B(PadButton.Y));
        _pad.SetButtonState(Xbox360Button.LeftShoulder, B(PadButton.LB));
        _pad.SetButtonState(Xbox360Button.RightShoulder, B(PadButton.RB));
        _pad.SetButtonState(Xbox360Button.LeftThumb, B(PadButton.L3));
        _pad.SetButtonState(Xbox360Button.RightThumb, B(PadButton.R3));
        _pad.SetButtonState(Xbox360Button.Back, B(PadButton.Back) || B(PadButton.Touchpad));
        _pad.SetButtonState(Xbox360Button.Start, B(PadButton.Start));
        _pad.SetButtonState(Xbox360Button.Guide, B(PadButton.Guide));
        _pad.SetButtonState(Xbox360Button.Up, B(PadButton.DpadUp));
        _pad.SetButtonState(Xbox360Button.Down, B(PadButton.DpadDown));
        _pad.SetButtonState(Xbox360Button.Left, B(PadButton.DpadLeft));
        _pad.SetButtonState(Xbox360Button.Right, B(PadButton.DpadRight));
        _pad.SetAxisValue(Xbox360Axis.LeftThumbX, ToShort(f.LX));
        _pad.SetAxisValue(Xbox360Axis.LeftThumbY, ToShort(f.LY));
        _pad.SetAxisValue(Xbox360Axis.RightThumbX, ToShort(f.RX));
        _pad.SetAxisValue(Xbox360Axis.RightThumbY, ToShort(f.RY));
        // A remapped button can also pull a trigger fully.
        _pad.SetSliderValue(Xbox360Slider.LeftTrigger, B(PadButton.LT) && f.LT < 0.5f ? (byte)255 : (byte)(f.LT * 255));
        _pad.SetSliderValue(Xbox360Slider.RightTrigger, B(PadButton.RT) && f.RT < 0.5f ? (byte)255 : (byte)(f.RT * 255));
        _pad.SubmitReport();
    }

    static short ToShort(float v) => (short)Math.Clamp(v * 32767f, -32768f, 32767f);
    public void Neutral() => Submit(GamepadFrame.Neutral());

    /// <summary>A controller straight through, without profile settings: for the extra players of "Multiple controllers".</summary>
    public void Direct(in TritonState s)
    {
        var held = s.Buttons;
        bool B(TritonButtons b) => (held & b) != 0;
        _pad.SetButtonState(Xbox360Button.A, B(TritonButtons.A));
        _pad.SetButtonState(Xbox360Button.B, B(TritonButtons.B));
        _pad.SetButtonState(Xbox360Button.X, B(TritonButtons.X));
        _pad.SetButtonState(Xbox360Button.Y, B(TritonButtons.Y));
        _pad.SetButtonState(Xbox360Button.LeftShoulder, B(TritonButtons.LB));
        _pad.SetButtonState(Xbox360Button.RightShoulder, B(TritonButtons.RB));
        _pad.SetButtonState(Xbox360Button.LeftThumb, B(TritonButtons.L3));
        _pad.SetButtonState(Xbox360Button.RightThumb, B(TritonButtons.R3));
        _pad.SetButtonState(Xbox360Button.Back, B(TritonButtons.Back));
        _pad.SetButtonState(Xbox360Button.Start, B(TritonButtons.Start));
        _pad.SetButtonState(Xbox360Button.Guide, B(TritonButtons.Steam));
        _pad.SetButtonState(Xbox360Button.Up, B(TritonButtons.DpadUp));
        _pad.SetButtonState(Xbox360Button.Down, B(TritonButtons.DpadDown));
        _pad.SetButtonState(Xbox360Button.Left, B(TritonButtons.DpadLeft));
        _pad.SetButtonState(Xbox360Button.Right, B(TritonButtons.DpadRight));
        _pad.SetAxisValue(Xbox360Axis.LeftThumbX, s.LeftX);
        _pad.SetAxisValue(Xbox360Axis.LeftThumbY, s.LeftY);
        _pad.SetAxisValue(Xbox360Axis.RightThumbX, s.RightX);
        _pad.SetAxisValue(Xbox360Axis.RightThumbY, s.RightY);
        _pad.SetSliderValue(Xbox360Slider.LeftTrigger, (byte)Math.Clamp(s.LeftTrigger / 128, 0, 255));
        _pad.SetSliderValue(Xbox360Slider.RightTrigger, (byte)Math.Clamp(s.RightTrigger / 128, 0, 255));
        _pad.SubmitReport();
    }
    public void Dispose()
    {
        Controller.XInputPads.CreatingUntil = Environment.TickCount64 + 2000;   // the slot empties a moment later
        _disposed = true;
        try { _pad.Disconnect(); } catch { }
        Controller.XInputPads.OwnSlot = -1;
        Controller.XInputPads.VirtualActive = false;
    }
}

public sealed class PlayStationOutput : IOutput
{
    readonly IDualShock4Controller _pad;
    public event Action<byte, byte>? Rumble;

    public PlayStationOutput()
    {
        _pad = ViGEm.Client.CreateDualShock4Controller();
        _pad.AutoSubmitReport = false;
        _pad.FeedbackReceived += (_, e) => Rumble?.Invoke(e.LargeMotor, e.SmallMotor);
        _pad.Connect();
    }

    public void Update(in TritonState s, Profile p, Processor proc, double dt, bool guideHeld)
    {
        proc.PadClicksAsMouse = true;
        proc.RightPadMouse = true;
        var f = proc.BuildGamepad(s, p, dt, guideHeld, out int mdx, out int mdy, out int scroll);
        Pointer.Send(mdx, mdy, scroll);
        Submit(f);
    }

    public void Send(in GamepadFrame f) => Submit(f);

    void Submit(GamepadFrame f)
    {
        bool B(PadButton b) => f.Buttons.Contains(b);
        _pad.SetButtonState(DualShock4Button.Cross, B(PadButton.A));
        _pad.SetButtonState(DualShock4Button.Circle, B(PadButton.B));
        _pad.SetButtonState(DualShock4Button.Square, B(PadButton.X));
        _pad.SetButtonState(DualShock4Button.Triangle, B(PadButton.Y));
        _pad.SetButtonState(DualShock4Button.ShoulderLeft, B(PadButton.LB));
        _pad.SetButtonState(DualShock4Button.ShoulderRight, B(PadButton.RB));
        _pad.SetButtonState(DualShock4Button.ThumbLeft, B(PadButton.L3));
        _pad.SetButtonState(DualShock4Button.ThumbRight, B(PadButton.R3));
        _pad.SetButtonState(DualShock4Button.Share, B(PadButton.Back));
        _pad.SetButtonState(DualShock4Button.Options, B(PadButton.Start));
        _pad.SetButtonState(DualShock4SpecialButton.Ps, B(PadButton.Guide));
        _pad.SetButtonState(DualShock4SpecialButton.Touchpad, B(PadButton.Touchpad));

        byte lt = B(PadButton.LT) && f.LT < 0.5f ? (byte)255 : (byte)(f.LT * 255);
        byte rt = B(PadButton.RT) && f.RT < 0.5f ? (byte)255 : (byte)(f.RT * 255);
        _pad.SetSliderValue(DualShock4Slider.LeftTrigger, lt);
        _pad.SetSliderValue(DualShock4Slider.RightTrigger, rt);
        _pad.SetButtonState(DualShock4Button.TriggerLeft, lt > 10);
        _pad.SetButtonState(DualShock4Button.TriggerRight, rt > 10);

        bool u = B(PadButton.DpadUp), d = B(PadButton.DpadDown), l = B(PadButton.DpadLeft), r = B(PadButton.DpadRight);
        var dir = (u, d, l, r) switch
        {
            (true, _, true, _) => DualShock4DPadDirection.Northwest,
            (true, _, _, true) => DualShock4DPadDirection.Northeast,
            (_, true, true, _) => DualShock4DPadDirection.Southwest,
            (_, true, _, true) => DualShock4DPadDirection.Southeast,
            (true, _, _, _) => DualShock4DPadDirection.North,
            (_, true, _, _) => DualShock4DPadDirection.South,
            (_, _, true, _) => DualShock4DPadDirection.West,
            (_, _, _, true) => DualShock4DPadDirection.East,
            _ => DualShock4DPadDirection.None,
        };
        _pad.SetDPadDirection(dir);

        _pad.SetAxisValue(DualShock4Axis.LeftThumbX, ToByte(f.LX));
        _pad.SetAxisValue(DualShock4Axis.LeftThumbY, ToByte(-f.LY));
        _pad.SetAxisValue(DualShock4Axis.RightThumbX, ToByte(f.RX));
        _pad.SetAxisValue(DualShock4Axis.RightThumbY, ToByte(-f.RY));
        _pad.SubmitReport();
    }

    static byte ToByte(float v) => (byte)Math.Clamp(128 + v * 127.5f, 0, 255);
    public void Neutral() => Submit(GamepadFrame.Neutral());
    public void Dispose() { try { _pad.Disconnect(); } catch { } }
}

/// <summary>Keys and mouse buttons held down for the app in front.</summary>
internal sealed class KeysOut
{
    readonly Dictionary<string, bool> _down = new();

    /// <summary>These are down now; whatever else was goes up first (another app came to the front with other keys).</summary>
    public void Apply(HashSet<string> wanted)
    {
        foreach (var key in _down.Where(kv => kv.Value && !wanted.Contains(kv.Key)).Select(kv => kv.Key).ToList()) Set(key, false);
        foreach (var key in wanted) Set(key, true);
        Repeat();
    }
    public void Release()
    {
        foreach (var k in _down.Where(kv => kv.Value).Select(kv => kv.Key).ToList()) Set(k, false);
    }
    public bool Any => _down.Any(kv => kv.Value);

    /// <summary>Keys for moving through text and lists go on while they're held, like on a keyboard. Windows only does that for real keyboards.</summary>
    static readonly HashSet<string> Repeats = new() { "Up", "Down", "Left", "Right", "Back", "Delete", "PageUp", "PageDown" };
    string? _repeatKey; long _repeatAt;

    void Repeat()
    {
        if (_repeatKey == null || Environment.TickCount64 < _repeatAt) return;
        _repeatAt = Environment.TickCount64 + 50;
        if (Enum.TryParse<Keys>(_repeatKey, true, out var k)) Input.Key((ushort)k, true);
    }

    void Set(string key, bool pressed)
    {
        _down.TryGetValue(key, out bool was);
        if (was == pressed) return;
        _down[key] = pressed;
        if (pressed && Repeats.Contains(key)) { _repeatKey = key; _repeatAt = Environment.TickCount64 + 450; }
        else if (key == _repeatKey) _repeatKey = null;
        switch (key)
        {
            case "MouseLeft": Input.MouseButton(0, pressed); break;
            case "MouseRight": Input.MouseButton(1, pressed); break;
            case "MouseMiddle": Input.MouseButton(2, pressed); break;
            case "MouseBack": Input.MouseButton(3, pressed); break;
            case "MouseForward": Input.MouseButton(4, pressed); break;
            case "WheelUp": if (pressed) Input.Wheel(120); break;
            case "WheelDown": if (pressed) Input.Wheel(-120); break;
            default:
                if (key.StartsWith("Combo:"))
                {
                    var parts = key[6..].Split('+').Select(x => Enum.TryParse<Keys>(x, true, out var kk) ? (ushort)kk : (ushort)0).Where(v => v != 0).ToList();
                    if (!pressed) parts.Reverse();
                    foreach (var v in parts) Input.Key(v, pressed);
                }
                else if (Enum.TryParse<Keys>(key, true, out var k)) Input.Key((ushort)k, pressed);
                break;
        }
    }
}

/// <summary>Keyboard &amp; mouse mode ("desktop mode").</summary>
public sealed class KeyboardMouseOutput : IOutput
{
    readonly KeysOut _keys = new();
    double _stickRemX, _stickRemY, _wheelRemX, _wheelRemY;
    /// <summary>The left stick scrolls instead of acting as WASD.</summary>
    public bool Desktop { get; set; }
    public event Action<byte, byte>? Rumble { add { } remove { } }

    /// <param name="desktop">Desktop mode: the left stick scrolls instead of acting as WASD.</param>
    public KeyboardMouseOutput(bool desktop = false) { Desktop = desktop; }

    static readonly Control[] Bindable = Enum.GetValues<Control>().Where(c => c != Control.Steam).ToArray();

    public void Update(in TritonState s, Profile p, Processor proc, double dt, bool guideHeld)
    {
        var wanted = new Dictionary<string, bool>();
        foreach (var c in Bindable)
        {
            if (!p.KeyMap.TryGetValue(c, out var key) || string.IsNullOrEmpty(key) || key == "None") continue;
            bool pressed = Processor.IsPressed(s, c)
                || c == Control.LT && p.LeftTrigger.HairTrigger && Processor.ShapeTrigger(s.LeftTrigger, p.LeftTrigger) > 0
                || c == Control.RT && p.RightTrigger.HairTrigger && Processor.ShapeTrigger(s.RightTrigger, p.RightTrigger) > 0;
            wanted[key] = (wanted.TryGetValue(key, out var w) && w) || pressed;
        }
        _keys.Apply(wanted.Where(w => w.Value).Select(w => w.Key).ToHashSet());

        // Trackpads, gyro: reuse the gamepad pipeline only for its mouse/scroll output.
        // Trackpad clicks come from the key map here, so don't also send them as mouse clicks.
        proc.PadClicksAsMouse = false;
        proc.RightPadMouse = true;
        proc.BuildGamepad(s, p, dt, false, out int mdx, out int mdy, out int scroll);

        // Right stick moves the mouse like a joystick (speed ~1500 px/s at full tilt, 100 %).
        var (rx, ry) = Processor.ShapeStick(s.RightX, s.RightY, p.RightStick);
        double sp = 1500 * p.StickMouseSpeed / 100.0 * dt;
        _stickRemX += rx * Math.Abs(rx) * sp; _stickRemY -= ry * Math.Abs(ry) * sp;
        int ix = (int)_stickRemX, iy = (int)_stickRemY;
        _stickRemX -= ix; _stickRemY -= iy;
        if (Desktop)
        {
            // Left stick scrolls (up to ~25 notches per second).
            var (lx, ly) = Processor.ShapeStick(s.LeftX, s.LeftY, p.LeftStick);
            _wheelRemY += ly * Math.Abs(ly) * 3000 * dt;
            _wheelRemX += lx * Math.Abs(lx) * 3000 * dt;
            int wy = (int)(_wheelRemY / 40) * 40, wx = (int)(_wheelRemX / 40) * 40;
            _wheelRemY -= wy; _wheelRemX -= wx;
            scroll += wy;
            if (wx != 0) Input.Wheel(wx, horizontal: true);
        }
        Pointer.Send(mdx + ix, mdy + iy, scroll);
    }

    public void Neutral() => _keys.Release();
    /// <summary>A layout sends its keys itself; there's no controller here for the rest.</summary>
    public void Send(in GamepadFrame f) { }

    public void Dispose() => Neutral();
}
