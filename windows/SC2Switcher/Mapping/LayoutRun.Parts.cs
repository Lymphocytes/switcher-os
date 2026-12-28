using SC2Switcher.Controller;

namespace SC2Switcher.Mapping;

/// <summary>Sticks, trackpads, the D-pad and the triggers.</summary>
public sealed partial class LayoutRun
{
    sealed class Part
    {
        public Source? S;
        public bool Was, Engaged, Moved, Woke, Stepping;
        public short Px, Py;
        public double RemX, RemY, SaveX, SaveY, BufX, BufY, Vx, Vy, Angle, FlickLeft, SweepBuf, HomeMag, Wheel, WheelV, Travel, CenterX, CenterY, TurnTicks;
        public int Picked = -1, Dir, ListAt = -1; public long ShownAt = long.MinValue / 2, TouchAt, TapAt = long.MinValue / 2, SwipeUntil; public double SwipeX, SwipeY;
        public bool Double, ExclusiveSoft, ExclusiveFull; public string PulseOf = ""; public long PulseFree;
        public SoftState Soft;
    }
    readonly Dictionary<string, Part> _parts = Slots.Sources.ToDictionary(s => s, _ => new Part());
    readonly Dictionary<string, List<Command>> _menuSlots = new();
    readonly Dictionary<string, int> _repeats = new();

    /// <summary>One look at a stick, trackpad or the D-pad: where it's pushed (-1 to 1, y up) and how far a thumb moved on it.</summary>
    readonly record struct At(string Name, double X, double Y, double Mag, int Mx, int My, bool Touch, bool Click, bool Pad, bool LetGo, double Dt, long Now);

    void RunParts(in TritonState s, LayoutFrame o, double dt, long now)
    {
        _repeats.Clear();
        Trigger("LT", s.LeftTrigger, s.Has(TritonButtons.LeftTriggerClick), o, now);
        Trigger("RT", s.RightTrigger, s.Has(TritonButtons.RightTriggerClick), o, now);
        short D(TritonButtons plus, TritonButtons minus) => (short)((_now.Has(plus) ? 32767 : 0) - (_now.Has(minus) ? 32767 : 0));
        short dx = D(TritonButtons.DpadRight, TritonButtons.DpadLeft), dy = D(TritonButtons.DpadUp, TritonButtons.DpadDown);
        Run("Dpad", dx, dy, dx != 0 || dy != 0, false, false, o, dt, now);
        Run("LStick", s.LeftX, s.LeftY, true, s.Has(TritonButtons.L3), false, o, dt, now);
        Run("RStick", s.RightX, s.RightY, true, s.Has(TritonButtons.R3), false, o, dt, now);
        // A trackpad can be left alone while the stick beside it is in use: the thumb often brushes it.
        bool Busy(bool on, TritonButtons touch, short x, short y) => on && (_now.Has(touch) || (double)x * x + (double)y * y > 9000.0 * 9000);
        bool l = s.Has(TritonButtons.LeftPadTouch) && !Busy(_needs.LeftLock, TritonButtons.LeftStickTouch, s.LeftX, s.LeftY), r = s.Has(TritonButtons.RightPadTouch) && !Busy(_needs.RightLock, TritonButtons.RightStickTouch, s.RightX, s.RightY);
        if (!l) _down.Remove("LPad.Touch"); if (!r) _down.Remove("RPad.Touch");
        Run("LPad", s.LeftPadX, s.LeftPadY, l, s.Has(TritonButtons.LeftPadClick), true, o, dt, now);
        Run("RPad", s.RightPadX, s.RightPadY, r, s.Has(TritonButtons.RightPadClick), true, o, dt, now);
    }

    // ------------------------------------------------------------------ triggers

    void Trigger(string name, int raw, bool click, LayoutFrame o, long now)
    {
        var src = SourceOf(name); var p = _parts[name];
        if (src == null || src.Behavior == Behavior.None) { p.Soft = default; p.ExclusiveFull = p.ExclusiveSoft = false; return; }
        float v = Math.Clamp(raw / 32767f, 0, 1);
        if (src.Analog != TriggerOut.Off && src.Behavior == Behavior.Trigger)
        {
            double inner = src.DeadInner / 100, outer = 1 - src.DeadOuter / 100;
            float a = v <= inner ? 0 : src.AnyPullIsFull ? 1 : (float)Curve(Math.Clamp((raw / 32767.0 - inner) / Math.Max(outer - inner, 0.01), 0, 1), src);
            if (src.Analog == TriggerOut.Left) o.Pad.LT = Math.Max(o.Pad.LT, a); else o.Pad.RT = Math.Max(o.Pad.RT, a);
            if (a > 0.5f) o.Pad.Buttons.Add(src.Analog == TriggerOut.Left ? PadButton.LT : PadButton.RT);
        }
        float at = (float)Math.Clamp(src.Threshold / 100, 0.01, 0.95);
        bool full = v >= FullPull || click, soft = p.Soft.Step(v, full, at, src.Style, now), was = p.Engaged;
        if (src.Style == TriggerStyle.HipFireExclusive)
        {
            // Whichever came first has the trigger until it's let go.
            if (v < at && !click) p.ExclusiveSoft = p.ExclusiveFull = false;
            else if (!p.ExclusiveSoft && !p.ExclusiveFull) { if (full) p.ExclusiveFull = true; else if (soft) p.ExclusiveSoft = true; }
            soft = soft && !p.ExclusiveFull; full = full && !p.ExclusiveSoft;
        }
        if (soft) _down.Add(Slots.Soft(name));
        if (full) _down.Add(Slots.Full(name));
        p.Engaged = soft || full; if (p.Engaged != was) o.Tick(src.Haptics, SideOf(name));
    }

