using SC2Switcher.Controller;

namespace SC2Switcher.Mapping;

/// <summary>The gyro. Right and up are positive; x of the controller is to the right, y to its front edge and z out of its face.</summary>
public sealed partial class LayoutRun
{
    double _tiltX, _tiltY, _owedX, _owedY, _upX, _upY, _upZ, _slowX, _slowY; bool _gyroOn, _gyroPrev, _gyroWas; long _gyroStopped;

    void ReleaseGyro() { _tiltX = _tiltY = _owedX = _owedY = _slowX = _slowY = 0; _gyroWas = false; }

    void Gyro(in TritonState s, LayoutFrame o, double dt, long now)
    {
        const double scale = 2000.0 / 32768.0; // degrees a second
        double gx = s.GyroX * scale, gy = s.GyroY * scale, gz = s.GyroZ * scale;
        if (s.HasImu) Gravity(s, gx, gy, gz, dt);
        var src = SourceOf("Gyro"); var p = _parts["Gyro"];
        if (!ReferenceEquals(p.S, src)) { p = _parts["Gyro"] = new Part { S = src }; ReleaseGyro(); }
        if (src == null || src.Behavior == Behavior.None || !s.HasImu) return;

        bool held = src.GyroAll ? Slots.AllHeld(s, src.GyroButtons) : Slots.AnyHeld(s, src.GyroButtons);
        if (held && !_gyroPrev) _gyroOn = !_gyroOn;
        _gyroPrev = held;
        bool on = src.When switch { GyroWhen.Always => true, GyroWhen.Hold => held, GyroWhen.HoldOff => !held, _ => _gyroOn };
        if (on != _gyroWas)
        {
            if (on && src.GyroTick is GyroTick.Start or GyroTick.Both || !on && src.GyroTick is GyroTick.Stop or GyroTick.Both) o.Tick(src.Haptics == HapticLevel.Off ? HapticLevel.Medium : src.Haptics, 1);
            if (on) { _tiltX = _tiltY = 0; if (src.CatchUp != CatchUp.Always) _owedX = _owedY = 0; }
            _gyroWas = on; _gyroStopped = now;
        }
        // On a D-pad, a menu or a stick that's leaned, how far counts and not how fast.
        bool leans = src.Behavior is Behavior.GyroDeflect or Behavior.Dpad or Behavior.Menu;
        var (x, y) = on ? Flat(src, gx, gy, gz) : (0, 0);
        if (leans) { if (on) Lean(src, p, x, y, dt, now, o); else if (src.Behavior == Behavior.Menu) Menu("Gyro", src, p, new At("Gyro", 0, 0, 0, 0, 0, false, false, true, true, dt, now), o); return; }

        if (on)
        {
            bool plain = src.Behavior is Behavior.Mouse or Behavior.MouseJoystick;
            if (plain) { if (Math.Abs(x) < src.GyroDeadzone) x = 0; if (Math.Abs(y) < src.GyroDeadzone) y = 0; }
            else
            {
                double v = Math.Sqrt(x * x + y * y), dead = src.GyroDeadzone, k = v <= dead ? 0 : dead > 0 && v < 2 * dead ? 2 * (v - dead) / v : 1;
                if (src.PreciseBelow > 0 && v < src.PreciseBelow) k *= v / src.PreciseBelow;
                x *= k; y *= k;
            }
            if (src.Mixer < 0) y *= 1 + src.Mixer / 100; else x *= 1 - src.Mixer / 100;
            // Leaned to a side: a command of its own.
            double roll = Math.Atan2(-_upX, _upZ == 0 && _upX == 0 ? 1 : _upZ) * 180 / Math.PI;
            if (roll > src.LeanAt) _down.Add(Slots.LeanRight("Gyro")); else if (roll < -src.LeanAt) _down.Add(Slots.LeanLeft("Gyro"));
            if (dt > 0) { double k = Math.Clamp(dt * 40, 0, 1); _slowX += (x - _slowX) * k; _slowY += (y - _slowY) * k; }
        }
        else if (src.GyroMomentum && Math.Abs(_slowX) + Math.Abs(_slowY) > 2)
        {
            _slowX *= Math.Exp(-dt * (0.5 + src.Friction / 100 * 9)); _slowY *= Math.Exp(-dt * (0.5 + src.VerticalFriction / 100 * 9)); x = _slowX; y = _slowY; _spinning = true;
        }
        else
        {
            _slowX = _slowY = 0;
            if (src.Behavior != Behavior.GyroCamera || src.CatchUp != CatchUp.Always || _owedX == 0 && _owedY == 0) return;
        }

        switch (src.Behavior)
        {
            case Behavior.Mouse: MoveMouse(src, p, x * dt * 12, y * dt * 12, dt, o); break;
            case Behavior.MouseJoystick: AsStick(src, x / 120, y / 120, o); break;
            case Behavior.Swipe: Swipes("Gyro", src, p, new At("Gyro", 0, 0, 0, (int)(x * dt * 600), (int)(y * dt * 600), true, false, true, false, dt, now), o); break;
            case Behavior.GyroMouse:
            {
                double real = _set!.DotsPerTurn / 360.0 / 1; // one degree of the hands is one in the game, at 100 %
                MoveMouse(src, p, x * dt * real, y * dt * real, dt, o); break;
            }
            case Behavior.GyroCamera: Camera(src, x, y, dt, o); break;
        }
    }

