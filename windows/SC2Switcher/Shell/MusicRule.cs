namespace SC2Switcher.Shell;

/// <summary>
/// Which song comes next in the music player. Shuffle doesn't repeat the song that just played, or one of the last few,
/// and Previous goes back through what you really heard.
/// </summary>
internal sealed class SongOrder
{
    readonly List<string> _heard = new();
    int _at = -1;
    /// <summary>This many songs in a row that don't play means the folder has nothing to play.</summary>
    public const int GiveUp = 10;

    public void Clear() { _heard.Clear(); _at = -1; }

    public string? First(IReadOnlyList<string> songs, bool shuffle, Random r) => songs.Count == 0 ? null : Went(songs[shuffle ? r.Next(songs.Count) : 0]);

    public string? Next(IReadOnlyList<string> songs, bool shuffle, Random r)
    {
        if (songs.Count == 0) return null;
        if (!shuffle) return Went(songs[(IndexOf(songs, Now) + 1) % songs.Count]);
        while (_at + 1 < _heard.Count) { _at++; if (songs.Contains(_heard[_at])) return Now; } // forward again after going back
        var lately = _heard.TakeLast(Math.Min(songs.Count / 2, 50)).ToHashSet();
        if (Now != null) lately.Add(Now);
        var left = songs.Where(s => !lately.Contains(s)).ToList();
        return Went(left.Count > 0 ? left[r.Next(left.Count)] : songs[r.Next(songs.Count)]);
    }

    public string? Previous(IReadOnlyList<string> songs, bool shuffle)
    {
        if (songs.Count == 0) return null;
        if (!shuffle) { int i = IndexOf(songs, Now); return Went(songs[i <= 0 ? songs.Count - 1 : i - 1]); }
        while (_at > 0) { _at--; if (songs.Contains(_heard[_at])) return Now; }
        return Now; // nothing was heard before this one: it starts again
    }

    string? Now => _at >= 0 ? _heard[_at] : null;
    static int IndexOf(IReadOnlyList<string> songs, string? s) { for (int i = 0; i < songs.Count; i++) if (songs[i] == s) return i; return -1; }

    string Went(string song)
    {
        _heard.RemoveRange(_at + 1, _heard.Count - _at - 1);
        _heard.Add(song);
        if (_heard.Count > 200) _heard.RemoveAt(0);
        _at = _heard.Count - 1;
        return song;
    }
}
