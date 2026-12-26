using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using LinkCore;
using LinkToSwitch.UI;

namespace LinkToSwitch;

/// <summary>Report a problem: pick what's wrong, say more, see all of it, then GitHub opens with the issue filled in. Nothing is sent before the person presses the button there.</summary>
internal static class Report
{
    static readonly (string Glyph, string Name, Hue Hue)[] Kinds =
    {
        ("\uE8EA", "Linking or pairing", Hue.Blue), ("\uEA8F", "Notifications, texts or calls", Hue.Amber), ("\uE7F4", "The phone's screen", Hue.Teal), ("\uE7FC", "Phone as a controller or touchpad", Hue.Green),
        ("\uE767", "Sound or voice chat", Hue.Violet), ("\uE8B7", "Files, photos or copying", Hue.Pink), ("\uE946", "Something else, or an idea", Hue.Grey),
    };
    public static void Begin(MainForm f) => f.Choose("What is it about?", "You see the whole report before anything is sent", Kinds.Select(k => (k.Glyph, k.Name, k.Hue, (Action)(() => f.Type("What happened? Leave out names and numbers", "", t => { if (t.Trim().Length > 0) Show(f, k.Name, t.Trim()); })))).ToArray());
    static void Show(MainForm f, string kind, string said)
    {
        var body = Body(kind, said, out var seen);
        f.Ask("Send this report?", seen + "\n\nIt becomes a public issue on GitHub. Your browser opens with it filled in; press Create there. You need a GitHub account.", "Open GitHub", () => { try { Process.Start(new ProcessStartInfo(Url(kind, said, body)) { UseShellExecute = true })?.Dispose(); f.Toast("Finish it in your browser"); } catch (Exception e) { Program.Log("report: " + e.Message); f.Toast("The browser didn't open"); } });
    }
    static string Body(string kind, string said, out string seen)
    {
        var p = Hub.Phone; var b = new StringBuilder();
        b.AppendLine("App: Link to Switch " + Updater.Installed + " on the PC").AppendLine("Windows: " + Environment.OSVersion.Version);
        if (p != null) b.AppendLine($"Phone: {Clean(p.Device.Model)}, Android {(p.S?.Hello.Num("android") is > 0 and var a ? "API " + a : "unknown")}, app build {(p.S?.Hello.Num("app") is > 0 and var v ? v.ToString() : "unknown")}, {(p.On ? "linked" : "not linked")}"); else b.AppendLine("Phone: none paired");
        b.AppendLine($"Firewall: {Firewall.Allowed switch { true => "lets phones in", false => "blocks phones", _ => "unknown" }}. VPN: {(Addresses.HasVpn() ? "on" : "off")}. Controller driver: {(Input_.Driver switch { true => "yes", false => "no", _ => "not checked" })}");
        var facts = b.ToString().Trim(); var log = Last();
        seen = $"{kind}: {(said.Length > 400 ? said[..400] + "…" : said)}\n\n{facts}{(log.Length > 0 ? "\n\nLast errors:\n" + string.Join("\n", log.Split('\n').TakeLast(5)) : "")}";
        return $"**About:** {kind}\n\n{said}\n\n```\n{facts}\n{(log.Length > 0 ? "\nLast errors:\n" + string.Join("\n", log.Split('\n').TakeLast(5)) + "\n" : "")}```\n";
    }
    static string Url(string kind, string said, string body)
    {
        var one = said.Replace('\r', ' ').Replace('\n', ' '); if (one.Length > 60) one = one[..60] + "…";
        for (string s = said; ; s = s[..(s.Length * 3 / 4)]) { var u = $"https://github.com/{Releases.Repo}/issues/new?title={Uri.EscapeDataString($"[Link to Switch] {one}")}&body={Uri.EscapeDataString(body.Replace(said, s))}"; if (u.Length < 7000 || s.Length < 100) return u; }
    }
    /// <summary>The newest lines of the log, without addresses, folders with a name in them, or phone names.</summary>
    static string Last()
    {
        try
        {
            using var f = new FileStream(Path.Combine(Program.Folder, "log.txt"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite); f.Seek(-Math.Min(f.Length, 20000), SeekOrigin.End);
            return string.Join("\n", new StreamReader(f).ReadToEnd().Split('\n').Where(l => l.Length > 15 && char.IsDigit(l[0]) && !l.Contains("phone connected")).TakeLast(5).Select(l => { l = Clean(l.Trim()); return l.Length > 160 ? l[..160] : l; }));
        }
        catch { return ""; }
    }
    internal static string Clean(string s)
    {
        s = Regex.Replace(s, @"[A-Za-z]:\\[^""'|<>\r\n]*", "[folder]"); s = Regex.Replace(s, @"\b\d{1,3}(\.\d{1,3}){3}\b", "[address]"); s = Regex.Replace(s, @"\b[0-9a-fA-F]{0,4}(:[0-9a-fA-F]{0,4}){3,7}\b", "[address]"); s = Regex.Replace(s, @"\+?\d[\d ()-]{7,}\d", "[number]");
        foreach (var n in new[] { Environment.UserName, Environment.MachineName }.Concat(Hub.Phones.Select(p => p.Name).Where(n => Hub.Phones.All(p => p.Device.Model != n)))) if (n.Length > 2) s = s.Replace(n, "[name]", StringComparison.OrdinalIgnoreCase);
        return s.Replace("```", "'''");
    }
}
