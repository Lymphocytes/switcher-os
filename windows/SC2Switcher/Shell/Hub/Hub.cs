using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using SC2Switcher.UI;

namespace SC2Switcher.Shell.Hub;

/// <summary>
/// What's going on in the background, gathered in one place for the controller menu sections and the Home banner:
/// Windows notifications, what's playing, the built-in music player, wireless devices, weather, news and facts,
/// and downloads. Everything refreshes on its own timers off the UI thread; Changed fires (on the UI thread) when something moved.
/// </summary>
internal static class Hub
{
    public static event Action? Changed;
    static SynchronizationContext? _ui;
    static System.Threading.Timer? _fast, _slow;
    static Engine? _engine;
    public static Engine? Engine => _engine;
    /// <summary>For drawing pictures: knows the engine, starts nothing.</summary>
    public static void ForPictures(Engine e) => _engine = e;

    public static void Start(Engine engine)
    {
        if (_ui != null) return;
        _engine = engine;
        _ui = SynchronizationContext.Current;
        Music.Init(engine.Config);
        // each timer skips a tick if the last one is still running (a slow network or a stuck media app can't pile them up)
        _fast = new System.Threading.Timer(_ => Once(ref _fastBusy, () => { if (Quiet.On) return; Safe(Media.Poll); Safe(Downloads.Poll); }), null, 500, 1000);
        _slow = new System.Threading.Timer(_ => Once(ref _slowBusy, () => { if (Quiet.On) return; Safe(LauncherNews.Poll); Safe(Notifs.Poll); Safe(Devices.Poll); Safe(Phone.Poll); Safe(Weather.Poll); Safe(Ticker.Poll); }), null, 1500, 20000);
        Quiet.Woke += () => { _fast?.Change(0, 1000); _slow?.Change(300, 20000); };
    }

    static int _fastBusy, _slowBusy;
    static void Once(ref int busy, Action a)
    {
        if (Interlocked.Exchange(ref busy, 1) == 1) return;
        try { a(); } finally { Volatile.Write(ref busy, 0); }
    }

    static void Safe(Action a) { try { a(); } catch (Exception e) { Program.Trace("hub: " + e.Message); } }

    public static void Raise()
    {
        if (_ui == null) { Changed?.Invoke(); return; }
        _ui.Post(_ => { try { Changed?.Invoke(); } catch { } }, null);
    }

    /// <summary>A short message at the top of the screen, from any thread.</summary>
    public static void Say(string text) => _ui?.Post(_ => { try { Osd.Show(text); } catch { } }, null);

    public static readonly HttpClient Http = new(new HttpClientHandler { AutomaticDecompression = System.Net.DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(12) };
    static Hub() { Http.DefaultRequestHeaders.UserAgent.ParseAdd("SwitcherOS/1.0"); }

    public static string Ago(DateTime t)
    {
        var d = DateTime.Now - t;
        if (d.TotalMinutes < 1) return "now";
        if (d.TotalMinutes < 60) return $"{(int)d.TotalMinutes}m";
        if (d.TotalHours < 24) return $"{(int)d.TotalHours}h";
        return $"{(int)d.TotalDays}d";
    }
}

// ====================================================================== notifications

internal sealed record Notif(long Id, string App, string AppId, string Title, string Body, DateTime At)
{
    /// <summary>The link the notification opens when clicked, when it's a plain link (otherwise its app opens).</summary>
    public string? Launch { get; init; }
    /// <summary>Its buttons that are plain links, which we can press for you.</summary>
    public List<(string Label, string Uri)> Actions { get; init; } = new();
    public string Tag { get; init; } = "";
    public string Group { get; init; } = "";
}

/// <summary>Windows notifications, read from Windows' own notification list (a copy of it, read-only).</summary>
internal static class Notifs
{
    public static List<Notif> All = new();
    static readonly HashSet<long> _dismissed = Load();
    static string DismissFile => Path.Combine(Config.Dir, "notifications-dismissed.json");
    static DateTime _lastWrite;

    public static IEnumerable<Notif> Visible => LauncherNews.List.Count == 0 ? All.Where(n => !_dismissed.Contains(n.Id)) : All.Where(n => !_dismissed.Contains(n.Id)).Concat(LauncherNews.List).OrderByDescending(n => n.At);
    public static int Count => Visible.Count();
    /// <summary>Unread in the last day: what the Home banner shows first.</summary>
    public static List<Notif> Recent => Visible.Where(n => DateTime.Now - n.At < TimeSpan.FromHours(24)).ToList();

    static string Db => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Notifications", "wpndatabase.db");

