using System.Xml.Linq;
namespace SC2Switcher.UI;

/// <summary>Reads and switches the sign-in trigger in a scheduled task's XML. The task itself stays: game mode's starter and the shortcuts run it by name.</summary>
internal static class SignInTask
{
    static readonly XNamespace N = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    static bool Yes(XElement? e) => e == null || e.Value.Trim() is "true" or "1";    // left out means on

    /// <summary>Is this task for the given program?</summary>
    public static bool Runs(string xml, string exe) =>
        XDocument.Parse(xml).Descendants(N + "Command").Any(c => c.Value.Trim().Trim('"').Equals(exe, StringComparison.OrdinalIgnoreCase));

    /// <summary>Does it start at sign-in?</summary>
    public static bool IsOn(string xml)
    {
        var t = XDocument.Parse(xml).Root!;
        return Yes(t.Element(N + "Settings")?.Element(N + "Enabled")) && t.Descendants(N + "LogonTrigger").Any(x => Yes(x.Element(N + "Enabled")));
    }

    /// <summary>The same task with its sign-in trigger on or off.</summary>
    public static string With(string xml, bool on)
    {
        var d = XDocument.Parse(xml); var t = d.Root!;
        if (on && t.Element(N + "Settings")?.Element(N + "Enabled") is { } all) all.Value = "true";
        if (on && !t.Descendants(N + "LogonTrigger").Any())
        {
            var made = new XElement(N + "LogonTrigger");
            if (t.Descendants(N + "UserId").FirstOrDefault() is { } user) made.Add(new XElement(N + "UserId", user.Value));
            if (t.Element(N + "Triggers") is { } list) list.Add(made);
            else if (t.Element(N + "RegistrationInfo") is { } info) info.AddAfterSelf(new XElement(N + "Triggers", made));
            else t.AddFirst(new XElement(N + "Triggers", made));
        }
        foreach (var x in t.Descendants(N + "LogonTrigger"))
        {
            x.Element(N + "Enabled")?.Remove();
            x.AddFirst(new XElement(N + "Enabled", on ? "true" : "false"));          // Windows wants it first
        }
        return d.ToString();
    }
}
