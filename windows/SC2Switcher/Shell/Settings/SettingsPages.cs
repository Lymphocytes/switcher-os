using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using SC2Switcher.Shell.Settings;
using SC2Switcher.UI;

namespace SC2Switcher.Shell;

/// <summary>The pages: everything the Windows Settings app has, rebuilt for the controller.</summary>
internal sealed partial class SettingsHub
{
    // ------------------------------------------------------------------ item shortcuts

    static Item Header(string t) => new() { Header = t };
    static Item Info(string title, string value, string sub = "") => new() { Title = title, Value = () => value, Sub = sub };
    static Item Toggle(string title, Func<bool> get, Action<bool> set, string sub = "", bool async = false) => new() { Title = title, Sub = sub, Get = get, Set = set, Async = async };
    static Item Win(string title, string page, string sub = "") => new() { Title = title, Sub = sub.Length > 0 ? sub : "Opens in Windows Settings", External = true, Run = () => Sys.WinPage(page) };
    static Item Ext(string title, string target, string sub, string args = "") => new() { Title = title, Sub = sub, External = true, Run = () => Sys.Open(target, args) };
    static Item Link(string title, Func<Page> open, string sub = "", string? value = null) => new() { Title = title, Sub = sub, Open = open, Value = value == null ? null : () => value };
    static Item Pick(string title, string[] options, int index, Action<int> choose, string sub = "", bool async = false, string? busy = null) =>
        new() { Title = title, Sub = sub, Options = () => options, Index = () => index, Choose = choose, Value = () => index >= 0 && index < options.Length ? options[index] : "", Async = async, Busy = busy };
    static Item Slider(string title, Func<float> level, Action<int> adjust, Func<string>? value = null, string sub = "") => new() { Title = title, Sub = sub, Level = level, Adjust = adjust, Value = value };

    const string CU = @"HKCU\Software\Microsoft\Windows\CurrentVersion";

    void BuildCategories()
    {
        void Add(string title, string glyph, Hue hue, Func<Page> make) => _cats.Add(new Category { Title = title, Glyph = glyph, Hue = hue, Make = make });
        Add("Display", "\uE7F4", Hue.Blue, DisplayPage);
        Add("Sound", "\uE767", Hue.Teal, SoundPage);
        Add("Network & internet", "\uE701", Hue.Teal, NetworkPage);
        Add("Bluetooth & devices", "\uE702", Hue.Blue, DevicesPage);
        Add("Notifications", "\uEA8F", Hue.Amber, NotificationsPage);
        Add("Power", Theme.GlyphPower, Hue.Red, PowerPage);
        Add("Storage", "\uEDA2", Hue.Violet, StoragePage);
        Add("Personalisation", "\uE771", Hue.Pink, PersonalisationPage);
        Add("Apps", "\uE71D", Hue.Green, AppsPage);
        Add("Accounts", "\uE77B", Hue.Violet, AccountsPage);
        Add("Time & language", "\uE823", Hue.Amber, TimePage);
        Add("Gaming & captures", "\uE714", Hue.Red, GamingPage);
        Add("Accessibility", "\uE776", Hue.Blue, AccessibilityPage);
        Add("Privacy & security", "\uE72E", Hue.Green, PrivacyPage);
        Add("Windows Update", "\uE895", Hue.Teal, UpdatePage);
        Add("System", "\uE770", Hue.Grey, SystemPage);
        Add("Controller", Theme.GlyphGame, Hue.Green, ControllerPage);
    }

    // ================================================================== Display

    Page DisplayPage() => new()
    {
        Title = "Display", Slow = true,
        Build = () =>
        {
            var mons = DisplayApi.Monitors();
            var list = new List<Item>();
            if (mons.Count == 1) list.AddRange(MonitorItems(mons[0]));
            else
            {
                list.Add(Header("Screens"));
                foreach (var m in mons)
                {
                    var st = DisplayApi.State(m.Device);
                    list.Add(Link(m.Name + (m.Primary ? " (main)" : ""), () => new Page { Title = m.Name, Slow = true, Build = () => MonitorItems(m) }, $"{st.W} × {st.H} at {st.Hz} Hz"));
                }
            }
            int connected = DisplayApi.Connected();
            if (connected > 1)
            {
                int topo = DisplayApi.Topology();
                list.Add(Header("Multiple displays"));
                list.Add(Pick("Show on", DisplayApi.TopologyNames, topo, i =>
                {
                    int before = DisplayApi.Topology();
                    if (!DisplayApi.SetTopology(i)) { Toast("Windows refused that"); return; }
                    if (before >= 0) KeepOrRevert("Keep these display settings?", () => DisplayApi.SetTopology(before));
                }, "Same as Win+P: one screen, both, or extend across"));
            }
            list.Add(Header("More"));
            if (NightLight.IsOn() is bool nl0) list.Add(Toggle("Night light", () => NightLight.IsOn() ?? nl0, on => NightLight.Set(on), "Warmer colours at night"));
            else list.Add(Win("Night light", "nightlight", "Warmer colours at night. Set it up once in Windows Settings, then it's a switch here"));
            list.Add(Win("Which graphics card each app uses", "display-advancedgraphics"));
            list.Add(Win("Advanced display", "display-advanced", "Display information, opens in Windows Settings"));
            return list;
        },
    };

    List<Item> MonitorItems(DisplayApi.Monitor m)
    {
        var list = new List<Item>();
        string dev = m.Device;
        var st = DisplayApi.State(dev);
        float? bright = DisplayApi.Brightness(dev);
        if (bright != null)
        {
            float b = bright.Value;
            list.Add(Slider("Brightness", () => b, d => { b = Math.Clamp(b + d * 0.05f, 0, 1); DisplayApi.SetBrightness(b, dev); }, () => $"{b * 100:0}%"));
        }
        var res = DisplayApi.Resolutions(dev);
        int ri = res.FindIndex(r => r.W == st.W && r.H == st.H);
        var best = DisplayApi.Native(m);
        var resNames = res.Select(r => $"{r.W} × {r.H}" + (r == best ? " (recommended)" : "")).ToArray();
        list.Add(Pick("Resolution", resNames, ri, i =>
        {
            var before = DisplayApi.State(dev);
            var r = res[i];
            var rates = DisplayApi.RefreshRates(dev, r.W, r.H);
            int hz = rates.Contains(before.Hz) ? before.Hz : rates.FirstOrDefault();
            var err = DisplayApi.Apply(dev, r.W, r.H, hz, before.Orient);
            if (err.Length > 0) { Toast(err); return; }
            KeepOrRevert("Keep this resolution?", () => DisplayApi.Apply(dev, before.W, before.H, before.Hz, before.Orient));
        }));
        var rates = DisplayApi.RefreshRates(dev, st.W, st.H);
        int hi = rates.IndexOf(st.Hz);
        list.Add(Pick("Refresh rate", rates.Select(r => $"{r} Hz").ToArray(), hi, i =>
        {
            var before = DisplayApi.State(dev);
            var err = DisplayApi.Apply(dev, before.W, before.H, rates[i], before.Orient);
            if (err.Length > 0) { Toast(err); return; }
            KeepOrRevert("Keep this refresh rate?", () => DisplayApi.Apply(dev, before.W, before.H, before.Hz, before.Orient));
        }, "Higher is smoother in games"));
        var sc = DisplayApi.Scale(m);
        if (sc is { } s)
        {
            var names = s.Allowed.Select(p => $"{p}%" + (p == s.Rec ? " (recommended)" : "")).ToArray();
            list.Add(Pick("Scale", names, Array.IndexOf(s.Allowed, s.Cur), i =>
            {
                int before = s.Cur;
                if (!DisplayApi.SetScale(m, s.Allowed[i])) { Toast("Windows refused that"); return; }
                KeepOrRevert("Keep this size?", () => DisplayApi.SetScale(m, before));
            }, "Size of text and apps"));
        }
        string[] orients = { "Landscape", "Portrait", "Landscape (flipped)", "Portrait (flipped)" };
        list.Add(Pick("Orientation", orients, st.Orient, i =>
        {
            var before = DisplayApi.State(dev);
            var err = DisplayApi.Apply(dev, before.W, before.H, before.Hz, i);
            if (err.Length > 0) { Toast(err); return; }
            KeepOrRevert("Keep this orientation?", () => DisplayApi.Apply(dev, before.W, before.H, before.Hz, before.Orient));
        }));
        var hdr = DisplayApi.Hdr(m);
        if (hdr.Supported) list.Add(Toggle("HDR", () => DisplayApi.Hdr(m).On, on => DisplayApi.SetHdr(m, on), "Brighter, more vivid picture in games and videos that support it"));
        return list;
    }

