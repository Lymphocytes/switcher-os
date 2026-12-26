namespace LinkCore;

/// <summary>Reads Windows Firewall's own list of rules, one line of text per rule, to see whether phones can reach a program.</summary>
public static class WallRules
{
    public const int Domain = 1, Private = 2, Public = 4, All = 7;

    /// <param name="now">The kinds of network this PC is on, added up.</param>
    /// <returns>True when both TCP and UDP get in on every one of them. A rule that blocks always wins, as it does in Windows.</returns>
    public static bool LetsIn(IEnumerable<string> rules, string exe, int now)
    {
        int tcp = 0, udp = 0;
        foreach (var line in rules)
        {
            string app = "", act = "", dir = "", proto = ""; bool on = false; int prof = 0;
            foreach (var part in line.Split('|'))
            {
                int e = part.IndexOf('='); if (e < 0) continue; var v = part[(e + 1)..];
                switch (part[..e])
                {
                    case "App": app = v; break; case "Action": act = v; break; case "Dir": dir = v; break; case "Protocol": proto = v; break;
                    case "Active": on = v.Equals("TRUE", StringComparison.OrdinalIgnoreCase); break;
                    case "Profile": prof |= v switch { "Domain" => Domain, "Private" => Private, "Public" => Public, _ => 0 }; break;
                }
            }
            if (!on || dir != "In" || !Environment.ExpandEnvironmentVariables(app).Equals(exe, StringComparison.OrdinalIgnoreCase)) continue;
            if (prof == 0) prof = All; bool t = proto is "" or "6", u = proto is "" or "17";
            if (act == "Block") { if ((t || u) && (prof & now) != 0) return false; }
            else if (act == "Allow") { if (t) tcp |= prof; if (u) udp |= prof; }
        }
        return (tcp & udp & now) == now;
    }
}
