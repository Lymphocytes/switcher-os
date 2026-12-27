using System.Diagnostics;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace SC2Switcher.Shell.Settings;

// ====================================================================== power

internal static class PowerApi
{
    [DllImport("powrprof.dll")] static extern uint PowerGetEffectiveOverlayScheme(out Guid g);
    [DllImport("powrprof.dll")] static extern uint PowerSetActiveOverlayScheme(Guid g);

    public static readonly string[] ModeNames = { "Best power efficiency", "Balanced", "Best performance" };
    static readonly Guid[] ModeGuids = { new("961cc777-2547-4f9d-8174-7d86181b8a7a"), Guid.Empty, new("ded574b5-45a0-4f42-8737-46345c09c238") };

    public static int Mode() { try { if (PowerGetEffectiveOverlayScheme(out var g) == 0) return Math.Max(0, Array.IndexOf(ModeGuids, g)); } catch { } return 1; }
    public static void SetMode(int i) { if (PowerSetActiveOverlayScheme(ModeGuids[i]) != 0) throw new Exception("Windows refused that power mode"); }

    public sealed record Plan(string Guid, string Name, bool Active);
    public static List<Plan> Plans()
    {
        var list = new List<Plan>();
        foreach (Match m in Regex.Matches(Sys.Run("powercfg.exe", "/list"), @"([0-9a-f\-]{36})\s+\((.+?)\)\s*(\*)?", RegexOptions.IgnoreCase))
            list.Add(new Plan(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Success));
        return list;
    }
    public static void SetPlan(string guid) => Sys.Run("powercfg.exe", "/setactive " + guid);

    /// <summary>AC value of a power setting of the current plan (seconds for timeouts).</summary>
    public static int Get(string sub, string setting)
    {
        var o = Sys.Run("powercfg.exe", $"/q SCHEME_CURRENT {sub} {setting}");
        // Its words are in Windows' language, so go by place: the last two numbers are the value on mains power and on battery.
        var m = Regex.Matches(o, @":\s*0x([0-9a-f]{8})\s*$", RegexOptions.IgnoreCase | RegexOptions.Multiline);
        return m.Count >= 2 ? unchecked((int)Convert.ToUInt32(m[^2].Groups[1].Value, 16)) : -1;
    }
    public static void Set(string sub, string setting, int value)
    {
        Sys.Run("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {sub} {setting} {value}");
        Sys.Run("powercfg.exe", $"/setdcvalueindex SCHEME_CURRENT {sub} {setting} {value}");
        Sys.Run("powercfg.exe", "/setactive SCHEME_CURRENT");
    }

    public static readonly int[] Timeouts = { 60, 120, 180, 300, 600, 900, 1200, 1800, 2700, 3600, 7200, 10800, 18000, 0 };
    public static string TimeoutName(int sec)
    {
        if (sec <= 0) return "Never";
        static string N(int n, string what) => n == 0 ? "" : $"{n} {what}{(n == 1 ? "" : "s")} ";
        return (N(sec / 3600, "hour") + N(sec / 60 % 60, "minute") + N(sec % 60, "second")).TrimEnd();
    }

    public static bool HibernateOn => Sys.RegBool(@"HKLM\SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled", false);
    public static bool FastStartup => Sys.RegBool(@"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", false);
}

// ====================================================================== network

