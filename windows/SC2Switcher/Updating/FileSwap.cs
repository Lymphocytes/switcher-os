using System.IO.Compression;

namespace SwitcherOS.Updating;

/// <summary>
/// Puts a whole new set of program files in place, or none of it. The new files are unpacked next to the old ones first, which is
/// where a full disk or a damaged setup shows. Only then does each old file step aside and the new one take its place: moves within
/// one disk need no space and take a moment, and Windows allows them for programs that are running. If one can't be placed, every
/// file goes back to how it was.
/// </summary>
public sealed class FileSwap
{
    readonly string _root, _new, _old, _half;
    readonly Action<string> _say;
    /// <summary>How often a file that something else holds is tried again (a virus scanner lets go within a moment), 250 ms apart.</summary>
    public int Tries = 20;
    /// <summary>Kept free besides the new files: logs, settings and Windows itself need some.</summary>
    public const long Spare = 200L << 20;

    public FileSwap(string root, Action<string> say)
    {
        _root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar); _say = say;
        _new = Path.Combine(_root, "update.new"); _old = Path.Combine(_root, "update.old");
        _half = Path.Combine(_root, "update.half");   // there while files are being swapped: finding it means the last time ended in between
    }

    /// <summary>What's missing in words, or null when there is room. Free: for tests; otherwise the disk is asked.</summary>
    public string? NoRoom(long need, long? free = null)
    {
        try
        {
            long have = free ?? new DriveInfo(Path.GetPathRoot(_root)!).AvailableFreeSpace;
            return have >= need + Spare ? null : $"Not enough free space: {(need + Spare) >> 20} MB is needed and {have >> 20} MB is free. Nothing was changed.";
        }
        catch { return null; }   // unknown: unpacking finds out, and nothing is replaced before that has worked
    }

    /// <summary>Replaces the files. Throws when that didn't work, with the old files back in place. Returns how many there were.
    /// The replaced files are then in <see cref="Replaced"/> until <see cref="Forget"/>.</summary>
    public int Put(ZipArchive zip)
    {
        if (!Recover()) throw new IOException("The last update ended halfway and Windows still holds some of its files. Restart the PC and run setup again.");
        Clear(_new); Clear(_old);
        var files = new List<string>();
        try
        {
            foreach (var e in zip.Entries)
            {
                var to = Path.GetFullPath(Path.Combine(_new, e.FullName));
                if (!to.StartsWith(_new + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || e.FullName.EndsWith('/')) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                Unpack(e, to);
                files.Add(Path.GetRelativePath(_new, to));
            }
        }
        catch { Clear(_new); throw; }

        File.WriteAllText(_half, "");
        var added = new List<string>(); var at = "";
        try
        {
            foreach (var f in files)
            {
                at = Path.Combine(_root, f);
                bool had = File.Exists(at);
                if (had) Move(at, Path.Combine(_old, f));
                else added.Add(at);
                Move(Path.Combine(_new, f), at);
            }
        }
        catch (Exception e)
        {
            foreach (var a in added) try { File.Delete(a); } catch { }
            bool back = PutBack();
            Clear(_new); if (back) Clear(_old);
            throw new IOException($"{at} couldn't be replaced: {e.Message}" + (back ? " The version that was there is back in place." : " Not every old file could be put back: restart the PC and run setup again."), e);
        }
        File.Delete(_half);
        Clear(_new);
        return files.Count;
    }

    /// <summary>Where the replaced files are after <see cref="Put"/>.</summary>
    public string Replaced => _old;
    /// <summary>Throws the replaced files away. One that is still running stays until the next time.</summary>
    public void Forget() => Clear(_old);

    /// <summary>The PC went off while files were being swapped: the old ones go back first, so that there is one whole version to replace.
    /// False: some couldn't, and they are only in update.old, which has to stay then.</summary>
    public bool Recover()
    {
        if (!File.Exists(_half)) return true;
        bool back = PutBack();
        _say("The last update ended halfway: " + (back ? "the version before it is back." : "not every old file could be put back."));
        return back;
    }

    /// <summary>.NET doesn't compare what it unpacks with the checksum in the zip, so a damaged file would be put in place unnoticed.</summary>
    static void Unpack(ZipArchiveEntry e, string to)
    {
        uint crc = ~0u; long n = 0; var buf = new byte[1 << 16];
        using (var from = e.Open())
        using (var f = File.Create(to))
            for (int got; (got = from.Read(buf)) > 0; n += got)
            {
                f.Write(buf, 0, got);
                for (int i = 0; i < got; i++) crc = Table[(byte)(crc ^ buf[i])] ^ (crc >> 8);
            }
        if (n != e.Length || ~crc != e.Crc32) throw new IOException($"{e.FullName} is damaged in this setup file: download it again.");
        File.SetLastWriteTime(to, e.LastWriteTime.DateTime);
    }

    static readonly uint[] Table = Enumerable.Range(0, 256).Select(i =>
    {
        uint c = (uint)i;
        for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    bool PutBack()
    {
        bool all = true;
        if (Directory.Exists(_old))
            foreach (var f in Directory.GetFiles(_old, "*", SearchOption.AllDirectories))
            {
                var at = Path.Combine(_root, Path.GetRelativePath(_old, f));
                try
                {
                    // A new file that is in use can't be written over, but it can step aside too.
                    if (File.Exists(at)) Move(at, Path.Combine(_new, "aside", Path.GetRelativePath(_old, f)));
                    Move(f, at);
                }
                catch (Exception e) { all = false; _say($"Couldn't put {Path.GetRelativePath(_old, f)} back: {e.Message}"); }
            }
        if (all) try { File.Delete(_half); } catch { }
        return all;
    }

    void Move(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        for (int n = 1; ; n++)
            try { File.Move(from, to, true); return; }
            catch (Exception e) when (n < Tries && File.Exists(from) && e is IOException or UnauthorizedAccessException) { Thread.Sleep(250); }
    }

    static void Clear(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); return; } catch { }
        // Something in it is still in use: everything else goes.
        try { foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) try { File.Delete(f); } catch { } } catch { }
    }
}
