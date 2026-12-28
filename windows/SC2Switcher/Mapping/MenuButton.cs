using SC2Switcher.Controller;

namespace SC2Switcher.Mapping;

public enum MenuPress { Press, Hold, Double }

/// <summary>What opens the controller menu on one kind of controller. Home unless something else was picked.</summary>
public sealed class MenuButton
{
    public List<Control> Buttons { get; set; } = new() { Control.Steam };
    public MenuPress Press { get; set; }
    /// <summary>Home by itself opens the menu as well.</summary>
    public bool HomeToo { get; set; } = true;

    [System.Text.Json.Serialization.JsonIgnore] public bool IsHome => Buttons.Count == 0 || Buttons.Count == 1 && Buttons[0] == Control.Steam && Press == MenuPress.Press;
    /// <summary>A press of Home opens the menu. Never lost by accident: with nothing else picked, it's always on.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool HomeOpens => HomeToo || IsHome;

    static readonly (Control C, TritonButtons B)[] Bits =
    {
        (Control.A, TritonButtons.A), (Control.B, TritonButtons.B), (Control.X, TritonButtons.X), (Control.Y, TritonButtons.Y), (Control.LB, TritonButtons.LB), (Control.RB, TritonButtons.RB),
        (Control.L3, TritonButtons.L3), (Control.R3, TritonButtons.R3), (Control.View, TritonButtons.Back), (Control.Menu, TritonButtons.Start), (Control.Steam, TritonButtons.Steam), (Control.QAM, TritonButtons.QAM),
        (Control.DpadUp, TritonButtons.DpadUp), (Control.DpadDown, TritonButtons.DpadDown), (Control.DpadLeft, TritonButtons.DpadLeft), (Control.DpadRight, TritonButtons.DpadRight),
        (Control.L4, TritonButtons.L4), (Control.R4, TritonButtons.R4), (Control.L5, TritonButtons.L5), (Control.R5, TritonButtons.R5),
        (Control.LeftPadClick, TritonButtons.LeftPadClick), (Control.RightPadClick, TritonButtons.RightPadClick),
    };
    /// <summary>The buttons that can open the menu, of the ones held now.</summary>
    public static List<Control> Held(TritonButtons b) => Bits.Where(x => (b & x.B) != 0).Select(x => x.C).ToList();
    public static TritonButtons Mask(IEnumerable<Control> c) { TritonButtons m = 0; foreach (var x in c) foreach (var (k, b) in Bits) if (k == x) m |= b; return m; }

    /// <summary>Buttons the menus themselves are worked with can't open the menu with a single press, or nothing could be picked in them any more.</summary>
    public static bool NeededInMenus(Control c) => c is Control.A or Control.B or Control.X or Control.Y or Control.LB or Control.RB or Control.DpadUp or Control.DpadDown or Control.DpadLeft or Control.DpadRight;

    /// <summary>Whether this can be used as it is.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool Works => Mask(Buttons) != 0 && !(Buttons.Count == 1 && Press == MenuPress.Press && NeededInMenus(Buttons[0]));
}

/// <summary>Notices the press that opens the menu. Nothing here touches a device, so it has tests.</summary>
public sealed class MenuTrigger
{
    public const int HoldMs = 500, DoubleMs = 350;
    TritonButtons _eaten; bool _was, _fired; long _downAt, _upAt = long.MinValue / 2;

    /// <summary>
    /// True when the menu should open. eaten: the buttons that must reach neither a menu nor the game. For a single press that's the button
    /// itself, always; for a hold, a double press or two buttons it starts once the menu opens, so until then they work as usual.
    /// </summary>
    public bool Step(MenuButton m, TritonButtons held, long now, out TritonButtons eaten)
    {
        var mask = MenuButton.Mask(m.Buttons);
        bool all = mask != 0 && (held & mask) == mask, fire = false;
        if (all && !_was)
        {
            fire = m.Press == MenuPress.Press || m.Press == MenuPress.Double && now - _upAt <= DoubleMs;
            _downAt = now; _fired = fire; _upAt = long.MinValue / 2;
        }
        else if (all && !_fired && m.Press == MenuPress.Hold && now - _downAt >= HoldMs) fire = _fired = true;
        else if (!all && _was && !_fired && now - _downAt <= DoubleMs) _upAt = now;
        _was = all;
        if (fire) _eaten |= mask;
        else if (m.Press == MenuPress.Press && m.Buttons.Count == 1) _eaten |= mask & held;
        _eaten &= held;
        eaten = _eaten;
        return fire;
    }
    /// <summary>Held, and time alone can make it open.</summary>
    public bool Waiting => _was && !_fired;
    public void Reset() { _was = _fired = false; _eaten = 0; _upAt = long.MinValue / 2; }
}