internal static class NetApi
{
    public sealed record Adapter(string Name, string Kind, bool Up, string Ip, string Speed, string Mac);
    public static List<Adapter> Adapters()
    {
        var list = new List<Adapter>();
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (n.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            if (n.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase) || n.Description.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase)
                || n.Description.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase) || n.Name.StartsWith("vEthernet", StringComparison.OrdinalIgnoreCase)) continue;
            string kind = n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wi-Fi" : n.NetworkInterfaceType == NetworkInterfaceType.Ethernet ? "Ethernet" : n.NetworkInterfaceType.ToString();
            if ((int)n.NetworkInterfaceType == 53) { if (n.OperationalStatus != OperationalStatus.Up) continue; kind = "Virtual"; } // made by a program, like a VPN
            string ip = "";
            try { ip = n.GetIPProperties().UnicastAddresses.FirstOrDefault(a => a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)?.Address.ToString() ?? ""; } catch { }
            string speed = n.OperationalStatus == OperationalStatus.Up && n.Speed > 0 ? (n.Speed >= 1_000_000_000 ? $"{n.Speed / 1_000_000_000.0:0.#} Gbps" : $"{n.Speed / 1_000_000} Mbps") : "";
            string mac = string.Join(":", n.GetPhysicalAddress().GetAddressBytes().Select(b => b.ToString("X2")));
            list.Add(new Adapter(n.Name, kind, n.OperationalStatus == OperationalStatus.Up, ip, speed, mac));
        }
        return list.OrderByDescending(a => a.Up).ToList();
    }

    public static bool Internet()
    {
        // Windows' own answer first: a VPN often drops pings while everything else works.
        try { if (Windows.Networking.Connectivity.NetworkInformation.GetConnectionProfiles().Any(c => c.GetNetworkConnectivityLevel() == Windows.Networking.Connectivity.NetworkConnectivityLevel.InternetAccess)) return true; } catch { }
        try { using var p = new Ping(); return p.Send("1.1.1.1", 1500).Status == IPStatus.Success; } catch { return false; }
    }

    public sealed record Wifi(string Ssid, int Signal, string Auth, bool Known, bool Connected);

    public static bool HasWifi => NetworkInterface.GetAllNetworkInterfaces().Any(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211);
    public static string? WifiAdapterName => NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)?.Name;

    public static (string? Ssid, int Signal) Connected()
    {
        var o = Sys.Run("netsh.exe", "wlan show interfaces");
        var s = Regex.Match(o, @"^\s*SSID\s*:\s*(.+)$", RegexOptions.Multiline);
        var q = Regex.Match(o, @"^\s*Signal\s*:\s*(\d+)%", RegexOptions.Multiline);
        bool conn = Regex.IsMatch(o, @"^\s*State\s*:\s*connected", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        return conn && s.Success ? (s.Groups[1].Value.Trim(), q.Success ? int.Parse(q.Groups[1].Value) : 0) : (null, 0);
    }

    public static List<string> Profiles() =>
        Regex.Matches(Sys.Run("netsh.exe", "wlan show profiles"), @"All User Profile\s*:\s*(.+)$", RegexOptions.Multiline).Select(m => m.Groups[1].Value.Trim()).ToList();

    /// <summary>Networks in range, or an error message (Windows needs location turned on to list Wi-Fi networks).</summary>
    static readonly object _scan = new();
    static (List<Wifi> List, string? Error) _nets = (new(), null);
    static long _scanned = -1, _read;

    /// <summary>The same network as it is now, for a page that was opened earlier.</summary>
    public static Wifi Latest(Wifi w) => _nets.List.FirstOrDefault(n => n.Ssid == w.Ssid) ?? w;

    /// <summary>After connecting, disconnecting or forgetting: who is connected and which are saved, without waiting for the next look around.</summary>
    static void Refresh()
    {
        var cur = Connected().Ssid; var known = Profiles();
        lock (_scan) _nets = (_nets.List.Select(n => n with { Connected = n.Ssid == cur, Known = known.Contains(n.Ssid) }).ToList(), _nets.Error);
    }

    public static void Rescan() { lock (_scan) _scanned = -1; }

    /// <summary>
    /// The networks Windows knows of right now; asks it to look around as well, and new ones show the next time this is asked
    /// (the page does every couple of seconds). Known ones keep their place, so nothing moves under the cursor.
    /// </summary>
    public static (List<Wifi> List, string? Error) Scan()
    {
        lock (_scan)
        {
            long now = Environment.TickCount64;
            if (_scanned < 0 || now - _read > 10000) _nets = (new(), null); // a fresh visit
            else if (now - _scanned is > 12000 and < 40000) { _read = now; return _nets; }
            if (_scanned < 0 || now - _scanned > 12000) { TriggerScan(); _scanned = now; }
            for (int i = 0; ; i++)
            {
                var got = ReadNetworks();
                if (got.Error != null) return _nets = got;
                var list = _nets.List.Select(o => got.List.FirstOrDefault(n => n.Ssid == o.Ssid) ?? o with { Connected = false }).ToList();
                list.AddRange(got.List.Where(n => list.All(o => o.Ssid != n.Ssid)));
                _nets = (list, null); _read = Environment.TickCount64;
                if (list.Any(w => !w.Connected) || i >= 6) return _nets; // the one you're on is often all it knows at first
                Thread.Sleep(600);
            }
        }
    }

    static (List<Wifi> List, string? Error) ReadNetworks()
    {
        var o = Sys.Run("netsh.exe", "wlan show networks mode=bssid");
        if (o.Contains("location", StringComparison.OrdinalIgnoreCase) && !o.Contains("SSID 1", StringComparison.OrdinalIgnoreCase))
            return (new(), "Windows only lists Wi-Fi networks when Location is on (in Privacy & security).");
        var known = Profiles(); var cur = Connected().Ssid;
        var list = new List<Wifi>();
        foreach (var block in Regex.Split(o, @"^SSID \d+ : ", RegexOptions.Multiline).Skip(1))
        {
            var lines = block.Split('\n');
            string ssid = lines[0].Trim();
            if (ssid.Length == 0) continue;
            var sig = Regex.Matches(block, @"Signal\s*:\s*(\d+)%").Select(m => int.Parse(m.Groups[1].Value)).DefaultIfEmpty(0).Max();
            var auth = Regex.Match(block, @"Authentication\s*:\s*(.+)").Groups[1].Value.Trim();
            list.Add(new Wifi(ssid, sig, auth, known.Contains(ssid), ssid == cur));
        }
        return (list.GroupBy(w => w.Ssid).Select(g => g.OrderByDescending(w => w.Signal).First()).OrderByDescending(w => w.Connected).ThenByDescending(w => w.Signal).ToList(), null);
    }

    [DllImport("wlanapi.dll")] static extern int WlanOpenHandle(uint v, IntPtr r, out uint nv, out IntPtr h);
    [DllImport("wlanapi.dll")] static extern int WlanEnumInterfaces(IntPtr h, IntPtr r, out IntPtr list);
    [DllImport("wlanapi.dll")] static extern int WlanScan(IntPtr h, ref Guid g, IntPtr ssid, IntPtr ie, IntPtr r);
    [DllImport("wlanapi.dll")] static extern int WlanCloseHandle(IntPtr h, IntPtr r);
    [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr p);

    static bool TriggerScan()
    {
        bool any = false;
        try
        {
            if (WlanOpenHandle(2, IntPtr.Zero, out _, out var h) != 0) return false;
            try
            {
                if (WlanEnumInterfaces(h, IntPtr.Zero, out var list) != 0) return false;
                int n = Marshal.ReadInt32(list);
                for (int i = 0; i < n; i++)
                {
                    var g = Marshal.PtrToStructure<Guid>(list + 8 + i * 532); // WLAN_INTERFACE_INFO is 532 bytes, GUID first
                    if (WlanScan(h, ref g, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) == 0) any = true;
                }
                WlanFreeMemory(list);
            }
            finally { WlanCloseHandle(h, IntPtr.Zero); }
        }
        catch { }
        return any;
    }
    public static string Connect(Wifi w, string? password) { try { return Join(w, password); } finally { Refresh(); } }

    static string Join(Wifi w, string? password)
    {
        if (!w.Known)
        {
            string esc(string s) => System.Security.SecurityElement.Escape(s)!;
            bool open = w.Auth.StartsWith("Open", StringComparison.OrdinalIgnoreCase);
            bool wpa3 = w.Auth.Contains("WPA3", StringComparison.OrdinalIgnoreCase);
            string auth = open ? "open" : wpa3 ? "WPA3SAE" : "WPA2PSK";
            string sec = open ? "<sharedKey><keyType>passPhrase</keyType><protected>false</protected><keyMaterial></keyMaterial></sharedKey>" : $"<sharedKey><keyType>passPhrase</keyType><protected>false</protected><keyMaterial>{esc(password ?? "")}</keyMaterial></sharedKey>";
            if (open) sec = "";
            var xml = $@"<?xml version=""1.0""?>
<WLANProfile xmlns=""http://www.microsoft.com/networking/WLAN/profile/v1"">
<name>{esc(w.Ssid)}</name><SSIDConfig><SSID><name>{esc(w.Ssid)}</name></SSID></SSIDConfig>
<connectionType>ESS</connectionType><connectionMode>auto</connectionMode>
<MSM><security><authEncryption><authentication>{auth}</authentication><encryption>{(open ? "none" : "AES")}</encryption><useOneX>false</useOneX></authEncryption>{sec}</security></MSM>
</WLANProfile>";
            var f = Path.Combine(Path.GetTempPath(), "sc2-wifi-" + Guid.NewGuid().ToString("N") + ".xml");
            File.WriteAllText(f, xml);
            try { Sys.Run("netsh.exe", $"wlan add profile filename=\"{f}\" user=all"); }
            finally { try { File.Delete(f); } catch { } } // our own temporary file, holds the password
        }
        Sys.Run("netsh.exe", $"wlan connect name=\"{w.Ssid}\" ssid=\"{w.Ssid}\"");
        for (int i = 0; i < 15; i++) { Thread.Sleep(1000); if (Connected().Ssid == w.Ssid) return $"Connected to {w.Ssid}"; }
        if (w.Known) return $"Couldn't connect to {w.Ssid}. If its password changed, forget the network first.";
        DropProfile(w.Ssid); // saved just now with a password that didn't work: Windows would keep trying it and never ask again
        return $"Couldn't connect to {w.Ssid}. Check the password and try again.";
    }

    public static void Disconnect() { Sys.Run("netsh.exe", "wlan disconnect"); for (int i = 0; i < 10 && Connected().Ssid != null; i++) Thread.Sleep(300); Refresh(); }
    public static void Forget(string ssid) { DropProfile(ssid); Refresh(); }
    static void DropProfile(string ssid) => Sys.Run("netsh.exe", $"wlan delete profile name=\"{ssid}\"");
}

