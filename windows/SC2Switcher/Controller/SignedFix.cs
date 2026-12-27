using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SC2Switcher.Controller;

/// <summary>
/// A fix as it arrives: the mailbox's answer, with "fix" (a string of JSON) and "signature" (ECDSA P-256, SHA-256,
/// 64 bytes r|s in base64) over that string's exact UTF-8 bytes. The string is
/// <c>{"v":1,"report":"&lt;id&gt;","appMin":"1.2","appMax":"1.3","expires":&lt;Unix seconds&gt;,"fix":{ ...format 1... }}</c>.
/// Checked in this order, refusing on the first failure: the signature (before anything inside is read), v and the
/// fields, the report is one of ours that's open, the app version, the expiry, the fix itself (from its raw text), and
/// the controller model is the one reported. Only the project's own key is accepted.
/// </summary>
internal static class SignedFix
{
    /// <summary>The project's fix-signing public key (SPKI, base64): the public half of the mailbox's signing key. Not a secret.</summary>
    const string ProjectKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEY/ZdhMjZQ1ypViM4nJHQPau2ESPK2Iaw76oWWqkcLaiaK8aHHpQuRwEL02pHn9sHI/ClwIBX6kwociaHjPz3gA==";
    static readonly HashSet<string> EnvelopeKeys = new() { "v", "report", "appMin", "appMax", "expires", "fix" };

    /// <summary>A report this app sent and hasn't closed: its number and the controller model it was about (or "").</summary>
    public sealed record OpenReport(string Id, string Controller);

    public static string OpenFile => Path.Combine(Config.Dir, "reports", "open.json");

    public static List<OpenReport> OpenReports()
    {
        return Mailbox.Load().Where(o => o.Waiting).Select(o => new OpenReport(o.Id, o.Controller)).ToList();
    }

    static IEnumerable<string> Keys()
    {
        if (ProjectKey.Length > 0) yield return ProjectKey;
    }

    static bool SignatureOk(byte[] data, string sigB64)
    {
        byte[] sig;
        try { sig = Convert.FromBase64String(sigB64); } catch { return false; }
        if (sig.Length != 64) return false;
        foreach (var k in Keys())
        {
            try
            {
                using var ec = ECDsa.Create();
                ec.ImportSubjectPublicKeyInfo(Convert.FromBase64String(k), out _);
                if (ec.KeySize == 256 && ec.VerifyData(data, sig, HashAlgorithmName.SHA256)) return true;
            }
            catch { }
        }
        return false;
    }

    static Version? Ver(string s) => Version.TryParse(s.Count(c => c == '.') == 0 ? s + ".0" : s, out var v) ? v : null;
    static int Cmp(Version a, Version b) => new Version(a.Major, a.Minor, Math.Max(0, a.Build), Math.Max(0, a.Revision))
        .CompareTo(new Version(b.Major, b.Minor, Math.Max(0, b.Build), Math.Max(0, b.Revision)));

