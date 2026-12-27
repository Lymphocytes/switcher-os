namespace SwitcherOS.Updating;

/// <summary>What is going on that an update would cut off. It closes the switcher (and with it a game's controller and work in Files),
/// Switcher Browser and Link to Switch.</summary>
public readonly record struct InUse(bool Game, bool Browser, bool Files, bool Link)
{
    /// <summary>What the update waits for, in words that follow "it waits until". Null when nothing is in the way.</summary>
    public string? Until => Game ? "the game is closed" : Files ? "Files is done" : Browser ? "Switcher Browser is closed" : Link ? "Link to Switch isn't in use" : null;
}

public static class WaitRule
{
    /// <summary>Whether nobody is using the PC through the switcher: in game mode a minute and a half on Home, on the desktop ten minutes without a switcher screen open.
    /// idle: how long no controller, mouse or keyboard was touched. fullscreen: something in front fills the screen (a film, a game with or without its own profile).</summary>
    public static bool Quiet(bool gameMode, bool onHome, bool screenOpen, bool fullscreen, long idleMs) =>
        gameMode ? onHome && idleMs >= 90_000 : !screenOpen && !fullscreen && idleMs >= 600_000;
}
