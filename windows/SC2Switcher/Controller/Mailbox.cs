using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace SC2Switcher.Controller;

/// <summary>
/// The project's report mailbox. Switched off when the build has no address for it:
/// <see cref="On"/> is false while <see cref="BaseUrl"/> is empty or sending is off, and then nothing here touches the network.
/// A sent report's number and ticket stay in reports\open.json, in this user's own settings folder. The ticket only goes
/// in the Authorization header. Checks for an answer only while a report is open: every 5 minutes for 2 hours, then
/// hourly, and never after 14 days.
/// </summary>
internal static class Mailbox
{
    /// <summary>The mailbox's https address, set when the program is built (-p:ReportMailbox=...). Empty in a build of your own: nothing is sent.</summary>
    public static readonly string BaseUrl = typeof(Mailbox).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
        .Cast<System.Reflection.AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "ReportMailbox")?.Value?.TrimEnd('/') ?? "";
    public const bool SendingOn = true;
    public static bool On => SendingOn && BaseUrl.StartsWith("https://", StringComparison.Ordinal);

    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    static readonly object _lock = new();

    public sealed class Open
    {
        public string Id { get; set; } = "";
        public string Ticket { get; set; } = "";
        public string Controller { get; set; } = "";
        public DateTime SentUtc { get; set; }
        public DateTime NextCheckUtc { get; set; }
        public string State { get; set; } = "received";
        public string Message { get; set; } = "";
    }

    static string File => SignedFix.OpenFile;

    public static List<Open> Load()
    {
        lock (_lock)
            try { return JsonSerializer.Deserialize<List<Open>>(System.IO.File.ReadAllText(File)) ?? new(); }
            catch { return new(); }
    }

    static void Save(List<Open> l)
    {
        lock (_lock)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File)!);
            System.IO.File.WriteAllText(File, JsonSerializer.Serialize(l));
        }
    }

    static HttpRequestMessage Req(HttpMethod m, string path, string? ticket = null, object? body = null)
    {
        var r = new HttpRequestMessage(m, BaseUrl + path);
        if (ticket != null) r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ticket);
        if (body != null) r.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        return r;
    }

    /// <summary>Sends a saved report (report-*.json). The plain-words result, and whether the mailbox took it.</summary>
    public static string Send(string reportJsonFile, out bool sent)
    {
        sent = false;
        if (!On) return "Sending isn't switched on yet in this version, so nothing was sent. The report stays saved on this PC.";
        var body = System.IO.File.ReadAllText(reportJsonFile);
        using var doc = JsonDocument.Parse(body);
        string controller = doc.RootElement.TryGetProperty("controller", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString()! : "";
        try
        {
            using var r = Req(HttpMethod.Post, "/v1/reports");
            r.Content = new StringContent(body, Encoding.UTF8, "application/json");
            using var resp = Http.Send(r);
            if (resp.StatusCode == (HttpStatusCode)429) return "Too many reports today, so this one wasn't sent. It stays here: try again tomorrow.";
            if (!resp.IsSuccessStatusCode) return $"The mailbox didn't take it ({(int)resp.StatusCode}), so it wasn't sent. It stays here: try again later.";
            using var ans = JsonDocument.Parse(resp.Content.ReadAsStringAsync().Result);
            string id = ans.RootElement.GetProperty("id").GetString()!, ticket = ans.RootElement.GetProperty("ticket").GetString()!;
            if (!System.Text.RegularExpressions.Regex.IsMatch(id, @"\A[0-9a-f]{16}\z") || !System.Text.RegularExpressions.Regex.IsMatch(ticket, @"\A[0-9a-f]{64}\z")) return "The mailbox's answer wasn't valid.";
            var l = Load();
            l.Add(new Open { Id = id, Ticket = ticket, Controller = controller, SentUtc = DateTime.UtcNow, NextCheckUtc = DateTime.UtcNow.AddMinutes(5) });
            Save(l);
            Program.Trace("report a problem: sent report " + id);
            sent = true;
            return "Sent. Your report number is " + id + ". A fix can arrive in Fix controller, usually within a few hours.";
        }
        catch (Exception e)
        {
            Program.Trace("report a problem: couldn't send (" + e.GetType().Name + ")");
            return sent ? "Sent." : "It couldn't be sent. Check your internet connection and try again. The report stays here.";
        }
    }

    /// <summary>Checks the open reports that are due. Saves a fix that's ready into fixes\ for Fix controller.</summary>
    public static void CheckDue()
    {
        if (!On) return;
        var l = Load(); bool changed = false;
        foreach (var o in l.ToList())
        {
            if (DateTime.UtcNow - o.SentUtc > TimeSpan.FromDays(14)) { l.Remove(o); changed = true; continue; }
            if (DateTime.UtcNow < o.NextCheckUtc) continue;
            o.NextCheckUtc = DateTime.UtcNow + (DateTime.UtcNow - o.SentUtc < TimeSpan.FromHours(2) ? TimeSpan.FromMinutes(5) : TimeSpan.FromHours(1));
            changed = true;
            try
            {
                using var r = Req(HttpMethod.Get, "/v1/reports/" + o.Id, o.Ticket);
                using var resp = Http.Send(r);
                if (resp.StatusCode == HttpStatusCode.NotFound) { l.Remove(o); continue; }
                if (!resp.IsSuccessStatusCode) continue;
                var text = resp.Content.ReadAsStringAsync().Result;
                if (text.Length > 64 * 1024) continue;
                using var doc = JsonDocument.Parse(text);
                var root = doc.RootElement;
                o.State = root.TryGetProperty("state", out var st) && st.ValueKind == JsonValueKind.String ? st.GetString()! : o.State;
                o.Message = root.TryGetProperty("message", out var mg) && mg.ValueKind == JsonValueKind.String ? Clean(mg.GetString()!) : "";
                if (o.State == "fix_ready" && root.TryGetProperty("fix", out var f) && f.ValueKind == JsonValueKind.String && root.TryGetProperty("signature", out var sg) && sg.ValueKind == JsonValueKind.String)
                {
                    Directory.CreateDirectory(ControllerFix.Folder);
                    System.IO.File.WriteAllText(Path.Combine(ControllerFix.Folder, "answer-" + o.Id + ".json"),
                        JsonSerializer.Serialize(new { fix = f.GetString(), signature = sg.GetString() }));
                }
                if (o.State is "closed" or "needs_new_version" or "fixed") l.Remove(o);
            }
            catch { }
        }
        if (changed) Save(l);
    }

    static string Clean(string s) => new string(s.Where(ch => !char.IsControl(ch)).Take(300).ToArray());

    /// <summary>The tester kept the fix (worked) or put it back (did not work). Nothing is sent when the 30 seconds ran out.</summary>
    public static void Result(string reportId, bool worked)
    {
        if (!On) return;
        var o = Load().FirstOrDefault(x => x.Id == reportId);
        if (o == null) return;
        try
        {
            using var r = Req(HttpMethod.Post, "/v1/reports/" + o.Id + "/result", o.Ticket, new { outcome = worked ? "worked" : "did_not_work" });
            using var resp = Http.Send(r);
            Program.Trace($"report a problem: result for {o.Id}: {(worked ? "worked" : "did not work")} ({(int)resp.StatusCode})");
        }
        catch { }
    }

    /// <summary>
    /// Withdraws a sent report: the mailbox deletes it. True when it's gone there (deleted now, or not there any more).
    /// Otherwise the report and its ticket are kept, so it can be tried again.
    /// </summary>
    public static bool Withdraw(string reportId)
    {
        var o = Load().FirstOrDefault(x => x.Id == reportId);
        if (o == null) return true;
        if (!On) return false;
        try
        {
            using var r = Req(HttpMethod.Delete, "/v1/reports/" + o.Id, o.Ticket);
            using var resp = Http.Send(r);
            Program.Trace($"report a problem: take back {o.Id} ({(int)resp.StatusCode})");
            if (!resp.IsSuccessStatusCode && resp.StatusCode != HttpStatusCode.NotFound) return false;
        }
        catch (Exception e) { Program.Trace($"report a problem: take back {o.Id} failed ({e.GetType().Name})"); return false; }
        var l = Load();   // read again: another report may have been sent meanwhile
        l.RemoveAll(x => x.Id == reportId); Save(l);
        return true;
    }
}
