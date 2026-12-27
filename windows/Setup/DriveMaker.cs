using System.Diagnostics;
using System.Text.Json;

namespace SwitcherOSSetup;

sealed record UsbDrive(int Number, string Name, long Bytes)
{
    public string Size => Bytes >= 1_000_000_000_000 ? $"{Bytes / 1e12:0.0} TB" : $"{Bytes / 1e9:0} GB";
}
sealed record WindowsFile(string Path, long Bytes)
{
    public string Name => System.IO.Path.GetFileName(Path);
    public string Where => $"{Bytes / 1e9:0.0} GB  ·  {System.IO.Path.GetDirectoryName(Path)}";
}

/// <summary>
/// Makes a Switcher OS install drive from a USB stick and the Windows file (ISO) you downloaded from Microsoft.
/// Nothing of Windows is shipped with Switcher OS: the stick is built on your PC from your own download.
/// The stick starts Windows' installer, which hands over to SwitcherPE.exe (the controller pages) at once.
/// </summary>
sealed class DriveMaker
{
    readonly Action<string> _say;
    public Action<int, int>? Progress;                  // step, percent (-1 = unknown)
    public DriveMaker(Action<string> say) { _say = say; }
    public const string MicrosoftPage = "https://www.microsoft.com/software-download/windows11";
    public static readonly string[] Steps = { "Checking the Windows file", "Erasing the stick", "Copying Windows' installer", "Copying Windows itself", "Adding Switcher OS" };

    // ------------------------------------------------------------------ finding things

    /// <summary>USB drives only, never the disk Windows runs from. Asked from Windows itself.</summary>
    public static List<UsbDrive> UsbDrives()
    {
        return ReadDrives(Ps("@(Get-Disk | Where-Object { $_.BusType -eq 'USB' -and -not $_.IsBoot -and -not $_.IsSystem -and $_.Size -ge 7GB } | Select-Object Number, FriendlyName, Size) | ConvertTo-Json -Compress"));
    }

    /// <summary>Reads PowerShell's answer: a list for two drives or more, but the drive itself, without a list around it, for one.</summary>
    public static List<UsbDrive> ReadDrives(string json)
    {
        var list = new List<UsbDrive>();
        if (string.IsNullOrWhiteSpace(json)) return list;
        try
        {
            using var doc = JsonDocument.Parse(json);
            foreach (var d in doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray().ToArray() : new[] { doc.RootElement })
                list.Add(new UsbDrive(d.GetProperty("Number").GetInt32(), (d.GetProperty("FriendlyName").GetString() ?? "USB drive").Trim(), d.GetProperty("Size").GetInt64()));
        }
        catch { }
        return list;
    }

