using SC2Switcher.Controller;

namespace SC2Switcher.Output;

/// <summary>Device-independent gamepad frame produced from the controller state and the active profile.</summary>
public struct GamepadFrame
{
    public HashSet<PadButton> Buttons;
    public float LX, LY, RX, RY;   // -1..1, +Y up
    public float LT, RT;           // 0..1
    public static GamepadFrame Neutral() => new() { Buttons = new HashSet<PadButton>() };
}

/// <summary>Deadzones, curves, gyro and trackpad handling — the "controls" half of Handheld Companion.</summary>
public sealed class Processor
{
    long _lastTicks = System.Diagnostics.Stopwatch.GetTimestamp();
    double _mouseRemX, _mouseRemY, _scrollRem;
    bool _gyroToggled, _gyroBtnPrev;
    bool _lPadPrev, _rPadPrev, _lClickPrev, _rClickPrev;
    /// <summary>When true, clicking a trackpad that's in Mouse role sends a mouse click (gamepad modes).</summary>
    public bool PadClicksAsMouse = true;
    /// <summary>False: the right trackpad set to Mouse does nothing (Xbox mode, unless the profile wants it).</summary>
    public bool RightPadMouse = true;
    short _lPadX, _lPadY, _rPadX, _rPadY;

    public void ReleaseClicks()
    {
        if (_lClickPrev) { SC2Switcher.Native.Input.MouseButton(1, false); _lClickPrev = false; }
        if (_rClickPrev) { SC2Switcher.Native.Input.MouseButton(0, false); _rClickPrev = false; }
    }

    public static bool IsPressed(in TritonState s, Control c) => c switch
    {
        Control.A => s.Has(TritonButtons.A), Control.B => s.Has(TritonButtons.B),
        Control.X => s.Has(TritonButtons.X), Control.Y => s.Has(TritonButtons.Y),
        Control.LB => s.Has(TritonButtons.LB), Control.RB => s.Has(TritonButtons.RB),
        Control.LT => s.LeftTrigger > 8000 || s.Has(TritonButtons.LeftTriggerClick),
        Control.RT => s.RightTrigger > 8000 || s.Has(TritonButtons.RightTriggerClick),
        Control.L3 => s.Has(TritonButtons.L3), Control.R3 => s.Has(TritonButtons.R3),
        Control.View => s.Has(TritonButtons.Back), Control.Menu => s.Has(TritonButtons.Start),
        Control.Steam => s.Has(TritonButtons.Steam), Control.QAM => s.Has(TritonButtons.QAM),
        Control.DpadUp => s.Has(TritonButtons.DpadUp), Control.DpadDown => s.Has(TritonButtons.DpadDown),
        Control.DpadLeft => s.Has(TritonButtons.DpadLeft), Control.DpadRight => s.Has(TritonButtons.DpadRight),
        Control.L4 => s.Has(TritonButtons.L4), Control.R4 => s.Has(TritonButtons.R4),
        Control.L5 => s.Has(TritonButtons.L5), Control.R5 => s.Has(TritonButtons.R5),
        Control.LeftPadClick => s.Has(TritonButtons.LeftPadClick), Control.RightPadClick => s.Has(TritonButtons.RightPadClick),
        Control.LeftPadTouch => s.Has(TritonButtons.LeftPadTouch), Control.RightPadTouch => s.Has(TritonButtons.RightPadTouch),
        Control.LeftStickUp => s.LeftY > 16000, Control.LeftStickDown => s.LeftY < -16000,
        Control.LeftStickLeft => s.LeftX < -16000, Control.LeftStickRight => s.LeftX > 16000,
        _ => false,
    };

    static readonly Control[] Remappable =
    {
        Control.A, Control.B, Control.X, Control.Y, Control.LB, Control.RB, Control.L3, Control.R3,
        Control.View, Control.Menu, Control.QAM, Control.DpadUp, Control.DpadDown, Control.DpadLeft, Control.DpadRight,
        Control.L4, Control.R4, Control.L5, Control.R5, Control.LeftPadClick, Control.RightPadClick,
    };

    /// <summary>Elapsed seconds since the previous frame (clamped).</summary>
    public double Tick()
    {
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        double dt = (now - _lastTicks) / (double)System.Diagnostics.Stopwatch.Frequency;
        _lastTicks = now;
        return Math.Clamp(dt, 0.0005, 0.05);
    }

