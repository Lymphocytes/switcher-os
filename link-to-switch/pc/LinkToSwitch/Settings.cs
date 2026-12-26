using System.Text.Json;

namespace LinkToSwitch;

/// <summary>What the person picked, kept in one small file.</summary>
internal sealed class Settings
{
    public bool Popups { get; set; } = true;
    public bool Sounds { get; set; } = true;
    public bool SendClipboard { get; set; }
    public bool FullScreen { get; set; } = true;
    /// <summary>"Switcher" follows Switcher OS; otherwise the name of a look.</summary>
    public string Look { get; set; } = "";
    public string SaveTo { get; set; } = "";
    /// <summary>A public download page for the phone app. Empty: this PC hands the app out itself.</summary>
    public string Page { get; set; } = "";
    public string Phone { get; set; } = "";
    /// <summary>0 clear, 1 balanced, 2 light on the network.</summary>
    public int Picture { get; set; } = 1;
    public string TalkTo { get; set; } = "";      // where a phone's microphone goes: a device's id, "" for the default output
    public bool PcMic { get; set; }               // this PC's microphone joins the voice chat
    public bool PhonesControl { get; set; } = true;
    public float PointerSpeed { get; set; } = 1;
    public bool MetPhone { get; set; }
    /// <summary>Newer versions go in by themselves while nothing here is in use.</summary>
    public bool AutoUpdate { get; set; } = true;

    static string File_ => Path.Combine(Program.Folder, "settings.json");
    static readonly object L = new();
    public static Settings Now { get; private set; } = new();
    public static void Load()
    {
        try { if (File.Exists(File_)) Now = JsonSerializer.Deserialize<Settings>(File.ReadAllText(File_)) ?? new(); }
        catch { try { File.Move(File_, File_ + ".broken", true); } catch { } }
    }
    public static void Save()
    {
        lock (L) try { var t = File_ + ".new"; File.WriteAllText(t, JsonSerializer.Serialize(Now, new JsonSerializerOptions { WriteIndented = true })); File.Move(t, File_, true); } catch { }
    }

    /// <summary>Where files from the phone land.</summary>
    public string Files
    {
        get
        {
            var d = SaveTo.Length > 0 && Directory.Exists(SaveTo) ? SaveTo : Path.Combine(Folders.Downloads, "Link to Switch");
            Directory.CreateDirectory(d); return d;
        }
    }
}

internal static class Folders
{
    [System.Runtime.InteropServices.DllImport("shell32.dll")] static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);
    /// <summary>The Downloads folder, also when it was moved to another drive.</summary>
    public static string Downloads
    {
        get
        {
            var id = new Guid("374DE290-123F-4565-9164-39C4925E467B");
            try { if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out var p) == 0) { var s = System.Runtime.InteropServices.Marshal.PtrToStringUni(p); System.Runtime.InteropServices.Marshal.FreeCoTaskMem(p); if (!string.IsNullOrEmpty(s)) return s; } } catch { }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }
    }
}