    /// <summary>How much of a movement is left while a trigger is pulled.</summary>
    double Damp(Source src)
    {
        if (src.Damping == Damping.Off) return 1;
        bool Pull(string t, bool any) => Slots.Held(_now, t + ".Soft") && (any || !Slots.Held(_now, t + ".Full"));
        bool on = src.Damping switch
        {
            Damping.LeftSoft => Pull("LT", false), Damping.RightSoft => Pull("RT", false), Damping.BothSoft => Pull("LT", false) || Pull("RT", false),
            Damping.LeftAny => Pull("LT", true), Damping.RightAny => Pull("RT", true), _ => Pull("LT", true) || Pull("RT", true),
        };
        return on ? 1 - Math.Clamp(src.DampAmount, 0, 100) / 100 : 1;
    }

    static double Curve(double n, Source s) => s.Curve switch
    {
        ResponseCurve.Aggressive => Math.Sqrt(n), ResponseCurve.Relaxed => Math.Pow(n, 1.5), ResponseCurve.Wide => n * n, ResponseCurve.ExtraWide => n * n * n,
        ResponseCurve.Custom => Math.Pow(n, Math.Clamp(s.CurveCustom, 10, 500) / 100), ResponseCurve.Smooth => n * n * (3 - 2 * n) * 0.5 + n * 0.5, _ => n,
    };

    // ------------------------------------------------------------------ sticks, trackpads and the D-pad

    void Run(string name, short rx, short ry, bool touch, bool click, bool pad, LayoutFrame o, double dt, long now)
    {
        var src = SourceOf(name); var p = _parts[name];
        if (!ReferenceEquals(p.S, src))
        {
            if (p.S is { Behavior: Behavior.MouseRegion, SnapBack: true } && p.Engaged) o.BackPoint = true;
            p = _parts[name] = new Part { S = src, Was = touch, Px = rx, Py = ry, Woke = true };
        }
        if (src == null || src.Behavior == Behavior.None) return;

        // Where it's pushed, -1 to 1. A trackpad only counts while it's touched, and reaches its edge a little before the rim.
        double scale = pad ? 26000 : 32767.0;
        double x = touch ? rx / scale : 0, y = touch ? ry / scale : 0;
        if (pad) { x = Math.Clamp(x, -1, 1); y = Math.Clamp(y, -1, 1); }
        if (src.Rotation != 0 && src.Behavior is not (Behavior.Mouse or Behavior.PadAngles or Behavior.MouseJoystick or Behavior.JoystickMouse)) (x, y) = Turned(x, y, src.Rotation);
        bool letGo = pad && p.Was && !touch, began = pad && touch && !p.Was;
        var a = new At(name, x, y, Math.Sqrt(x * x + y * y), pad && touch && p.Was ? rx - p.Px : 0, pad && touch && p.Was ? ry - p.Py : 0, touch, click, pad, letGo, dt, now);
        if (pad) { p.Was = touch; p.Px = rx; p.Py = ry; if (began) p.TouchAt = now; }

        // Two quick taps are a command of their own.
        if (pad)
        {
            if (began) { p.Double = now - p.TapAt <= src.DoubleTapMs; if (p.Double && src.DoubleTapBeep && CommandsOf(Slots.DoubleTap(name)) is { Count: > 0 }) o.Beep = true; }
            if (letGo) p.TapAt = now - p.TouchAt <= src.DoubleTapMs && !p.Double ? now : long.MinValue / 2;
            if (touch && p.Double) _down.Add(Slots.DoubleTap(name));
        }
        if (pad && touch && src.Haptics != HapticLevel.Off && src.Behavior is not (Behavior.Dpad or Behavior.Buttons or Behavior.Scroll or Behavior.Swipe or Behavior.Menu))
        {
            p.Travel += Math.Sqrt((double)a.Mx * a.Mx + (double)a.My * a.My);
            if (p.Travel > 3500) { p.Travel = 0; o.Tick(src.Haptics, SideOf(name)); }
        }
        // The ring, for whatever is pushed or touched. A D-pad has its own look at it below.
        if (src.Behavior is Behavior.Joystick or Behavior.JoystickMouse or Behavior.JoystickCamera or Behavior.JoystickAngles or Behavior.FlickStick or Behavior.MouseRegion or Behavior.Dpad or Behavior.Mouse or Behavior.MouseJoystick && name != "Dpad") RingOf(name, src, a.Mag, touch && pad);

        switch (src.Behavior)
        {
            case Behavior.Joystick: case Behavior.JoystickMouse: case Behavior.JoystickCamera: Stick(src, p, a, o); break;
            case Behavior.JoystickAngles:
            {
                var (sx, sy) = Shape(src, a.X, a.Y, NeedOf(name));
                Degrees(src, p, sx * src.TurnSpeed * dt, sy * src.TurnSpeed * dt, dt, o); if (sx != 0 || sy != 0) _spinning = true;
                break;
            }
            case Behavior.PadAngles: Rolling(src, p, a, 1 / 52000.0, out double ax, out double ay); Degrees(src, p, ax * src.SwipeDegrees, ay * src.SwipeDegrees, dt, o); break;
            case Behavior.Mouse:
                if (pad)
                {
                    Rolling(src, p, a, 1 / 40.0, out double vx, out double vy);
                    if (touch && src.EdgeSpin > 0 && a.Mag >= src.EdgeSpinAt / 100) { double k = src.EdgeSpin * 12 * dt / Math.Max(a.Mag, 0.01); vx += a.X * k; vy += a.Y * k; _spinning = true; }
                    MoveMouse(src, p, vx, vy, dt, o);
                }
                else Stick(src, p, a, o, true);
                break;
            case Behavior.MouseJoystick:
            {
                // How fast the thumb moves becomes how far the stick is pushed.
                double gx, gy;
                if (pad) { Rolling(src, p, a, 1 / 40.0, out gx, out gy); gx /= Math.Max(dt, 0.001) * 600; gy /= Math.Max(dt, 0.001) * 600; } else (gx, gy) = Shape(src, a.X, a.Y, NeedOf(name));
                double k = Math.Clamp(dt * 40, 0, 1); p.BufX += (gx - p.BufX) * k; p.BufY += (gy - p.BufY) * k;
                if (letGo && !src.Trackball) p.BufX = p.BufY = 0;
                if (Math.Abs(p.BufX) + Math.Abs(p.BufY) > 0.002) _spinning = true;
                AsStick(src, p.BufX, p.BufY, o);
                break;
            }
            case Behavior.FlickStick: Flick(src, p, a, o); break;
            case Behavior.Dpad: case Behavior.Buttons:
                if (src.NeedsClick && pad) { _down.Remove(Slots.Click(name)); if (!click) { p.Dir = 0; break; } }
                if (src.Behavior == Behavior.Buttons && name != "Dpad") FourButtons(name, src, p, a, o); else Directions(name, src, p, a.X, a.Y, a.Mag, now, o);
                break;
            case Behavior.SingleButton: break; // only its click and touch
            case Behavior.Scroll: Wheel(name, src, p, a, o); break;
            case Behavior.Swipe: Swipes(name, src, p, a, o); break;
            case Behavior.MouseRegion: Region(src, p, a, o); break;
            case Behavior.Menu: Menu(name, src, p, a, o); break;
        }
        p.Woke = false;
    }

