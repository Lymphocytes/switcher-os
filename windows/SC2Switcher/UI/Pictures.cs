using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace SC2Switcher.UI;

/// <summary>Game pictures that a launcher only keeps as a web address: fetched once and kept on this PC.</summary>
internal static class Pictures
{
    static readonly ConcurrentDictionary<string, string> _from = new(StringComparer.OrdinalIgnoreCase);
    static readonly ConcurrentDictionary<string, long> _failed = new(StringComparer.OrdinalIgnoreCase);
    static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SC2Switcher", "covers");

    /// <summary>Where the picture is, or will be once Have() has fetched it.</summary>
    public static string? For(string? url)
    {
        if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != "https") return null;
        var file = Path.Combine(Dir, Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(url))) + ".img");
        _from[file] = url;
        return file;
    }

    /// <summary>True when it still has to come from the web.</summary>
    public static bool Far(string? path) => path != null && _from.ContainsKey(path) && !File.Exists(path);

    /// <summary>True when the picture is on this PC. Fetches it first if needed, so call it off the screen's thread.</summary>
    public static bool Have(string? path)
    {
        if (path == null) return false;
        if (File.Exists(path)) return true;
        if (!_from.TryGetValue(path, out var url)) return false;
        if (_failed.TryGetValue(path, out var at) && Environment.TickCount64 < at) return false;
        try
        {
            var bytes = SC2Switcher.Shell.Hub.Hub.Http.GetByteArrayAsync(url).GetAwaiter().GetResult();
            if (bytes.Length is < 200 or > 12_000_000) throw new InvalidDataException();
            Directory.CreateDirectory(Dir);
            var tmp = path + "." + Environment.CurrentManagedThreadId; File.WriteAllBytes(tmp, bytes); File.Move(tmp, path, true);
            return true;
        }
        // No answer at all is most likely this PC being offline: soon again. A picture the web doesn't have can wait.
        catch (Exception e) { _failed[path] = Environment.TickCount64 + (e is HttpRequestException { StatusCode: null } or TaskCanceledException ? 1 : 30) * 60_000; return false; }
    }
}