    // ================================================================== Sound

    Page SoundPage() => new()
    {
        Title = "Sound", Live = true,
        Build = () =>
        {
            var c = _engine.Config;
            var list = new List<Item> { Header("Output") };
            var outs = AudioApi.Devices(true);
            if (outs.Count == 0) list.Add(Info("Speakers or headphones", "None plugged in"));
            else
            {
                list.Add(Pick("Play sound through", outs.Select(d => d.Name).ToArray(), outs.FindIndex(d => d.IsDefault), i => { if (!AudioApi.SetDefault(outs[i].Id)) Toast("Windows refused that"); }));
                list.Add(Slider("Volume", () => AudioApi.GetVolume(true), d => AudioApi.SetVolume(true, AudioApi.GetVolume(true) + d * 0.04f), () => $"{AudioApi.GetVolume(true) * 100:0}%"));
                list.Add(Toggle("Mute", () => AudioApi.GetMute(true), on => AudioApi.SetMute(true, on)));
            }
            var ins = AudioApi.Devices(false);
            list.Add(Header("Microphone"));
            if (ins.Count == 0) list.Add(Info("Microphone", "None plugged in"));
            else
            {
                list.Add(Pick("Use this microphone", ins.Select(d => d.Name).ToArray(), ins.FindIndex(d => d.IsDefault), i => { if (!AudioApi.SetDefault(ins[i].Id)) Toast("Windows refused that"); }));
                list.Add(Slider("Microphone volume", () => AudioApi.GetVolume(false), d => AudioApi.SetVolume(false, AudioApi.GetVolume(false) + d * 0.04f), () => $"{AudioApi.GetVolume(false) * 100:0}%"));
                list.Add(Toggle("Mute microphone", () => AudioApi.GetMute(false), on => AudioApi.SetMute(false, on)));
            }
            list.Add(Header("Apps"));
            list.Add(Link("Volume for each app", MixerPage, "Games, browser, music…"));
            list.Add(Header("More"));
            list.Add(Toggle("Menu sounds", () => c.UiSounds, on => { c.UiSounds = UiSound.Enabled = on; c.Save(); }, "Clicks as you move around Home"));
            list.Add(Toggle("Mono audio", () => Sys.RegBool(@"HKCU\Software\Microsoft\Multimedia\Audio", "AccessibilityMonoMixState", false),
                on => Sys.RegSetBool(@"HKCU\Software\Microsoft\Multimedia\Audio", "AccessibilityMonoMixState", on), "Same sound in both ears. Apps pick it up when reopened"));
            list.Add(Win("Spatial sound and device properties", "sound"));
            return list;
        },
    };

    Page MixerPage()
    {
        var order = new List<uint>(); // apps keep their place: a browser's name changes with every page it shows
        List<AudioApi.AppVolume> Apps()
        {
            var apps = AudioApi.Apps();
            order.AddRange(apps.Select(a => a.Pid).Where(p => !order.Contains(p)).ToList());
            return apps.OrderBy(a => order.IndexOf(a.Pid)).ToList();
        }
        return new()
        {
        Title = "Volume for each app", Live = true, Empty = "No apps are playing sound right now",
        Build = () => Apps().Select(a =>
        {
            uint pid = a.Pid;
            return new Item
            {
                Title = a.Name, Id = "app " + pid, Sub = "Left and right change it, A mutes",
                Level = () => AudioApi.AppGet(pid), Adjust = d => AudioApi.AppSet(pid, AudioApi.AppGet(pid) + d * 0.05f),
                Value = () => a.Muted ? "Muted" : $"{AudioApi.AppGet(pid) * 100:0}%",
                Run = () => AudioApi.AppMute(pid, !a.Muted),
            };
        }).ToList(),
        };
    }

    // ================================================================== Network & internet

    Page NetworkPage() => new()
    {
        Title = "Network & internet", Slow = true,
        Build = () =>
        {
            var list = new List<Item> { Header("Status") };
            bool online = NetApi.Internet();
            list.Add(Info("Internet", online ? "Connected" : "No internet"));
            foreach (var a in NetApi.Adapters())
                list.Add(Info(a.Kind == a.Name ? a.Kind : $"{a.Kind}, {a.Name}", a.Up ? string.Join(", ", new[] { "Connected", a.Speed, a.Ip }.Where(x => x.Length > 0)) : "Not connected"));
            var radios = RadioApi.List();
            if (NetApi.HasWifi)
            {
                list.Add(Header("Wi-Fi"));
                var wr = radios.FirstOrDefault(r => r.Kind == "WiFi");
                if (wr != null) list.Add(Toggle("Wi-Fi", () => wr.On, on => RadioApi.Set("WiFi", on), async: true));
                var cur = NetApi.Connected();
                list.Add(Link("Wi-Fi networks", WifiPage, cur.Ssid != null ? $"Connected to {cur.Ssid}, signal {cur.Signal}%" : "Not connected. Pick a network"));
            }
            if (radios.Count > 0)
            {
                bool airplane = radios.All(r => !r.On);
                var sw = Toggle("Airplane mode", () => airplane, on => RadioApi.Set("*", !on), "Turns off Wi-Fi and Bluetooth", async: true);
                sw.Sure = on => on ? LosesController("Turn airplane mode on?", "Turn it on") : null;
                list.Add(sw);
            }
            list.Add(Header("More"));
            list.Add(Ext("Network connections", "ncpa.cpl", "Adapters, IP settings (keyboard & mouse)"));
            list.Add(Win("Proxy", "network-proxy"));
            list.Add(Win("VPN", "network-vpn"));
            list.Add(Win("Data usage", "datausage"));
            list.Add(Win("Advanced network settings", "network-advancedsettings", "Network reset and more, opens in Windows Settings"));
            return list;
        },
    };

    Page WifiPage() => new()
    {
        Title = "Wi-Fi networks", Slow = true, Live = true, Wait = "Looking for networks", Again = NetApi.Rescan, Empty = $"No networks found. Press {Kit.Say("X")} to look again.",
        Build = () =>
        {
            var (nets, err) = NetApi.Scan();
            var list = new List<Item>();
            if (err != null)
            {
                list.Add(Info("Can't list networks", "", err));
                list.Add(Toggle("Location", () => ConsentOn("location"), on => SetConsent("location", on), "Windows needs this on to show Wi-Fi networks"));
                return list;
            }
            foreach (var w in nets)
            {
                var net = w;
                string state = w.Connected ? "Connected" : w.Known ? "Saved" : w.Auth.StartsWith("Open", StringComparison.OrdinalIgnoreCase) ? "Open network" : "Secured";
                list.Add(new Item
                {
                    Title = w.Ssid, Sub = state, Glyph = w.Signal > 75 ? "\uE701" : w.Signal > 50 ? "\uE874" : w.Signal > 25 ? "\uE873" : "\uE872", Value = () => net.Signal > 0 ? $"{net.Signal}%" : "",
                    Open = () => new Page
                    {
                        Title = net.Ssid,
                        Build = () =>
                        {
                            var l = new List<Item>();
                            net = NetApi.Latest(net); // this page is built again after connecting
                            if (net.Connected) l.Add(new Item { Title = "Disconnect", Run = () => Work("Disconnecting…", () => { NetApi.Disconnect(); return "Disconnected"; }) });
                            else l.Add(new Item
                            {
                                Title = "Connect", Sub = net.Known || net.Auth.StartsWith("Open", StringComparison.OrdinalIgnoreCase) ? "" : "You'll type the password with the controller",
                                Run = () =>
                                {
                                    if (net.Known || net.Auth.StartsWith("Open", StringComparison.OrdinalIgnoreCase)) Work($"Connecting to {net.Ssid}…", () => NetApi.Connect(net, null));
                                    else Ask($"Password for {net.Ssid}", "", pw => Work($"Connecting to {net.Ssid}…", () => NetApi.Connect(net, pw)), capital: false);
                                },
                            });
                            if (net.Known) l.Add(new Item { Title = "Forget this network", Sub = "You'll need the password again", Danger = true, Run = () => { Pop(); Work($"Forgetting {net.Ssid}…", () => { NetApi.Forget(net.Ssid); return $"Forgot {net.Ssid}"; }); } });
                            l.Add(Info("Signal", $"{net.Signal}%"));
                            l.Add(Info("Security", net.Auth));
                            return l;
                        },
                    },
                });
            }
            return list;
        },
    };

    // ================================================================== Bluetooth & devices

