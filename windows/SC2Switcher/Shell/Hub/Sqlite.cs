using System.Runtime.InteropServices;

namespace SC2Switcher.Shell.Hub;

/// <summary>Read-only queries with the SQLite that ships in Windows (winsqlite3.dll). Opens a copy, so a database another program holds open is never touched.</summary>
internal static class Sqlite
{
    /// <summary>Copies the database (and its -wal/-shm journal) to a temp folder and runs the query on the copy. Each row is an array of column values (string, long, byte[] or null).</summary>
    public static List<object?[]> Query(string dbPath, string sql, string tag)
    {
        var rows = new List<object?[]>();
        if (!File.Exists(dbPath)) return rows;
        var dir = Path.Combine(Path.GetTempPath(), "sc2switcher-db", tag);
        Directory.CreateDirectory(dir);
        var copy = Path.Combine(dir, "copy.db");
        try
        {
            CopyShared(dbPath, copy);
            foreach (var ext in new[] { "-wal", "-shm" })
            {
                var j = dbPath + ext;
                try { if (File.Exists(j)) CopyShared(j, copy + ext); else File.Delete(copy + ext); } catch { }
            }
        }
        catch { return rows; }
        if (sqlite3_open_v2(copy, out var db, 2 /*read-write, so the journal is replayed*/, IntPtr.Zero) != 0) { sqlite3_close(db); return rows; }
        try { rows = Read(db, sql); }
        catch { }
        finally { sqlite3_close(db); }
        return rows;
    }

    static List<object?[]> Read(IntPtr db, string sql)
    {
        var rows = new List<object?[]>();
        if (sqlite3_prepare16_v2(db, sql, -1, out var st, IntPtr.Zero) != 0) return rows;
        try
        {
            int n = sqlite3_column_count(st);
            while (sqlite3_step(st) == 100)
            {
                var row = new object?[n];
                for (int c = 0; c < n; c++)
                {
                    switch (sqlite3_column_type(st, c))
                    {
                        case 1: row[c] = sqlite3_column_int64(st, c); break;
                        case 3: row[c] = Marshal.PtrToStringUni(sqlite3_column_text16(st, c)); break;
                        case 4:
                            int len = sqlite3_column_bytes(st, c);
                            var b = new byte[len];
                            if (len > 0) Marshal.Copy(sqlite3_column_blob(st, c), b, 0, len);
                            row[c] = b; break;
                        case 2: row[c] = (long)sqlite3_column_double(st, c); break;
                        default: row[c] = null; break;
                    }
                }
                rows.Add(row);
            }
        }
        finally { sqlite3_finalize(st); }
        return rows;
    }

    /// <summary>Looks something up in a big database without copying it. Reads the file as it is and never locks or changes it.</summary>
    public static List<object?[]> Peek(string dbPath, string sql)
    {
        if (!File.Exists(dbPath)) return new();
        try { return PeekNow(dbPath, sql); } catch { return new(); }
    }

    static List<object?[]> PeekNow(string dbPath, string sql)
    {
        if (sqlite3_open_v2("file:///" + dbPath.Replace('\\', '/').Replace("%", "%25").Replace("#", "%23").Replace("?", "%3f") + "?immutable=1", out var db, 1 | 0x40, IntPtr.Zero) != 0) { sqlite3_close(db); return new(); }
        try { return Read(db, sql); } catch { return new(); } finally { sqlite3_close(db); }
    }

    /// <summary>Copies a file that another program has open for writing.</summary>
    static void CopyShared(string src, string dst)
    {
        using var i = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var o = new FileStream(dst, FileMode.Create, FileAccess.Write);
        i.CopyTo(o);
    }

    public static string Text(object? v) => v switch { string s => s, byte[] b => System.Text.Encoding.UTF8.GetString(b), null => "", _ => v.ToString() ?? "" };
    public static long Num(object? v) => v switch { long l => l, string s when long.TryParse(s, out var x) => x, _ => 0 };

    [DllImport("winsqlite3", CharSet = CharSet.Unicode)] static extern int sqlite3_open16(string f, out IntPtr db);
    [DllImport("winsqlite3", CharSet = CharSet.Ansi)] static extern int sqlite3_open_v2(string filename, out IntPtr db, int flags, IntPtr vfs);
    [DllImport("winsqlite3", CharSet = CharSet.Unicode)] static extern int sqlite3_prepare16_v2(IntPtr db, string sql, int nBytes, out IntPtr stmt, IntPtr tail);
    [DllImport("winsqlite3")] static extern int sqlite3_step(IntPtr stmt);
    [DllImport("winsqlite3")] static extern int sqlite3_column_count(IntPtr stmt);
    [DllImport("winsqlite3")] static extern int sqlite3_column_type(IntPtr stmt, int col);
    [DllImport("winsqlite3")] static extern IntPtr sqlite3_column_text16(IntPtr stmt, int col);
    [DllImport("winsqlite3")] static extern IntPtr sqlite3_column_blob(IntPtr stmt, int col);
    [DllImport("winsqlite3")] static extern int sqlite3_column_bytes(IntPtr stmt, int col);
    [DllImport("winsqlite3")] static extern long sqlite3_column_int64(IntPtr stmt, int col);
    [DllImport("winsqlite3")] static extern double sqlite3_column_double(IntPtr stmt, int col);
    [DllImport("winsqlite3")] static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport("winsqlite3")] static extern int sqlite3_close(IntPtr db);
}