    /// <summary>Which way is up, from what the controller feels, kept steady by how it turns.</summary>
    void Gravity(in TritonState s, double gx, double gy, double gz, double dt)
    {
        double ax = s.AccelX, ay = s.AccelY, az = s.AccelZ, m = Math.Sqrt(ax * ax + ay * ay + az * az);
        if (m < 1000) { if (_upX == 0 && _upY == 0 && _upZ == 0) _upZ = 1; return; }
        ax /= m; ay /= m; az /= m;
        if (_upX == 0 && _upY == 0 && _upZ == 0) { _upX = ax; _upY = ay; _upZ = az; return; }
        double r = Math.PI / 180 * dt, wx = gx * r, wy = gy * r, wz = gz * r; // something fixed outside turns the other way
        double x = _upX - (wy * _upZ - wz * _upY), y = _upY - (wz * _upX - wx * _upZ), z = _upZ - (wx * _upY - wy * _upX), k = Math.Clamp(dt * 3, 0, 1);
        x += (ax - x) * k; y += (ay - y) * k; z += (az - z) * k; m = Math.Sqrt(x * x + y * y + z * z); if (m < 1e-6) return;
        _upX = x / m; _upY = y / m; _upZ = z / m;
    }

    /// <summary>A turn of the controller as left and right, up and down, in degrees a second.</summary>
    (double X, double Y) Flat(Source src, double gx, double gy, double gz)
    {
        double turn = -gz, roll = gy, pitch = gx;
        switch (src.Space)
        {
            case GyroSpace.Roll: return (roll, pitch);
            case GyroSpace.YawAndRoll: return (turn + roll * src.RollShare / 100, pitch);
            case GyroSpace.Local:
            {
                double a = src.AxisTilt * Math.PI / 180, c = Math.Cos(a), n = Math.Sin(a);
                return (turn * c + roll * n + (roll * c - turn * n) * src.OtherAxis / 100, pitch);
            }
            case GyroSpace.Player:
            {
                double w = -(gy * _upY + gz * _upZ); return (Math.Sign(w) * Math.Min(Math.Abs(w) * 1.41, Math.Sqrt(gy * gy + gz * gz)), pitch);
            }
            case GyroSpace.World:
            {
                // Up and down round the line that's level, from left to right. Held on its side there's no such line, so then there's none.
                double w = -(gx * _upX + gy * _upY + gz * _upZ), lx = 1 - _upX * _upX, ly = -_upX * _upY, lz = -_upX * _upZ, m = Math.Sqrt(lx * lx + ly * ly + lz * lz);
                return (w, m < 0.3 ? 0 : (gx * lx + gy * ly + gz * lz) / m * Math.Clamp((m - 0.3) / 0.3, 0, 1));
            }
            case GyroSpace.Pointer:
            {
                // Where the front edge points, seen upright however the controller is leaned.
                double side = Math.Sqrt(_upX * _upX + _upZ * _upZ); if (side < 0.1) return (turn, pitch);
                double c = _upZ / side, n = -_upX / side; return (turn * c + pitch * n, pitch * c - turn * n);
            }
            default: return (turn, pitch);
        }
    }

