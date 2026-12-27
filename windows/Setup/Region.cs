using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Win32;

namespace SwitcherOSSetup;

/// <summary>
/// Gives a PC that is set up from the stick the time zone, keyboard layout and date format of the PC the stick was made on.
/// The first start asks nothing, and without these Windows takes US Pacific time and a US keyboard.
/// Anything that can't be read for certain stays as the answer file has it: Windows' setup stops at an answer it doesn't know.
/// </summary>
static class Region
{
    static readonly XNamespace N = "urn:schemas-microsoft-com:unattend";

    /// <summary>The answer file with these three filled in; null leaves one as it is.</summary>
    public static string Fill(string xml, string? timeZone, string? keyboard, string? format)
    {
        var doc = XDocument.Parse(xml, LoadOptions.PreserveWhitespace);
        XElement Part(string name) => doc.Descendants(N + "component").First(c => (string?)c.Attribute("name") == name);
        var core = Part("Microsoft-Windows-International-Core");
        if (keyboard != null) core.Element(N + "InputLocale")!.Value = keyboard;
        if (format != null) core.Element(N + "UserLocale")!.Value = format;
        if (timeZone != null) Part("Microsoft-Windows-Shell-Setup").AddFirst(new XElement(N + "TimeZone", timeZone));
        return doc.Declaration + "\n" + doc.ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>The first keyboard in Windows' list ("00000407", or "d0010409" with the real one under Substitutes) as an answer file wants it: "0407:00000407".
    /// Languages typed through an input method (Chinese, Japanese, Korean) go by name, and Windows picks the method.</summary>
    public static string? Keyboard(string? first, string? substitute)
    {
        if (first == null || !Regex.IsMatch(first, "\\A[0-9A-Fa-f]{8}\\z")) return null;
        var lang = first[4..].ToLowerInvariant(); int id = Convert.ToInt32(lang, 16);
        if ((id & 0x3ff) is 0x04 or 0x11 or 0x12) return Name(id);
        if (id is 0 or 0x0c00 or 0x1000 || (id & 0xfc00) >= 0x2000 && (id & 0xff) == 0) return null;   // languages without a fixed number
        var layout = (substitute ?? first).ToLowerInvariant();
        return Regex.IsMatch(layout, "\\A0[0-9a-f]{7}\\z") ? lang + ":" + layout : null;
    }

    static string? Name(int id) { try { return Format(CultureInfo.GetCultureInfo(id).Name); } catch { return null; } }

    /// <summary>"en-GB" and the like; anything more unusual is left out.</summary>
    public static string? Format(string? culture) => culture != null && Regex.IsMatch(culture, "\\A[a-z]{2,3}-[A-Z]{2}\\z") ? culture : null;

    public static string FillFromThisPc(string xml)
    {
        string? zone = null, keys = null, format = null;
        try { using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\TimeZoneInformation"); zone = (k?.GetValue("TimeZoneKeyName") as string)?.Split('\0')[0]; } catch { }
        try { using var z = zone is { Length: > 0 } ? Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Time Zones\" + zone) : null; if (z == null) zone = null; } catch { zone = null; }
        try
        {
            using var p = Registry.CurrentUser.OpenSubKey(@"Keyboard Layout\Preload"); using var s = Registry.CurrentUser.OpenSubKey(@"Keyboard Layout\Substitutes");
            var first = p?.GetValue("1") as string; keys = Keyboard(first, first == null ? null : s?.GetValue(first) as string);
        }
        catch { }
        try { using var i = Registry.CurrentUser.OpenSubKey(@"Control Panel\International"); format = Format(i?.GetValue("LocaleName") as string); } catch { }
        try { return Fill(xml, zone, keys, format); } catch { return xml; }
    }
}