    Page DevicesPage() => new()
    {
        Title = "Bluetooth & devices", Slow = true,
        Build = () =>
        {
            var list = new List<Item>();
            var bt = RadioApi.List().FirstOrDefault(r => r.Kind == "Bluetooth");
            list.Add(Header("Bluetooth"));
            if (bt == null) list.Add(Info("Bluetooth", "Not available on this PC"));
            else
            {
                var sw = Toggle("Bluetooth", () => bt.On, on => RadioApi.Set("Bluetooth", on), async: true);
                sw.Sure = on => on ? null : LosesController("Turn Bluetooth off?", "Turn it off");
                list.Add(sw);
                list.Add(new Item { Title = "Add a device", Sub = "Headphones, controllers, speakers. Put it in pairing mode first", Glyph = Theme.GlyphAdd, Open = NearbyPage });
                var paired = BtApi.Paired();
                if (paired.Count > 0) list.Add(Header("Your devices"));
                foreach (var d in paired)
                {
                    var dev = d;
                    list.Add(new Item
                    {
                        Title = d.Name, Glyph = Theme.GlyphBluetooth, Value = () => dev.Connected ? "Connected" : "Paired",
                        Open = () => new Page
                        {
                            Title = dev.Name,
                            Build = () => new List<Item>
                            {
                                Info("Status", dev.Connected ? "Connected" : "Paired, not connected", "Turn the device on to connect it"),
                                new() { Title = "Remove device", Sub = "Unpair it from this PC", Danger = true, Run = () => { Pop(); Work($"Removing {dev.Name}…", () => BtApi.Remove(dev)); } },
                            },
                        },
                    });
                }
            }

            list.Add(Header("Mouse"));
            int speed = Sys.SpiGetInt(0x70);
            list.Add(Slider("Pointer speed", () => speed / 20f, d => { speed = Math.Clamp(speed + d, 1, 20); Sys.SpiSetPv(0x71, speed); }, () => speed.ToString()));
            bool swapped = GetSystemMetrics(23) != 0;
            list.Add(Pick("Primary button", new[] { "Left", "Right" }, swapped ? 1 : 0, i => { SwapMouseButton(i == 1); Sys.RegSet(@"HKCU\Control Panel\Mouse", "SwapMouseButtons", i == 1 ? "1" : "0", RegistryValueKind.String); }));
            list.Add(Toggle("Enhance pointer precision", () => MouseAccel(), on => SetMouseAccel(on), "Mouse acceleration"));
            int lines = Sys.SpiGetInt(0x68);
            var lineOpts = Enumerable.Range(1, 10).Select(n => n.ToString()).ToArray();
            list.Add(Pick("Lines to scroll at a time", lineOpts, Math.Clamp(lines, 1, 10) - 1, i => Sys.SpiSetUi(0x69, (uint)(i + 1))));

            list.Add(Header("More"));
            list.Add(Toggle("AutoPlay", () => !Sys.RegBool(CU + @"\Explorer\AutoplayHandlers", "DisableAutoplay", false), on => Sys.RegSetBool(CU + @"\Explorer\AutoplayHandlers", "DisableAutoplay", !on), "Asks what to do when you plug in a USB drive or card"));
            list.Add(Ext("Game controllers", "joy.cpl", "Test and calibrate controllers (keyboard & mouse)"));
            list.Add(Link("Printers", PrintersPage, "Choose the default, print a test page"));
            list.Add(Win("All Bluetooth & devices settings", "bluetooth"));
            return list;
        },
    };

    /// <summary>The question before Bluetooth goes off, when that would leave you without the controller you're holding.</summary>
    (string, string, string)? LosesController(string title, string yes) =>
        _engine.ActiveNeedsBluetooth ? (title, "Your controller uses it, so you'd need a mouse or keyboard to go on", yes) : null;

    Page PrintersPage() => new()
    {
        Title = "Printers", Slow = true, Empty = "No printers on this PC",
        Build = () =>
        {
            var list = new List<Item>();
            if (WindowsParts.IsOff("print")) { list.Add(Info("Printing is off in game mode", "", "To keep it on, turn off Printing under Personalisation, Windows in game mode")); return list; }
            var o = Sys.Ps("Get-CimInstance Win32_Printer | ForEach-Object { \"P`t$($_.Name)`t$($_.Default)`t$($_.WorkOffline)`t$($_.PrinterStatus)\" }", 30000);
            foreach (var line in o.Split('\n').Where(l => l.StartsWith("P\t")))
            {
                var a = line.Trim().Split('\t');
                if (a.Length < 3) continue;
                string name = a[1]; bool def = a[2] == "True", off = a.Length > 3 && a[3] == "True";
                list.Add(new Item
                {
                    Title = name, Glyph = "\uE749", Value = () => def ? "Default" : off ? "Offline" : "",
                    Open = () => new Page
                    {
                        Title = name,
                        Build = () => new List<Item>
                        {
                            new() { Title = "Make this the default printer", Run = () => { Sys.Run("rundll32.exe", $"printui.dll,PrintUIEntry /y /n \"{name}\""); Pop(); Toast(name + " is the default"); } },
                            new() { Title = "Print a test page", Run = () => { Sys.Open("rundll32.exe", $"printui.dll,PrintUIEntry /k /n \"{name}\""); Toast("Test page sent"); } },
                            new() { Title = "See what's printing", Sub = "The print queue (keyboard & mouse)", External = true, Run = () => Sys.Open("rundll32.exe", $"printui.dll,PrintUIEntry /o /n \"{name}\"") },
                        },
                    },
                });
            }
            list.Add(Win("Add a printer or scanner", "printers"));
            return list;
        },
    };

    Page NearbyPage() => new()
    {
        Title = "Add a device", Slow = true, Live = true, Wait = "Looking for devices", Again = BtApi.LookAgain,
        Empty = "No devices found. Put the device in pairing mode, then press " + Kit.Say("X") + " to look again.",
        Build = () =>
        {
            // devices come in one by one as Windows finds them, always at the end so nothing moves under the cursor
            var (found, looking) = BtApi.Nearby();
            var list = found.Select(d => new Item
            {
                Title = d.Name, Glyph = Theme.GlyphBluetooth, Sub = $"Press {Kit.Say("A")} to pair",
                Run = () => { var dev = d; Pop(); Work($"Pairing with {dev.Name}…", () => BtApi.Pair(dev)); },
            }).ToList();
            if (list.Count > 0 || looking) list.Insert(0, Header(looking ? "Looking for devices…" : "Devices nearby"));
            return list;
        },
    };

