#pragma warning disable CS0618
using System.Diagnostics;
using Nefarius.Drivers.HidHide;
using Nefarius.Utilities.DeviceManagement.PnP;

namespace SC2Switcher.Controller;

/// <summary>
/// Cuts Steam (and every other app) off from the controller using the HidHide filter driver.
/// Only this app is whitelisted, so Steam Input never sees the controller while a mode other than Off is active.
/// </summary>
public sealed class SteamCutoff
{
    readonly Config _cfg;
    readonly HidHideControlService? _svc;
    public string? Problem { get; private set; }

    public SteamCutoff(Config cfg)
    {
        _cfg = cfg;
        try
        {
            _svc = new HidHideControlService();
            if (!_svc.IsInstalled) { Problem = "HidHide isn't installed, so Steam can still see the controller."; _svc = null; }
        }
        catch (Exception e) { Problem = "HidHide unavailable: " + e.Message; _svc = null; }
    }

    public bool Available => _svc != null;
    public bool IsHiding => _cfg.HiddenInstanceIds.Count > 0;

    string _checked = ""; long _checkedAt;

    /// <summary>
    /// Hides the given device instances. Returns the ones that weren't hidden before: the caller restarts those, and only those,
    /// because restarting a controller drops it for a moment.
    /// </summary>
    public List<string> Hide(List<string> instanceIds)
    {
        var none = new List<string>();
        if (_svc == null) return none;
        // This runs every time devices are looked for: with the same ones as last time there's nothing to ask the driver.
        var key = string.Join("|", instanceIds);
        if (key == _checked && Environment.TickCount64 - _checkedAt < 60000) return none;
        try
        {
            var exe = Environment.ProcessPath!;
            if (!_svc.ApplicationPaths.Any(p => string.Equals(p, exe, StringComparison.OrdinalIgnoreCase)))
                _svc.AddApplicationPath(exe);

            var blocked = _svc.BlockedInstanceIds.ToList();
            bool on = _svc.IsActive;
            var restart = PadChoice.ToHide(instanceIds, blocked, on);
            foreach (var id in restart) if (!blocked.Contains(id, StringComparer.OrdinalIgnoreCase)) _svc.AddBlockedInstanceId(id);
            var ours = instanceIds.Where(id => !_cfg.HiddenInstanceIds.Contains(id, StringComparer.OrdinalIgnoreCase)).ToList();
            if (ours.Count > 0) { _cfg.HiddenInstanceIds.AddRange(ours); _cfg.Save(); }
            if (!on) _svc.IsActive = true;
            Problem = _svc.IsAppListInverted ? "HidHide's app list is inverted; turn that off in HidHide Configuration Client." : null;
            _checked = key; _checkedAt = Environment.TickCount64;
            if (restart.Count > 0) Program.Trace($"cut off: hid {restart.Count} new device(s), {instanceIds.Count - restart.Count} already hidden were left alone");
            return restart;
        }
        catch (Exception e) { Problem = "Couldn't hide the controller: " + e.Message; return none; }
    }

    /// <summary>Removes every entry this app added. Safe to call any time, including at startup after a crash.</summary>
    public void Unhide()
    {
        _checked = "";
        if (_cfg.HiddenInstanceIds.Count == 0) return;
        if (_svc != null)
        {
            foreach (var id in _cfg.HiddenInstanceIds.ToList())
                try { _svc.RemoveBlockedInstanceId(id); } catch { }
        }
        _cfg.HiddenInstanceIds.Clear();
        _cfg.Save();
    }

    /// <summary>
    /// HidHide only blocks new handles. Steam may already have the controller open, so restart the device:
    /// everyone's handles drop, and only whitelisted apps can reopen it.
    /// </summary>
    public static void RestartDevices(IEnumerable<string> instanceIds)
    {
        var parents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in instanceIds)
        {
            try
            {
                var dev = PnPDevice.GetDeviceByInstanceId(id, DeviceLocationFlags.Normal);
                var parent = dev.Parent;
                // A HID node is restarted through its USB function (so the whole controller re-enumerates). A USB node is
                // restarted itself. Never a hub or a host controller: that would drop every device plugged into it.
                bool hubOrHost = parent == null || parent.InstanceId.Contains("ROOT_HUB", StringComparison.OrdinalIgnoreCase)
                    || parent.InstanceId.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase) || parent.InstanceId.StartsWith("ACPI\\", StringComparison.OrdinalIgnoreCase)
                    || IsHub(parent);
                string target = !id.StartsWith("USB\\", StringComparison.OrdinalIgnoreCase) && !hubOrHost
                    && !parent!.InstanceId.StartsWith("HID\\", StringComparison.OrdinalIgnoreCase)
                    && !parent.InstanceId.StartsWith("BTH", StringComparison.OrdinalIgnoreCase)
                    ? parent.InstanceId : id;
                parents.Add(target);
            }
            catch (Exception e) { Debug.WriteLine(e); }
        }
        foreach (var p in parents)
        {
            try { PnPDevice.GetDeviceByInstanceId(p, DeviceLocationFlags.Normal).Restart(); }
            catch (Exception e) { Debug.WriteLine(e); }
        }
    }

    static bool IsHub(IPnPDevice d)
    {
        try { return string.Equals(d.GetProperty<string>(DevicePropertyKey.Device_Service), "USBHUB3", StringComparison.OrdinalIgnoreCase)
                  || string.Equals(d.GetProperty<string>(DevicePropertyKey.Device_Service), "usbhub", StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }

    /// <summary>Stops hiding just these instances (used when hiding an Xbox pad's USB node hid it from this app too).</summary>
    public void UnhideSome(IEnumerable<string> ids)
    {
        _checked = "";
        foreach (var id in ids.ToList())
        {
            try { _svc?.RemoveBlockedInstanceId(id); } catch { }
            _cfg.HiddenInstanceIds.RemoveAll(x => string.Equals(x, id, StringComparison.OrdinalIgnoreCase));
        }
        _cfg.Save();
    }

    public static string? InstanceIdFromPath(string path)
    {
        try { return PnPDevice.GetInstanceIdFromInterfaceId(path); } catch { return null; }
    }
}