    /// <summary>Windows files in the places downloads usually land.</summary>
    public static List<WindowsFile> FindWindowsFiles()
    {
        var found = new List<WindowsFile>();
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var places = new List<string> { Path.Combine(home, "Downloads"), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) };
        foreach (var d in DriveInfo.GetDrives()) if (d.IsReady && d.DriveType is DriveType.Fixed or DriveType.Removable) places.Add(d.RootDirectory.FullName);
        foreach (var dir in places.Distinct(StringComparer.OrdinalIgnoreCase))
            try
            {
                foreach (var f in Directory.EnumerateFiles(dir, "*.iso"))
                {
                    var fi = new FileInfo(f);
                    if (fi.Length > 3_000_000_000 && !fi.Name.Contains("SwitcherOS", StringComparison.OrdinalIgnoreCase)) found.Add(new WindowsFile(f, fi.Length));
                }
            }
            catch { }
        return found.OrderByDescending(f => File.GetLastWriteTime(f.Path)).ToList();
    }

    // ------------------------------------------------------------------ making the stick

    public void Make(WindowsFile iso, UsbDrive usb)
    {
        string? mounted = null;
        try
        {
            Progress?.Invoke(0, -1);
            mounted = Ps($"(Mount-DiskImage -ImagePath '{iso.Path.Replace("'", "''")}' -PassThru | Get-Volume).DriveLetter").Trim();
            if (mounted.Length != 1) throw new InvalidOperationException("Windows couldn't open that file. Download it again from Microsoft's page.");
            var src = mounted + @":\";
            var wim = new[] { "install.wim", "install.esd" }.Select(n => Path.Combine(src, "sources", n)).FirstOrDefault(File.Exists);
            if (wim == null || !File.Exists(Path.Combine(src, "sources", "boot.wim"))) throw new InvalidOperationException("That file isn't a Windows install disc (it has no sources\\install.wim).");
            _say("Windows file: " + iso.Name);

            // The same stick, still there, still USB? Checked again right before it is erased.
            var now = UsbDrives().FirstOrDefault(d => d.Number == usb.Number);
            if (now == null || now.Name != usb.Name || now.Bytes != usb.Bytes) throw new InvalidOperationException("The USB stick changed or was unplugged. Nothing was erased.");

            Progress?.Invoke(1, -1);
            char letter = FreeLetter();
            // One FAT32 partition (what every PC can start from), at most 32 GB, which is as large as Windows formats FAT32.
            long mb = Math.Min(usb.Bytes / 1_048_576 - 16, 32_000);
            var script = Path.Combine(Path.GetTempPath(), "switcheros-stick.txt");
            File.WriteAllText(script, $"select disk {usb.Number}\r\nclean\r\nconvert mbr\r\ncreate partition primary size={mb}\r\nformat quick fs=fat32 label=\"SWITCHEROS\"\r\nactive\r\nassign letter={letter}\r\nexit\r\n");
            if (Run("diskpart.exe", $"/s \"{script}\"") != 0 || !Directory.Exists(letter + @":\")) throw new InvalidOperationException("The stick couldn't be erased and formatted. Try another stick or another USB port.");
            var dst = letter + @":\";
            _say($"Stick erased: {usb.Name} is now {letter}:");

            Progress?.Invoke(2, -1);
            bool big = new FileInfo(wim).Length >= 4_290_000_000;
            int rc = Run("robocopy.exe", $"{src} {dst} /E /R:1 /W:1 /NFL /NDL /NJH /NJS /NP" + (big ? $" /XF {Path.GetFileName(wim)}" : ""));
            if (rc >= 8) throw new InvalidOperationException("Copying Windows' installer to the stick failed. The stick may be faulty.");

            Progress?.Invoke(3, -1);
            if (big)
            {
                if (wim.EndsWith(".esd", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("This Windows file is packed in a way that doesn't fit on a stick. Use the ISO from Microsoft's download page.");
                // FAT32 can't hold a file over 4 GB, so Windows' own tool splits it; the installer reads the pieces back as one.
                if (Run("dism.exe", $"/Split-Image /ImageFile:\"{wim}\" /SWMFile:\"{dst}sources\\install.swm\" /FileSize:3800") != 0) throw new InvalidOperationException("Copying Windows to the stick failed. The stick may be faulty or too small.");
            }

            Progress?.Invoke(4, -1);
            AddSwitcherOs(dst);
            _say("Done.");
        }
        finally
        {
            if (mounted != null) try { Ps($"Dismount-DiskImage -ImagePath '{iso.Path.Replace("'", "''")}' | Out-Null"); } catch { }
        }
    }

    /// <summary>The Switcher OS part of the stick: this setup program itself, the controller pages for the installer, and the two answer files.</summary>
    public void AddSwitcherOs(string dst)
    {
        var os = Path.Combine(dst, "SwitcherOS"); var pe = Path.Combine(os, "pe"); var setup = Path.Combine(os, "setup");
        Directory.CreateDirectory(pe); Directory.CreateDirectory(setup); Directory.CreateDirectory(Path.Combine(pe, "drivers"));   // drivers: only for a disk controller driver the user adds
        File.Copy(Environment.ProcessPath!, Path.Combine(os, "SwitcherOS-Setup.exe"), true);
        foreach (var name in new[] { "SwitcherPE.exe", "main-r.ttf", "main-b.ttf" }) Res(name, Path.Combine(pe, name));
        Res("autounattend.xml", Path.Combine(dst, "autounattend.xml"));
        Res("first-start.xml", Path.Combine(setup, "first-start.xml"));
        File.WriteAllText(Path.Combine(setup, "first-start.xml"), Region.FillFromThisPc(File.ReadAllText(Path.Combine(setup, "first-start.xml"))));
        Res("stick-readme.txt", Path.Combine(os, "README.txt"));
        // No Xbox controller files go on the stick: the small Windows a stick starts can't use this PC's copies (its XInput closes the
        // install pages at once, and its drivers are refused there without their signature files). Found in the first install test.
        _say("Switcher OS added to the stick.");
    }

    static void Res(string name, string to)
    {
        using var s = typeof(DriveMaker).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException(name + " is missing from this setup program.");
        using var f = File.Create(to); s.CopyTo(f);
    }

    static void CopyDir(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
        foreach (var d in Directory.GetDirectories(from)) CopyDir(d, Path.Combine(to, Path.GetFileName(d)));
    }

    static char FreeLetter()
    {
        var used = DriveInfo.GetDrives().Select(d => char.ToUpperInvariant(d.Name[0])).ToHashSet();
        for (char c = 'U'; c >= 'G'; c--) if (!used.Contains(c)) return c;
        throw new InvalidOperationException("No free drive letter.");
    }

    int Run(string exe, string args)
    {
        using var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
        p.OutputDataReceived += (_, e) =>
        {
            if (e.Data == null) return;
            int i = e.Data.IndexOf('%');
            if (i > 0) { int j = i; while (j > 0 && (char.IsDigit(e.Data[j - 1]) || e.Data[j - 1] == '.')) j--; if (double.TryParse(e.Data[j..i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)) Progress?.Invoke(-1, (int)v); }
        };
        p.BeginOutputReadLine(); p.WaitForExit();
        return p.ExitCode;
    }

    static string Ps(string command)
    {
        using var p = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"" + command.Replace("\"", "\\\"") + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
        var o = p.StandardOutput.ReadToEnd(); p.WaitForExit();
        return o;
    }
}