    public static void Poll()
    {
        var db = Db;
        if (!File.Exists(db)) return;
        var wt = new[] { db, db + "-wal" }.Where(File.Exists).Max(File.GetLastWriteTimeUtc);
        if (wt == _lastWrite && All.Count > 0) return;
        _lastWrite = wt;
        var rows = Sqlite.Query(db, "SELECT n.Id, h.PrimaryId, n.Payload, n.ArrivalTime, n.Tag, n.[Group] FROM Notification n JOIN NotificationHandler h ON n.HandlerId = h.RecordId WHERE n.Type = 'toast' ORDER BY n.ArrivalTime DESC LIMIT 60", "wpn");
        if (rows.Count == 0) // older layouts without Tag/Group
            rows = Sqlite.Query(db, "SELECT n.Id, h.PrimaryId, n.Payload, n.ArrivalTime FROM Notification n JOIN NotificationHandler h ON n.HandlerId = h.RecordId WHERE n.Type = 'toast' ORDER BY n.ArrivalTime DESC LIMIT 60", "wpn");
        var list = new List<Notif>();
        foreach (var r in rows)
        {
            try
            {
                var xml = Sqlite.Text(r[2]);
                var x = XDocument.Parse(xml);
                var texts = x.Descendants("text").Select(t => t.Value.Trim()).Where(t => t.Length > 0).ToList();
                if (texts.Count == 0) continue;
                var appId = Sqlite.Text(r[1]);
                var app = AppName(appId);
                string title = texts[0], body = string.Join(" · ", texts.Skip(1));
                if (body.Length == 0) { body = title; title = app; }
                long ft = Sqlite.Num(r[3]);
                var at = ft > 0 ? DateTime.FromFileTimeUtc(ft).ToLocalTime() : DateTime.Now;
                var toast = x.Root;
                string? launch = toast?.Attribute("activationType")?.Value == "protocol" ? toast.Attribute("launch")?.Value : null;
                var acts = x.Descendants("action")
                    .Where(a => a.Attribute("activationType")?.Value == "protocol" && a.Attribute("arguments")?.Value is { Length: > 0 } && a.Attribute("content")?.Value is { Length: > 0 })
                    .Select(a => (a.Attribute("content")!.Value, a.Attribute("arguments")!.Value)).Take(3).ToList();
                list.Add(new Notif(Sqlite.Num(r[0]), app, appId, title, body, at)
                {
                    Launch = launch, Actions = acts,
                    Tag = r.Length > 4 ? Sqlite.Text(r[4]) : "", Group = r.Length > 5 ? Sqlite.Text(r[5]) : "",
                });
            }
            catch { }
        }
        All = list;
        Hub.Raise();
    }

    public static string AppName(string id)
    {
        var known = new (string Key, string Name)[]
        {
            ("Claude", "Claude"), ("YourPhone", "Phone Link"), ("Steam", "Steam"), ("EpicGames", "Epic Games"), ("GalaxyClient", "GOG Galaxy"), ("GOG.com", "GOG Galaxy"), ("EADesktop", "EA app"), ("Electronic Arts", "EA app"),
            ("Ubisoft", "Ubisoft Connect"), ("Battle.net", "Battle.net"), ("Blizzard", "Battle.net"), ("Riot", "Riot Games"), ("Rockstar", "Rockstar Games"), ("Amazon Games", "Amazon Games"), ("itch.io", "itch.io"), ("GamingApp", "Xbox"), ("Discord", "Discord"),
            ("Windows.Defender", "Windows Security"), ("SecHealth", "Windows Security"), ("WindowsUpdate", "Windows Update"),
            ("Explorer", "File Explorer"), ("Brave", "Brave"), ("Chrome", "Chrome"), ("Edge", "Edge"), ("Xbox", "Xbox"), ("Spotify", "Spotify"),
            ("AMD", "AMD Software"), ("Radeon", "AMD Software"), ("SwitcherBrowser", "Switcher Browser"), ("Outlook", "Outlook"), ("Teams", "Teams"),
        };
        foreach (var (k, n) in known) if (id.Contains(k, StringComparison.OrdinalIgnoreCase)) return n;
        var s = id;
        int bang = s.IndexOf('!'); if (bang > 0) s = s[(bang + 1)..];
        s = s.Split('.', '_').LastOrDefault(p => p.Length > 2 && !p.All(char.IsDigit)) ?? s;
        return s.Length > 0 ? char.ToUpper(s[0]) + s[1..] : "Windows";
    }

    public static void Dismiss(Notif n) { if (LauncherNews.Remove(n)) { Hub.Raise(); return; } _dismissed.Add(n.Id); Save(); RemoveFromWindows(n); Hub.Raise(); }

    /// <summary>Also takes it out of Windows' notification centre when Windows allows that (it may refuse for other apps).</summary>
    static void RemoveFromWindows(Notif n)
    {
        if (n.Tag.Length == 0) return;
        try { Windows.UI.Notifications.ToastNotificationManager.History.Remove(n.Tag, n.Group, n.AppId); Program.Trace("notif: removed in Windows " + n.App); }
        catch (Exception e) { Program.Trace("notif: Windows kept it (" + e.GetType().Name + ")"); }
    }

    /// <summary>Does what clicking the notification does: its link, or else opens its app.</summary>
    public static void Open(Notif n)
    {
        if (LauncherNews.Open(n)) return;
        if (n.Launch is { Length: > 0 } u && Uri.TryCreate(u, UriKind.Absolute, out var uri) && uri.Scheme is not ("file" or "javascript")) { ShellMode.Launch(u); return; }
        if (n.AppId.Length > 0) ShellMode.LaunchApp(n.AppId);
    }

    public static void Press(Notif n, string uri)
    {
        if (Uri.TryCreate(uri, UriKind.Absolute, out var u) && u.Scheme is not ("file" or "javascript")) ShellMode.Launch(uri);
    }
    public static void ClearAll() { LauncherNews.Clear(); foreach (var n in All) _dismissed.Add(n.Id); Save(); Hub.Raise(); }