    static (double, double) Turned(double x, double y, double degrees) { double r = degrees * Math.PI / 180; return (x * Math.Cos(r) + y * Math.Sin(r), -x * Math.Sin(r) + y * Math.Cos(r)); }
    double NeedOf(string name) => name == "LStick" ? _needs.LeftDead : name == "RStick" ? _needs.RightDead : 0;

    void RingOf(string name, Source src, double mag, bool touched)
    {
        double ring = src.RingAt / 100;
        if (src.RingInside ? (mag > 0.05 || touched) && mag < ring : mag >= ring) _down.Add(Slots.Ring(name));
    }

    /// <summary>Dead zones, response, sensitivity, and what the game's own dead zone takes. In and out: -1 to 1.</summary>
    static (double X, double Y) Shape(Source s, double x, double y, double need, double speed = -1)
    {
        if (speed < 0) speed = s.Speed;
        double mag = Math.Sqrt(x * x + y * y);
        if (mag < 1e-6) return (0, 0);
        double inner = (s.DeadFrom switch { DeadFrom.None => 0, DeadFrom.Controller => need, _ => s.DeadInner }) / 100, outer = 1 - (s.DeadFrom == DeadFrom.None ? 0 : s.DeadOuter) / 100, span = Math.Max(outer - inner, 0.01);
        double ox, oy;
        if (s.DeadShape == DeadShape.Circle && !s.PerAxis)
        {
            if (mag <= inner) return (0, 0);
            double n = Math.Clamp(Curve(Math.Clamp((mag - inner) / span, 0, 1), s) * speed / 100, 0, 1);
            if (s.AntiDead > 0) n = n < s.AntiBuffer / 100 ? 0 : s.AntiDead / 100 + (1 - s.AntiDead / 100) * n;
            ox = x / mag * n; oy = y / mag * n;
        }
        else
        {
            double One(double v) { double a = Math.Abs(v); return a <= inner ? 0 : Math.Sign(v) * Math.Clamp((a - inner) / span, 0, 1); }
            if (s.DeadShape == DeadShape.Circle) { if (mag <= inner) return (0, 0); double n = Math.Clamp((mag - inner) / span, 0, 1); ox = x / mag * n; oy = y / mag * n; }
            else
            {
                // A square also reaches both edges at once in the corners.
                if (s.DeadShape == DeadShape.Square) { double big = Math.Max(Math.Abs(x), Math.Abs(y)); if (big > 0) { double k = Math.Min(mag, 1) / big; x *= k; y *= k; } }
                ox = One(x); oy = One(y);
            }
            if (s.PerAxis) { ox = Math.Sign(ox) * Curve(Math.Abs(ox), s); oy = Math.Sign(oy) * Curve(Math.Abs(oy), s); }
            else { double m = Math.Sqrt(ox * ox + oy * oy); if (m > 1e-6) { double k = Curve(Math.Min(m, 1), s) / Math.Min(m, 1); ox *= k; oy *= k; } }
            ox = Math.Clamp(ox * speed / 100, -1, 1); oy = Math.Clamp(oy * speed / 100, -1, 1);
            if (s.AntiDead > 0)
            {
                double m = Math.Sqrt(ox * ox + oy * oy); if (m < Math.Max(s.AntiBuffer / 100, 1e-6)) return (0, 0);
                double k = (s.AntiDead / 100 + (1 - s.AntiDead / 100) * Math.Min(m, 1)) / Math.Min(m, 1); ox = Math.Clamp(ox * k, -1, 1); oy = Math.Clamp(oy * k, -1, 1);
            }
        }
        oy = Math.Clamp(oy * s.VerticalScale / 100, -1, 1);
        if (s.InvertX) ox = -ox; if (s.InvertY) oy = -oy;
        return Only(s, ox, oy);
    }
    static (double, double) Only(Source s, double x, double y) => (s.Axis == OutAxis.Vertical ? 0 : x, s.Axis == OutAxis.Horizontal ? 0 : y);

