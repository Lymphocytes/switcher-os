namespace SC2Switcher.Shell;

/// <summary>
/// The question before Restart, Shut down and Sign out while programs are open. Windows only shows its own warning while its desktop
/// is running: without it, a program that refuses to close is closed anyway. Apart from Windows, so it can be checked by the tests.
/// </summary>
public static class StillOpenRule
{
    /// <summary>The press that opened the question can arrive twice: it must not answer it.</summary>
    const int GuardMs = 350;

    /// <param name="exe">The program a window belongs to. Folder windows have nothing to save.</param>
    public static bool Counts(string exe) => !exe.Equals("explorer", StringComparison.OrdinalIgnoreCase);

    public static bool Asks(int windows) => windows > 0;

    /// <param name="programs">The program's name for each open window.</param>
    public static string Text(IReadOnlyCollection<string> programs)
    {
        var names = programs.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return names.Count == 1
            ? names[0] + " is still open. Anything you haven't saved in it is lost."
            : names.Count + " programs are still open. Anything you haven't saved in them is lost.";
    }

    public static bool Answers(long askedAt, long now) => now - askedAt >= GuardMs;
}