// ====================================================================== radios and Bluetooth (through WinRT in PowerShell)

internal static class RadioApi
{
    public sealed record Radio(string Kind, bool On);

    const string Load = @"
[Windows.Devices.Radios.Radio,Windows.System.Devices,ContentType=WindowsRuntime] | Out-Null
[void](Await ([Windows.Devices.Radios.Radio]::RequestAccessAsync()) ([Windows.Devices.Radios.RadioAccessStatus]))
$radios = Await ([Windows.Devices.Radios.Radio]::GetRadiosAsync()) ([System.Collections.Generic.IReadOnlyList[Windows.Devices.Radios.Radio]])
";

    public static List<Radio> List()
    {
        var o = Sys.Ps(Sys.WinRt + Load + "foreach ($r in $radios) { \"R`t$($r.Kind)`t$($r.State)\" }", 30000);
        return o.Split('\n').Where(l => l.StartsWith("R\t")).Select(l => l.Trim().Split('\t')).Where(a => a.Length >= 3).Select(a => new Radio(a[1], a[2] == "On")).ToList();
    }

    /// <summary>kind: Bluetooth, WiFi, MobileBroadband, or * for all (airplane mode).</summary>
    public static void Set(string kind, bool on) =>
        Sys.Ps(Sys.WinRt + Load + $"foreach ($r in $radios) {{ if ('{kind}' -eq '*' -or $r.Kind -eq '{kind}') {{ [void](Await ($r.SetStateAsync('{(on ? "On" : "Off")}')) ([Windows.Devices.Radios.RadioAccessStatus])) }} }}", 30000);
}