    public GamepadFrame BuildGamepad(in TritonState s, Profile p, double dt, bool guideHeld, out int mouseDx, out int mouseDy, out int scroll)
    {
        var f = GamepadFrame.Neutral();
        foreach (var c in Remappable)
        {
            if (!IsPressed(s, c)) continue;
            var b = p.ButtonMap.TryGetValue(c, out var mapped) ? mapped : PadButton.None;
            if (p.SwapABXY) b = b switch { PadButton.A => PadButton.B, PadButton.B => PadButton.A, PadButton.X => PadButton.Y, PadButton.Y => PadButton.X, _ => b };
            if (b != PadButton.None) f.Buttons.Add(b);
        }
        if (guideHeld) f.Buttons.Add(PadButton.Guide);

        (f.LX, f.LY) = ShapeStick(s.LeftX, s.LeftY, p.LeftStick);
        (f.RX, f.RY) = ShapeStick(s.RightX, s.RightY, p.RightStick);
        f.LT = ShapeTrigger(s.LeftTrigger, p.LeftTrigger);
        f.RT = ShapeTrigger(s.RightTrigger, p.RightTrigger);
        if (f.LT > 0.5f) f.Buttons.Add(PadButton.LT);
        if (f.RT > 0.5f) f.Buttons.Add(PadButton.RT);

        mouseDx = mouseDy = scroll = 0;
        ApplyTrackpad(true, s, p, ref f, ref mouseDx, ref mouseDy, ref scroll);
        ApplyTrackpad(false, s, p, ref f, ref mouseDx, ref mouseDy, ref scroll);
        ApplyGyro(s, p, dt, ref f, ref mouseDx, ref mouseDy);
        return f;
    }

    public static (float x, float y) ShapeStick(short rawX, short rawY, StickSettings st)
    {
        double x = rawX / 32767.0, y = rawY / 32767.0;
        double mag = Math.Sqrt(x * x + y * y);
        if (mag < 1e-6) return (0, 0);
        double inner = st.InnerDeadzone / 100.0, outer = 1 - st.OuterDeadzone / 100.0;
        if (mag <= inner) return (0, 0);
        double n = Math.Clamp((mag - inner) / Math.Max(outer - inner, 0.01), 0, 1);
        n = st.Curve switch
        {
            StickCurve.Smooth => n * n * (3 - 2 * n) * 0.5 + n * 0.5,
            StickCurve.Aggressive => Math.Sqrt(n),
            StickCurve.Precise => n * n,
            _ => n,
        };
        n = Math.Clamp(n * st.Sensitivity / 100.0, 0, 1);
        double anti = st.AntiDeadzone / 100.0;
        if (anti > 0) n = anti + (1 - anti) * n;
        double ox = x / mag * n, oy = y / mag * n;
        if (st.InvertX) ox = -ox;
        if (st.InvertY) oy = -oy;
        return ((float)Math.Clamp(ox, -1, 1), (float)Math.Clamp(oy, -1, 1));
    }

    public static float ShapeTrigger(int raw, TriggerSettings t)
    {
        double v = raw / 32767.0;
        double inner = t.InnerDeadzone / 100.0, outer = 1 - t.OuterDeadzone / 100.0;
        if (v <= inner) return 0;
        if (t.HairTrigger) return 1;
        return (float)Math.Clamp((v - inner) / Math.Max(outer - inner, 0.01), 0, 1);
    }

