using System.Text;
using SC2Switcher.Native;

namespace SC2Switcher.Controller;

/// <summary>
/// "SC2Switcher.exe --controller-report": writes what the switcher can see to SwitcherOS-controller-report.txt on the desktop,
/// for testers to send back. Serial numbers are cut out of device ids; nothing else about the PC or user is written.
/// Runs next to a running switcher (it only reads).
/// </summary>
internal static class ControllerReport
{
    public static int Run(string? file)
    {
        file ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "SwitcherOS-controller-report.txt");
        var sb = new StringBuilder();
        void L(string s) => sb.AppendLine(s);
        // Instance ids lose their last part (a serial number), and any 12-digit hex run (a Bluetooth address) is blanked.
        static string Clean(string? id) => id == null ? "(none)" : System.Text.RegularExpressions.Regex.Replace(id.Contains('\\') ? id[..id.LastIndexOf('\\')] + "\\..." : id, "(?i)[0-9a-f]{12}", "############");
        L("Switcher OS controller report " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ", app " + typeof(ControllerReport).Assembly.GetName().Version);
        L("Windows " + Environment.OSVersion.Version);
        try
        {
            var cfg = Config.Load();
            L($"Settings: OtherControllers={cfg.OtherControllers} CutOffSteam={cfg.CutOffSteam} hidden by the app now={cfg.HiddenInstanceIds.Count}");
            foreach (var id in cfg.HiddenInstanceIds) L("  hidden: " + Clean(id));
        }
        catch (Exception e) { L("Settings: couldn't read (" + e.GetType().Name + ")"); }
        try
        {
            var svc = new Nefarius.Drivers.HidHide.HidHideControlService();
            L($"HidHide: installed={svc.IsInstalled} active={svc.IsActive} inverted={svc.IsAppListInverted} blocked={svc.BlockedInstanceIds.Count()}");
            var exe = Environment.ProcessPath ?? "";
            L("  this app allowed: " + svc.ApplicationPaths.Any(p => string.Equals(p, exe, StringComparison.OrdinalIgnoreCase)));
        }
        catch (Exception e) { L("HidHide: not available (" + e.GetType().Name + ")"); }
        // The driver behind Xbox and PlayStation modes. Only opened, no virtual controller is made.
        try { using var bus = new Nefarius.ViGEm.Client.ViGEmClient(); L("ViGEmBus: installed and answering"); }
        catch (Exception e) { L("ViGEmBus: not available (" + e.GetType().Name + ")"); }
        L("");
        // Share button (Xbox Series) through GameInput: start it, give it 3 s to find the controllers, report what it says.
        GameInputShare.Start();
        Thread.Sleep(3000);
        L("Share button: " + GameInputShare.Status + (GameInputShare.Held ? " (held now)" : ""));
        GameInputShare.Stop();
        L("Xbox driver devices:");
        foreach (var xp in XusbPad.DevicePaths())
        {
            bool virt = Pads.IsVirtual(xp);
            string st;
            using (var h = XusbPad.Open(xp, out int err))
            {
                if (h.IsInvalid) st = "can't open, error " + err;
                else if (XusbPad.Info(h) is not { } inf) st = "opened, but the driver didn't answer";
                else st = $"{inf.vid:X4}:{inf.pid:X4}, {inf.count} pad(s), " + string.Join(" ", Enumerable.Range(0, inf.count).Select(i => XusbPad.Read(h, (byte)i) is { } r ? $"pad {i} buttons {r[12]:X2}{r[11]:X2}" : $"pad {i} empty"));
            }
            L($"  {(virt ? "virtual (ViGEm)" : "real")}: {Clean(SteamCutoff.InstanceIdFromPath(xp) ?? xp)}: {st}");
        }
        L("XInput slots (0-3):");
        for (uint i = 0; i < 4; i++)
            L($"  slot {i}: " + (XInputPad.Present(i) ? "connected" + (XInputPad.Ids(i) is { } d ? $" {d.vid:X4}:{d.pid:X4}" + (XInputPad.LooksVirtual(i) ? " (looks like a ViGEm virtual pad)" : "") : "") : "empty"));
        L("");
        L("HID game controllers:");
        foreach (var i in Hid.Enumerate((v, p) => true))
        {
            bool steam = TritonDevice.IsSteamController(i.VendorId, i.ProductId);
            bool sony = Pads.IsSony(i.VendorId, i.ProductId), sw = Pads.IsSwitchPro(i.VendorId, i.ProductId), xin = Pads.IsXInputPath(i.Path);
            if (!steam && !sony && !sw && !xin && !Pads.IsGamepadUsage(i)) continue;
            string kind = steam ? "Steam Controller" : sony ? "PlayStation" : sw ? "Switch Pro" : xin ? "Xbox/XInput" : "generic";
            string conn = i.Path.Contains("00001124", StringComparison.OrdinalIgnoreCase) || i.Path.Contains("00001812", StringComparison.OrdinalIgnoreCase) ? "Bluetooth" : "USB/other";
            L($"  {i.VendorId:X4}:{i.ProductId:X4} {kind}, {conn}, usage {i.UsagePage:X}/{i.Usage:X}, virtual={Pads.IsVirtual(i.Path)}, id {Clean(SteamCutoff.InstanceIdFromPath(i.Path))}");
        }
        L("");
        L("Would hide (other controllers):");
        foreach (var id in Pads.HideIds()) L("  " + Clean(id));
        L("Xbox USB nodes: " + string.Join(", ", Pads.LastXInputUsbIds.Select(Clean)));
        L("");
        L("Reading each controller for 3 seconds (press a button now):");
        var hid = Pads.OpenNew(_ => false);
        var xin2 = Enumerable.Range(0, 4).Where(i => XInputPad.Present((uint)i)).Select(i => new XInputPad(i)).ToList();
        // Counts changes, not reports: an XInput slot answers every poll even when nothing is touched.
        var counts = new Dictionary<IPad, int>();
        var last = new Dictionary<IPad, (TritonButtons, int, int, int, int, int, int)>();
        foreach (var p in hid.Concat<IPad>(xin2))
        {
            counts[p] = 0;
            p.StateReceived += (x, st) =>
            {
                var k = (st.Buttons, (int)st.LeftX, (int)st.LeftY, (int)st.RightX, (int)st.RightY, (int)st.LeftTrigger, (int)st.RightTrigger);
                lock (counts) { if (!last.TryGetValue(x, out var o) || o != k) { last[x] = k; counts[x]++; } }
            };
            p.Start();
        }
        long end = Environment.TickCount64 + 3000;
        while (Environment.TickCount64 < end) { foreach (var p in xin2) p.Poll(); Thread.Sleep(4); }
        // The switcher's own virtual Xbox pad sits in an XInput slot too; this separate process can't tell its slot, so it's named.
        foreach (var (p, n) in counts)
        {
            string own = p is XInputPad xv && XInputPad.LooksVirtual((uint)xv.Slot) ? " (looks like the switcher's own virtual pad, not a real controller)" : "";
            L($"  {p.Kind} ({p.Connection}) {(p is XInputPad xp ? "slot " + xp.Slot : "")}{own}: {n} changes");
            p.Dispose();
        }
        if (counts.Count == 0) L("  nothing to read");
        L("");
        File.WriteAllText(file, sb.ToString());
        return 0;
    }
}