internal static class BtApi
{
    public sealed record Dev(string Id, string Name, bool Connected, bool Paired);

    const string Load = @"
[Windows.Devices.Enumeration.DeviceInformation,Windows.Devices.Enumeration,ContentType=WindowsRuntime] | Out-Null
[Windows.Devices.Bluetooth.BluetoothDevice,Windows.Devices.Bluetooth,ContentType=WindowsRuntime] | Out-Null
[Windows.Devices.Bluetooth.BluetoothLEDevice,Windows.Devices.Bluetooth,ContentType=WindowsRuntime] | Out-Null
$props = [System.Collections.Generic.List[string]]::new(); $props.Add('System.Devices.Aep.IsConnected')
function Find($sel) { Await ([Windows.Devices.Enumeration.DeviceInformation]::FindAllAsync($sel, $props)) ([Windows.Devices.Enumeration.DeviceInformationCollection]) }
";

    static List<Dev> Parse(string o, bool paired) => o.Split('\n').Where(l => l.StartsWith("D\t")).Select(l => l.TrimEnd('\r').Split('\t')).Where(a => a.Length >= 4 && a[2].Length > 0)
        .Select(a => new Dev(a[1], a[2], a[3] == "True", paired)).ToList() is var all ? SameNameRule.Sort(all, d => d.Id, d => d.Name, d => d.Connected).Select(s => s.Dev with { Name = s.Name }).ToList() : new();

