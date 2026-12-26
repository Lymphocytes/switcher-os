using Windows.Devices.Radios;
using SC2Switcher.Shell.Settings;

namespace SC2Switcher.Shell.Hub;

/// <summary>Cached state for the controller menu's Quick settings: Wi-Fi, Bluetooth, airplane mode, night light,
/// do not disturb, brightness. Reads and writes run off the UI thread; Hub.Raise repaints when they land.</summary>
internal static class QuickSettings
{
    public static bool? Wifi, Bluetooth, NightLight;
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
            try { NightLight = Settings.NightLight.IsOn(); } catch { }
            try { Brightness = DisplayApi.Brightness(); } catch { }
            Volatile.Write(ref _busy, 0);
            Hub.Raise();
        });
    }

    public static void SetRadio(RadioKind? kind, bool on)
    {
        Task.Run(async () =>
        {
            try
            {
                var radios = await Radio.GetRadiosAsync();
                foreach (var r in radios)
                    if (kind == null ? r.Kind is RadioKind.WiFi or RadioKind.Bluetooth or RadioKind.MobileBroadband : r.Kind == kind)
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
