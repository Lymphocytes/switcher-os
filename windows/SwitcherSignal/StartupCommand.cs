/// <summary>How Windows reads a start-up entry. Apart from Windows, so it can be checked by the tests.</summary>
public static class StartupCommand
{
    /// <summary>The program and its arguments. A path with spaces often has no quotation marks: then the first part that is a file is the program.</summary>
    public static (string file, string args) Split(string cmd, Func<string, bool> exists)
    {
        cmd = cmd.Trim();
        if (cmd.StartsWith('"'))
        {
            int end = cmd.IndexOf('"', 1);
            return end < 0 ? (cmd[1..], "") : (cmd[1..end], cmd[(end + 1)..].Trim());
        }
        for (int i = cmd.IndexOf(' '); ; i = cmd.IndexOf(' ', i + 1))
        {
            string file = i < 0 ? cmd : cmd[..i], args = i < 0 ? "" : cmd[i..].Trim();
            if (exists(file)) return (file, args);
            if (exists(file + ".exe")) return (file + ".exe", args);
            if (i < 0) break;
        }
        int space = cmd.IndexOf(' ');
        return space < 0 ? (cmd, "") : (cmd[..space], cmd[space..].Trim());
    }
}
