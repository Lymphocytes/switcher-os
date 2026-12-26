using System.Runtime.InteropServices;
using System.Text.Json;

namespace SwitcherBrowser;

/// <summary>
/// Brings your Brave history and bookmarks over, once, the first time Switcher Browser starts.
/// Brave's sign-ins and saved passwords are locked to Brave (Windows app-bound encryption), so they can't move:
/// sites ask you to sign in once more.
/// </summary>
internal static class Import
{
    static string Brave => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BraveSoftware", "Brave-Browser", "User Data", "Default");

    public static void FromBraveOnce()
    {
        if (Store.Prefs.ImportedBrave || !Directory.Exists(Brave)) return;
        try
        {
            int b = Bookmarks(), h = History();
            Store.Prefs.ImportedBrave = true;
            Store.SavePrefs();
            Store.Log(new Exception($"Imported from Brave: {b} bookmarks, {h} history entries (not an error)"));
        }
        catch (Exception ex) { Store.Log(ex); }
    }

    static int Bookmarks()
    {
        var f = Path.Combine(Brave, "Bookmarks");
        if (!File.Exists(f)) return 0;
        using var doc = JsonDocument.Parse(File.ReadAllText(f));
        int n = 0;
        void Walk(JsonElement e)
        {
            if (e.TryGetProperty("type", out var t) && t.GetString() == "url" && e.TryGetProperty("url", out var u) && u.GetString() is { } url && url.StartsWith("http"))
            {
                if (!Store.IsBookmarked(url)) { Store.Bookmarks.Add(new Entry { Title = e.TryGetProperty("name", out var nm) ? nm.GetString() ?? url : url, Url = url }); n++; }
            }
            if (e.TryGetProperty("children", out var ch)) foreach (var c in ch.EnumerateArray()) Walk(c);
        }
        foreach (var root in doc.RootElement.GetProperty("roots").EnumerateObject()) if (root.Value.ValueKind == JsonValueKind.Object) Walk(root.Value);
        if (n > 0) Store.SaveBookmarks();
        return n;
    }

    static int History()
    {
        var src = Path.Combine(Brave, "History");
        if (!File.Exists(src)) return 0;
        var tmp = Path.Combine(Path.GetTempPath(), "sb-brave-history.db");
        File.Copy(src, tmp, true); // Brave keeps it open while running
        var rows = new List<Entry>();
        if (sqlite3_open_v2(tmp, out var db, 1 /*read only*/, IntPtr.Zero) != 0) return 0;
        try
        {
            if (sqlite3_prepare16_v2(db, "SELECT url, title, last_visit_time FROM urls WHERE hidden = 0 ORDER BY last_visit_time DESC LIMIT 5000", -1, out var st, IntPtr.Zero) != 0) return 0;
            try
            {
                while (sqlite3_step(st) == 100)
                {
                    var url = Marshal.PtrToStringUni(sqlite3_column_text16(st, 0)) ?? "";
                    var title = Marshal.PtrToStringUni(sqlite3_column_text16(st, 1)) ?? "";
                    long t = sqlite3_column_int64(st, 2); // microseconds since 1601
                    if (!url.StartsWith("http")) continue;
                    var at = t > 0 ? DateTime.FromFileTimeUtc(t * 10).ToLocalTime() : DateTime.Now;
                    rows.Add(new Entry { Url = url, Title = title, At = at });
                }
            }
            finally { sqlite3_finalize(st); }
        }
        finally { sqlite3_close(db); try { File.Delete(tmp); } catch { } }
        var have = new HashSet<string>(Store.History.Select(h => h.Url));
        Store.History.AddRange(rows.Where(r => have.Add(r.Url)));
        Store.History.Sort((a, b) => b.At.CompareTo(a.At));
        if (Store.History.Count > 5000) Store.History.RemoveRange(5000, Store.History.Count - 5000);
        Store.SaveHistorySoon();
        Store.Flush(true);
        return rows.Count;
    }

    // SQLite that ships with Windows
    [DllImport("winsqlite3", CharSet = CharSet.Ansi)] static extern int sqlite3_open_v2(string filename, out IntPtr db, int flags, IntPtr vfs);
    [DllImport("winsqlite3", CharSet = CharSet.Unicode)] static extern int sqlite3_prepare16_v2(IntPtr db, string sql, int nBytes, out IntPtr stmt, IntPtr tail);
    [DllImport("winsqlite3")] static extern int sqlite3_step(IntPtr stmt);
    [DllImport("winsqlite3")] static extern IntPtr sqlite3_column_text16(IntPtr stmt, int col);
    [DllImport("winsqlite3")] static extern long sqlite3_column_int64(IntPtr stmt, int col);
    [DllImport("winsqlite3")] static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport("winsqlite3")] static extern int sqlite3_close(IntPtr db);
}