    void Stick(Source src, Part p, in At a, LayoutFrame o, bool mouse = false)
    {
        double x = a.X, y = a.Y;
        bool on = a.Touch;
        if (a.Pad && src.Adaptive)
        {
            // The middle is where the thumb came down, if that was near enough to the real one.
            if (a.Touch && !p.Engaged) { p.Engaged = true; bool near = a.Mag <= src.AdaptStart / 100; p.CenterX = near ? x : 0; p.CenterY = near ? y : 0; }
            if (!a.Touch) p.Engaged = false;
            else { double r = Math.Max(src.AdaptRange / 100, 0.05); x = Math.Clamp((x - p.CenterX) / r, -1, 1); y = Math.Clamp((y - p.CenterY) / r, -1, 1); double m = Math.Sqrt(x * x + y * y); if (m > 1) { x /= m; y /= m; } }
        }
        bool camera = src.Behavior == Behavior.JoystickCamera && a.Pad;
        if (camera)
        {
            // A quick swipe holds the stick to that side for a moment.
            if (a.Touch && a.Dt > 0) { double k = Math.Clamp(a.Dt * 60, 0, 1); p.Vx += (a.Mx / 26000.0 / a.Dt - p.Vx) * k; p.Vy += (a.My / 26000.0 / a.Dt - p.Vy) * k; }
            if (a.LetGo && src.SwipeMs > 0) { double v = Math.Sqrt(p.Vx * p.Vx + p.Vy * p.Vy); if (v > 2.5) { p.SwipeUntil = a.Now + src.SwipeMs; p.SwipeX = p.Vx / v; p.SwipeY = p.Vy / v; } p.Vx = p.Vy = 0; }
            if (!a.Touch && a.Now < p.SwipeUntil) { x = p.SwipeX; y = p.SwipeY; on = true; _spinning = true; }
        }
        // Smoothed: it goes back to the middle like on a spring.
        if (src.Smoothing > 0 && src.Behavior != Behavior.Joystick)
        {
            double k = 1 - Math.Exp(-a.Dt * 1000 / (src.Smoothing * 2)); p.BufX += (x - p.BufX) * k; p.BufY += (y - p.BufY) * k; x = p.BufX; y = p.BufY; on = true;
            if (Math.Abs(x) + Math.Abs(y) > 0.01) _spinning = true; else if (Math.Abs(a.X) + Math.Abs(a.Y) < 0.01) { p.BufX = p.BufY = 0; return; }
        }
        if (!on) return;
        var (sx, sy) = Shape(src, x, y, NeedOf(a.Name));
        if (mouse || src.Behavior == Behavior.JoystickMouse || src.Out == StickOut.Mouse)
        {
            // For the mouse the speed is how fast it goes, not how far the stick counts as pushed.
            var (mx, my) = Shape(src, x, y, NeedOf(a.Name), 100);
            double k = 1500 * src.Speed / 100 * a.Dt * Damp(src);
            Pixels(src, p, mx * Math.Abs(mx) * k, my * Math.Abs(my) * k, o); if (sx != 0 || sy != 0) _spinning = true;
        }
        else AddStick(o, src.Out, sx, sy);
    }

    static void AddStick(LayoutFrame o, StickOut side, double x, double y)
    {
        if (side == StickOut.Right) { o.Pad.RX = (float)Math.Clamp(o.Pad.RX + x, -1, 1); o.Pad.RY = (float)Math.Clamp(o.Pad.RY + y, -1, 1); }
        else { o.Pad.LX = (float)Math.Clamp(o.Pad.LX + x, -1, 1); o.Pad.LY = (float)Math.Clamp(o.Pad.LY + y, -1, 1); }
    }

    // ------------------------------------------------------------------ mouse

    /// <summary>How far a thumb moved, and what a trackball adds once it's let go.</summary>
    void Rolling(Source src, Part p, in At a, double per, out double x, out double y)
    {
        x = a.Mx * per; y = a.My * per;
        if (a.Touch) { if (a.Dt > 0) { p.Vx = p.Vx * 0.6 + x / a.Dt * 0.4; p.Vy = p.Vy * 0.6 + y / a.Dt * 0.4; } return; }
        if (!src.Trackball || p.Vx == 0 && p.Vy == 0) { p.Vx = p.Vy = 0; return; }
        // Rolls on after a flick, slower and slower. In the middle, up and down slow as much as left and right.
        double f = 0.5 + Math.Clamp(src.Friction, 0, 100) / 100 * 9;
        p.Vx *= Math.Exp(-a.Dt * f); p.Vy *= Math.Exp(-a.Dt * f * Math.Pow(4, (src.VerticalFriction - 50) / 50));
        if (Math.Abs(p.Vx) + Math.Abs(p.Vy) < 600 * per) { p.Vx = p.Vy = 0; return; }
        x = p.Vx * a.Dt; y = p.Vy * a.Dt; _spinning = true;
    }

    static double Faster(HapticLevel l, double perSecond) => l == HapticLevel.Off ? 1 : 1 + (l switch { HapticLevel.Low => 0.4, HapticLevel.Medium => 0.9, _ => 1.8 }) * Math.Min(perSecond / 800, 2);

