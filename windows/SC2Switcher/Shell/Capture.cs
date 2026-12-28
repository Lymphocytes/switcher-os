using SC2Switcher.Native;

namespace SC2Switcher.Shell;

/// <summary>
/// Game recording through AMD Software (ReLive / "Record &amp; Stream"), by pressing its hotkeys.
/// Defaults match AMD's: Ctrl+Shift+E start/stop recording, Ctrl+Shift+S save instant replay, Ctrl+Shift+I screenshot.
/// They can be changed in config.json (CaptureRecordKeys etc.) if they were changed in AMD Software.
/// Without AMD Software they are Windows' own: Win+Print Screen, and the Game Bar's Win+Alt+R and Win+Alt+G.
/// Instant Replay itself (on, off, its length, the clips) is in Replay.cs.
/// </summary>
internal static class Capture
{
    public static void ToggleRecording(Config c) => Send(HasAmd ? c.CaptureRecordKeys : "Win+Alt+R");
    /// <summary>Only the keys. Replay.Save also says whether a clip came of it.</summary>
    public static void ReplayKeys(Config c) => Send(HasAmd ? c.CaptureReplayKeys : "Win+Alt+G");
    public static void Screenshot(Config c) => Send(HasAmd ? c.CaptureScreenshotKeys : "Win+PrintScreen");

    /// <summary>Opens AMD Software's Record &amp; Stream page (where recordings, Instant Replay and hotkeys live).</summary>
    public static void OpenAmdSoftware()
    {
        if (HasAmd) ShellMode.Launch(AmdExe);
    }

    internal const string AmdExe = @"C:\Program Files\AMD\CNext\CNext\RadeonSoftware.exe";
    /// <summary>Without it there is nothing to answer the hotkeys.</summary>
    public static bool HasAmd => File.Exists(AmdExe);

    /// <summary>Recordings folder AMD uses by default (Videos\Radeon ReLive).</summary>
    public static string RecordingsFolder
    {
        get
        {
            var vids = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            var relive = Path.Combine(vids, "Radeon ReLive");
            return Directory.Exists(relive) ? relive : vids;
        }
    }

    /// <summary>"Ctrl+Shift+E" → key presses.</summary>
    static void Send(string combo)
    {
        var vks = new List<ushort>();
        foreach (var part in combo.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            ushort vk = part.ToLowerInvariant() switch
            {
                "ctrl" or "control" => 0x11, "shift" => 0x10, "alt" => 0x12, "win" => 0x5B, "printscreen" => 0x2C,
                var p when p.Length == 1 && char.IsLetterOrDigit(p[0]) => (ushort)char.ToUpperInvariant(p[0]),
                var p when p.StartsWith("f") && int.TryParse(p[1..], out int f) && f is >= 1 and <= 24 => (ushort)(0x6F + f),
                _ => 0,
            };
            if (vk != 0) vks.Add(vk);
        }
        if (vks.Count == 0) return;
        foreach (var vk in vks) Input.Key(vk, true);
        Thread.Sleep(30);
        for (int i = vks.Count - 1; i >= 0; i--) Input.Key(vks[i], false);
    }
}