    static HashSet<long> Load()
    {
        try { return JsonSerializer.Deserialize<HashSet<long>>(File.ReadAllText(Path.Combine(Config.Dir, "notifications-dismissed.json"))) ?? new(); } catch { return new(); }
    }
    static void Save()
    {
        try { var keep = _dismissed.Where(id => All.Any(n => n.Id == id)).ToHashSet(); File.WriteAllText(DismissFile, JsonSerializer.Serialize(keep)); } catch { }
    }
}

// ====================================================================== news from the game launchers

/// <summary>Notifications about your games, the same for every launcher: ready to play, updated, or waiting for an update.</summary>
internal static class LauncherNews
{
    public sealed class Item { public long Id { get; set; } public string From { get; set; } = ""; public string Key { get; set; } = ""; public string Title { get; set; } = ""; public string Text { get; set; } = ""; public DateTime At { get; set; } }
    public sealed class Book { public Dictionary<string, LauncherFiles.Seen> Seen { get; set; } = new(); public List<string> Known { get; set; } = new(); public List<Item> Items { get; set; } = new(); }

    static Book? _b; static readonly object _lock = new();
    static volatile List<Notif> _list = new();
    public static List<Notif> List => _list;
    static string File_ => Path.Combine(Config.Dir, "launcher-news.json");

    public static void Poll()
    {
        lock (_lock)
        {
            if (_b == null) { try { _b = JsonSerializer.Deserialize<Book>(File.ReadAllText(File_)); } catch { } _b ??= new Book(); Show(); }
            var before = JsonSerializer.Serialize(_b);
            foreach (var l in Launchers.All)
            {
                if (Hub.Engine is { } e && !Launchers.On(l, e.Config)) continue;
                var games = Launchers.Games(l, 20000);
                bool first = !_b.Known.Contains(l.Id);
                if (first && games.Count == 0) continue;
                if (first) _b.Known.Add(l.Id); // what's already there isn't news
                var said = new List<(Game G, string Text)>();
                foreach (var g in games)
                    if (LauncherFiles.News(_b.Seen, l.Id + "|" + g.Key, g.Name, g.Version, g.InstallDir, SteamScreen.Ready(g), (g.StateFlags & 2) != 0 && !SteamScreen.Coming(g), first) is { } t) said.Add((g, t));
                // forget games that were uninstalled (not ones on a drive that's unplugged), so installing one again is news
                foreach (var (k, s) in _b.Seen.Where(x => x.Key.StartsWith(l.Id + "|")).ToList())
                    if (!games.Any(g => l.Id + "|" + g.Key == k) && s.Folder is { Length: > 2 } d && Directory.Exists(Path.GetPathRoot(d)) && !Directory.Exists(d)) _b.Seen.Remove(k);
                foreach (var grp in said.GroupBy(x => x.Text))
                {
                    var all = grp.ToList();
                    if (all.Count <= 3) foreach (var (g, t) in all) Add(l, g.Key, g.Name, t);
                    else Add(l, "", $"{all.Count} games", grp.Key switch { "Ready to play" => "Ready to play", "Updated to the newest version" => "Updated to the newest versions", _ => "Need an update before you can play" });
                }
            }
            _b.Items.RemoveAll(i => DateTime.Now - i.At > TimeSpan.FromDays(7));
            if (_b.Items.Count > 30) _b.Items.RemoveRange(0, _b.Items.Count - 30);
            if (JsonSerializer.Serialize(_b) == before) return;
            Save(); Show();
        }
        Hub.Raise();
    }

    static void Add(Launcher l, string key, string title, string text)
    {
        _b!.Items.RemoveAll(i => i.From == l.Id && i.Key == key && key.Length > 0); // one line per game, the newest
        _b.Items.Add(new Item { Id = -DateTime.Now.Ticks - _b.Items.Count, From = l.Id, Key = key, Title = title, Text = text, At = DateTime.Now });
        Program.Trace($"news: {l.Id} {title}: {text}");
    }

    static void Save() { try { File.WriteAllText(File_, JsonSerializer.Serialize(_b)); } catch { } }
    static void Show() => _list = _b!.Items.Select(i => new Notif(i.Id, Launchers.Find(i.From)?.Name ?? i.From, "launcher:" + i.From, i.Title, i.Text, i.At) { Group = i.Key }).ToList();

    public static bool Remove(Notif n)
    {
        if (!n.AppId.StartsWith("launcher:")) return false;
        lock (_lock) { if (_b != null) { _b.Items.RemoveAll(i => i.Id == n.Id); Save(); Show(); } }
        return true;
    }
    public static void Clear() { lock (_lock) { if (_b == null || _b.Items.Count == 0) return; _b.Items.Clear(); Save(); Show(); } }

    /// <summary>Opens the game's page, or its launcher's library.</summary>
    public static bool Open(Notif n)
    {
        if (!n.AppId.StartsWith("launcher:") || Launchers.Find(n.AppId[9..]) is not { } l) return false;
        var g = n.Group.Length > 0 ? Launchers.Games(l, 60000).FirstOrDefault(x => x.Key == n.Group) : null;
        if (g != null) Launchers.Panel(l.Id)?.OpenGame(g); else Launchers.Panel(l.Id)?.OpenTab("Library");
        return true;
    }

    /// <summary>For drawing pictures: shows this list without reading or saving anything.</summary>
    public static void ForPictures(IEnumerable<Notif> l) => _list = l.ToList();
}

// ====================================================================== what's playing (any app) + volume

internal static class Media
{
    public sealed record Now(string Title, string Artist, string App, bool Playing, TimeSpan Pos, TimeSpan Len, bool Ours);
    public static Now? Current;
    public static byte[]? Art;
    static string? _artKey;
    static Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager? _mgr;