    /// <summary>The stick that turns a game's camera as fast as the controller turns, if MaxTurn is what the camera does at a full push.</summary>
    void Camera(Source src, double x, double y, double dt, LayoutFrame o)
    {
        double k = src.Speed / 100 * Damp(src) * Faster(src.Acceleration, Math.Sqrt(x * x + y * y) * 6);
        if (src.Rotation != 0) (x, y) = Turned(x, y, src.Rotation);
        x *= k * (src.InvertX ? -1 : 1); y *= k * src.VerticalScale / 100 * (src.InvertY ? -1 : 1); (x, y) = Only(src, x, y);
        double top = Math.Max(src.MaxTurn, 10);
        if (src.CatchUp != CatchUp.Off && dt > 0)
        {
            // What the camera was too slow for is made up for afterwards.
            double wantX = x + _owedX / dt, wantY = y + _owedY / dt, w = Math.Sqrt(wantX * wantX + wantY * wantY), f = w > top ? top / w : 1;
            x = wantX * f; y = wantY * f; _owedX = Math.Clamp((wantX - x) * dt, -90, 90); _owedY = Math.Clamp((wantY - y) * dt, -90, 90);
            if (Math.Abs(_owedX) + Math.Abs(_owedY) > 0.01) _spinning = true; else _owedX = _owedY = 0;
        }
        double v = Math.Sqrt(x * x + y * y); if (v <= Math.Max(src.MinTurn, 0.01)) return;
        double n = Math.Pow(Math.Clamp((v - src.MinTurn) / Math.Max(top - src.MinTurn, 1), 0, 1), Math.Clamp(src.CurveCustom, 10, 400) / 100), lo = src.MinOut / 100, hi = src.MaxOut / 100;
        n = lo + (hi - lo) * n; AddStick(o, src.Out, x / v * n, y / v * n);
    }

    /// <summary>How far the controller is leaned, as a stick, a D-pad or a place in a menu.</summary>
    void Lean(Source src, Part p, double x, double y, double dt, long now, LayoutFrame o)
    {
        double full = Math.Max(src.TiltMax, 5);
        _tiltX += x * dt; _tiltY += y * dt;
        if (src.LockEdges || src.DragCenter)
        {
            // Past the edge it stays there. Dragged: it starts back as soon as you do; if not, only from where the edge was.
            double most = src.DragCenter ? full : 170; _tiltX = Math.Clamp(_tiltX, -most, most); _tiltY = Math.Clamp(_tiltY, -most, most);
        }
        else { if (_tiltX > 180) _tiltX -= 360; else if (_tiltX < -180) _tiltX += 360; if (_tiltY > 180) _tiltY -= 360; else if (_tiltY < -180) _tiltY += 360; }
        double lx = _tiltX, ly = _tiltY;
        if (!src.RollFromHere && src.Space is GyroSpace.Roll or GyroSpace.YawAndRoll) lx = Math.Atan2(-_upX, _upZ == 0 && _upX == 0 ? 1 : _upZ) * 180 / Math.PI;
        if (!src.FromHere) ly = Math.Atan2(_upY, Math.Sqrt(_upX * _upX + _upZ * _upZ)) * 180 / Math.PI - src.Horizon;
        if (src.Rotation != 0) (lx, ly) = Turned(lx, ly, src.Rotation);
        if (src.Mixer < 0) ly *= 1 + src.Mixer / 100; else lx *= 1 - src.Mixer / 100;
        double m = Math.Sqrt(lx * lx + ly * ly), n = m <= src.TiltMin ? 0 : Math.Clamp((m - src.TiltMin) / Math.Max(full - src.TiltMin, 1), 0, 1);
        double ux = m > 0 ? lx / m * n : 0, uy = m > 0 ? ly / m * n : 0;
        switch (src.Behavior)
        {
            case Behavior.Dpad: RingOf("Gyro", src, n, false); Directions("Gyro", src, p, ux, uy, n, now, o); break;
            case Behavior.Menu: Menu("Gyro", src, p, new At("Gyro", ux, uy, n, 0, 0, true, false, true, false, dt, now), o); break;
            default:
                if (n <= 0) break;
                double c = Math.Pow(n, Math.Clamp(src.CurveCustom, 10, 400) / 100), lo = src.MinOut / 100, hi = src.MaxOut / 100, by = (lo + (hi - lo) * c) / n;
                var (ax, ay) = Only(src, ux * by * (src.InvertX ? -1 : 1), uy * by * (src.InvertY ? -1 : 1)); AddStick(o, src.Out, ax, ay);
                break;
        }
    }
}