    /// <summary>x and y in pixels at 100 %, y up.</summary>
    void MoveMouse(Source src, Part p, double x, double y, double dt, LayoutFrame o)
    {
        if (src.Smoothing > 0)
        {
            // Spread out over a little time; none of the movement gets lost.
            p.BufX += x; p.BufY += y; double k = 1 - Math.Exp(-dt * 1000 / src.Smoothing); x = p.BufX * k; y = p.BufY * k; p.BufX -= x; p.BufY -= y;
            if (Math.Abs(p.BufX) + Math.Abs(p.BufY) > 0.3) _spinning = true;
        }
        if (x == 0 && y == 0) return;
        double by = src.Speed / 100 * Damp(src) * (dt > 0 ? Faster(src.Acceleration, Math.Sqrt(x * x + y * y) / dt) : 1);
        if (src.Rotation != 0) (x, y) = Turned(x, y, src.Rotation);
        (x, y) = Only(src, x, y);
        Pixels(src, p, x * by * (src.InvertX ? -1 : 1), y * by * src.VerticalScale / 100 * (src.InvertY ? -1 : 1), o);
    }

    /// <summary>Whole pixels go out, the rest waits for the next time.</summary>
    static void Pixels(Source src, Part p, double x, double y, LayoutFrame o)
    {
        p.RemX += x; p.RemY -= y;
        if (src.MoveThreshold > 1 && Math.Sqrt(p.RemX * p.RemX + p.RemY * p.RemY) < src.MoveThreshold) return;
        int ix = (int)p.RemX, iy = (int)p.RemY; p.RemX -= ix; p.RemY -= iy; o.Dx += ix; o.Dy += iy;
    }

    /// <summary>Degrees the camera should turn, y up, as mouse movement.</summary>
    void Degrees(Source src, Part p, double x, double y, double dt, LayoutFrame o)
    {
        if (x == 0 && y == 0) return;
        double k = _set!.DotsPerTurn / 360.0 * Damp(src) * (dt > 0 ? Faster(src.Acceleration, Math.Sqrt(x * x + y * y) / dt * 8) : 1);
        (x, y) = Only(src, x, y);
        bool raw = src.Behavior == Behavior.PadAngles;
        Pixels(src, p, x * k * (raw && src.InvertX ? -1 : 1), y * k * (raw ? src.VerticalScale / 100 * (src.InvertY ? -1 : 1) : 1), o);
    }

    /// <summary>A speed (1 is a full push at 100 %) as a stick, starting just past the dead zone games have.</summary>
    void AsStick(Source src, double x, double y, LayoutFrame o)
    {
        double d = Damp(src) * Faster(src.Acceleration, Math.Sqrt(x * x + y * y) * 800); if (src.Rotation != 0) (x, y) = Turned(x, y, src.Rotation);
        x *= src.Speed / 100 * d * (src.InvertX ? -1 : 1); y *= src.Speed / 100 * src.VerticalScale / 100 * d * (src.InvertY ? -1 : 1);
        (x, y) = Only(src, x, y);
        double m = Math.Sqrt(x * x + y * y);
        if (m <= 1e-4) return;
        double lx = src.MinX / 100, ly = src.MinY / 100;
        if (src.Precise && m < 0.05) { lx *= m / 0.05; ly *= m / 0.05; }
        double c = Curve(Math.Min(m, 1), src), least = Math.Sqrt(x / m * lx * (x / m * lx) + y / m * ly * (y / m * ly)), n = Math.Min(1, least + c * (1 - least));
        if (src.Out == StickOut.Mouse) return;
        AddStick(o, src.Out, (float)(x / m * n), (float)(y / m * n));
    }

    // ------------------------------------------------------------------ flick stick

    void Flick(Source src, Part p, in At a, LayoutFrame o)
    {
        double inner = src.DeadInner > 0 ? src.DeadInner / 100 : 0.8, ang = Math.Atan2(a.X, a.Y) * 180 / Math.PI, dot = _set!.DotsPerTurn / 360.0;
        if (p.Woke && a.Mag >= inner && !src.FlickOnAwake) p.Stepping = true; // already pushed as this came on: wait until it has been back
        if (a.Mag < inner) { p.Engaged = p.Stepping = false; p.SweepBuf = 0; }
        else if (!p.Stepping)
        {
            if (!p.Engaged)
            {
                p.Engaged = true; p.HomeMag = a.Mag;
                double to = ang, step = src.Snap switch { FlickSnap.Half => 180, FlickSnap.Quarter => 90, FlickSnap.Sixths => 60, FlickSnap.Eighths => 45, _ => 0 };
                if (step > 0) to = Math.Round(to / step) * step;
                if (Math.Abs(ang) <= src.FrontAngle || src.Snap == FlickSnap.Forward && Math.Abs(ang) <= Math.Max(src.FrontAngle, 15)) to = 0;
                p.FlickLeft = to; p.Vx = Math.Abs(to) / Math.Max(src.FlickMs, 1);
                if (to != 0) o.Tick(src.TurnHaptics, SideOf(a.Name));
            }
            else
            {
                double d = ang - p.Angle; if (d > 180) d -= 360; else if (d < -180) d += 360;
                if (Math.Abs(d) <= 0.2) ang = p.Angle;
                else
                {
                    // On its way back to the middle a stick wobbles: the faster it goes there, the less of that counts.
                    double home = a.Dt > 0 ? Math.Max(0, (p.HomeMag - a.Mag) / a.Dt) : 0;
                    if (src.ReleaseDamping > 0) d *= 1 - Math.Clamp(home * src.ReleaseDamping / 100 / 3, 0, 1);
                    p.SweepBuf += d * src.Sweep / 100;
                }
                p.HomeMag = a.Mag;
            }
            p.Angle = ang;
        }
        double turn = 0;
        if (p.FlickLeft != 0)
        {
            turn = Math.Min(Math.Abs(p.FlickLeft), Math.Max(p.Vx, 0.001) * a.Dt * 1000) * Math.Sign(p.FlickLeft);
            if (Math.Abs(p.FlickLeft) < 0.01) { turn = p.FlickLeft; p.FlickLeft = 0; } else p.FlickLeft -= turn;
        }
        if (p.SweepBuf != 0)
        {
            double k = src.SweepSmoothing > 0 ? 1 - Math.Exp(-a.Dt * 1000 / src.SweepSmoothing) : 1, sweep = p.SweepBuf * k; p.SweepBuf -= sweep; if (Math.Abs(p.SweepBuf) < 0.01) p.SweepBuf = 0; else _spinning = true;
            turn += sweep; p.TurnTicks += Math.Abs(sweep);
            if (p.TurnTicks >= Math.Max(src.TurnHapticDegrees, 1)) { p.TurnTicks = 0; o.Tick(src.TurnHaptics, SideOf(a.Name)); }
        }
        if (turn == 0) return;
        turn *= dot * (src.InvertX ? -1 : 1);
        if (src.Axis == OutAxis.Vertical) Pixels(src, p, 0, turn, o); else Pixels(src, p, turn, 0, o);
    }

