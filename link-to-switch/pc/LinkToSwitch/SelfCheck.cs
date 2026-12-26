namespace LinkToSwitch;
/// <summary>"--check file": tries the parts that depend on this Windows and writes what it found.</summary>
internal static class SelfCheck
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
    public static unsafe int Run(string? file)
    {
        var l = new List<string>(); int bad = 0;
        void Try(string n, Func<string> f) { try { l.Add("ok   " + n + ": " + f()); } catch (Exception e) { bad++; l.Add("FAIL " + n + ": " + e.GetType().Name + " " + e.Message); } }
        Try("identity", () => { var d = new LinkCore.Devices(Path.Combine(Program.Folder, "check"), b => System.Security.Cryptography.ProtectedData.Protect(b, null, 0), b => System.Security.Cryptography.ProtectedData.Unprotect(b, null, 0)); return d.Identity.Fingerprint.Length + " bytes"; });
        Try("quick lane", () => { var a = new LinkCore.FastLane(); return a.Seal(new byte[20]).Length + " bytes"; });
        Try("addresses", () => LinkCore.Addresses.Local().Count + " found, vpn " + LinkCore.Addresses.HasVpn());
        foreach (var name in new[] { "check.h264", "phone.h264" }) Try("video " + name, () => { int n = 0, w = 0, h = 0; var clip = Path.Combine(Path.GetDirectoryName(file) ?? ".", name); using var s = File.Exists(clip) ? File.OpenRead(clip) : null; using var d = new Decoder((p, st, ch, x, y, vw, vh) => { n++; w = vw; h = vh; }); if (s == null) return "starts"; var b = new byte[s.Length]; s.ReadExactly(b); int from = 0; for (int i = 4; i <= b.Length; i++) if (i == b.Length || i + 4 < b.Length && b[i] == 0 && b[i + 1] == 0 && b[i + 2] == 0 && b[i + 3] == 1 && (b[i + 4] & 31) is 9) { d.Feed(b.AsSpan(from, i - from)); from = i; } if (n < 20) throw new Exception(n + " pictures"); return $"{n} pictures of {w} x {h}"; });
        foreach (var k in Enum.GetValues<Wasapi.Kind>()) Try("sound " + k, () => { using var a = new Wasapi(k); var b = new short[48000]; long all = 0; int top = 0; for (int i = 0; i < 50; i++) { if (k == Wasapi.Kind.Play) { if (a.Waiting() < 2400) a.Write(new short[960]); all += a.Waiting(); } else { int n = a.Read(b); all += n; for (int j = 0; j < n; j++) top = Math.Max(top, Math.Abs((int)b[j])); } Thread.Sleep(10); } if (k == Wasapi.Kind.Play && all == 0) throw new Exception("nothing taken"); return all + " samples, loudest " + top; });
        Try("outputs", () => string.Join(", ", UI.AudioApi.Devices(true).Select(d => d.Name + (d.IsDefault ? " (in use)" : ""))));
        Try("mouse", () => { GetCursorPos(out var a); Input_.Nudge(40, 25); Thread.Sleep(60); GetCursorPos(out var b); if (a == b) return Hands.Blocked ? "ignored, because the program in front runs as administrator" : throw new Exception("the pointer didn't move"); Input_.Nudge(-40, -25); return $"{b.X - a.X}, {b.Y - a.Y}"; });
        if (Environment.GetCommandLineArgs().Contains("--pad")) Try("controller", Input_.TryPad);
        if (Environment.GetCommandLineArgs().Contains("--reach")) Try("pointer with permission", () => { Hands.TurnOn(); for (int i = 0; i < 300 && (Hands.Asking || i < 2); i++) Thread.Sleep(100); if (!Hands.On) throw new Exception(Hands.Trouble); GetCursorPos(out var a); Input_.Nudge(40, 25); Thread.Sleep(150); GetCursorPos(out var b); Input_.Nudge(-40, -25); Thread.Sleep(100); bool still = Hands.On; Hands.TurnOff(); if (a == b) throw new Exception("the pointer didn't move, helper there: " + still); return $"{b.X - a.X}, {b.Y - a.Y}"; });
        try { Directory.Delete(Path.Combine(Program.Folder, "check"), true); } catch { }
        if (file != null) File.WriteAllLines(file, l);
        return bad;
    }
}
