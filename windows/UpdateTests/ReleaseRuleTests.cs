using SwitcherOS.Updating;

static class ReleaseRuleTests
{
    static Version V(string s) => Version.Parse(s);

    public static void Preview()
    {
        Check.Is("a finished release is for everyone", !ReleaseRule.IsPreview("v2.1.0", false));
        Check.Is("one marked as a pre-release isn't, whatever its name", ReleaseRule.IsPreview("v2.1.0", true));
        Check.Is("one named like a pre-release isn't, also when the mark was forgotten", ReleaseRule.IsPreview("v2.1-beta", false) && ReleaseRule.IsPreview("2.1.0-rc.1", false));
    }

    public static void Newer()
    {
        Check.Is("a higher number replaces a lower one", ReleaseRule.Replaces(V("2.1.0"), V("2.0.2"), "2.0.2+abc"));
        Check.Is("the same number doesn't, and a lower one doesn't", !ReleaseRule.Replaces(V("2.0.2"), V("2.0.2"), "2.0.2") && !ReleaseRule.Replaces(V("2.0.1"), V("2.0.2"), "2.0.2-beta"));
        Check.Is("the finished version replaces its own preview", ReleaseRule.Replaces(V("2.1.0"), V("2.1.0"), "2.1.0-beta+abc"));
        Check.Is("a dash after the + is only a build mark", !ReleaseRule.Replaces(V("2.1.0"), V("2.1.0"), "2.1.0+my-build"));
    }
}
