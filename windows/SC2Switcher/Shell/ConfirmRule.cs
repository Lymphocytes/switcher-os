namespace SC2Switcher.Shell;

/// <summary>"Press A again to shut down". Apart from Windows, so it can be checked by the tests.</summary>
public static class ConfirmRule
{
    public enum Next { Ask, Ignore, Go }
    /// <summary>How long the question stands.</summary>
    public const int StandsMs = 3000;
    /// <summary>A second press this soon is the first one bouncing or an impatient double press, not an answer.</summary>
    const int GuardMs = 350;

    /// <param name="asked">The question on screen is about this same row.</param>
    /// <param name="until">When the question goes away (it came up StandsMs before that).</param>
    public static Next Press(bool asked, long until, long now) => !asked || now > until ? Next.Ask : now - (until - StandsMs) < GuardMs ? Next.Ignore : Next.Go;
}
