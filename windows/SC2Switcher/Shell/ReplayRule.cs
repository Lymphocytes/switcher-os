namespace SC2Switcher.Shell;

/// <summary>The parts of the replay menu that are only words, numbers and names of files.</summary>
internal static class ReplayRule
{
    /// <summary>How long a replay can be, in seconds. AMD Software goes up to 20 minutes, the Game Bar up to 10.</summary>
    static readonly int[] All = { 15, 30, 60, 120, 180, 300, 600, 900, 1200 };
    public static int[] Lengths(bool amd) => amd ? All : All.Where(s => s <= 600).ToArray();

    /// <summary>The next length up or down. One set elsewhere that isn't in the list goes to its neighbour.</summary>
    public static int Step(int now, int d, bool amd)
    {
        var l = Lengths(amd);
        return d > 0 ? l.FirstOrDefault(s => s > now, l[^1]) : l.LastOrDefault(s => s < now, l[0]);
    }

    /// <summary>"30 seconds", "2 minutes", "1 minute 15 seconds".</summary>
    public static string Say(int seconds)
    {
        int m = seconds / 60, s = seconds % 60;
        string min = m == 1 ? "1 minute" : m + " minutes", sec = s == 1 ? "1 second" : s + " seconds";
        return m == 0 ? sec : s == 0 ? min : min + " " + sec;
    }
    /// <summary>After "the last": "the last minute", not "the last 1 minute".</summary>
    public static string Last(int seconds) => seconds == 60 ? "last minute" : "last " + Say(seconds);

    /// <summary>How long after the first hold of ••• a second one counts, in milliseconds.</summary>
    public const long AskMs = 6000;
    public const long NotAsked = long.MinValue / 2;

    /// <summary>
    /// Whether holding ••• in a game starts or stops a recording now. View and Menu together, and Share, count as ••• too, so a hold
    /// happens by accident: starting takes a second one soon after the first. A recording that is known to run stops at once.
    /// </summary>
    public static bool HoldRecords(bool recording, long now, long askedAt) => recording || now - askedAt <= AskMs;

    /// <summary>What the first hold says. canTell: whether a running recording can be seen, so that this one can only be a start.</summary>
    public static string AskHold(bool canTell) => "Hold the same button again to " + (canTell ? "start recording" : "start or stop recording");

    /// <summary>What to say after starting or stopping a recording: whether one ran before, and whether one runs now.</summary>
    public static string Recorded(bool was, bool now, string by, bool holdStops) =>
        was && now ? "Still recording. " + by + " didn't stop it" :
        now ? "Recording started. " + (holdStops ? "Hold ••• to stop it" : "Stop it in the replay menu") :
        was ? "Recording stopped. It's in My clips" : "Start or stop recording sent to " + by;

    static readonly string[] Films = { ".mp4", ".mkv", ".mov", ".avi", ".webm", ".wmv", ".m4v" }, Pictures = { ".png", ".jpg", ".jpeg", ".bmp", ".gif" };
    public static bool IsFilm(string path) => Films.Contains(Path.GetExtension(path).ToLowerInvariant());
    public static bool IsCapture(string path) => IsFilm(path) || Pictures.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>A file that wasn't there before: what was just saved. The newest, when there are more.</summary>
    public static string? New(IReadOnlySet<string> before, IEnumerable<(string Path, DateTime At)> now) =>
        now.Where(f => !before.Contains(f.Path)).OrderByDescending(f => f.At).Select(f => f.Path).FirstOrDefault();

    /// <summary>"0:07 / 2:00": where a clip is.</summary>
    public static string Clock(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, Math.Floor(double.IsFinite(seconds) ? seconds : 0)));
        return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
    }
}