    // ------------------------------------------------------------------ directions and buttons

    void Directions(string name, Source src, Part p, double x, double y, double mag, long now, LayoutFrame o)
    {
        var shape = src.Behavior == Behavior.Buttons && name == "Dpad" && src.Shape == DpadShape.Analog ? DpadShape.EightWay : src.Shape;
        double dead = Math.Clamp(src.Deadzone, 0, 95) / 100;
        int dir = 0;
        if (mag > Math.Max(dead, 0.02))
        {
            if (src.InvertX) x = -x; if (src.InvertY) y = -y;
            double ax = Math.Abs(x), ay = Math.Abs(y); bool h, v;
            switch (shape)
            {
                // The overlap is how much of the way between two directions gives both: 50 is an even eight ways, 0 four, 100 always both.
                case DpadShape.EightWay: case DpadShape.CrossGate:
                {
                    double part = shape == DpadShape.CrossGate ? Math.Clamp(src.Overlap, 0, 100) * 0.4 : Math.Clamp(src.Overlap, 0, 100), from = Math.Tan((45 - part / 100 * 45) * Math.PI / 180);
                    h = ax > ay * from; v = ay > ax * from; if (part <= 0) { h = ax > ay; v = !h; }
                    break;
                }
                case DpadShape.Analog:
                {
                    // Each way in pulses, longer the more it's pushed that way, for games that only take keys.
                    long at = now % Math.Max(src.PulseMs, 20); double on = src.PulseMs * Math.Clamp(src.PulsePercent, 1, 100) / 100, m = Math.Clamp((mag - dead) / Math.Max(1 - dead, 0.01), 0, 1), most = Math.Max(ax, ay);
                    bool Pulse(double part) => part > 0.05 * most && (part / Math.Max(mag, 0.01) * m >= 0.98 || at < on * Math.Min(1, part / most) * (0.5 + m * 1.5));
                    h = Pulse(ax); v = Pulse(ay); _spinning = true;
                    break;
                }
                default: h = ax > ay; v = !h; break;
            }
            if (h) dir |= x > 0 ? 1 : 2; if (v) dir |= y > 0 ? 4 : 8;
        }
        Press(name, src, p, dir, o);
    }

    void Press(string name, Source src, Part p, int dir, LayoutFrame o)
    {
        void One(int bit, string slot) { if ((dir & bit) == 0) return; _down.Add(slot); if (src.Repeat) _repeats[slot] = src.RepeatMs; }
        One(1, Slots.Right(name)); One(2, Slots.Left(name)); One(4, Slots.Up(name)); One(8, Slots.Down(name));
        if (dir != p.Dir) { if ((dir & ~p.Dir) != 0) o.Tick(src.Haptics, SideOf(name)); p.Dir = dir; }
    }

    /// <summary>Four round buttons on a trackpad or around a stick; a thumb between two presses both.</summary>
    void FourButtons(string name, Source src, Part p, in At a, LayoutFrame o)
    {
        int dir = 0;
        if (a.Pad ? a.Touch : a.Mag > Math.Max(src.Deadzone / 100, 0.02))
        {
            double x = src.InvertX ? -a.X : a.X, y = src.InvertY ? -a.Y : a.Y, far = 0.3 + src.ButtonDistance / 100 * 0.6, size = 0.2 + src.ButtonSize / 100 * 0.6;
            bool In(double bx, double by) => (x - bx) * (x - bx) + (y - by) * (y - by) <= size * size;
            dir = (In(far, 0) ? 1 : 0) | (In(-far, 0) ? 2 : 0) | (In(0, far) ? 4 : 0) | (In(0, -far) ? 8 : 0);
        }
        Press(name, src, p, dir, o);
    }

    // ------------------------------------------------------------------ wheel and swipes

    void Wheel(string name, Source src, Part p, in At a, LayoutFrame o)
    {
        double sp = src.Speed / 100, notches = 0;
        if (src.Way == ScrollWay.Circular)
        {
            if (a.Mag < 0.35 || !a.Touch) p.Engaged = false;
            else
            {
                double ang = Math.Atan2(a.X, a.Y) * 180 / Math.PI;
                if (p.Engaged) { double d = ang - p.Angle; if (d > 180) d -= 360; else if (d < -180) d += 360; notches = -d / 15 * sp; } // clockwise is down
                p.Engaged = true; p.Angle = ang;
            }
        }
        else if (a.Pad) notches = (src.Way == ScrollWay.Vertical ? a.My : -a.Mx) * sp / 12 / 120;
        else { double v = src.Way == ScrollWay.Vertical ? a.Y : -a.X; if (Math.Abs(v) > 0.15) { notches = v * Math.Abs(v) * 25 * sp * a.Dt; _spinning = true; } }
        if (src.InvertY) notches = -notches;
        if (src.Momentum && a.Pad)
        {
            if (a.Touch) { if (a.Dt > 0) p.WheelV = p.WheelV * 0.6 + notches / a.Dt * 0.4; }
            else if (Math.Abs(p.WheelV) > 0.8) { p.WheelV *= Math.Exp(-a.Dt * (0.5 + src.Friction / 100 * 9)); notches = p.WheelV * a.Dt; _spinning = true; }
            else p.WheelV = 0;
        }
        p.Wheel += notches;
        for (; p.Wheel >= 1; p.Wheel--) Notch(name, src, p, true, o, a.Now);
        for (; p.Wheel <= -1; p.Wheel++) Notch(name, src, p, false, o, a.Now);
    }