    void ApplyTrackpad(bool left, in TritonState s, Profile p, ref GamepadFrame f, ref int mdx, ref int mdy, ref int scroll)
    {
        var role = left ? p.LeftTrackpad : p.RightTrackpad;
        bool touch = s.Has(left ? TritonButtons.LeftPadTouch : TritonButtons.RightPadTouch);
        short x = left ? s.LeftPadX : s.RightPadX, y = left ? s.LeftPadY : s.RightPadY;
        ref bool prev = ref left ? ref _lPadPrev : ref _rPadPrev;
        ref short px = ref left ? ref _lPadX : ref _rPadX;
        ref short py = ref left ? ref _lPadY : ref _rPadY;
        int dx = touch && prev ? x - px : 0, dy = touch && prev ? y - py : 0;
        prev = touch; px = x; py = y;

        switch (role)
        {
            case TrackpadRole.Mouse:
            {
                bool on = left || RightPadMouse;
                bool click = on && s.Has(left ? TritonButtons.LeftPadClick : TritonButtons.RightPadClick) && PadClicksAsMouse;
                ref bool cprev = ref left ? ref _lClickPrev : ref _rClickPrev;
                if (click != cprev) { SC2Switcher.Native.Input.MouseButton(left ? 1 : 0, click); cprev = click; }
                if (!on) break;
                double k = p.TrackpadSensitivity / 100.0 / 40.0;
                _mouseRemX += dx * k; _mouseRemY -= dy * k;
                int ix = (int)_mouseRemX, iy = (int)_mouseRemY;
                _mouseRemX -= ix; _mouseRemY -= iy;
                mdx += ix; mdy += iy;
                break;
            }
            case TrackpadRole.Scroll:
            {
                _scrollRem += dy * p.ScrollSensitivity / 100.0 / 12.0;
                int step = (int)(_scrollRem / 120) * 120;
                if (step != 0) { scroll += step; _scrollRem -= step; }
                break;
            }
            case TrackpadRole.RightStick or TrackpadRole.LeftStick when touch:
            {
                float sx = Math.Clamp(x / 26000f, -1, 1), sy = Math.Clamp(y / 26000f, -1, 1);
                if (role == TrackpadRole.RightStick) { f.RX = Merge(f.RX, sx); f.RY = Merge(f.RY, sy); }
                else { f.LX = Merge(f.LX, sx); f.LY = Merge(f.LY, sy); }
                break;
            }
            case TrackpadRole.Dpad when s.Has(left ? TritonButtons.LeftPadClick : TritonButtons.RightPadClick):
            {
                if (Math.Abs(x) > Math.Abs(y)) f.Buttons.Add(x > 0 ? PadButton.DpadRight : PadButton.DpadLeft);
                else f.Buttons.Add(y > 0 ? PadButton.DpadUp : PadButton.DpadDown);
                // In D-pad role the click is a direction, not the mapped click button.
                f.Buttons.Remove(PadButton.Touchpad);
                break;
            }
        }
    }

    void ApplyGyro(in TritonState s, Profile p, double dt, ref GamepadFrame f, ref int mdx, ref int mdy)
    {
        var g = p.Gyro;
        if (g.Target == GyroTarget.Off || !s.HasImu) return;
        bool btn = IsPressed(s, g.ActivationButton);
        if (btn && !_gyroBtnPrev) _gyroToggled = !_gyroToggled;
        _gyroBtnPrev = btn;
        bool active = g.Activation switch { GyroActivation.Always => true, GyroActivation.WhileHeld => btn, _ => _gyroToggled };
        if (!active) return;

        const double scale = 2000.0 / 32768.0; // deg/s per LSB
        double yaw = (g.UseRoll ? s.GyroY : -s.GyroZ) * scale;
        double pitch = s.GyroX * scale;
        if (Math.Abs(yaw) < g.Deadzone) yaw = 0;
        if (Math.Abs(pitch) < g.Deadzone) pitch = 0;
        if (g.InvertX) yaw = -yaw;
        if (g.InvertY) pitch = -pitch;

        if (g.Target == GyroTarget.Mouse)
        {
            // ~12 px per degree at 100 %.
            _mouseRemX += yaw * dt * 12 * g.SensitivityX / 100.0;
            _mouseRemY -= pitch * dt * 12 * g.SensitivityY / 100.0;
            int ix = (int)_mouseRemX, iy = (int)_mouseRemY;
            _mouseRemX -= ix; _mouseRemY -= iy;
            mdx += ix; mdy += iy;
        }
        else
        {
            // Full deflection at 120 deg/s (scaled by sensitivity), with a small kick past typical game deadzones.
            double sx = yaw / 120.0 * g.SensitivityX / 100.0, sy = pitch / 120.0 * g.SensitivityY / 100.0;
            double m = Math.Sqrt(sx * sx + sy * sy);
            if (m > 1e-4) { double n = Math.Min(1, 0.12 + m * 0.88); sx = sx / m * n; sy = sy / m * n; }
            if (g.Target == GyroTarget.RightStick) { f.RX = Merge(f.RX, (float)sx); f.RY = Merge(f.RY, (float)sy); }
            else { f.LX = Merge(f.LX, (float)sx); f.LY = Merge(f.LY, (float)sy); }
        }
    }

    static float Merge(float a, float b) => Math.Clamp(a + b, -1f, 1f);
}
