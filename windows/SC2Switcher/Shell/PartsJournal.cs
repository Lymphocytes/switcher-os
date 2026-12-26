using System.Text.Json;

namespace SC2Switcher.Shell;

/// <summary>One part of Windows that game mode can turn off. Kind says how (service, process, explorer, reg).</summary>
public sealed record Part(string Id, string Kind, string Target, string Name, string Why, string Group, string? Back = null, bool Default = true);

/// <summary>What the journal needs from Windows. Kept apart so the rules below can be checked without Windows.</summary>
public interface IPartsOs
{
    /// <summary>How the part is right now, as text that <see cref="Back"/> understands; null when there is nothing to turn off
    /// (it isn't there, or it was already off, in which case it must stay off afterwards too).</summary>
    string? Read(Part p);
    bool Off(Part p, string was);
    /// <summary>Puts the part back exactly as <paramref name="was"/> says.</summary>
    bool Back(Part p, string was);
}

/// <summary>
/// The record of what game mode turned off. The rule that makes it safe: how a part was is written to disk BEFORE
/// the part is touched, and that first note is never overwritten, so whatever happens (crash, power cut, update,
/// uninstall) the next run can put back exactly what was there, and things that were already off stay off.
/// </summary>
public sealed class PartsJournal
{
    public sealed class Entry
    {
        public Part Part { get; set; } = null!;
        public string Was { get; set; } = "";
        public DateTime At { get; set; }
        public int Tries { get; set; }
    }

    readonly string _path;
    readonly IPartsOs _os;
    readonly Action<string> _log;
    readonly object _lock = new();
    List<Entry> _entries;

    public PartsJournal(string path, IPartsOs os, Action<string>? log = null)
    {
        _path = path; _os = os; _log = log ?? (_ => { });
        _entries = Load(path, out bool fromCopy);
        // The journal itself was missing or unreadable and its copy was used: write the journal again at once, so everything that
        // looks for it (the starter, the installer, the next run) finds it.
        if (fromCopy && _entries.Count > 0) { try { Save(); _log("parts: the notes were restored from their copy"); } catch (Exception e) { _log("parts: the notes couldn't be rewritten (" + e.Message + ")"); } }
    }

    public bool Pending { get { lock (_lock) return _entries.Count > 0; } }
    public IReadOnlyList<Entry> Entries { get { lock (_lock) return _entries.ToList(); } }
    public bool IsOff(string id) { lock (_lock) return _entries.Any(e => e.Part.Id == id); }

    static List<Entry> Load(string path, out bool fromCopy)
    {
        // The journal, or its last good copy if a power cut caught it half-written or something took the file away.
        fromCopy = false;
        foreach (var f in new[] { path, path + ".bak" })
        {
            try { if (File.Exists(f)) { var l = JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(f))?.Where(e => e?.Part != null).ToList() ?? new(); fromCopy = f != path; return l; } }
            catch { }
        }
        return new();
    }

    void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        // Everything is back: the copy goes first. If only the journal were deleted and the copy stayed (a crash in between),
        // the next run would take the older copy for the truth and "put back" things a second time.
        if (_entries.Count == 0) { File.Delete(_path + ".bak"); File.Delete(_path); return; }
        var tmp = _path + ".new";
        using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            f.Write(JsonSerializer.SerializeToUtf8Bytes(_entries, new JsonSerializerOptions { WriteIndented = true }));
            f.Flush(true); // on the disk, not just in Windows' cache, before anything is turned off
        }
        if (File.Exists(_path)) File.Replace(tmp, _path, _path + ".bak"); else File.Move(tmp, _path, true);
    }

    /// <summary>Turns the given parts off. Safe to call again and again (a service that came back is stopped again).</summary>
    public void TurnOff(IEnumerable<Part> parts)
    {
        lock (_lock)
            foreach (var p in parts)
            {
                try
                {
                    var known = _entries.FirstOrDefault(e => e.Part.Id == p.Id);
                    var now = _os.Read(p);
                    if (now == null) continue;                       // already off or not there: leave it, note nothing new
                    if (known == null)
                    {
                        known = new Entry { Part = p, Was = now, At = DateTime.Now };
                        _entries.Add(known);
                        try { Save(); }
                        catch (Exception e) { _entries.Remove(known); _log($"parts: {p.Id} left on, the note couldn't be saved ({e.Message})"); continue; }
                    }
                    bool ok = _os.Off(p, known.Was);
                    _log($"parts: {p.Id} off{(ok ? "" : " (didn't work)")}, was {known.Was}");
                    if (!ok && _os.Read(p) == known.Was) { _entries.Remove(known); Save(); } // nothing changed: nothing to put back
                }
                catch (Exception e) { _log($"parts: {p.Id}: {e.Message}"); }
            }
    }

    /// <summary>Puts everything back, newest first. Only the given ids when <paramref name="only"/> is set.</summary>
    /// <param name="stop">Asked before every part: true leaves it and the rest noted for the next run (Windows is closing).</param>
    public void PutBack(Func<Part, bool>? only = null, Func<bool>? stop = null)
    {
        lock (_lock)
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                var e = _entries[i];
                if (only != null && !only(e.Part)) continue;
                if (stop?.Invoke() == true) { _log("parts: Windows is closing, the rest stays noted"); return; }
                bool ok = false;
                try { ok = _os.Back(e.Part, e.Was); } catch (Exception ex) { _log($"parts: {e.Part.Id} back: {ex.Message}"); }
                _log($"parts: {e.Part.Id} back to {e.Was}{(ok ? "" : " (didn't work)")}");
                // Something that can't be put back is tried again at the next three starts, then dropped with a note in the log.
                if (ok || ++e.Tries >= 4) _entries.RemoveAt(i);
                try { Save(); } catch { }
            }
    }
}