    /// <summary>A short press by itself. False while the one before of the same kind isn't over yet: without a gap a game would see one long press.</summary>
    bool Tap(string slot, Part p, long now)
    {
        if (p.PulseOf == slot && now < p.PulseFree) return false;
        _pulses[slot] = now + PulseMs; p.PulseOf = slot; p.PulseFree = now + PulseMs + 40; return true;
    }

    /// <summary>One notch of a wheel. Scrolling can go faster than a button can be pressed, so that goes straight out.</summary>
    void Notch(string name, Source src, Part p, bool up, LayoutFrame o, long now)
    {
        string slot = up ? Slots.ScrollUp(name) : Slots.ScrollDown(name);
        if (src.ListItems > 0)
        {
            // Along a row of commands: down is the next one.
            int to = p.ListAt < 0 ? up ? src.ListItems - 1 : 0 : p.ListAt + (up ? -1 : 1);
            if (to < 0 || to >= src.ListItems) { if (!src.ListWrap) return; to = (to + src.ListItems) % src.ListItems; }
            p.ListAt = to; slot = Slots.List(name, to);
        }
        o.Tick(src.Haptics, SideOf(name));
        var c = CommandsOf(slot);
        if (c is not { Count: > 0 }) return;
        if (c.Count == 1 && c[0].Do is { Count: 1 } d && d[0] is "Key:WheelUp" or "Key:WheelDown") { o.Scroll += c[0].Do[0] == "Key:WheelUp" ? 120 : -120; o.Tick(c[0].Haptics, SideOf(name)); }
        else Tap(slot, p, now);
    }

    void Swipes(string name, Source src, Part p, in At a, LayoutFrame o)
    {
        long at = a.Now;
        void Give(int dir) { if (Tap(dir switch { 1 => Slots.Right(name), 2 => Slots.Left(name), 4 => Slots.Up(name), _ => Slots.Down(name) }, p, at)) o.Tick(src.Haptics, SideOf(name)); }
        if (!a.Pad)
        {
            int to = a.Mag < Math.Max(src.Deadzone / 100, 0.1) ? 0 : Math.Abs(a.X) > Math.Abs(a.Y) ? a.X > 0 != src.InvertX ? 1 : 2 : a.Y > 0 != src.InvertY ? 4 : 8;
            if (to != 0) _spinning = true;
            if (to != p.Dir) { p.Dir = to; p.ShownAt = a.Now; if (to != 0) Give(to); }
            else if (to != 0 && src.Momentum && a.Now - p.ShownAt > 250) { p.ShownAt = a.Now; Give(to); }
            return;
        }
        var (mx, my) = src.Rotation != 0 ? Turned(a.Mx, a.My, src.Rotation) : (a.Mx, a.My);
        if (a.Touch && !a.LetGo) { if (a.Dt > 0) { p.Vx = p.Vx * 0.6 + mx / a.Dt * 0.4; p.Vy = p.Vy * 0.6 + my / a.Dt * 0.4; } }
        else
        {
            double f = Math.Exp(-a.Dt * (0.5 + src.Friction / 100 * 9)); p.Vx *= f; p.Vy *= f;
            if (src.Momentum && Math.Abs(p.Vx) + Math.Abs(p.Vy) > 12000) { mx = p.Vx * a.Dt; my = p.Vy * a.Dt; _spinning = true; } else { p.Vx = p.Vy = p.SaveX = p.SaveY = 0; p.Dir = 0; return; }
        }
        double k = src.Speed / 100 * Damp(src); p.SaveX += mx * k * (src.InvertX ? -1 : 1); p.SaveY += my * k * src.VerticalScale / 100 * (src.InvertY ? -1 : 1);
        const double far = 9000;
        if (Math.Max(Math.Abs(p.SaveX), Math.Abs(p.SaveY)) < far) return;
        int way = Math.Abs(p.SaveX) > Math.Abs(p.SaveY) ? p.SaveX > 0 ? 1 : 2 : p.SaveY > 0 ? 4 : 8; p.SaveX = p.SaveY = 0;
        // Without momentum a swipe counts once, until one goes another way.
        if (src.Momentum || way != p.Dir) Give(way);
        p.Dir = way;
    }

    // ------------------------------------------------------------------ part of the screen

    static void Region(Source src, Part p, in At a, LayoutFrame o)
    {
        bool on = a.Pad ? a.Touch : a.Mag > 0.05;
        // A square part of the screen, so a circle of the thumb is a circle there: the width is measured in heights (16:9).
        double half = src.RegionSize / 200, x = src.X / 100, y = src.Y / 100;
        if (on)
        {
            if (!p.Engaged) o.SavePoint = src.SnapBack;
            bool first = !p.Engaged && src.SnapStart; p.Engaged = true;
            double k = first ? 0 : 1;
            o.Point = (Math.Clamp(x + (src.InvertX ? -a.X : a.X) * k * half * 9 / 16 * src.HorizontalScale / 100, 0, 1), Math.Clamp(y - (src.InvertY ? -a.Y : a.Y) * k * half * src.VerticalScale / 100, 0, 1));
        }
        else if (p.Engaged) { p.Engaged = false; if (src.SnapBack) o.BackPoint = true; else if (!a.Pad) o.Point = (x, y); }
    }