    public static void Poll()
    {
        Now? n = null;
        if (Music.Active)
        {
            n = new Now(Music.Title, Music.Artist, "Music", Music.Playing, Music.Position, Music.Length, true);
            if (_artKey != "music:" + Music.Path) { _artKey = "music:" + Music.Path; Art = Music.Art; }
        }
        else
        {
            try
            {
                _mgr ??= Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask().GetAwaiter().GetResult();
                var s = _mgr.GetCurrentSession();
                if (s != null)
                {
                    var p = s.TryGetMediaPropertiesAsync().AsTask().GetAwaiter().GetResult();
                    var info = s.GetPlaybackInfo();
                    var tl = s.GetTimelineProperties();
                    bool playing = info.PlaybackStatus == Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                    var pos = tl.Position;
                    if (playing && tl.LastUpdatedTime.Year > 2000) pos += DateTimeOffset.Now - tl.LastUpdatedTime;
                    if (pos > tl.EndTime && tl.EndTime > TimeSpan.Zero) pos = tl.EndTime;
                    if (!string.IsNullOrWhiteSpace(p.Title))
                        n = new Now(p.Title, p.Artist ?? "", Notifs.AppName(s.SourceAppUserModelId ?? ""), playing, pos, tl.EndTime - tl.StartTime, false);
                    var key = s.SourceAppUserModelId + "|" + p.Title;
                    if (key != _artKey)
                    {
                        _artKey = key; Art = null;
                        if (p.Thumbnail != null)
                        {
                            using var st = p.Thumbnail.OpenReadAsync().AsTask().GetAwaiter().GetResult().AsStreamForRead();
                            using var ms = new MemoryStream(); st.CopyTo(ms); Art = ms.ToArray();
                        }
                    }
                }
            }
            catch { }
        }
        bool changed = n != Current && (n == null || Current == null || n.Title != Current.Title || n.Playing != Current.Playing || (n.Pos - Current.Pos).Duration() > TimeSpan.FromSeconds(0.9));
        Current = n;
        if (changed) Hub.Raise();
    }

    static Windows.Media.Control.GlobalSystemMediaTransportControlsSession? Session() { try { return _mgr?.GetCurrentSession(); } catch { return null; } }

    public static void PlayPause() { if (Music.Active) Music.PlayPause(); else _ = Session()?.TryTogglePlayPauseAsync(); Later(); }
    public static void Next() { if (Music.Active) Music.Next(); else _ = Session()?.TrySkipNextAsync(); Later(); }
    public static void Prev() { if (Music.Active) Music.Prev(); else _ = Session()?.TrySkipPreviousAsync(); Later(); }
    static void Later() => Task.Delay(250).ContinueWith(_ => { try { Poll(); } catch { } });
}

// ====================================================================== built-in music player

internal static class Music
{
    static Windows.Media.Playback.MediaPlayer? _p;
    static List<string> _files = new();
    static readonly SongOrder _order = new();
    static readonly object _lock = new();
    static long _readAt = -1_000_000; static bool _reading, _on; static int _bad;
    static Config? _cfg;
    public static string Title = "", Artist = "", Path = "";
    public static byte[]? Art;
    public static bool Active => _on && _p != null;
    public static bool Playing => _p?.PlaybackSession.PlaybackState == Windows.Media.Playback.MediaPlaybackState.Playing;
    public static TimeSpan Position => _p?.PlaybackSession.Position ?? TimeSpan.Zero;
    public static TimeSpan Length => _p?.PlaybackSession.NaturalDuration ?? TimeSpan.Zero;
    public static bool Shuffle => _cfg?.MusicShuffle ?? true;
    static readonly string[] Ext = { ".mp3", ".m4a", ".aac", ".flac", ".wav", ".wma", ".alac", ".opus", ".ogg" };

    public static void Init(Config c) => _cfg = c;

    public static string Folder => _cfg?.MusicFolder is { Length: > 0 } f ? f : Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);

    /// <summary>How many songs there were when the folder was last read. It's read again in the background, so new songs turn up.</summary>
    public static int TrackCount { get { Look(); return _files.Count; } }
    /// <summary>The folder is being read for the first time, which can take a while when it's a big one.</summary>
    public static bool Looking => _reading && _files.Count == 0;

    static void Look()
    {
        lock (_lock) { if (_reading || Environment.TickCount64 - _readAt < 30_000) return; _reading = true; }
        Task.Run(() =>
        {
            int had = _files.Count;
            try { Read(); } finally { _reading = false; }
            if (_files.Count != had || had == 0) Hub.Raise();
        });
    }

