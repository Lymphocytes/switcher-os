using Windows.Devices.Radios;
using SC2Switcher.Shell.Settings;

namespace SC2Switcher.Shell.Hub;

/// <summary>Cached state for the controller menu's Quick settings: Wi-Fi, Bluetooth, airplane mode, night light,
/// do not disturb, brightness. Reads and writes run off the UI thread; Hub.Raise repaints when they land.</summary>
internal static class QuickSettings
{
    public static bool? Wifi, Bluetooth, NightLight;
    /// <summary>Wi-Fi and Bluetooth have been looked for: one that's still unknown isn't on this PC.</summary>
    public static bool Loaded;
    public static bool Airplane => Wifi == false && Bluetooth != true;
    public static float? Brightness;
    const string Toasts = @"HKCU\Software\Microsoft\Windows\CurrentVersion\PushNotifications";
    public static bool DoNotDisturb => !Sys.RegBool(Toasts, "ToastEnabled", true);

    static int _busy;
    public static void Refresh()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        Task.Run(async () =>
        {
            try
            {
                var radios = await Radio.GetRadiosAsync();
                Wifi = radios.Where(r => r.Kind == RadioKind.WiFi).Select(r => (bool?)(r.State == RadioState.On)).FirstOrDefault();
                Bluetooth = radios.Where(r => r.Kind == RadioKind.Bluetooth).Select(r => (bool?)(r.State == RadioState.On)).FirstOrDefault();
            }
            catch { }
            Loaded = true;
            try { NightLight = Settings.NightLight.IsOn(); } catch { }
            try { Brightness = DisplayApi.Brightness(); } catch { }
            Volatile.Write(ref _busy, 0);
            Hub.Raise();
        });
    }

    /// <summary>Airplane mode: off and on again, but what you had already turned off yourself stays off.</summary>
    public static void SetAirplane(bool on)
    {
        var cfg = Hub.Engine?.Config;
        if (on && cfg != null)
        {
            var off = new List<string>();
            if (Wifi == false) off.Add(nameof(RadioKind.WiFi));
            if (Bluetooth == false) off.Add(nameof(RadioKind.Bluetooth));
            cfg.OffBeforeAirplane = off; cfg.Save();
        }
        var stay = on || cfg == null ? new List<string>() : cfg.OffBeforeAirplane;
        if (!on && cfg != null && stay.Count > 0) { cfg.OffBeforeAirplane = new(); cfg.Save(); }
        if (Wifi != null) Wifi = !on && !stay.Contains(nameof(RadioKind.WiFi));
        if (Bluetooth != null) Bluetooth = !on && !stay.Contains(nameof(RadioKind.Bluetooth));
        SetRadio(null, !on, stay);
    }

    public static void SetRadio(RadioKind? kind, bool on, List<string>? except = null)
    {
        Task.Run(async () =>
        {
            try
            {
                var radios = await Radio.GetRadiosAsync();
                foreach (var r in radios)
                    if (kind == null ? r.Kind is RadioKind.WiFi or RadioKind.Bluetooth or RadioKind.MobileBroadband : r.Kind == kind)
                    if (except?.Contains(r.Kind.ToString()) != true)
                        await r.SetStateAsync(on ? RadioState.On : RadioState.Off);
            }
            catch (Exception e) { Program.Trace("quick: radio " + e.Message); }
            await Task.Delay(600);
            Refresh();
            Devices.Poll();
        });
    }

    public static void SetDoNotDisturb(bool on) { Sys.RegSetBool(Toasts, "ToastEnabled", !on); Sys.Broadcast(); Hub.Raise(); }

    public static void SetNightLight(bool on)
    {
        Task.Run(() => { try { Settings.NightLight.Set(on); } catch (Exception e) { Program.Trace("quick: night light " + e.Message); } Refresh(); });
    }

    public static void AdjustBrightness(int d)
    {
        if (Brightness is not float b) return;
        Brightness = Math.Clamp(b + d * 0.1f, 0, 1);
        float v = Brightness.Value;
        Task.Run(() => DisplayApi.SetBrightness(v));
    }
}