    public static List<Dev> Paired() => Parse(Sys.Ps(Sys.WinRt + Load + @"
foreach ($sel in @([Windows.Devices.Bluetooth.BluetoothDevice]::GetDeviceSelectorFromPairingState($true), [Windows.Devices.Bluetooth.BluetoothLEDevice]::GetDeviceSelectorFromPairingState($true))) {
  foreach ($d in (Find $sel)) { ""D`t$($d.Id)`t$($d.Name)`t$($d.Properties['System.Devices.Aep.IsConnected'])"" } }", 40000), true);

    // ---- looking for new devices: normal and low-energy Bluetooth at the same time, for half a minute

    static readonly object _gate = new();
    static readonly List<Dev> _found = new();
    static readonly Dictionary<string, Windows.Devices.Enumeration.DeviceInformation> _seen = new();
    static List<Windows.Devices.Enumeration.DeviceWatcher> _watchers = new();
    static long _lookUntil, _asked;

    /// <summary>What has been found so far, oldest first, and whether it's still looking. Ask again every couple of seconds; it stops when nobody asks.</summary>
    public static (List<Dev> Found, bool Looking) Nearby()
    {
        lock (_gate)
        {
            long now = Environment.TickCount64;
            if (_asked == 0 || now - _asked > 8000) { _found.Clear(); _seen.Clear(); Start(now); }
            _asked = now;
            if (_watchers.Count > 0 && now > _lookUntil) Stop();
            return (_found.ToList(), _watchers.Count > 0);
        }
    }

    public static void LookAgain() { lock (_gate) { Stop(); _asked = 0; } }

    static void Start(long now)
    {
        Stop();
        _lookUntil = now + 30000;
        foreach (var sel in new[] { Windows.Devices.Bluetooth.BluetoothDevice.GetDeviceSelectorFromPairingState(false), Windows.Devices.Bluetooth.BluetoothLEDevice.GetDeviceSelectorFromPairingState(false) })
        {
            var w = Windows.Devices.Enumeration.DeviceInformation.CreateWatcher(sel, new[] { "System.Devices.Aep.IsConnected" });
            w.Added += (_, d) => { lock (_gate) { _seen[d.Id] = d; Note(d); } };
            w.Updated += (_, up) => { lock (_gate) if (_seen.TryGetValue(up.Id, out var d)) { try { d.Update(up); } catch { return; } Note(d); } }; // names often come a moment later
            w.Start();
            _watchers.Add(w);
        }
        _ = Task.Run(async () => { while (true) { await Task.Delay(3000); lock (_gate) { if (_watchers.Count == 0) return; if (Environment.TickCount64 - _asked > 8000 || Environment.TickCount64 > _lookUntil) { Stop(); return; } } } });
    }

    static void Note(Windows.Devices.Enumeration.DeviceInformation d)
    {
        if (!string.IsNullOrWhiteSpace(d.Name) && !_found.Any(f => f.Name == d.Name && SameNameRule.OneDevice(f.Id, d.Id))) _found.Add(new Dev(d.Id, d.Name, false, false));
    }

    static void Stop()
    {
        foreach (var w in _watchers) try { w.Stop(); } catch { }
        _watchers = new();
    }

    public static string Pair(Dev d)
    {
        var o = Sys.Ps(Sys.WinRt + Load + $@"
$d = Await ([Windows.Devices.Enumeration.DeviceInformation]::CreateFromIdAsync('{d.Id.Replace("'", "''")}')) ([Windows.Devices.Enumeration.DeviceInformation])
$r = Await ($d.Pairing.PairAsync()) ([Windows.Devices.Enumeration.DevicePairingResult])
""S`t$($r.Status)""", 90000);
        var st = Regex.Match(o, @"S\t(\w+)").Groups[1].Value;
        return st is "Paired" or "AlreadyPaired" ? $"Paired with {d.Name}" : $"Couldn't pair with {d.Name} ({(st.Length > 0 ? st : "no answer")}). Put it in pairing mode and try again.";
    }

    public static string Remove(Dev d)
    {
        var o = Sys.Ps(Sys.WinRt + Load + $@"
$d = Await ([Windows.Devices.Enumeration.DeviceInformation]::CreateFromIdAsync('{d.Id.Replace("'", "''")}')) ([Windows.Devices.Enumeration.DeviceInformation])
$r = Await ($d.Pairing.UnpairAsync()) ([Windows.Devices.Enumeration.DeviceUnpairingResult])
""S`t$($r.Status)""", 60000);
        return o.Contains("Unpaired") || o.Contains("AlreadyUnpaired") ? $"Removed {d.Name}" : $"Couldn't remove {d.Name}";
    }
}

// ====================================================================== Windows Update

internal static class UpdateApi
{
    public sealed record Update(string Title, string Size);
    public static string? LastResult;

    static List<Update>? _waiting; static long _checked;
    public static void Forget() => _waiting = null;

    /// <summary>What's waiting. Windows takes 10 to 30 seconds to say, so the answer is kept for ten minutes.</summary>
    public static List<Update> Search()
    {
        if (_waiting is { } kept && Environment.TickCount64 - _checked < 600_000) return kept;
        LastResult = null; // an older answer says nothing about now
        // Stop at the first problem: without it, a check that failed (no internet) went on to say DONE with nothing waiting.
        var o = Sys.Ps(@"$ErrorActionPreference = 'Stop'
$s = New-Object -ComObject Microsoft.Update.Session
$r = $s.CreateUpdateSearcher().Search(""IsInstalled=0 and IsHidden=0"")
if ($r.ResultCode -ne 2 -and $r.ResultCode -ne 3) { exit 1 }
foreach ($u in $r.Updates) { ""U`t$($u.Title)`t$([math]::Round($u.MaxDownloadSize/1MB))"" }
""DONE""", 300000);
        if (!o.Split('\n').Any(l => l.Trim() == "DONE")) { LastResult = "Couldn't check for updates"; throw new Exception("Windows Update couldn't check. See if the internet works, then try again."); }
        Sys.RegSet(@"HKCU\Software\SC2Switcher", "LastUpdateCheck", DateTime.Now.ToString("o"), RegistryValueKind.String);
        _checked = Environment.TickCount64;
        return _waiting = o.Split('\n').Where(l => l.StartsWith("U\t")).Select(l => l.TrimEnd('\r').Split('\t')).Select(a => new Update(a[1], a.Length > 2 && a[2] != "0" ? a[2] + " MB" : "")).ToList();
    }

    public static string Install()
    {
        Forget();
        var o = Sys.Ps(@"$ErrorActionPreference = 'Stop'
$s = New-Object -ComObject Microsoft.Update.Session
$r = $s.CreateUpdateSearcher().Search(""IsInstalled=0 and IsHidden=0"")
if ($r.ResultCode -ne 2 -and $r.ResultCode -ne 3) { exit 1 }
if ($r.Updates.Count -eq 0) { ""R`tnone""; return }
$c = New-Object -ComObject Microsoft.Update.UpdateColl
foreach ($u in $r.Updates) { if (-not $u.EulaAccepted) { $u.AcceptEula() }; [void]$c.Add($u) }
$d = $s.CreateUpdateDownloader(); $d.Updates = $c; [void]$d.Download()
$i = $s.CreateUpdateInstaller(); $i.Updates = $c; $res = $i.Install()
""R`t$($res.ResultCode)`t$($res.RebootRequired)`t$($c.Count)""", 3 * 3600 * 1000);
        var m = Regex.Match(o, @"R\t(\w+)(?:\t(\w+)\t(\d+))?");
        if (!m.Success) return LastResult = "Windows Update didn't finish. Try again.";
        if (m.Groups[1].Value == "none") return LastResult = "You're up to date";
        bool ok = m.Groups[1].Value is "2" or "3";
        bool reboot = m.Groups[2].Value == "True";
        return LastResult = ok ? $"Installed {m.Groups[3].Value} update(s){(reboot ? ", restart to finish" : "")}" : "Some updates didn't install. Try again, or restart first.";
    }

    public sealed record Past(string Title, string Date, bool Ok);
    public static List<Past> History()
    {
        var o = Sys.Ps(@"$s = New-Object -ComObject Microsoft.Update.Session; $q = $s.CreateUpdateSearcher(); $n = [Math]::Min(30, $q.GetTotalHistoryCount())
if ($n -gt 0) { foreach ($h in $q.QueryHistory(0, $n)) { if ($h.Title) { ""H`t$($h.Title)`t$($h.Date.ToLocalTime().ToString('d MMM yyyy'))`t$($h.ResultCode)"" } } }", 60000);
        return o.Split('\n').Where(l => l.StartsWith("H\t")).Select(l => l.TrimEnd('\r').Split('\t')).Where(a => a.Length >= 4).Select(a => new Past(a[1], a[2], a[3] is "2" or "3")).ToList();
    }

    const string UX = @"HKLM\SOFTWARE\Microsoft\WindowsUpdate\UX\Settings";
    public static DateTime? PausedUntil
    {
        get
        {
            var s = Sys.RegStr(UX, "PauseUpdatesExpiryTime");
            return s != null && DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d) && d > DateTime.UtcNow ? d.ToLocalTime() : null;
        }
    }

    /// <summary>Pause for some days (0 = resume now).</summary>
    public static void Pause(int days)
    {
        var start = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
        var end = DateTime.UtcNow.AddDays(days).ToString("yyyy-MM-ddTHH:mm:ssZ");
        foreach (var n in new[] { "PauseFeatureUpdatesStartTime", "PauseQualityUpdatesStartTime", "PauseUpdatesStartTime" }) Sys.RegSet(UX, n, start, RegistryValueKind.String);
        foreach (var n in new[] { "PauseFeatureUpdatesEndTime", "PauseQualityUpdatesEndTime", "PauseUpdatesExpiryTime" }) Sys.RegSet(UX, n, end, RegistryValueKind.String);
    }

    public static bool RestartPending => Sys.KeyExists(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");

    public static string LastCheck
    {
        get
        {
            var s = Sys.RegStr(@"HKCU\Software\SC2Switcher", "LastUpdateCheck");
            return s != null && DateTime.TryParse(s, null, DateTimeStyles.RoundtripKind, out var d) ? Sys.When(d, "d MMM") : "Not yet";
        }
    }
}

// ====================================================================== installed apps and startup apps

internal static class AppsApi
{
    public sealed record App(string Name, string Publisher, string Version, string Size, string Uninstall, string? StorePackage, string Key);

    public static List<App> Installed()
    {
        var list = new List<App>();
        foreach (var (hive, path) in new[] { (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"), (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"), (Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall") })
        {
            using var root = hive.OpenSubKey(path);
            if (root == null) continue;
            foreach (var sub in root.GetSubKeyNames())
            {
                try
                {
                    using var k = root.OpenSubKey(sub);
                    if (k == null) continue;
                    var name = k.GetValue("DisplayName") as string;
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    if (k.GetValue("SystemComponent") is int sc && sc == 1) continue;
                    if (k.GetValue("ParentKeyName") != null || k.GetValue("ReleaseType") is string rt && (rt.Contains("Update") || rt.Contains("Hotfix"))) continue;
                    var un = (k.GetValue("UninstallString") as string) ?? "";
                    if (un.Length == 0) continue;
                    long kb = k.GetValue("EstimatedSize") is int es ? es : 0;
                    list.Add(new App(name.Trim(), (k.GetValue("Publisher") as string) ?? "", (k.GetValue("DisplayVersion") as string) ?? "", kb > 0 ? Sys.Size(kb * 1024) : "", un, null, sub));
                }
                catch { }
            }
        }
        // Store apps that show in Start
        var o = Sys.Ps(@"$start = Get-StartApps
Get-AppxPackage | ? { -not $_.IsFramework -and -not $_.NonRemovable -and $_.SignatureKind -eq 'Store' } | % {
  $fam = $_.PackageFamilyName; $sa = $start | ? { $_.AppID -like ""$fam!*"" } | Select -First 1
  if ($sa) { ""S`t$($sa.Name)`t$($_.Publisher -replace '^CN=([^,]+).*','$1')`t$($_.Version)`t$($_.PackageFullName)"" } }", 60000);
        foreach (var l in o.Split('\n').Where(l => l.StartsWith("S\t")))
        {
            var a = l.TrimEnd('\r').Split('\t');
            if (a.Length >= 5 && !list.Any(x => x.Name == a[1])) list.Add(new App(a[1], a[2], a[3], "", "", a[4], a[4]));
        }
        return list.GroupBy(a => a.Name).Select(g => g.First()).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Starts the app's own uninstaller (it gets keyboard &amp; mouse), or removes a Store app.</summary>
    public static string Uninstall(App a)
    {
        if (a.StorePackage != null)
        {
            var o = Sys.Ps($"Remove-AppxPackage -Package '{a.StorePackage.Replace("'", "''")}'; if ($?) {{ 'OK' }}", 300000);
            return UninstallRule.Said(o, "OK") ? $"Removed {a.Name}" : $"Couldn't remove {a.Name}";
        }
        var cmd = a.Uninstall.Trim();
        var msi = Regex.Match(cmd, @"msiexec(\.exe)?\s+/[IX]\s*(\{[0-9A-F\-]+\})", RegexOptions.IgnoreCase);
        if (msi.Success) { Process.Start(new ProcessStartInfo("msiexec.exe", "/x " + msi.Groups[2].Value) { UseShellExecute = true }); return $"Opening {a.Name}'s uninstaller"; }
        var run = Environment.ExpandEnvironmentVariables(cmd);
        if (UninstallRule.Split(run, File.Exists) is { } un) { Process.Start(new ProcessStartInfo(un.Exe, un.Args) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(un.Exe) }); return $"Opening {a.Name}'s uninstaller"; }
        if (UninstallRule.Named(run) is { } gone && !File.Exists(gone)) return $"{a.Name}'s uninstaller isn't on this PC any more";
        Process.Start(new ProcessStartInfo("cmd.exe", "/c \"" + cmd + "\"") { UseShellExecute = false, CreateNoWindow = true });
        return $"Opening {a.Name}'s uninstaller";
    }

    public sealed record Startup(string Name, string Command, string ApprovedKey, string ValueName, bool On, bool Store = false);

    const string StoreData = @"HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";

    /// <summary>Store apps keep their own switch, one per thing they start. 0 and 1 are off, 2 is on; more than that is set by an organisation.</summary>
    static IEnumerable<Startup> StoreStartup()
    {
        foreach (var family in Sys.SubKeys(StoreData))
            foreach (var task in Sys.SubKeys(StoreData + "\\" + family))
            {
                var key = $@"{StoreData}\{family}\{task}";
                int state = Sys.RegInt(key, "State", -1);
                if (state is >= 0 and <= 2) yield return new Startup(StoreName(family), "From the Microsoft Store", key, "State", state == 2, true);
            }
    }

    static string StoreName(string family)
    {
        try { var name = new Windows.Management.Deployment.PackageManager().FindPackagesForUser("", family).FirstOrDefault()?.DisplayName; if (!string.IsNullOrWhiteSpace(name)) return name; } catch { }
        var id = family.Split('_')[0]; return id[(id.LastIndexOf('.') + 1)..]; // "SpotifyAB.SpotifyMusic_abc" is SpotifyMusic
    }

    public static List<Startup> StartupApps()
    {
        var list = new List<Startup>();
        void FromRun(string runKey, string approvedKey)
        {
            foreach (var n in Sys.ValueNames(runKey))
            {
                var cmd = Sys.RegStr(runKey, n) ?? "";
                if (n.Length == 0 || cmd.Length == 0) continue;
                list.Add(new Startup(n, cmd, approvedKey, n, IsOn(approvedKey, n)));
            }
        }
        FromRun(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Run", @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run");
        FromRun(@"HKLM\Software\Microsoft\Windows\CurrentVersion\Run", @"HKLM\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run");
        FromRun(@"HKLM\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", @"HKLM\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32");
        foreach (var (dir, key) in new[] { (Environment.GetFolderPath(Environment.SpecialFolder.Startup), @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder"),
                                           (Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), @"HKLM\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder") })
        {
            try
            {
                foreach (var f in Directory.GetFiles(dir).Where(f => !f.EndsWith("desktop.ini", StringComparison.OrdinalIgnoreCase)))
                {
                    var n = Path.GetFileName(f);
                    list.Add(new Startup(Path.GetFileNameWithoutExtension(f), f, key, n, IsOn(key, n)));
                }
            }
            catch { }
        }
        list.AddRange(StoreStartup());
        return list.OrderBy(s => s.Name).ToList();
    }

    static bool IsOn(string approvedKey, string name) => Sys.RegGet(approvedKey, name) is not byte[] b || b.Length == 0 || (b[0] & 1) == 0;

    /// <summary>Same switch Task Manager's Startup tab uses.</summary>
    public static void SetStartup(Startup s, bool on)
    {
        if (s.Store) { Sys.RegSet(s.ApprovedKey, s.ValueName, on ? 2 : 1); return; }
        var data = new byte[12];
        data[0] = (byte)(on ? 2 : 3);
        if (!on) BitConverter.GetBytes(DateTime.Now.ToFileTime()).CopyTo(data, 4);
        Sys.RegSet(s.ApprovedKey, s.ValueName, data, RegistryValueKind.Binary);
    }
}

// ====================================================================== about this PC

internal static class AboutApi
{
    public static string Cpu => (Sys.RegStr(@"HKLM\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString") ?? "").Trim();
    public static string Ram { get { var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() }; GlobalMemoryStatusEx(ref m); return $"{Math.Round(m.ullTotalPhys / (double)(1L << 30))} GB ({Math.Round((m.ullTotalPhys - m.ullAvailPhys) / (double)(1L << 30), 1)} GB in use)"; } }
    public static string Gpus
    {
        get
        {
            var names = new List<string>();
            var d = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            for (uint i = 0; EnumDisplayDevices(null, i, ref d, 0); i++) { if (!names.Contains(d.DeviceString)) names.Add(d.DeviceString); d.cb = Marshal.SizeOf<DISPLAY_DEVICE>(); }
            return string.Join(", ", names.Where(n => !n.Contains("Basic", StringComparison.OrdinalIgnoreCase) && !n.Contains("Indirect", StringComparison.OrdinalIgnoreCase)));
        }
    }
    public static string Windows
    {
        get
        {
            const string k = @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            var name = Sys.RegStr(k, "ProductName") ?? "Windows";
            int build = int.TryParse(Sys.RegStr(k, "CurrentBuild"), out var b) ? b : 0;
            if (build >= 22000) name = name.Replace("Windows 10", "Windows 11");
            return $"{name} {Sys.RegStr(k, "DisplayVersion")} (build {build}.{Sys.RegInt(k, "UBR", 0)})";
        }
    }
    public static string Uptime { get { var t = TimeSpan.FromMilliseconds(Environment.TickCount64); return t.TotalDays >= 1 ? $"{(int)t.TotalDays} d {t.Hours} h" : $"{t.Hours} h {t.Minutes} min"; } }

    public static string Activation()
    {
        var o = Sys.Ps("(Get-CimInstance SoftwareLicensingProduct -Filter \"PartialProductKey IS NOT NULL AND Name LIKE 'Windows%'\" | Select -First 1).LicenseStatus", 30000).Trim();
        return o switch { "1" => "Activated", "0" => "Not activated", "" => "Unknown", _ => "Needs attention" };
    }

    [StructLayout(LayoutKind.Sequential)] struct MEMORYSTATUSEX { public uint dwLength, dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DISPLAY_DEVICE
    {
        public int cb; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string? dev, uint i, ref DISPLAY_DEVICE d, uint flags);
}

// ====================================================================== firewall

internal static class FirewallApi
{
    /// <summary>For how many of Windows' three kinds of network it's on. Read from its settings: what netsh prints is in Windows' language.</summary>
    public static int On() => new[] { "DomainProfile", "StandardProfile", "PublicProfile" }.Count(p =>
        Sys.RegInt(@"HKLM\SOFTWARE\Policies\Microsoft\WindowsFirewall\" + p, "EnableFirewall", Sys.RegInt(@"HKLM\SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\" + p, "EnableFirewall", 1)) != 0);
}

// ====================================================================== storage

internal static class StorageApi
{
    // 24 bytes on 64-bit Windows: packed any tighter, Windows turns it down or the numbers land in the wrong place
    [StructLayout(LayoutKind.Sequential)] struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string? root, ref SHQUERYRBINFO info);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr hwnd, string? root, uint flags);

    public static (long Size, long Items) RecycleBin()
    {
        var i = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
        return SHQueryRecycleBin(null, ref i) == 0 ? (i.i64Size, i.i64NumItems) : (0, 0);
    }
    public static void EmptyRecycleBin() => SHEmptyRecycleBin(IntPtr.Zero, null, 1 | 2 | 4);
}

// ====================================================================== accessibility structs

internal static class A11yApi
{
    [StructLayout(LayoutKind.Sequential)] public struct FLAGS { public uint cbSize, dwFlags; }
    [StructLayout(LayoutKind.Sequential)] struct FILTERKEYS { public uint cbSize, dwFlags, iWaitMSec, iDelayMSec, iRepeatMSec, iBounceMSec; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct HIGHCONTRAST { public uint cbSize, dwFlags; public IntPtr lpszDefaultScheme; }
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint a, uint u, ref FLAGS p, uint w);
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint a, uint u, ref FILTERKEYS p, uint w);
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint a, uint u, ref HIGHCONTRAST p, uint w);

    // Sticky keys (0x3A/0x3B) and toggle keys (0x34/0x35) share a {cbSize, dwFlags} layout. Bit 4 = the keyboard shortcut is on.
    public static bool Shortcut(uint get) { var f = new FLAGS { cbSize = 8 }; SystemParametersInfo(get, 8, ref f, 0); return (f.dwFlags & 4) != 0; }
    public static void SetShortcut(uint get, uint set, bool on) { var f = new FLAGS { cbSize = 8 }; SystemParametersInfo(get, 8, ref f, 0); f.dwFlags = on ? f.dwFlags | 4 : f.dwFlags & ~4u; SystemParametersInfo(set, 8, ref f, 3); }
    public static bool FilterShortcut { get { var f = new FILTERKEYS { cbSize = 24 }; SystemParametersInfo(0x32, 24, ref f, 0); return (f.dwFlags & 4) != 0; } }
    public static void SetFilterShortcut(bool on) { var f = new FILTERKEYS { cbSize = 24 }; SystemParametersInfo(0x32, 24, ref f, 0); f.dwFlags = on ? f.dwFlags | 4 : f.dwFlags & ~4u; SystemParametersInfo(0x33, 24, ref f, 3); }
    public static bool HighContrast { get { var h = new HIGHCONTRAST { cbSize = (uint)Marshal.SizeOf<HIGHCONTRAST>() }; SystemParametersInfo(0x42, h.cbSize, ref h, 0); return (h.dwFlags & 1) != 0; } }
    public static void SetHighContrast(bool on) { var h = new HIGHCONTRAST { cbSize = (uint)Marshal.SizeOf<HIGHCONTRAST>() }; SystemParametersInfo(0x42, h.cbSize, ref h, 0); h.dwFlags = on ? h.dwFlags | 1 : h.dwFlags & ~1u; h.lpszDefaultScheme = IntPtr.Zero; SystemParametersInfo(0x43, h.cbSize, ref h, 3); }
}