    /// <summary>Reads the folder now. Slow for a big one: not on the screen's thread.</summary>
    public static int Read()
    {
        var folder = Folder; List<string> l;
        try
        {
            l = Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 6 })
                .Where(f => Ext.Contains(System.IO.Path.GetExtension(f).ToLowerInvariant())).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch { l = new(); }
        lock (_lock) if (folder == Folder) { _files = l; _readAt = Environment.TickCount64; }
        return l.Count;
    }

    /// <summary>Another folder was picked.</summary>
    public static void Rescan() { Stop(); lock (_lock) { _files = new(); _readAt = -1_000_000; } Look(); Hub.Raise(); }

    public static void Start() => Task.Run(() =>
    {
        if (_files.Count == 0) Read();
        lock (_lock) { _order.Clear(); _bad = 0; Play(_order.First(_files, Shuffle, Random.Shared)); }
    });

    static void Play(string? song)
    {
        if (song == null) return;
        Path = song; _on = true;
        Title = System.IO.Path.GetFileNameWithoutExtension(Path); Artist = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(Path)) ?? ""; Art = null;
        if (_p == null)
        {
            _p = new Windows.Media.Playback.MediaPlayer { AudioCategory = Windows.Media.Playback.MediaPlayerAudioCategory.Media };
            _p.MediaEnded += (_, _) => Next();
            _p.MediaOpened += (_, _) => _bad = 0;
            _p.MediaFailed += (_, _) => Failed(Path);
        }
        var path = Path;
        Task.Run(async () =>
        {
            try
            {
                var file = await Windows.Storage.StorageFile.GetFileFromPathAsync(path);
                var item = new Windows.Media.Playback.MediaPlaybackItem(Windows.Media.Core.MediaSource.CreateFromStorageFile(file));
                try
                {
                    var mp = await file.Properties.GetMusicPropertiesAsync();
                    if (!string.IsNullOrWhiteSpace(mp.Title)) Title = mp.Title;
                    if (!string.IsNullOrWhiteSpace(mp.Artist)) Artist = mp.Artist;
                    var dp = item.GetDisplayProperties();
                    dp.Type = Windows.Media.MediaPlaybackType.Music;
                    dp.MusicProperties.Title = Title; dp.MusicProperties.Artist = Artist;
                    item.ApplyDisplayProperties(dp);
                    using var th = await file.GetThumbnailAsync(Windows.Storage.FileProperties.ThumbnailMode.MusicView, 300);
                    if (th != null && th.Type == Windows.Storage.FileProperties.ThumbnailType.Image)
                    {
                        using var st = th.AsStreamForRead(); using var ms = new MemoryStream(); st.CopyTo(ms); Art = ms.ToArray();
                    }
                }
                catch { }
                if (path != Path) return;
                _p!.Source = item;
                _p.Play();
                Hub.Raise();
            }
            catch (Exception e) { Program.Trace("music: " + e.Message); Failed(path); }
        });
    }

    /// <summary>A song that can't be played is skipped. When it's one after the other, the player stops and says so.</summary>
    static void Failed(string song)
    {
        if (!_on || song != Path) return;
        if (++_bad >= Math.Min(SongOrder.GiveUp, Math.Max(1, _files.Count))) { Task.Run(Stop); Hub.Say("These songs can't be played on this PC"); return; }
        Task.Delay(400).ContinueWith(_ => { if (song == Path) Next(); });
    }

    public static void PlayPause()
    {
        if (!Active) { Start(); return; }
        if (Playing) _p!.Pause(); else _p!.Play();
        Hub.Raise();
    }
    public static void Next() { lock (_lock) if (Active) Play(_order.Next(_files, Shuffle, Random.Shared)); }
    public static void Prev() { lock (_lock) { if (!Active) return; if (Position.TotalSeconds > 4) _p!.PlaybackSession.Position = TimeSpan.Zero; else Play(_order.Previous(_files, Shuffle)); } }
    public static void Stop() { lock (_lock) { _on = false; try { _p?.Pause(); _p?.Dispose(); } catch { } _p = null; } Hub.Raise(); }
}

// ====================================================================== wireless devices

internal static class Devices
{
    public sealed record Dev(string Name, string Kind, bool Connected, string Detail, string Glyph);
    public static List<Dev> List = new();
    public static bool? BluetoothOn;
    public static int ConnectedCount => List.Count(d => d.Connected);
    static List<string> _all = new(); static long _allAt = -1_000_000;

    /// <summary>fresh: also ask Windows for every device in the PC again (slow; otherwise that list may be 3 minutes old).</summary>
    public static void Poll() => Poll(false);
    public static void Poll(bool fresh)
    {
        var list = new List<Dev>();
        // Bluetooth first
        try
        {
            var radios = Windows.Devices.Radios.Radio.GetRadiosAsync().AsTask().GetAwaiter().GetResult();
            var bt = radios.FirstOrDefault(r => r.Kind == Windows.Devices.Radios.RadioKind.Bluetooth);
            BluetoothOn = bt == null ? null : bt.State == Windows.Devices.Radios.RadioState.On;
        }
        catch { BluetoothOn = null; }
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var sel in new[]
        {
            Windows.Devices.Bluetooth.BluetoothDevice.GetDeviceSelectorFromPairingState(true),
            Windows.Devices.Bluetooth.BluetoothLEDevice.GetDeviceSelectorFromPairingState(true),
        })
        {
            try
            {
                var found = Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(sel, new[] { "System.Devices.Aep.IsConnected" }).AsTask().GetAwaiter().GetResult();
                foreach (var d in found)
                {
                    if (string.IsNullOrWhiteSpace(d.Name) || !seen.Add(d.Name)) continue;
                    bool on = d.Properties.TryGetValue("System.Devices.Aep.IsConnected", out var v) && v is bool b && b;
                    list.Add(new Dev(d.Name, "Bluetooth", on, on ? "Connected" : "Paired", Glyph(d.Name)));
                }
            }
            catch { }
        }
        list = list.OrderByDescending(d => d.Connected).ThenBy(d => d.Name).ToList();

