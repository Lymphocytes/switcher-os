using System.Text.RegularExpressions;

namespace SC2Switcher.Shell;

/// <summary>Takes apart the command a program left in Windows for uninstalling it.</summary>
internal static class UninstallRule
{
    /// <summary>
    /// The program and what comes after it. Older programs write the path without quotes ("C:\Program Files\Game\unins.exe /x"):
    /// then the first part that is a file is the program. Null when it isn't a plain path to a file that's there.
    /// </summary>
    public static (string Exe, string Args)? Split(string command, Func<string, bool> exists)
    {
        command = command.Trim();
        if (command.StartsWith('"'))
        {
            int end = command.IndexOf('"', 1);
            return end > 1 && exists(command[1..end]) ? (command[1..end], command[(end + 1)..].Trim()) : null;
        }
        for (int i = command.IndexOf(' '); ; i = command.IndexOf(' ', i + 1))
        {
            var exe = i < 0 ? command : command[..i];
            if (exe.Contains('\\') && exists(exe)) return (exe, i < 0 ? "" : command[(i + 1)..].Trim());
            if (i < 0) return null;
        }
    }

    /// <summary>The program's path when the command names one, there or not.</summary>
    public static string? Named(string command) => Regex.Match(command.Trim(), @"^""?([a-z]:\\[^""]*?\.exe)", RegexOptions.IgnoreCase) is { Success: true } m ? m.Groups[1].Value : null;

    /// <summary>True when a script printed this answer on a line of its own. An error message repeats the script, answer and all.</summary>
    public static bool Said(string output, string answer) => output.Split('\n').Any(l => l.Trim() == answer);
}
