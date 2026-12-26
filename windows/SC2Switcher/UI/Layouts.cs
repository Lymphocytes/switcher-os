namespace SC2Switcher.UI;

/// <summary>What the switcher needs from whatever stands in for Home.</summary>
internal interface IHome
{
    bool Visible { get; }
    bool NavOpen { get; }
    bool IsInFront { get; }
    void ShowHome();
    void CloseHome();
    void PinsChanged();
    void GamesChanged();
    void ShowToast(string text);
}

/// <summary>What the switcher needs from the Home-button menu.</summary>
internal interface IGuide
{
    bool Visible { get; }
    void ShowMenu();
    void HideMenu();
}

/// <summary>The rest of the switcher, for a layout that brings its own Home and menu.</summary>
internal sealed class LayoutParts
{
    public Engine Engine = null!;
    public Action ShowHome = () => { }, OpenLibrary = () => { }, OpenTasks = () => { }, OpenControllerSettings = () => { }, OpenMenu = () => { }, OpenApps = () => { },
        Desktop = () => { }, OpenSettings = () => { }, OpenBrowser = () => { }, AddFromApps = () => { }, AddFromFile = () => { }, MenuShown = () => { }, MenuHidden = () => { };
    public Action<string> OpenSection = _ => { }, SearchWeb = _ => { };
    public Func<bool> GameMode = () => false;
}

/// <summary>A theme can come with a layout of its own. None of the built-in themes has one: they all use the same Home and menu.</summary>
internal static partial class Layouts
{
    /// <summary>Makes the Home and menu of a theme's own layout, or null when the theme uses the usual ones. Asked once per theme.</summary>
    public static Func<Look, LayoutParts, (IHome Home, IGuide Guide)?>? Make;
    /// <summary>Pictures of a layout's screens, for checking.</summary>
    public static Action<Engine, string>? Render;

    /// <summary>Called once at the start, with the settings just read.</summary>
    public static Action<Config>? Starting;

    static readonly Dictionary<Look, (IHome, IGuide)?> _made = new();
    public static (IHome Home, IGuide Guide)? For(Look l, LayoutParts parts)
    {
        if (Make == null) return null;
        if (!_made.TryGetValue(l, out var m)) _made[l] = m = Make(l, parts);
        return m;
    }
}