        // the controller itself
        if (Hub.Engine is { } e)
            list.Insert(0, new Dev("Steam Controller", "Controller", e.Connected,
                e.Connected ? (e.ConnectionText.Length > 0 ? e.ConnectionText : "Connected") + (e.Battery >= 0 ? $" · {e.Battery}%" + (e.Charging ? " charging" : "") : "") : "Not connected", "\uE7FC"));

        // Wi-Fi
        try
        {
            if (SC2Switcher.Shell.Settings.NetApi.HasWifi)
            {
                var (ssid, sig) = SC2Switcher.Shell.Settings.NetApi.Connected();
                list.Add(new Dev(ssid ?? "Wi-Fi", "Wi-Fi", ssid != null, ssid != null ? $"Connected · {sig}% signal" : "Not connected", "\uE701"));
            }
        }
        catch { }

        // wireless receivers (2.4 GHz dongles, remotes, headsets)
        try
        {
            if (fresh || Environment.TickCount64 - _allAt > 180_000)
            {
                _all = Windows.Devices.Enumeration.DeviceInformation.FindAllAsync("System.Devices.Present:=System.StructuredQueryType.Boolean#True", null, Windows.Devices.Enumeration.DeviceInformationKind.Device).AsTask().GetAwaiter().GetResult().Select(d => d.Name ?? "").Distinct().ToList();
                _allAt = Environment.TickCount64;
            }
            foreach (var n in _all)
            {
                if (!Regex.IsMatch(n, @"wireless|receiver|dongle|2\.4\s?g|unifying|lightspeed|remote", RegexOptions.IgnoreCase)) continue;
                if (Regex.IsMatch(n, @"bluetooth|wi-?fi|wlan|802\.11|radio|enumerator|ndis|miniport|wan |microsoft wi|desktop|redirector|\bbus\b|^(microphone|speakers?|headphones?|headset|line|digital audio)\s*\(", RegexOptions.IgnoreCase)) continue;
                if (!seen.Add(n)) continue;
                list.Add(new Dev(n, "Receiver", true, "Wireless receiver · plugged in", "\uE88E"));
            }
        }
        catch { }

        List = list;
        Hub.Raise();
    }

    static string Glyph(string n)
    {
        n = n.ToLowerInvariant();
        if (Regex.IsMatch(n, "bud|pod|head|ear|airpod|wh-|wf-|jbl|beats|speaker|soundbar|audio")) return "\uE7F6";
        if (Regex.IsMatch(n, "controller|gamepad|xbox|dualsense|dualshock|joy-con|pro con")) return "\uE7FC";
        if (Regex.IsMatch(n, "keyboard|keys")) return "\uE765";
        if (Regex.IsMatch(n, "mouse|mx ")) return "\uE962";
        if (Regex.IsMatch(n, "phone|galaxy|pixel|iphone|s2\\d")) return "\uE8EA";
        if (Regex.IsMatch(n, "watch|band")) return "\uE916";
        if (Regex.IsMatch(n, "tv|remote")) return "\uE7F4";
        return "\uE702";
    }

    public static void SetBluetooth(bool on)
    {
        Task.Run(async () =>
        {
            try
            {
                var radios = await Windows.Devices.Radios.Radio.GetRadiosAsync();
                var bt = radios.FirstOrDefault(r => r.Kind == Windows.Devices.Radios.RadioKind.Bluetooth);
                if (bt != null) await bt.SetStateAsync(on ? Windows.Devices.Radios.RadioState.On : Windows.Devices.Radios.RadioState.Off);
            }
            catch { }
            await Task.Delay(800);
            Poll();
            QuickSettings.Refresh();
        });
    }
}

// ====================================================================== weather

internal static class Weather
{
    public static int? Temp;
    public static string Conditions = "";
    public static string Glyph = "";
    public static string Place = "";
    static DateTime _next = DateTime.MinValue; static int _missed;
    static (double Lat, double Lon)? _loc;

    public static void Poll()
    {
        if (DateTime.Now < _next) return;
        var cfg = Hub.Engine?.Config;
        if (cfg != null && !cfg.HomeWeather) return;
        _next = DateTime.Now.AddMinutes(Math.Min(15, 1 << Math.Min(_missed, 4))); // no answer: again in a minute, then less and less often
        _missed++;
        try
        {
            _loc ??= Locate(cfg);
            if (_loc == null) return;
            bool f = cfg?.WeatherFahrenheit ?? true;
            var url = FormattableString.Invariant($"https://api.open-meteo.com/v1/forecast?latitude={_loc.Value.Lat:0.00}&longitude={_loc.Value.Lon:0.00}&current=temperature_2m,weather_code,is_day&temperature_unit={(f ? "fahrenheit" : "celsius")}");
            using var doc = JsonDocument.Parse(Hub.Http.GetStringAsync(url).GetAwaiter().GetResult());
            var cur = doc.RootElement.GetProperty("current");
            Temp = (int)Math.Round(cur.GetProperty("temperature_2m").GetDouble());
            int code = cur.GetProperty("weather_code").GetInt32();
            bool day = cur.GetProperty("is_day").GetInt32() == 1;
            (Conditions, Glyph) = Describe(code, day);
            _next = DateTime.Now.AddMinutes(15); _missed = 0;
            Hub.Raise();
        }
        catch (Exception e) { Program.Trace("weather: " + e.Message); }
    }