    /// <summary>Checks a signed fix. The fix, or null and the reason in plain words.</summary>
    public static ControllerFix? Check(string fixText, string signature, out string why, Version? appVersion = null, DateTimeOffset? now = null, List<OpenReport>? open = null)
    {
        why = "";
        var data = Encoding.UTF8.GetBytes(fixText);
        if (data.Length > 16 * 1024) { why = "it's too big"; return null; }
        // 1. the signature, before anything inside is read
        if (!SignatureOk(data, signature)) { why = "it isn't signed by the Switcher OS project"; return null; }
        try
        {
            // 2. v, and no unknown or repeated fields
            if (ControllerFix.HasRepeats(data)) { why = "a field is in it twice"; return null; }
            using var doc = JsonDocument.Parse(data, new JsonDocumentOptions { MaxDepth = 5 });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) { why = "it isn't a fix"; return null; }
            foreach (var p in root.EnumerateObject()) if (!EnvelopeKeys.Contains(p.Name)) { why = "it has an unknown field"; return null; }
            foreach (var k in EnvelopeKeys) if (!root.TryGetProperty(k, out _)) { why = "it's missing " + k; return null; }
            if (root.GetProperty("v").ValueKind != JsonValueKind.Number || !root.GetProperty("v").TryGetInt32(out var v) || v != 1) { why = "it's for a different version"; return null; }
            // 3. one of our open reports
            var rep = root.GetProperty("report").ValueKind == JsonValueKind.String ? root.GetProperty("report").GetString()! : "";
            var mine = (open ?? OpenReports()).FirstOrDefault(o => o.Id == rep);
            if (mine == null) { why = "it isn't for a report sent from this PC"; return null; }
            // 4. the app version
            var app = appVersion ?? typeof(SignedFix).Assembly.GetName().Version ?? new Version(0, 0);
            var min = root.GetProperty("appMin").ValueKind == JsonValueKind.String ? Ver(root.GetProperty("appMin").GetString()!) : null;
            var max = root.GetProperty("appMax").ValueKind == JsonValueKind.String ? Ver(root.GetProperty("appMax").GetString()!) : null;
            if (min == null || max == null) { why = "its versions aren't valid"; return null; }
            var app2 = new Version(app.Major, app.Minor);
            if (Cmp(app2, new Version(min.Major, min.Minor)) < 0 || Cmp(app2, new Version(max.Major, max.Minor)) > 0) { why = "it's for a different version of the switcher"; return null; }
            // 5. not expired
            if (root.GetProperty("expires").ValueKind != JsonValueKind.Number || !root.GetProperty("expires").TryGetInt64(out var exp)) { why = "its expiry isn't valid"; return null; }
            if ((now ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds() >= exp) { why = "it has expired"; return null; }
            // 6. the fix itself, from its raw text
            var fixEl = root.GetProperty("fix");
            if (fixEl.ValueKind != JsonValueKind.Object) { why = "it has no fix in it"; return null; }
            var fix = ControllerFix.FromBytes(Encoding.UTF8.GetBytes(fixEl.GetRawText()), out why);
            if (fix == null) return null;
            // 7. the model that was reported
            if (fix.Controller != "" && !string.Equals(fix.Controller, mine.Controller, StringComparison.OrdinalIgnoreCase)) { why = "it's for a different controller"; return null; }
            fix.Report = rep;
            return fix;
        }
        catch (Exception e) { why = "it can't be read (" + e.GetType().Name + ")"; return null; }
    }

    /// <summary>A mailbox answer saved in fixes\ (fields "fix" and "signature"; others ignored).</summary>
    public static ControllerFix? FromAnswerFile(string file, out string why)
    {
        why = "";
        try
        {
            if (new FileInfo(file).Length > 32 * 1024) { why = "it's too big"; return null; }
            using var doc = JsonDocument.Parse(File.ReadAllBytes(file), new JsonDocumentOptions { MaxDepth = 4 });
            var root = doc.RootElement.TryGetProperty("answer", out var a) ? a : doc.RootElement;
            if (!root.TryGetProperty("fix", out var f) || f.ValueKind != JsonValueKind.String || !root.TryGetProperty("signature", out var s) || s.ValueKind != JsonValueKind.String)
            { why = "it isn't a signed fix"; return null; }
            var fix = Check(f.GetString()!, s.GetString()!, out why);
            if (fix != null) { fix.File = file; fix.FixText = f.GetString()!; fix.Signature = s.GetString()!; }
            return fix;
        }
        catch (Exception e) { why = "it can't be read (" + e.GetType().Name + ")"; return null; }
    }

    /// <summary>Signed answers waiting in fixes\, newest first.</summary>
    public static List<string> Waiting()
    {
        try
        {
            if (!Directory.Exists(ControllerFix.Folder)) return new();
            return new DirectoryInfo(ControllerFix.Folder).GetFiles("*.json").Where(f => !f.Name.Equals("undo.json", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => f.LastWriteTimeUtc).Select(f => f.FullName).ToList();
        }
        catch { return new(); }
    }
}
