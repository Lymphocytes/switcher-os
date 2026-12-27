using System.IO.Compression;

namespace SC2Switcher.Shell;

/// <summary>Makes a zip of files and folders. Either all of it is in there, or no zip is left behind.</summary>
internal static class ZipMaker
{
    public static void Make(string zipPath, IReadOnlyList<string> items)
    {
        try
        {
            using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in items)
            {
                var path = Path.TrimEndingDirectorySeparator(item);
                var name = Free(Path.GetFileName(path), Directory.Exists(path), used);
                if (File.Exists(path)) zip.CreateEntryFromFile(path, name);
                else if (Directory.Exists(path)) Folder(zip, path, name);
                else throw new FileNotFoundException(Path.GetFileName(path) + " isn't there any more");
            }
        }
        catch { try { File.Delete(zipPath); } catch { } throw; }
    }

    static void Folder(ZipArchive zip, string path, string name)
    {
        var inside = Directory.GetFileSystemEntries(path);
        if (inside.Length == 0) zip.CreateEntry(name + "/"); // an empty folder is part of it too
        foreach (var p in inside)
        {
            var inner = name + "/" + Path.GetFileName(p);
            if (Directory.Exists(p)) Folder(zip, p, inner); else zip.CreateEntryFromFile(p, inner);
        }
    }

    /// <summary>Search results can come from different folders and share a name: the second becomes "name (2)".</summary>
    static string Free(string name, bool folder, HashSet<string> used)
    {
        string stem = folder ? name : Path.GetFileNameWithoutExtension(name), ext = folder ? "" : Path.GetExtension(name);
        for (int i = 2; !used.Add(name); i++) name = $"{stem} ({i}){ext}";
        return name;
    }
}