    // ------------------------------------------------------------------ on-screen menus

    /// <summary>Columns of a grid with this many buttons.</summary>
    public static int Columns(int items) => items switch { <= 1 => 1, <= 4 => 2, <= 9 => 3, _ => 4 };

    void Menu(string name, Source src, Part p, in At a, LayoutFrame o)
    {
        var m = _layout!.MenuOf(src.Menu); if (m == null || m.Items.Count == 0) { p.Engaged = false; return; }
        int n = m.Kind == MenuKind.Radial ? m.Items.Count : Math.Min(m.Items.Count, 16), was = p.Picked; bool dpad = name == "Dpad";
        for (int i = 0; i < n; i++) _menuSlots[Slots.Item(name, i)] = m.Items[i];
        if (m.Center.Count > 0) _menuSlots[Slots.Center(name)] = m.Center;
        string SlotAt(int i) => i == -2 ? Slots.Center(name) : Slots.Item(name, i);
        bool click = a.Click || Slots.AnyHeld(_now, src.PickWith), open, use;
        double sp = Math.Max(src.Speed, 10) / 100, x = Math.Clamp(a.X * sp, -1, 1), y = Math.Clamp(a.Y * sp, -1, 1), dead = Math.Clamp(m.Deadzone, 5, 95) / 100;

        if (m.Kind == MenuKind.Hotbar && !a.Pad)
        {
            // Left and right move along the bar, the click (or up and down on the D-pad) uses what's picked.
            int step = Math.Abs(x) > Math.Max(dead, 0.5) && Math.Abs(x) > Math.Abs(y) ? Math.Sign(x) : 0;
            bool shown = a.Now - p.ShownAt < 1500;
            if (p.Picked < 0 || p.Picked >= n || !shown && m.Recenter) p.Picked = m.Recenter ? (n - 1) / 2 : 0;
            if (step != 0 && !p.Stepping) { if (shown) p.Picked = m.Wrap ? (p.Picked + step + n) % n : Math.Clamp(p.Picked + step, 0, n - 1); p.ShownAt = a.Now; }
            p.Stepping = step != 0 || p.Stepping && Math.Abs(x) > 0.3;
            use = dpad ? Math.Abs(y) > 0.6 || click : click;
            if (use || p.Stepping) p.ShownAt = a.Now;
            open = a.Now - p.ShownAt < 1500;
            if (use && open) p.Moved = true;
            else if (p.Moved) { p.Moved = false; if (m.CloseAfter) { p.ShownAt = long.MinValue / 2; open = false; } }
            if (open) _spinning = true;
            if (src.Pick is MenuPick.TouchRelease && p.Engaged && !open && !m.CloseAfter) _pulses[SlotAt(p.Picked)] = a.Now + PulseMs;
            if (src.Pick == MenuPick.Release) { if (p.Double && !use && open) _pulses[SlotAt(p.Picked)] = a.Now + PulseMs; p.Double = use; use = false; }
            if (src.Pick == MenuPick.Always && open) use = true;
            if (src.Pick == MenuPick.TouchRelease) use = false;
            p.Engaged = open;
        }
        else
        {
            // Once an item was used, a bar that closes after that stays shut until the thumb comes back.
            open = a.Pad ? a.Touch : a.Mag > dead;
            if (!open) p.Moved = false; if (p.Moved && m.CloseAfter) open = false;
            if (open)
            {
                double mag = Math.Sqrt(x * x + y * y);
                if (m.Kind == MenuKind.Radial) p.Picked = mag > (m.Center.Count > 0 || a.Pad ? 0.35 : 0) ? (int)Math.Floor(((Math.Atan2(x, y) / (2 * Math.PI) + 1) % 1) * n + 0.5) % n : m.Center.Count > 0 ? -2 : -1;
                else if (m.Kind == MenuKind.Hotbar) p.Picked = Math.Clamp((int)((x + 1) / 2 * n), 0, n - 1);
                else { int cols = Columns(n), rows = (n + cols - 1) / cols; p.Picked = Math.Min(Math.Clamp((int)((1 - y) / 2 * rows), 0, rows - 1) * cols + Math.Clamp((int)((x + 1) / 2 * cols), 0, cols - 1), n - 1); }
            }
            if (!open && p.Engaged && src.Pick == MenuPick.TouchRelease && was != -1) _pulses[SlotAt(was)] = a.Now + PulseMs;
            bool pressed = open && (click || dpad && src.PickWith.Count == 0);
            if (src.Pick == MenuPick.Release && p.Double && !pressed && was != -1) _pulses[SlotAt(was)] = a.Now + PulseMs;
            if (p.Double && !pressed && m.CloseAfter) p.Moved = true;
            p.Double = pressed; p.Engaged = open;
            use = open && (src.Pick == MenuPick.Always || src.Pick == MenuPick.Click && pressed);
            if (!open) p.Picked = -1;
        }
        // The click picks here, so it isn't also a button.
        if (src.Pick is MenuPick.Click or MenuPick.Release && Slots.Click(name) is { Length: > 0 } c) _down.Remove(c);
        if (!open) return;
        if (use && p.Picked != -1) _down.Add(SlotAt(p.Picked));
        if (p.Picked != was && was != -1) o.Tick(src.Haptics, SideOf(name));
        o.Menu = new MenuLook(name, m, p.Picked);
    }
}