    static bool MouseAccel() { var a = new int[3]; SystemParametersInfo(3, 0, a, 0); return a[2] != 0; }
    static void SetMouseAccel(bool on) { var a = on ? new[] { 6, 10, 1 } : new[] { 0, 0, 0 }; SystemParametersInfo(4, 0, a, 3); }
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint a, uint u, int[] p, uint w);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] static extern bool SwapMouseButton(bool swap);

    // ================================================================== Notifications

    Page NotificationsPage() => new()
    {
        Title = "Notifications",
        Build = () => new List<Item>
        {
            Toggle("Notifications", () => Sys.RegBool(CU + @"\PushNotifications", "ToastEnabled", true), on => { Sys.RegSetBool(CU + @"\PushNotifications", "ToastEnabled", on); Sys.Broadcast(); }, "Pop-ups from apps and Windows"),
            Win("Do not disturb and per-app settings", "notifications"),
            Header("Windows suggestions"),
            Toggle("Tips and suggestions", () => Sys.RegBool(CU + @"\ContentDeliveryManager", "SubscribedContent-338389Enabled", true), on => Sys.RegSetBool(CU + @"\ContentDeliveryManager", "SubscribedContent-338389Enabled", on)),
            Toggle("Welcome screen after updates", () => Sys.RegBool(CU + @"\ContentDeliveryManager", "SubscribedContent-310093Enabled", true), on => Sys.RegSetBool(CU + @"\ContentDeliveryManager", "SubscribedContent-310093Enabled", on)),
            Toggle("Ways to finish setting up Windows", () => Sys.RegBool(CU + @"\UserProfileEngagement", "ScoobeSystemSettingEnabled", true), on => Sys.RegSetBool(CU + @"\UserProfileEngagement", "ScoobeSystemSettingEnabled", on)),
        },
    };

    // ================================================================== Power

    Page PowerPage() => new()
    {
        Title = "Power", Slow = true,
        Build = () =>
        {
            var list = new List<Item>
            {
                new() { Title = "Lock", Glyph = "\uE72E", Sub = "Your apps stay open", Run = WinTools.Lock },
                new() { Title = "Switch user", Glyph = "\uE748", Danger = true, Run = WinTools.SwitchUser },
                new() { Title = "Sleep", Glyph = "\uE708", Danger = true, Run = ShellMode.Sleep },
                new() { Title = "Restart", Glyph = "\uE777", Danger = true, Run = ShellMode.Restart },
                new() { Title = "Shut down", Glyph = Theme.GlyphPower, Danger = true, Run = ShellMode.ShutDown },
                new() { Title = "Sign out", Glyph = "\uE748", Danger = true, Run = ShellMode.SignOut },
                Header("Power"),
                Pick("Power mode", PowerApi.ModeNames, PowerApi.Mode(), PowerApi.SetMode, "Best performance uses more power"),
            };
            var plans = PowerApi.Plans();
            if (plans.Count > 1) list.Add(Pick("Power plan", plans.Select(p => p.Name).ToArray(), plans.FindIndex(p => p.Active), i => PowerApi.SetPlan(plans[i].Guid), async: true));
            Item After(string title, string sub, string setting)
            {
                int now = PowerApi.Get(sub, setting);
                // a time set somewhere else is on the list as well, in its place
                var times = PowerApi.Timeouts.Append(now).Where(t => t >= 0).Distinct().OrderBy(t => t == 0 ? int.MaxValue : t).ToArray();
                return Pick(title, times.Select(PowerApi.TimeoutName).ToArray(), Array.IndexOf(times, now), i => PowerApi.Set(sub, setting, times[i]), async: true);
            }
            list.Add(After("Turn off the screen after", "SUB_VIDEO", "VIDEOIDLE"));
            list.Add(After("Sleep after", "SUB_SLEEP", "STANDBYIDLE"));
            string[] btn = { "Do nothing", "Sleep", "Hibernate", "Shut down", "Turn off the screen" };
            list.Add(Pick("Power button", btn, PowerApi.Get("SUB_BUTTONS", "PBUTTONACTION"), i => PowerApi.Set("SUB_BUTTONS", "PBUTTONACTION", i), "What the PC's power button does", async: true));
            list.Add(Toggle("Hibernate", () => PowerApi.HibernateOn, on => Sys.Run("powercfg.exe", "/hibernate " + (on ? "on" : "off")), "Saves everything to disk and powers off", async: true));
            list.Add(Toggle("Fast startup", () => PowerApi.FastStartup, on => Sys.RegSetBool(@"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", on), "Starts faster after Shut down"));
            list.Add(Win("Battery and other power settings", "powersleep"));
            return list;
        },
    };

    // ================================================================== Storage

    Page StoragePage() => new()
    {
        Title = "Storage", Slow = true,
        Build = () =>
        {
            var list = new List<Item> { Header("Drives") };
            foreach (var d in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType is DriveType.Fixed or DriveType.Removable))
            {
                long total = d.TotalSize, free = d.TotalFreeSpace;
                string label = d.VolumeLabel.Length > 0 ? $"{d.VolumeLabel} ({d.Name.TrimEnd('\\')})" : $"Drive {d.Name.TrimEnd('\\')}";
                list.Add(new Item { Title = label, Sub = $"{Sys.Size(free)} free of {Sys.Size(total)}{(d.DriveType == DriveType.Removable ? ", removable" : "")}", Level = () => 1 - free / (float)total, Run = () => FilesOpen(d.Name) });
            }
            var (rbSize, rbItems) = StorageApi.RecycleBin();
            list.Add(Header("Free up space"));
            list.Add(Toggle("Storage Sense", () => Sys.RegBool(CU + @"\StorageSense\Parameters\StoragePolicy", "01", false), on => Sys.RegSetBool(CU + @"\StorageSense\Parameters\StoragePolicy", "01", on), "Clears temporary files and the Recycle Bin by itself when space runs low"));
            list.Add(new Item { Title = "Empty the Recycle Bin", Sub = rbItems > 0 ? $"{rbItems} item(s), {Sys.Size(rbSize)} that can't be brought back" : "It's empty", Danger = rbItems > 0, Run = rbItems > 0 ? () => { StorageApi.EmptyRecycleBin(); Toast("Recycle Bin emptied"); } : null });
            list.Add(Ext("Disk Cleanup", "cleanmgr.exe", "Windows' cleanup tool (keyboard & mouse)"));
            list.Add(Win("More storage settings", "storagesense"));
            return list;
        },
    };

    static void FilesOpen(string path) { if (ShellMode.OpenFiles != null) ShellMode.OpenFiles(path); else Sys.Open(path); }

    // ================================================================== Personalisation

    static readonly (string Name, Color C)[] Accents =
    {
        ("Green", Color.FromArgb(16, 124, 16)), ("Blue", Color.FromArgb(0, 120, 212)), ("Navy", Color.FromArgb(0, 99, 177)), ("Purple", Color.FromArgb(135, 100, 184)),
        ("Pink", Color.FromArgb(227, 0, 140)), ("Red", Color.FromArgb(232, 17, 35)), ("Orange", Color.FromArgb(247, 99, 12)), ("Gold", Color.FromArgb(255, 185, 0)),
        ("Teal", Color.FromArgb(0, 153, 188)), ("Grey", Color.FromArgb(118, 118, 118)),
    };

    Page PersonalisationPage() => new()
    {
        Title = "Personalisation",
        Build = () =>
        {
            const string P = CU + @"\Themes\Personalize";
            int accent = AccentIndex();
            var names = Accents.Select(a => a.Name).ToArray();
            return new List<Item>
            {
                new() { Title = "Theme", Sub = "Colours and button pictures: the original and four more", Value = () => ThemePicker.NameOf(_engine.Config.Theme), Run = () => ThemePicker.Instance?.Open() },
                new() { Title = "Home wallpaper", Sub = "Dynamic, colours, pictures, or browse in Files", Value = () => SC2Switcher.Shell.Wallpaper.NameOf(_engine.Config.HomeWallpaper), Run = () => ShellMode.OpenWallpaper?.Invoke() },
                Link("Windows in game mode", WindowsPartsPage, "Turn off the parts of Windows that Switcher OS replaces while game mode is on", _engine.Config.WindowsPartsOff ? "On" : "Off"),
                Toggle("Start-up animation", () => _engine.Config.BootAnimation, on => { _engine.Config.BootAnimation = on; _engine.Config.Save(); }, "The switches and PCs scene when Switcher OS starts"),
                Toggle("Start-up details", () => _engine.Config.BootVerbose, on => { _engine.Config.BootVerbose = on; _engine.Config.Save(); }, "Show what's starting, line by line, while the switches flip"),
                Toggle("Apps open full screen", () => _engine.Config.AppsFullScreen, on => { _engine.Config.AppsFullScreen = on; _engine.Config.Save(); if (!on) SC2Switcher.Shell.WindowFit.UnfitAll(); }, "Programs fill the screen with no border. Games are never touched"),
                MusicFolderPick(),
                Toggle("Shuffle music", () => _engine.Config.MusicShuffle, on => { _engine.Config.MusicShuffle = on; _engine.Config.Save(); }, "For the built-in music player"),
                Toggle("Weather on Home", () => _engine.Config.HomeWeather, on => { _engine.Config.HomeWeather = on; _engine.Config.Save(); }, "Temperature and conditions, top right. Needs a place, below"),
                new() { Title = "Weather place", Sub = "Type a town or city", Value = () => _engine.Config.WeatherPlace.Length > 0 ? _engine.Config.WeatherPlace : SC2Switcher.Shell.Hub.Weather.UsesLocation(_engine.Config) ? "Where this PC is" : "Not set",
                        Run = () => Ask("Town or city for the weather", _engine.Config.WeatherPlace, t => { _engine.Config.WeatherPlace = t.Trim(); _engine.Config.Save(); SC2Switcher.Shell.Hub.Weather.Relocate(); Reload(); }) },
                Toggle("Use this PC's location for the weather", () => _engine.Config.WeatherPlace.Length == 0 && SC2Switcher.Shell.Hub.Weather.UsesLocation(_engine.Config), on => { _engine.Config.WeatherUseLocation = on; if (on) _engine.Config.WeatherPlace = ""; _engine.Config.Save(); SC2Switcher.Shell.Hub.Weather.Relocate(); }, "Windows may ask once whether that's allowed. Answer with a mouse or keyboard"),
                Pick("Temperature", new[] { "Fahrenheit", "Celsius" }, _engine.Config.WeatherFahrenheit ? 0 : 1, i => { _engine.Config.WeatherFahrenheit = i == 0; _engine.Config.Save(); SC2Switcher.Shell.Hub.Weather.Relocate(); }),
                Toggle("News on Home's banner", () => _engine.Config.BannerNews, on => { _engine.Config.BannerNews = on; _engine.Config.Save(); }, "Headlines when there are no notifications"),
                Toggle("Facts on Home's banner", () => _engine.Config.BannerFacts, on => { _engine.Config.BannerFacts = on; _engine.Config.Save(); }, "Food for thought when there are no notifications"),
                Pick("Web browser", new[] { "Switcher Browser", "Brave" }, _engine.Config.Browser == "Brave" ? 1 : 0, i => { _engine.Config.Browser = i == 1 ? "Brave" : "Switcher"; _engine.Config.Save(); }, "What Web browser on Home opens"),
                Pick("Windows colour", new[] { "Dark", "Light" }, Sys.RegBool(P, "SystemUsesLightTheme", false) ? 1 : 0, i => { Sys.RegSetBool(P, "SystemUsesLightTheme", i == 1); Sys.Broadcast("ImmersiveColorSet"); }, "Taskbar, Start, menus"),
                Pick("App colour", new[] { "Dark", "Light" }, Sys.RegBool(P, "AppsUseLightTheme", false) ? 1 : 0, i => { Sys.RegSetBool(P, "AppsUseLightTheme", i == 1); Sys.Broadcast("ImmersiveColorSet"); }, "Windows apps and most others"),
                Toggle("Transparency effects", () => Sys.RegBool(P, "EnableTransparency", true), on => { Sys.RegSetBool(P, "EnableTransparency", on); Sys.Broadcast("ImmersiveColorSet"); }),
                Pick("Accent colour", names, accent, i => { SetAccent(Accents[i].C); }, "Some parts update after you sign out"),
                Toggle("Accent colour on title bars", () => Sys.RegBool(@"HKCU\Software\Microsoft\Windows\DWM", "ColorPrevalence", false), on => { Sys.RegSetBool(@"HKCU\Software\Microsoft\Windows\DWM", "ColorPrevalence", on); Sys.Broadcast("ImmersiveColorSet"); }),
                Win("Lock screen, themes and fonts", "personalization"),
            };
        },
    };

    static int AccentIndex()
    {
        var v = Sys.RegGet(@"HKCU\Software\Microsoft\Windows\DWM", "AccentColor");
        if (v is not int abgr) return -1;
        var c = Color.FromArgb(abgr & 0xFF, (abgr >> 8) & 0xFF, (abgr >> 16) & 0xFF);
        return Array.FindIndex(Accents, a => Math.Abs(a.C.R - c.R) + Math.Abs(a.C.G - c.G) + Math.Abs(a.C.B - c.B) < 24);
    }

    static void SetAccent(Color c)
    {
        static int Abgr(Color c) => unchecked((int)(0xFF000000u | (uint)(c.B << 16) | (uint)(c.G << 8) | c.R));
        static Color Mix(Color a, Color b, float t) => Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        var shades = new[] { Mix(c, Color.White, 0.6f), Mix(c, Color.White, 0.4f), Mix(c, Color.White, 0.2f), c, Mix(c, Color.Black, 0.2f), Mix(c, Color.Black, 0.4f), Mix(c, Color.Black, 0.6f), Color.FromArgb(105, 121, 126) };
        var pal = new byte[32];
        for (int i = 0; i < 8; i++) { pal[i * 4] = shades[i].R; pal[i * 4 + 1] = shades[i].G; pal[i * 4 + 2] = shades[i].B; pal[i * 4 + 3] = 0; }
        const string A = CU + @"\Explorer\Accent", D = @"HKCU\Software\Microsoft\Windows\DWM";
        Sys.RegSet(A, "AccentPalette", pal, RegistryValueKind.Binary);
        Sys.RegSet(A, "AccentColorMenu", Abgr(c));
        Sys.RegSet(A, "StartColorMenu", Abgr(shades[4]));
        Sys.RegSet(D, "AccentColor", Abgr(c));
        Sys.RegSet(D, "ColorizationColor", unchecked((int)(0xC4000000u | (uint)(c.R << 16) | (uint)(c.G << 8) | c.B)));
        Sys.RegSet(D, "ColorizationAfterglow", unchecked((int)(0xC4000000u | (uint)(c.R << 16) | (uint)(c.G << 8) | c.B)));
        Sys.RegSet(@"HKCU\Control Panel\Desktop", "AutoColorization", "0", RegistryValueKind.String);
        Sys.Broadcast("ImmersiveColorSet");
    }

    // ================================================================== Apps

    Page AppsPage() => new()
    {
        Title = "Apps",
        Build = () =>
        {
            var c = _engine.Config;
            var list = new List<Item>
            {
                Link("Installed apps", InstalledPage, "Uninstall apps and games"),
                Link("Startup apps", StartupPage, "What starts when you sign in"),
                Toggle("Close apps fully when you leave them", () => c.CloseAppsFully, on => { c.CloseAppsFully = on; c.Save(); }, "Backing out of an app ends it, instead of leaving it running"),
                Win("Default apps", "defaultapps", "Which app opens each kind of file, opens in Windows Settings"),
                Win("Optional features", "optionalfeatures"),
            };
            var wsa = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "WsaSettings.exe");
            if (Directory.Exists(@"C:\WSA") || File.Exists(wsa) || Process.GetProcessesByName("WsaClient").Length > 0)
                list.Add(Ext("Android apps", "wsa-settings://", "Windows Subsystem for Android settings (keyboard & mouse)"));
            return list;
        },
    };

    Page InstalledPage() => new()
    {
        Title = "Installed apps", Slow = true, Empty = "No apps found",
        Build = () => AppsApi.Installed().Select(a => new Item
        {
            Title = a.Name, Sub = string.Join(", ", new[] { a.Publisher, a.Version }.Where(x => x.Length > 0)), Value = a.Size.Length > 0 ? () => a.Size : null,
            Open = () => new Page
            {
                Title = a.Name,
                Build = () => new List<Item>
                {
                    Info("Publisher", a.Publisher.Length > 0 ? a.Publisher : "Unknown"),
                    Info("Version", a.Version.Length > 0 ? a.Version : "Unknown"),
                    Info("Size", a.Size.Length > 0 ? a.Size : "Unknown"),
                    new() { Title = "Uninstall", Sub = a.StorePackage != null ? "Removes it now" : "Opens its uninstaller (keyboard & mouse)", Danger = true,
                        Run = () => { Pop(); Work(a.StorePackage != null ? $"Removing {a.Name}…" : $"Opening {a.Name}'s uninstaller…", () => AppsApi.Uninstall(a)); } },
                },
            },
        }).ToList(),
    };

    Page StartupPage() => new()
    {
        Title = "Startup apps", Empty = "Nothing starts by itself",
        Build = () => AppsApi.StartupApps().Select(s => Toggle(s.Name, () => s.On, on => AppsApi.SetStartup(s, on), s.Command)).ToList(),
    };

    // ================================================================== Accounts

    Page AccountsPage() => new()
    {
        Title = "Accounts",
        Build = () =>
        {
            const string WL = @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon";
            bool admin = new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            return new List<Item>
            {
                Info("Signed in as", Environment.UserName),
                Info("Account type", admin ? "Administrator" : "Standard user"),
                Info("Signs in by itself", Sys.RegStr(WL, "AutoAdminLogon") == "1" ? "Yes" : "No"),
                Win("Your info and picture", "yourinfo"),
                Win("Sign-in options", "signinoptions", "PIN and password, opens in Windows Settings"),
                Win("Other users", "otherusers"),
                Win("Email & accounts", "emailandaccounts"),
            };
        },
    };

    // ================================================================== Time & language

    Page TimePage() => new()
    {
        Title = "Time & language", Slow = true,
        Build = () =>
        {
            const string W32 = @"HKLM\SYSTEM\CurrentControlSet\Services\W32Time\Parameters", TZA = @"HKLM\SYSTEM\CurrentControlSet\Services\tzautoupdate", INTL = @"HKCU\Control Panel\International";
            TimeZoneInfo.ClearCachedData();
            var zones = TimeZoneInfo.GetSystemTimeZones().ToList();
            int zi = zones.FindIndex(z => z.Id == TimeZoneInfo.Local.Id);
            return new List<Item>
            {
                Info("Now", Sys.When(DateTime.Now, "ddd d MMM yyyy")),
                Toggle("Set the time automatically", () => (Sys.RegStr(W32, "Type") ?? "NTP") != "NoSync", on =>
                {
                    Sys.RegSet(W32, "Type", on ? "NTP" : "NoSync", RegistryValueKind.String);
                    Sys.Run("net.exe", "stop w32time"); Sys.Run("net.exe", "start w32time");
                    if (on) Sys.Run("w32tm.exe", "/resync /force");
                }, async: true),
                new() { Title = "Sync the clock now", Run = () => Work("Syncing the clock…", () => { Sys.Run("net.exe", "start w32time"); return Sys.Worked("w32tm.exe", "/resync /force") ? "The clock is right now" : "Couldn't sync the clock. See if the internet works, then try again."; }) },
                Toggle("Set the time zone automatically", () => Sys.RegInt(TZA, "Start", 4) == 3, on => Sys.RegSet(TZA, "Start", on ? 3 : 4)),
                Pick("Time zone", zones.Select(z => z.DisplayName).ToArray(), zi, i => { Sys.Run("tzutil.exe", $"/s \"{zones[i].Id}\""); TimeZoneInfo.ClearCachedData(); }),
                Toggle("24-hour clock", () => (Sys.RegStr(INTL, "sShortTime") ?? "").Contains('H'), on =>
                {
                    Sys.RegSet(INTL, "sShortTime", on ? "HH:mm" : "h:mm tt", RegistryValueKind.String);
                    Sys.RegSet(INTL, "sTimeFormat", on ? "HH:mm:ss" : "h:mm:ss tt", RegistryValueKind.String);
                    Sys.Broadcast("intl"); CultureInfo.CurrentCulture.ClearCachedData();
                }),
                Win("Set the date and time by hand", "dateandtime"),
                Header("Language"),
                Info("Windows language", CultureInfo.CurrentUICulture.DisplayName),
                Win("Languages and keyboard layouts", "regionlanguage"),
                Win("Region and formats", "regionformatting", "Date, number and currency formats, opens in Windows Settings"),
            };
        },
    };

    // ================================================================== Gaming & captures

    const string DX = @"HKCU\Software\Microsoft\DirectX\UserGpuPreferences";
    static bool DxGet(string name, bool def)
    {
        var s = Sys.RegStr(DX, "DirectXUserGlobalSettings") ?? "";
        foreach (var part in s.Split(';')) { var kv = part.Split('='); if (kv.Length == 2 && kv[0] == name) return kv[1] == "1"; }
        return def;
    }
    static void DxSet(string name, bool on)
    {
        var parts = (Sys.RegStr(DX, "DirectXUserGlobalSettings") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).Where(p => !p.StartsWith(name + "=")).ToList();
        parts.Add($"{name}={(on ? 1 : 0)}");
        Sys.RegSet(DX, "DirectXUserGlobalSettings", string.Join(";", parts) + ";", RegistryValueKind.String);
    }

    Page GamingPage() => new()
    {
        Title = "Gaming & captures",
        Build = () =>
        {
            var c = _engine.Config;
            const string GB = @"HKCU\Software\Microsoft\GameBar";
            bool amd = SC2Switcher.Shell.Capture.HasAmd;
            var list = new List<Item>
            {
                Header("Captures"),
                Toggle("Capture button", () => c.CaptureButton, on => { c.CaptureButton = on; c.Save(); }, "In games: hold ••• to start or stop recording, or tap it and press Y for the replay menu"),
                new() { Title = "Instant Replay", Sub = ReplayMenu.Summary(), Run = () => ReplayMenu.Open(_engine) },
                new() { Title = "Start or stop recording", Sub = "AMD Software, " + c.CaptureRecordKeys, Run = () => { SC2Switcher.Shell.Capture.ToggleRecording(c); Toast("Sent to AMD Software"); } },
                new() { Title = "Take a screenshot", Sub = "AMD Software, " + c.CaptureScreenshotKeys, Run = () => { SC2Switcher.Shell.Capture.Screenshot(c); Toast("Sent to AMD Software"); } },
                new() { Title = "My clips", Sub = "Watch or delete them", Run = () => ClipsScreen.Open(_engine) },
                new() { Title = "Folder with my captures", Sub = Replay.Folder, Run = () => FilesOpen(Replay.Folder) },
                new() { Title = "AMD recording settings", Sub = "Instant Replay, quality, hotkeys (keyboard & mouse)", External = true, Run = SC2Switcher.Shell.Capture.OpenAmdSoftware },
                Header("Performance overlay"),
                Pick("Steam's overlay", SC2Switcher.Shell.Perf.SteamDisplay.Levels.Select(l => l.Name).ToArray(), SC2Switcher.Shell.Perf.SteamDisplay.Level, SC2Switcher.Shell.Perf.SteamDisplay.SetLevel, "In Steam games. Shows after Steam restarts"),
                Pick("Place", SC2Switcher.Shell.Perf.SteamDisplay.Places, SC2Switcher.Shell.Perf.SteamDisplay.Place, SC2Switcher.Shell.Perf.SteamDisplay.SetPlace),
                new() { Title = "Restart Steam", Sub = "Shows a level or place you just picked", Run = () => SC2Switcher.Shell.Perf.SteamDisplay.RestartSteam(t => { try { BeginInvoke(() => Toast(t)); } catch { } }) },
                Pick("Switcher's own overlay", SC2Switcher.Shell.Perf.PerfOverlay.Levels.Select(l => l.Name).ToArray(), SC2Switcher.Shell.Perf.PerfOverlay.Level, SC2Switcher.Shell.Perf.PerfOverlay.SetLevel, "Also in games outside Steam. Changes right away"),
                Pick("Its corner", SC2Switcher.Shell.Perf.PerfOverlay.Places, SC2Switcher.Shell.Perf.PerfOverlay.Place, SC2Switcher.Shell.Perf.PerfOverlay.SetPlace),
                Header("Games"),
                Toggle("Game Mode", () => Sys.RegBool(GB, "AutoGameModeEnabled", true), on => Sys.RegSetBool(GB, "AutoGameModeEnabled", on), "Windows puts the game first while you play"),
                Toggle("Optimizations for windowed games", () => DxGet("SwapEffectUpgradeEnable", false), on => DxSet("SwapEffectUpgradeEnable", on), "Lower lag in windowed and borderless games"),
                Toggle("Variable refresh rate", () => DxGet("VRROptimizeEnable", false), on => DxSet("VRROptimizeEnable", on), "For FreeSync / G-Sync screens"),
                Toggle("Auto HDR", () => DxGet("AutoHDREnable", false), on => DxSet("AutoHDREnable", on), "Needs an HDR screen with HDR on"),
                Toggle("Hardware-accelerated GPU scheduling", () => Sys.RegInt(@"HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 1) == 2,
                    on => { Sys.RegSet(@"HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", on ? 2 : 1); Toast("Restart to finish"); }, "Takes effect after a restart"),
                Header("Xbox Game Bar"),
                Toggle("Open Game Bar with a controller's Xbox button", () => Sys.RegBool(GB, "UseNexusForGameBarEnabled", true), on => Sys.RegSetBool(GB, "UseNexusForGameBarEnabled", on)),
                Toggle("Windows background recording", () => Sys.RegBool(CU + @"\GameDVR", "AppCaptureEnabled", false), on => { Sys.RegSetBool(CU + @"\GameDVR", "AppCaptureEnabled", on); Sys.RegSetBool(@"HKCU\System\GameConfigStore", "GameDVR_Enabled", on); },
                    "Off saves performance; AMD's Instant Replay does this instead"),
                Win("More Game Bar settings", "gaming-gamebar"),
            };
            if (!amd)
            {
                // recording is AMD Software's: say so instead of sending it keys it isn't there to hear
                list.RemoveAll(i => i.Title is "Start or stop recording" or "Take a screenshot" or "AMD recording settings");
                list.Insert(2, Info("Recording and screenshots", "Xbox Game Bar", "In the replay menu. AMD Software isn't on this PC, so Windows does it"));
            }
            return list;
        },
    };

    // ================================================================== Accessibility

    Page AccessibilityPage() => new()
    {
        Title = "Accessibility",
        Build = () =>
        {
            const string ACC = @"HKCU\Software\Microsoft\Accessibility", CF = @"HKCU\Software\Microsoft\ColorFiltering";
            int text = Sys.RegInt(ACC, "TextScaleFactor", 100);
            string[] filters = { "Greyscale", "Inverted", "Greyscale inverted", "Red-green (green weak)", "Red-green (red weak)", "Blue-yellow" };
            // These take a moment to start or stop: until then the switch shows what was asked for, then what's really so.
            Item Settling(string title, Func<bool> real, Action<bool> set, string sub = "") => Toggle(title, () => _asked.TryGetValue(title, out var a) && Environment.TickCount64 < a.Until ? a.On : real(), on =>
            {
                set(on);
                _asked[title] = (on, Environment.TickCount64 + 4000);
                Task.Delay(4200).ContinueWith(_ => Later(() => { if (Top?.Title == "Accessibility") Reload(); }));
            }, sub);
            static bool Running(string exe) { var all = Process.GetProcessesByName(exe); foreach (var p in all) p.Dispose(); return all.Length > 0; }
            return new List<Item>
            {
                Header("Vision"),
                Slider("Text size", () => (text - 100) / 125f, d => { text = Math.Clamp(text + d * 5, 100, 225); Sys.RegSet(ACC, "TextScaleFactor", text); Sys.Broadcast(); }, () => $"{text}%", "Apps pick it up when reopened"),
                Toggle("Animation effects", () => Sys.SpiGetBool(0x1042), on => Sys.SpiSetPv(0x1043, on ? 1 : 0)),
                Toggle("Transparency effects", () => Sys.RegBool(CU + @"\Themes\Personalize", "EnableTransparency", true), on => { Sys.RegSetBool(CU + @"\Themes\Personalize", "EnableTransparency", on); Sys.Broadcast("ImmersiveColorSet"); }),
                Toggle("Always show scrollbars", () => Sys.RegInt(@"HKCU\Control Panel\Accessibility", "DynamicScrollbars", 1) == 0, on => { Sys.RegSet(@"HKCU\Control Panel\Accessibility", "DynamicScrollbars", on ? 0 : 1); Sys.Broadcast(); }),
                Toggle("High contrast", () => A11yApi.HighContrast, A11yApi.SetHighContrast, "Very strong colours for easier reading"),
                Settling("Colour filters", () => Sys.RegBool(CF, "Active", false), on => { if (Sys.RegBool(CF, "Active", false) != on) ToggleColorFilter(); }),
                Pick("Colour filter", filters, Sys.RegInt(CF, "FilterType", 0), i => { Sys.RegSet(CF, "FilterType", i); if (Sys.RegBool(CF, "Active", false)) { ToggleColorFilter(); Thread.Sleep(300); ToggleColorFilter(); } }),
                Settling("Magnifier", () => Running("Magnify"), on => { if (on) Sys.Open("magnify.exe"); else foreach (var p in Process.GetProcessesByName("Magnify")) using (p) try { p.Kill(); } catch { } }, "Zooms in on part of the screen"),
                Header("Hearing"),
                Toggle("Mono audio", () => Sys.RegBool(@"HKCU\Software\Microsoft\Multimedia\Audio", "AccessibilityMonoMixState", false), on => Sys.RegSetBool(@"HKCU\Software\Microsoft\Multimedia\Audio", "AccessibilityMonoMixState", on)),
                Win("Captions", "easeofaccess-closedcaptioning"),
                Header("Keyboard"),
                Toggle("Sticky keys shortcut", () => A11yApi.Shortcut(0x3A), on => A11yApi.SetShortcut(0x3A, 0x3B, on), "Pressing Shift five times asks to turn on sticky keys"),
                Toggle("Filter keys shortcut", () => A11yApi.FilterShortcut, A11yApi.SetFilterShortcut, "Holding right Shift for 8 seconds"),
                Toggle("Toggle keys shortcut", () => A11yApi.Shortcut(0x34), on => A11yApi.SetShortcut(0x34, 0x35, on), "Holding Num Lock for 5 seconds"),
                Header("Narrator"),
                Settling("Narrator", () => Running("Narrator"), on => { if (on) Sys.Open("narrator.exe"); else foreach (var p in Process.GetProcessesByName("Narrator")) using (p) try { p.Kill(); } catch { } }, "Reads the screen aloud"),
                Win("More accessibility settings", "easeofaccess"),
            };
        },
    };

    readonly Dictionary<string, (bool On, long Until)> _asked = new();

    /// <summary>Windows' own colour-filter shortcut (Win+Ctrl+C), turned on first.</summary>
    static void ToggleColorFilter()
    {
        Sys.RegSet(@"HKCU\Software\Microsoft\ColorFiltering", "HotkeyEnabled", 1);
        SC2Switcher.Native.Input.Key(0x5B, true); SC2Switcher.Native.Input.Key(0x11, true); SC2Switcher.Native.Input.Key(0x43, true);
        SC2Switcher.Native.Input.Key(0x43, false); SC2Switcher.Native.Input.Key(0x11, false); SC2Switcher.Native.Input.Key(0x5B, false);
    }

    // ================================================================== Privacy & security

    const string Consent = @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore";
    static bool ConsentOn(string cap) => (Sys.RegStr(@"HKLM\" + Consent + "\\" + cap, "Value") ?? "Allow") != "Deny" && (Sys.RegStr(@"HKCU\" + Consent + "\\" + cap, "Value") ?? "Allow") != "Deny";
    static void SetConsent(string cap, bool on)
    {
        Sys.RegSet(@"HKLM\" + Consent + "\\" + cap, "Value", on ? "Allow" : "Deny", RegistryValueKind.String);
        Sys.RegSet(@"HKCU\" + Consent + "\\" + cap, "Value", on ? "Allow" : "Deny", RegistryValueKind.String);
    }

    Page PrivacyPage() => new()
    {
        Title = "Privacy & security", Slow = true,
        Build = () =>
        {
            var list = new List<Item> { Header("Windows Security") };
            var def = Sys.Ps("$s = Get-MpComputerStatus; \"D`t$($s.RealTimeProtectionEnabled)`t$($s.AntivirusSignatureLastUpdated.ToString('d MMM yyyy'))`t$(if ($s.QuickScanEndTime) { $s.QuickScanEndTime.ToString('d MMM') } else { 'Never' })\"", 30000);
            var dp = def.Split('\n').FirstOrDefault(l => l.StartsWith("D\t"))?.TrimEnd('\r').Split('\t');
            string mp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Windows Defender", "MpCmdRun.exe");
            if (dp != null && dp.Length >= 4)
            {
                list.Add(Info("Virus protection", dp[1] == "True" ? "On" : "Off", $"Definitions {dp[2]}, last scan {dp[3]}"));
                list.Add(new Item { Title = "Quick scan", Sub = "Takes a few minutes", Run = () => Work("Scanning… you can keep using the PC", () => Sys.Worked(mp, "-Scan -ScanType 1", 30 * 60000) ? "The scan is done. Nothing needs your attention" : "The scan found something or didn't finish. Open Windows Security to see") });
                list.Add(new Item { Title = "Update virus definitions", Run = () => Work("Updating definitions…", () => Sys.Worked(mp, "-SignatureUpdate", 10 * 60000) ? "Virus definitions are up to date" : "Couldn't update the definitions. See if the internet works, then try again.") });
            }
            int fwOn = FirewallApi.On();
            list.Add(Info("Firewall", fwOn >= 3 ? "On" : fwOn > 0 ? "Partly on" : "Off"));
            list.Add(Ext("Open Windows Security", "windowsdefender:", "Full controls (keyboard & mouse)"));
            list.Add(Header("What apps can use"));
            list.Add(Toggle("Location", () => ConsentOn("location"), on => SetConsent("location", on), "Also needed to list Wi-Fi networks"));
            list.Add(Toggle("Camera", () => ConsentOn("webcam"), on => SetConsent("webcam", on)));
            list.Add(Toggle("Microphone", () => ConsentOn("microphone"), on => SetConsent("microphone", on)));
            list.Add(Header("General"));
            list.Add(Toggle("Personalised ads", () => Sys.RegBool(CU + @"\AdvertisingInfo", "Enabled", true), on => Sys.RegSetBool(CU + @"\AdvertisingInfo", "Enabled", on), "Advertising ID"));
            list.Add(Toggle("Tailored experiences", () => Sys.RegBool(CU + @"\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", true), on => Sys.RegSetBool(CU + @"\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", on)));
            int tel = Sys.RegInt(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", -1);
            list.Add(Info("Diagnostic data", tel == 0 ? "Off (set by Switcher OS)" : tel == 1 ? "Required only" : "Windows default"));
            list.Add(Win("Find my device", "findmydevice"));
            list.Add(Win("More privacy settings", "privacy"));
            return list;
        },
    };

    // ================================================================== Windows Update

    Page UpdatePage() => new()
    {
        Title = "Windows Update",
        Build = () =>
        {
            var paused = UpdateApi.PausedUntil;
            string status = UpdateApi.RestartPending ? "Restart to finish installing updates" : paused != null ? "Paused until " + Sys.Day(paused.Value) : UpdateApi.LastResult ?? "Pick Check for updates";
            var list = new List<Item>
            {
                Info("Status", status, $"Last checked: {UpdateApi.LastCheck}"),
                Link("Check for updates", UpdateListPage, "See what's waiting, then install"),
            };
            if (UpdateApi.RestartPending) list.Add(new Item { Title = "Restart now", Glyph = "\uE777", Danger = true, Run = ShellMode.Restart });
            string[] pause = { "Don't pause", "1 week", "2 weeks", "3 weeks", "4 weeks", "5 weeks" };
            // paused for longer than these: say until when, and picking that leaves it as it is
            bool longer = paused != null && (paused.Value - DateTime.Now).TotalDays > 38;
            if (longer) pause = pause.Append("Until " + Sys.Day(paused!.Value)).ToArray();
            list.Add(Pick("Pause updates", pause, longer ? 6 : paused == null ? 0 : Math.Clamp((int)Math.Round((paused.Value - DateTime.Now).TotalDays / 7), 1, 5), i => { if (i < 6) UpdateApi.Pause(i * 7); }));
            list.Add(Link("Update history", HistoryPage));
            list.Add(Win("Advanced options", "windowsupdate-options", "Active hours, optional updates, opens in Windows Settings"));
            return list;
        },
    };

    Page UpdateListPage() => new()
    {
        Title = "Check for updates", Slow = true, Wait = "Asking Windows Update, this can take half a minute", Patience = 90000, Again = UpdateApi.Forget,
        Build = () =>
        {
            var ups = UpdateApi.Search();
            var list = new List<Item>();
            if (ups.Count == 0) { UpdateApi.LastResult = "You're up to date"; list.Add(Info("You're up to date", DateTime.Now.ToString("t"))); return list; }
            UpdateApi.LastResult = $"{ups.Count} update(s) waiting";
            list.Add(new Item
            {
                Title = $"Download and install {(ups.Count == 1 ? "it" : $"all {ups.Count}")}", Glyph = "\uE896", Danger = true, Sub = UpdateApi.PausedUntil is { } until ? $"Updates are paused until {Sys.Day(until)}. This installs them anyway" : "Can take a while. You can keep using the PC",
                Run = () => { Pop(); Work("Installing updates… this can take a while", UpdateApi.Install); },
            });
            list.Add(Header("Waiting"));
            list.AddRange(ups.Select(u => Info(u.Title, u.Size)));
            return list;
        },
    };

    Page HistoryPage() => new()
    {
        Title = "Update history", Slow = true, Empty = "No updates installed yet",
        Build = () => UpdateApi.History().Select(h => Info(h.Title, h.Ok ? h.Date : "Failed, " + h.Date)).ToList(),
    };

    // ================================================================== System

    Page SystemPage() => new()
    {
        Title = "System",
        Build = () => { CheckActivation(); return new List<Item>
        {
            Header("About this PC"),
            new() { Title = "Device name", Value = () => Environment.MachineName, Sub = "Pick it to rename",
                Run = () => Ask("New name for this PC", Environment.MachineName, name =>
                {
                    name = name.Trim();
                    if (name.Length is 0 or > 15 || name.Any(ch => !char.IsLetterOrDigit(ch) && ch != '-')) { Toast("Use 1 to 15 letters, numbers or -, without spaces"); return; }
                    Work("Renaming…", () => UninstallRule.Said(Sys.Ps($"Rename-Computer -NewName '{name}' -Force -ErrorAction Stop; 'OK'", 60000), "OK") ? "Renamed. Restart to finish" : "Windows refused that name");
                }) },
            Info("Processor", AboutApi.Cpu),
            Info("Memory", AboutApi.Ram),
            Info("Graphics", AboutApi.Gpus),
            Info("Windows", AboutApi.Windows),
            new() { Title = "Activation", Value = () => _activation ?? "Checking…" },
            Info("On for", AboutApi.Uptime),
            Header("Multitasking"),
            Toggle("Clipboard history", () => Sys.RegBool(@"HKCU\Software\Microsoft\Clipboard", "EnableClipboardHistory", false), on => Sys.RegSetBool(@"HKCU\Software\Microsoft\Clipboard", "EnableClipboardHistory", on), "Win+V shows what you copied before"),
            Toggle("Snap windows", () => Sys.SpiGetBool(0x0082), on => { Sys.SpiSetUi(0x0083, on ? 1u : 0u); Sys.RegSet(@"HKCU\Control Panel\Desktop", "WindowArrangementActive", on ? "1" : "0", RegistryValueKind.String); }),
            Header("Recovery"),
            new() { Title = "Restart to advanced startup", Sub = "Safe mode, system restore, startup repair", Danger = true, Run = ShellMode.RestartAdvanced },
            Win("Reset this PC", "recovery"),
            Win("Troubleshoot", "troubleshoot"),
            Win("Remote Desktop", "remotedesktop"),
            Win("Activation", "activation"),
            Win("Everything else in Windows Settings", ""),
        }; },
    };

    // Asking Windows about activation takes a few seconds, so it's checked once in the background.
    static string? _activation; static bool _checkingActivation;
    void CheckActivation()
    {
        if (_activation != null || _checkingActivation) return;
        _checkingActivation = true;
        Task.Run(AboutApi.Activation).ContinueWith(t => { _activation = t.IsCompletedSuccessfully ? t.Result : "Unknown"; _checkingActivation = false; if (!IsDisposed) BeginInvoke(Invalidate); });
    }

    // ================================================================== Controller

    Page ControllerPage() => new()
    {
        Title = "Controller",
        Build = () =>
        {
            var c = _engine.Config;
            return new List<Item>
            {
                new() { Title = "Controller layout", Sub = "Buttons, sticks, gyro, modes and each game's own layout", Run = _openControllerSettings },
                Toggle("Controller cursor in the browser", () => c.BraveCursor, on => { c.BraveCursor = on; c.Save(); }, "Xbox-style cursor: left stick moves, right stick scrolls, A clicks"),
                Toggle("Hide the mouse pointer", () => c.HidePointer, on => { c.HidePointer = on; c.Save(); _engine.UpdatePointer(); }, "Only show it in Keyboard & mouse mode"),
                Toggle("Game mode", () => c.ShellMode, on => ShellMode.SetEnabled?.Invoke(on), "Home replaces the taskbar and Start"),
            };
        },
    };

    /// <summary>Where the built-in music player gets its songs: your Music folder, its sub-folders, or other usual places.</summary>
    Item MusicFolderPick()
    {
        var music = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
        var opts = new List<string> { music };
        try { opts.AddRange(Directory.GetDirectories(music).OrderBy(d => d)); } catch { }
        foreach (var p in new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "OneDrive", "Music"),
        })
            if (Directory.Exists(p) && !opts.Contains(p, StringComparer.OrdinalIgnoreCase)) opts.Add(p);
        var cur = _engine.Config.MusicFolder is { Length: > 0 } c ? c : music;
        if (!opts.Contains(cur, StringComparer.OrdinalIgnoreCase)) opts.Add(cur);
        string Label(string p) => p.Equals(music, StringComparison.OrdinalIgnoreCase) ? "Music" : p.StartsWith(music, StringComparison.OrdinalIgnoreCase) ? "Music, " + Path.GetFileName(p) : Path.GetFileName(p.TrimEnd('\\'));
        int idx = Math.Max(0, opts.FindIndex(o => o.Equals(cur, StringComparison.OrdinalIgnoreCase)));
        return Pick("Music folder", opts.Select(Label).ToArray(), idx, i => { _engine.Config.MusicFolder = opts[i]; _engine.Config.Save(); SC2Switcher.Shell.Hub.Music.Rescan(); }, "Where the music player in the controller menu finds songs");
    }

    /// <summary>Which parts of Windows game mode turns off. Everything listed comes back when you leave game mode.</summary>
    Page WindowsPartsPage() => new()
    {
        Title = "Windows in game mode", Live = true,
        Build = () =>
        {
            var c = _engine.Config;
            var list = new List<Item>
            {
                Toggle("Turn Windows parts off in game mode", () => c.WindowsPartsOff, on => WindowsParts.SetAll(c, on),
                    "Frees memory for games. Everything comes back when you leave game mode", async: true),
            };
            foreach (var g in WindowsParts.All.GroupBy(p => p.Group))
            {
                list.Add(Header(g.Key));
                foreach (var p in g)
                    list.Add(new Item { Title = p.Name, Sub = p.Why, Get = () => WindowsParts.Chosen(c, p), Set = on => WindowsParts.Set(c, p, on), Async = true, Value = () => WindowsParts.State(p) });
            }
            list.Add(Header("Always left on"));
            list.Add(Info("Games, anti-cheat, Xbox and Store services", "On"));
            list.Add(Info("Sound, network, Bluetooth and controllers", "On"));
            list.Add(Info("Security, updates and drivers", "On"));
            return list;
        },
    };
}