    /// <summary>
    /// Windows already lets this program read the location (the user said yes at some point). Read from Windows' own record,
    /// because asking Windows directly is what makes its question pop up, and a controller can't answer that.
    /// </summary>
    public static bool UsesLocation(Config? cfg) => cfg?.WeatherUseLocation ?? LocationAlreadyAllowed();

    static bool LocationAlreadyAllowed()
    {
        try
        {
            const string store = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location";
            using var all = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(store);
            if (all?.GetValue("Value") as string != "Allow") return false;
            using var desktop = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(store + @"\NonPackaged");
            if (desktop?.GetValue("Value") as string != "Allow") return false;
            using var mine = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(store + @"\NonPackaged\" + Environment.ProcessPath!.Replace('\\', '#'));
            // Its own entry is only there once this program has read the location before; newer Windows also notes the answer in it.
            return mine != null && mine.GetValue("Value") as string != "Deny";
        }
        catch { return false; }
    }

    /// <summary>The place typed in Settings; else Windows' location, but only when the user chose that or Windows already allows it.
    /// Never asks by itself: on a fresh PC there is simply no weather until a place is set.</summary>
    static (double, double)? Locate(Config? cfg)
    {
        if (cfg?.WeatherPlace is { Length: > 0 } place)
        {
            try
            {
                using var doc = JsonDocument.Parse(Hub.Http.GetStringAsync("https://geocoding-api.open-meteo.com/v1/search?count=1&name=" + Uri.EscapeDataString(place)).GetAwaiter().GetResult());
                var r = doc.RootElement.GetProperty("results")[0];
                Place = r.GetProperty("name").GetString() ?? place;
                return (r.GetProperty("latitude").GetDouble(), r.GetProperty("longitude").GetDouble());
            }
            catch { }
        }
        if (!UsesLocation(cfg)) return null;
        try
        {
            var access = Windows.Devices.Geolocation.Geolocator.RequestAccessAsync().AsTask().GetAwaiter().GetResult();
            if (access != Windows.Devices.Geolocation.GeolocationAccessStatus.Allowed) { Program.Trace("weather: location " + access); return null; }
            var g = new Windows.Devices.Geolocation.Geolocator { DesiredAccuracy = Windows.Devices.Geolocation.PositionAccuracy.Default };
            var pos = g.GetGeopositionAsync(TimeSpan.FromMinutes(30), TimeSpan.FromSeconds(10)).AsTask().GetAwaiter().GetResult();
            return (pos.Coordinate.Point.Position.Latitude, pos.Coordinate.Point.Position.Longitude);
        }
        catch (Exception e) { Program.Trace("weather: location " + e.Message); return null; }
    }

    public static void Relocate() { _loc = null; _next = DateTime.MinValue; _missed = 0; Temp = null; Task.Run(Poll); }

    static (string, string) Describe(int c, bool day) => c switch
    {
        0 => (day ? "Sunny" : "Clear", day ? "\uE706" : "\uE708"),
        1 or 2 => ("Partly cloudy", day ? "\uE9D2" : "\uE708"),
        3 => ("Cloudy", "\uE753"),
        45 or 48 => ("Fog", "\uE753"),
        51 or 53 or 55 or 56 or 57 => ("Drizzle", "\uE9C4"),
        61 or 63 or 65 or 66 or 67 or 80 or 81 or 82 => ("Rain", "\uE9C4"),
        71 or 73 or 75 or 77 or 85 or 86 => ("Snow", "\uE9C8"),
        95 or 96 or 99 => ("Thunderstorms", "\uE945"),
        _ => ("", "\uE753"),
    };
}

// ====================================================================== the banner's words: news and facts

internal static class Ticker
{
    public static List<string> News = new();
    static DateTime _newsAt = DateTime.MinValue;
    static readonly string[] Feeds = { "https://feeds.bbci.co.uk/news/world/rss.xml", "https://feeds.npr.org/1001/rss.xml" };

    public static void Poll()
    {
        var cfg = Hub.Engine?.Config;
        if (cfg != null && !cfg.BannerNews) return;
        if (DateTime.Now - _newsAt < TimeSpan.FromMinutes(30)) return;
        _newsAt = DateTime.Now;
        var items = new List<string>();
        foreach (var f in Feeds)
        {
            try
            {
                var x = XDocument.Parse(Hub.Http.GetStringAsync(f).GetAwaiter().GetResult());
                items.AddRange(x.Descendants("item").Take(8).Select(i => (i.Element("title")?.Value ?? "").Trim()).Where(t => t.Length > 0));
            }
            catch { }
        }
        if (items.Count > 0) { News = items; Hub.Raise(); }
    }

    public static readonly string[] Facts =
    {
        "Honey never spoils: pots of it found in ancient Egyptian tombs were still edible.",
        "Octopuses have three hearts, and their blood is blue.",
        "A day on Venus is longer than its year.",
        "Bananas are berries, but strawberries aren't.",
        "The Eiffel Tower grows about 15 cm taller in summer as the iron expands.",
        "There are more possible games of chess than atoms in the observable universe.",
        "Sharks existed before trees did.",
        "A group of flamingos is called a flamboyance.",
        "The first video game Easter egg was hidden in Adventure on the Atari 2600 in 1980.",
        "Your brain uses about 20% of your body's energy while being only 2% of its weight.",
        "Light from the Sun takes about 8 minutes and 20 seconds to reach Earth.",
        "Wombat poop is cube-shaped.",
        "The Game Boy that survived a bombing in the Gulf War still works.",
        "Sea otters hold hands while they sleep so they don't drift apart.",
        "There's enough DNA in your body to stretch to the Sun and back over 300 times.",
        "The shortest war in history lasted about 38 minutes.",
        "A single cloud can weigh over a million pounds.",
        "Pac-Man's ghosts each chase you with a different strategy.",
        "The Moon drifts about 3.8 cm farther from Earth every year.",
        "Hot water can freeze faster than cold water under some conditions: the Mpemba effect.",
        "Cows have best friends and get stressed when they're apart.",
        "The inventor of the Pringles can is buried in one.",
        "A teaspoon of a neutron star would weigh about a billion tons.",
        "Butterflies taste with their feet.",
        "The first webcam watched a coffee pot at Cambridge University.",
        "Saturn would float if you could find a bathtub big enough.",
        "Some turtles can breathe through their rear ends.",
        "Lightning is about five times hotter than the surface of the Sun.",
        "The longest-running video game series by release count is Mario.",
        "Koalas sleep up to 22 hours a day.",
        "An astronaut can grow up to 5 cm taller in space.",
        "The word 'robot' comes from the Czech word for forced labour.",
        "Sloths can hold their breath longer than dolphins.",
        "The Steam platform launched in 2003, mainly to update Counter-Strike.",
        "Every second, the Sun turns about 4 million tons of matter into energy.",
        "Crows can recognise human faces and hold grudges.",
        "The dot over a lowercase i or j is called a tittle.",
        "A blue whale's heart is about the size of a small car.",
        "Earth's oceans hold about 20 million tons of dissolved gold.",
        "The first computer bug was a real moth stuck in a relay in 1947.",
    };
}

// ====================================================================== downloads

internal static class Downloads
{
    public sealed record Dl(string Name, long Done, long Total, string Source);
    public static List<Dl> Active = new();
    static long _lastScan;

    public static void Poll()
    {
        long now = Environment.TickCount64;
        if (now - _lastScan < 4000) return;
        _lastScan = now;
        var list = new List<Dl>();
        try
        {
            // Steam is read often, the others every 20 seconds until one of them is busy.
            foreach (var l in Launchers.All)
                foreach (var g in Launchers.Games(l, l.Id == "Steam" || Active.Any(a => a.Source == l.Id) ? 3000 : 20000))
                    if (SteamScreen.Coming(g) && (l.Id != "Steam" || g.BytesToDownload > 0 && g.BytesDownloaded < g.BytesToDownload)) // not paused, and not only waiting its turn
                        list.Add(new Dl(g.Name, g.BytesDownloaded, g.BytesToDownload, l.Id));
        }
        catch { }
        // Switcher Browser writes what it's downloading
        try
        {
            var f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwitcherBrowser", "downloading.json");
            if (File.Exists(f) && DateTime.Now - File.GetLastWriteTime(f) < TimeSpan.FromSeconds(10))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(f));
                foreach (var d in doc.RootElement.EnumerateArray())
                    list.Add(new Dl(d.GetProperty("name").GetString() ?? "File", d.GetProperty("done").GetInt64(), d.GetProperty("total").GetInt64(), "Browser"));
            }
        }
        catch { }
        bool changed = list.Count != Active.Count || list.Zip(Active).Any(p => p.First.Done != p.Second.Done);
        Active = list;
        if (changed) Hub.Raise();
    }

    public static string Human(long b) => b >= 1L << 30 ? $"{b / (double)(1L << 30):0.0} GB" : $"{b / (double)(1L << 20):0} MB";
}

// ====================================================================== Phone Link

internal static class Phone
{
    public sealed record Msg(string From, string Text, DateTime At);
    public static bool Installed;
    public static bool Linked;
    public static List<Msg> Messages = new();
    public static List<Notif> Alerts = new();
    static string Pkg => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages", "Microsoft.YourPhone_8wekyb3d8bbwe");

    public static void Poll()
    {
        Installed = Directory.Exists(Pkg);
        Alerts = Notifs.Visible.Where(n => n.AppId.Contains("YourPhone", StringComparison.OrdinalIgnoreCase)).Take(20).ToList();
        if (!Installed) { Linked = false; Messages = new(); return; }
        try
        {
            var db = Directory.EnumerateFiles(Path.Combine(Pkg, "LocalCache"), "phone.db", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTime).FirstOrDefault();
            Linked = db != null;
            if (db == null) return;
            var rows = Sqlite.Query(db, "SELECT from_address, body, timestamp FROM message ORDER BY timestamp DESC LIMIT 25", "phone");
            Messages = rows.Select(r =>
            {
                long ts = Sqlite.Num(r[2]);
                var at = ts > 100_000_000_000_000 ? DateTime.FromFileTimeUtc(ts).ToLocalTime() : ts > 1_000_000_000_000 ? DateTimeOffset.FromUnixTimeMilliseconds(ts).LocalDateTime : DateTime.Now;
                return new Msg(Sqlite.Text(r[0]), Sqlite.Text(r[1]), at);
            }).Where(m => m.Text.Length > 0).ToList();
        }
        catch { }
        Hub.Raise();
    }

    public static void Open(string page = "")
    {
        try
        {
            // through the shell's launcher, so it opens as you (not elevated) and comes to the front over Home
            SC2Switcher.Shell.ShellMode.Launch(Installed ? "ms-phone:" + page : "ms-windows-store://pdp/?productid=9NMPJ99VJBWV");
        }
        catch { }
    }
}
