using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using SC2Switcher.UI;

namespace SwitcherBrowser;

internal sealed class Tab
{
    static int _ids;
    public readonly int Id = ++_ids; // for the pages: places in the list change, this doesn't
    public Tab? Opener;              // B goes back to this one when there is nothing else to go back to
    public CoreWebView2Controller C = null!;
    public CoreWebView2 W => C.CoreWebView2;
    public string Title = "New tab", Url = "";
    public Image? Icon;
    public bool Loading, Music, Audio, Overview;
    public int Blocked;
    public double Zoom = Store.Prefs.Zoom;
    public string PageHost = "", NavTarget = "", ScriptHost = "", ScriptId = "", SkipId = "";
    public bool ContentStarted;
}

internal sealed class Download
{
    public string Path = "";
    public long Received, Total;
    public string State = "running";
    public CoreWebView2DownloadOperation? Op;
}

/// <summary>
/// Switcher Browser: a full-screen, controller-first web browser on the Chromium engine built into Windows (WebView2).
/// Tabs, its own start page, bookmarks, history, downloads, ad blocking and music from chat. The controller layer in
/// SC2 Switcher drives it with the same keys as any browser (Ctrl+T, Ctrl+Tab, Alt+Left, Ctrl+L...), and the D-pad
/// jumps between links on the page.
/// </summary>
internal sealed class BrowserForm : Form
{
    readonly string? _startUrl, _shot;
    CoreWebView2Environment? _env;
    readonly List<Tab> _tabs = new();
    int _cur = -1;
    readonly Stack<string> _closed = new();
    public readonly List<Download> Downloads = new();
    readonly TextBox _addr = new();
    bool _editing, _immersive, _fullscreen, _sessionDirty;
    float _s = 1;
    string? _toast; long _toastUntil;
    readonly System.Windows.Forms.Timer _tick = new() { Interval = 120 };
    int _spin;

    Tab? Cur => _cur >= 0 && _cur < _tabs.Count ? _tabs[_cur] : null;
    IEnumerable<Tab> Real => _tabs.Where(t => !t.Overview);
    Tab? _overviewFrom;

    /// <summary>The open tabs, for the tab switcher page.</summary>
    public List<(int Id, string Title, string Url, bool Music, bool Current)> OpenTabs =>
        Real.Select(t => (t.Id, t.Title, t.Url, t.Music, t == (_overviewFrom ?? Cur))).ToList();

    public BrowserForm(string? startUrl, string? shot)
    {
        _startUrl = startUrl; _shot = shot;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        var scr = Screen.PrimaryScreen!.Bounds;
        Bounds = shot == null ? scr : new Rectangle(-scr.Width - 200, 0, scr.Width, scr.Height); // pictures are drawn off screen
        ShowInTaskbar = shot == null;
        Theme.Follow();
        BackColor = Theme.L.Ink;
        DoubleBuffered = true;
        KeyPreview = true;
        Text = "Switcher Browser";
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        _addr.BorderStyle = BorderStyle.None;
        _addr.Visible = false;
        _addr.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Go(_addr.Text); }
            else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; EndEdit(); }
        };
        _addr.LostFocus += (_, _) => { if (_editing) BeginInvoke(EndEdit); };
        Controls.Add(_addr);
        _tick.Tick += (_, _) => Tick();
        Shown += async (_, _) => await Init();
    }

    // ------------------------------------------------------------------ layout

    float TabsH => 82 * _s;
    float AddrH => 82 * _s;
    float BarH => (_immersive || _fullscreen) && !_editing ? 0 : TabsH + AddrH; // while you type an address you can see it
    Rectangle PageRect() => new(0, (int)BarH, ClientSize.Width, ClientSize.Height - (int)BarH);
    RectangleF PillRect => new(252 * _s, TabsH + 6 * _s, ClientSize.Width - 700 * _s, 58 * _s);

    /// <summary>In the corner the bar shrinks less than the window, so you can still read it.</summary>
    float BarScale() => Math.Max(Kit.Unit(ClientSize), Math.Min(Pages.Small * Kit.Unit(Screen.PrimaryScreen!.Bounds.Size), ClientSize.Width / 1150f));

    void Relayout()
    {
        _s = BarScale();
        foreach (var t in _tabs) t.C.Bounds = PageRect();
        var p = PillRect;
        _addr.BackColor = Theme.L.Well; _addr.ForeColor = Theme.L.Text;
        _addr.Font = new Font("Segoe UI", 27 * _s, GraphicsUnit.Pixel);
        _addr.Bounds = new Rectangle((int)(p.X + 72 * _s), (int)(p.Y + (p.Height - _addr.PreferredHeight) / 2), (int)(p.Width - 200 * _s), _addr.PreferredHeight);
        Invalidate();
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); _s = Kit.Unit(ClientSize); if (_env != null) Relayout(); ShowNote(); }
    protected override void OnMove(EventArgs e) { base.OnMove(e); if (_note.Visible) ShowNote(); }
    protected override void OnDpiChanged(DpiChangedEventArgs e) { base.OnDpiChanged(e); Relayout(); }

    // ------------------------------------------------------------------ start

    async Task Init()
    {
        _s = Kit.Unit(ClientSize);
        AdEngine.StartLoading();
        if (_shot == null) Import.FromBraveOnce();
        WarmPageScripts();
        try
        {
            var opts = new CoreWebView2EnvironmentOptions(EngineArgs);
            _env = await CoreWebView2Environment.CreateAsync(null, Store.ProfileDir, opts);
        }
        catch (WebView2RuntimeNotFoundException) { NoEngine(); Close(); return; }
        catch (Exception ex) { Store.Log(ex); MessageBox.Show("The web engine (WebView2) couldn't start: " + ex.Message, "Switcher Browser"); Close(); return; }
        if (IsDisposed) return; // closed again already
        Relayout();
        // Your tabs from last time, then the link it was opened with. The list is copied: opening the first tab already saves it again.
        var urls = _shot != null ? new List<string>() : Store.Prefs.Session.Where(u => u.StartsWith("http")).ToList();
        int show = Store.Prefs.SessionActive;
        if (!string.IsNullOrEmpty(_startUrl)) { urls.Add(Store.ToUrl(_startUrl)); show = urls.Count - 1; }
        if (urls.Count == 0) urls.Add(Pages.Start);
        foreach (var u in urls) await NewTab(u, false, _tabs.Count);
        Select(Math.Clamp(show, 0, _tabs.Count - 1));
        _started = true;
        foreach (var u in _waiting) await NewTab(u);
        _waiting.Clear();
        _tick.Start();
        if (_shot != null) _ = TakeShot();
    }

    /// <summary>The web engine is part of Windows 11, but it can be missing on Windows 10 or a slimmed-down Windows.</summary>
    void NoEngine()
    {
        var a = MessageBox.Show(this, "Switcher Browser needs WebView2, a free part of Windows from Microsoft. It's missing on this PC.\n\n" +
            "Open Microsoft's download page now? Pick the Evergreen Bootstrapper there, install it, then open the browser again.\n\n" +
            "If you have Brave, you can use that instead: in Settings, pick it as Web browser.", "Switcher Browser", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
        if (a == DialogResult.Yes) Shell("https://developer.microsoft.com/microsoft-edge/webview2/");
    }

    bool _reviving; long _revivedAt; int _revives;

    /// <summary>The web engine's own process stopped, and every page with it: start it again and open the same tabs.</summary>
    async void Revive()
    {
        if (_reviving || IsDisposed) return;
        _reviving = true;
        try
        {
            _revives = Environment.TickCount64 - _revivedAt < 60_000 ? _revives + 1 : 0;
            _revivedAt = Environment.TickCount64;
            var keep = Real.Where(t => !t.Music && t.Url.StartsWith("http")).ToList();
            var urls = keep.Select(t => t.Url).ToList();
            int show = Math.Max(0, keep.IndexOf((Cur?.Overview == true ? _overviewFrom : Cur)!));
            Store.Prefs.Session = urls.ToList(); Store.Prefs.SessionActive = show; Store.SavePrefs(); // whatever happens next, they are kept
            foreach (var t in _tabs) { try { t.C.Close(); } catch { } }
            _tabs.Clear(); _cur = -1; _overviewFrom = null; _fullscreen = false; _returnTo = -1;
            EndEdit();
            Invalidate();
            if (_revives >= 3) { MessageBox.Show(this, "The web engine keeps stopping. Restart the PC, then open the browser again. Your tabs are kept.", "Switcher Browser"); Close(); return; }
            _env = await CoreWebView2Environment.CreateAsync(null, Store.ProfileDir, new CoreWebView2EnvironmentOptions(EngineArgs));
            if (IsDisposed) return;
            if (urls.Count == 0) urls.Add(Pages.Start);
            foreach (var u in urls) await NewTab(u, false, _tabs.Count);
            Select(Math.Clamp(show, 0, _tabs.Count - 1));
            Toast("The web engine stopped, so your tabs were opened again");
            _reviving = false; // only now: until the tabs are back, nothing may save the empty list
        }
        catch (Exception ex) { Store.Log(ex); if (!IsDisposed) { MessageBox.Show(this, "The web engine stopped and couldn't start again. Open the browser again. Your tabs are kept.", "Switcher Browser"); Close(); } }
    }
    const string EngineArgs = "--autoplay-policy=no-user-gesture-required";

    public async Task<Tab> NewTab(string? url, bool select = true, int? at = null, bool music = false)
    {
        var c = await _env!.CreateCoreWebView2ControllerAsync(Handle);
        var t = new Tab { C = c, Music = music, Title = music ? "Music" : "New tab" };
        c.DefaultBackgroundColor = Theme.L.Ink;
        c.IsVisible = false;
        c.Bounds = PageRect();
        await Wire(t);
        int idx = at ?? (_cur < 0 ? _tabs.Count : _cur + 1);
        idx = Math.Clamp(idx, 0, _tabs.Count);
        _tabs.Insert(idx, t);
        if (_cur >= idx && !select) _cur++;
        if (!string.IsNullOrEmpty(url)) t.W.Navigate(url);
        if (select) Select(idx);
        _sessionDirty = true;
        Invalidate();
        return t;
    }

    async Task Wire(Tab t)
    {
        var w = t.W;
        var st = w.Settings;
        st.IsStatusBarEnabled = false;
        st.IsZoomControlEnabled = true;
        st.AreBrowserAcceleratorKeysEnabled = true;
        st.IsGeneralAutofillEnabled = true;
        st.IsPasswordAutosaveEnabled = true;
        st.AreDefaultContextMenusEnabled = true;
        await w.AddScriptToExecuteOnDocumentCreatedAsync(Scripts.SpatialNav);
        await w.AddScriptToExecuteOnDocumentCreatedAsync(Scripts.MusicShim);
        await YouTubeSkipper(t);
        if (t.Music && Directory.Exists(Store.Prefs.MusicFolder))
            w.SetVirtualHostNameToFolderMapping("music.switcher", Store.Prefs.MusicFolder, CoreWebView2HostResourceAccessKind.Allow);
        t.C.ZoomFactor = t.Zoom;

        w.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        w.WebResourceRequested += (_, e) =>
        {
            if (!Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var u)) return;
            if (u.Host == Pages.Host)
            {
                if (Pages.Font(u.AbsolutePath) is { } font)
                {
                    var copy = new MemoryStream(); using (font) font.CopyTo(copy); copy.Position = 0;
                    e.Response = _env!.CreateWebResourceResponse(copy, 200, "OK", "Content-Type: font/ttf\r\nCache-Control: max-age=31536000");
                    return;
                }
                if (u.AbsolutePath.StartsWith("/icon/"))
                {
                    // only for our own pages: another site could learn from it where you've been
                    if (t.PageHost != Pages.Host) { e.Response = _env!.CreateWebResourceResponse(null, 404, "Not found", ""); return; }
                    var (data, type) = Pages.SiteIcon(u.AbsolutePath);
                    e.Response = _env!.CreateWebResourceResponse(new MemoryStream(data), 200, "OK", "Content-Type: " + type + "\r\nCache-Control: no-store");
                    return;
                }
                var html = Pages.Render(u.AbsolutePath, this) ?? "<h1>Not found</h1>";
                e.Response = _env!.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(html)), 200, "OK", "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
                return;
            }
            if (!Store.Prefs.AdBlock || u.Scheme is not ("http" or "https" or "ws" or "wss")) return;
            bool block;
            var eng = AdEngine.Current;
            if (eng != null)
            {
                var ctx = e.ResourceContext;
                if (ctx == CoreWebView2WebResourceContext.Document && (e.Request.Uri == t.NavTarget || t.PageHost.Length == 0)) return; // the page itself
                var rt = ctx switch
                {
                    CoreWebView2WebResourceContext.Script => AdEngine.ReqType.Script, CoreWebView2WebResourceContext.Image => AdEngine.ReqType.Image,
                    CoreWebView2WebResourceContext.Stylesheet => AdEngine.ReqType.Style, CoreWebView2WebResourceContext.Font => AdEngine.ReqType.Font,
                    CoreWebView2WebResourceContext.Media or CoreWebView2WebResourceContext.TextTrack => AdEngine.ReqType.Media,
                    CoreWebView2WebResourceContext.XmlHttpRequest or CoreWebView2WebResourceContext.Fetch or CoreWebView2WebResourceContext.EventSource => AdEngine.ReqType.Xhr,
                    CoreWebView2WebResourceContext.Websocket => AdEngine.ReqType.Socket, CoreWebView2WebResourceContext.Ping or CoreWebView2WebResourceContext.CspViolationReport => AdEngine.ReqType.Ping,
                    CoreWebView2WebResourceContext.Document => AdEngine.ReqType.Frame, _ => AdEngine.ReqType.Other,
                };
                try { block = eng.ShouldBlock(e.Request.Uri, u.Host.ToLowerInvariant(), t.PageHost.Length > 0 ? t.PageHost : u.Host.ToLowerInvariant(), rt); } catch { block = false; }
            }
            else block = e.ResourceContext != CoreWebView2WebResourceContext.Document && AdBlock.Blocked(u);
            if (block)
            {
                e.Response = _env!.CreateWebResourceResponse(null, 403, "Blocked", "");
                t.Blocked++;
                if (t == Cur) InvalidateBar();
            }
        };
        w.NavigationStarting += (_, e) =>
        {
            t.Loading = true; t.Blocked = 0; t.ContentStarted = false;
            t.NavTarget = e.Uri;
            if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var nu) && nu.Scheme.StartsWith("http")) { t.PageHost = nu.Host.ToLowerInvariant(); _ = PageScript(t, t.PageHost); }
            if (t == Cur) InvalidateBar();
        };
        w.NavigationCompleted += (_, e) =>
        {
            t.Loading = false;
            t.C.ZoomFactor = t.Zoom;
            if (e.IsSuccess && !t.Music && !t.Overview && !t.Url.Contains(Pages.Host)) Store.AddHistory(t.Title, t.Url);
            if (t.Music && _pendingMusic != null) { PostMusic(t, _pendingMusic); _pendingMusic = null; }
            _sessionDirty = true;
            if (t == Cur) InvalidateBar();
        };
        w.ContentLoading += (_, _) => t.ContentStarted = true;
        w.SourceChanged += (_, _) => { t.Url = w.Source; _sessionDirty = true; if (t == Cur) { InvalidateBar(); UpdateTitle(); } };
        w.DocumentTitleChanged += (_, _) =>
        {
            t.Title = t.Music ? "Music" : string.IsNullOrWhiteSpace(w.DocumentTitle) ? Domain(w.Source) : w.DocumentTitle;
            if (!t.Music && Store.History.Count > 0 && Store.History[0].Url == t.Url) { Store.History[0].Title = t.Title; Store.SaveHistorySoon(); }
            InvalidateBar(); if (t == Cur) UpdateTitle();
        };
        w.FaviconChanged += async (_, _) =>
        {
            try
            {
                var site = Domain(w.Source); // the page can change while its icon is on the way
                using var s = await w.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png);
                if (s == null) { t.Icon = null; return; }
                var ms = new MemoryStream(); await s.CopyToAsync(ms); ms.Position = 0;
                t.Icon = ms.Length > 0 ? Image.FromStream(ms) : null;
                if (t.Icon != null && !t.Music && site != Pages.Host) Store.SaveIcon(site, ms.ToArray());
                InvalidateBar();
            }
            catch { }
        };
        w.NewWindowRequested += async (_, e) =>
        {
            // Pop-ups and "open in new tab" become tabs. Handing over the new page keeps sign-in pop-ups working.
            // One that no press asked for is an ad: it doesn't open.
            if (!e.IsUserInitiated) { e.Handled = true; Toast("Pop-up blocked"); return; }
            var d = e.GetDeferral();
            try { var nt = await NewTab(null, true, _tabs.IndexOf(t) + 1); e.NewWindow = nt.W; e.Handled = true; }
            catch (Exception ex) { Store.Log(ex); }
            finally { d.Complete(); }
        };
        w.WindowCloseRequested += (_, _) => CloseTab(t);
        w.ContainsFullScreenElementChanged += (_, _) => { if (t == Cur) { _fullscreen = w.ContainsFullScreenElement; Relayout(); } };
        w.IsDocumentPlayingAudioChanged += (_, _) => { t.Audio = w.IsDocumentPlayingAudio; InvalidateBar(); };
        w.DownloadStarting += (_, e) =>
        {
            e.Handled = true; // no pop-up; the Downloads page shows them
            var op = e.DownloadOperation;
            var dl = new Download { Path = e.ResultFilePath, Op = op, Total = (long)(op.TotalBytesToReceive ?? 0) };
            op.BytesReceivedChanged += (_, _) => { dl.Received = op.BytesReceived; if (op.TotalBytesToReceive is ulong tb) dl.Total = (long)tb; };
            op.StateChanged += (_, _) =>
            {
                dl.State = op.State switch { CoreWebView2DownloadState.Completed => "done", CoreWebView2DownloadState.Interrupted => "failed", _ => "running" };
                if (dl.State == "done") Toast("Downloaded " + Path.GetFileName(dl.Path));
                if (dl.State == "failed") Toast("Download didn't finish: " + Path.GetFileName(dl.Path));
            };
            Downloads.Add(dl);
            Toast("Downloading " + Path.GetFileName(dl.Path) + " (Menu > Downloads)");
        };
        w.WebMessageReceived += (_, e) => { try { var m = e.TryGetWebMessageAsString(); if (PageMessages.Allowed(e.Source, m)) OnMessage(t, m); } catch { } };
        w.ProcessFailed += (_, e) => { if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) { BeginInvoke(Revive); return; } if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited || e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessUnresponsive) { try { w.Reload(); } catch { } } };
        t.C.AcceleratorKeyPressed += (_, e) =>
        {
            if (e.KeyEventKind is not (CoreWebView2KeyEventKind.KeyDown or CoreWebView2KeyEventKind.SystemKeyDown)) return;
            if (Shortcut((int)e.VirtualKey)) e.Handled = true;
        };
    }

    /// <summary>The YouTube ad skipper is there while ad blocking is on. Pages that are already open follow along.</summary>
    async Task YouTubeSkipper(Tab t)
    {
        try
        {
            bool on = Store.Prefs.AdBlock;
            if (!on && t.SkipId.Length > 0) { t.W.RemoveScriptToExecuteOnDocumentCreated(t.SkipId); t.SkipId = ""; }
            if (on && t.SkipId.Length == 0) t.SkipId = await t.W.AddScriptToExecuteOnDocumentCreatedAsync(AdBlock.YouTubeJs);
            if (t.Url.Length > 0) await t.W.ExecuteScriptAsync("window.__sbAdsOff = " + (on ? "false;" + AdBlock.YouTubeJs : "true"));
        }
        catch (Exception ex) { Store.Log(ex); }
    }

    /// <summary>Puts this site's hiding rules and scriptlets in place before the page's own code runs.</summary>
    async Task PageScript(Tab t, string host, bool runNow = false)
    {
        var eng = AdEngine.Current;
        if (eng == null || !Store.Prefs.AdBlock || host == Pages.Host || host == "music.switcher") host = "";
        if (host == t.ScriptHost) return;
        t.ScriptHost = host;
        try
        {
            if (t.ScriptId.Length > 0) { t.W.RemoveScriptToExecuteOnDocumentCreated(t.ScriptId); t.ScriptId = ""; }
            if (host.Length == 0) return;
            bool late = runNow;
            string? js; bool have; lock (_pageScripts) have = _pageScripts.TryGetValue(host, out js);
            if (!have || js == null) { late = true; js = await Task.Run(() => eng!.PageScript(host)); lock (_pageScripts) _pageScripts[host] = js; }
            if (t.ScriptHost != host) return;
            t.ScriptId = await t.W.AddScriptToExecuteOnDocumentCreatedAsync(js);
            // first visit to a site: the page may already be loading, so run it now as well
            if (late && t.ContentStarted) await t.W.ExecuteScriptAsync(js);
        }
        catch (Exception ex) { Store.Log(ex); }
    }
    readonly Dictionary<string, string> _pageScripts = new();

    /// <summary>Once the lists are loaded, prepares the scripts for the sites you visit most, so they're ready in time.</summary>
    void WarmPageScripts()
    {
        var hosts = new[] { "www.youtube.com", "m.youtube.com", "www.twitch.tv", "www.reddit.com", "www.google.com", "store.steampowered.com" }
            .Concat(Store.History.Take(300).Select(h => Uri.TryCreate(h.Url, UriKind.Absolute, out var u) ? u.Host.ToLowerInvariant() : "").Where(h => h.Length > 0)).Distinct().Take(40).ToList();
        Task.Run(async () =>
        {
            for (int i = 0; i < 200 && !AdEngine.Loaded; i++) await Task.Delay(250);
            var eng = AdEngine.Current; if (eng == null) return;
            foreach (var h in hosts) { try { var js = eng.PageScript(h); lock (_pageScripts) _pageScripts.TryAdd(h, js); } catch { } }
        });
    }

    // ------------------------------------------------------------------ tabs

    void Select(int i)
    {
        if (_tabs.Count == 0) return;
        i = Math.Clamp(i, 0, _tabs.Count - 1);
        var old = Cur;
        _cur = i;
        var t = _tabs[i];
        t.C.Bounds = PageRect();
        t.C.IsVisible = true;
        if (old != null && old != t) old.C.IsVisible = false;
        bool fs = t.W.ContainsFullScreenElement;
        if (fs != _fullscreen) { _fullscreen = fs; Relayout(); }
        if (!_editing) t.C.MoveFocus(CoreWebView2MoveFocusReason.Programmatic);
        _sessionDirty = true;
        UpdateTitle();
        Invalidate();
        if (old != null && old != t && old.Overview) { _overviewFrom = null; CloseTab(old); } // the tab switcher is only there while you look at it
    }

    void CloseTab(Tab t)
    {
        int i = _tabs.IndexOf(t);
        if (i < 0) return;
        if (!t.Music && !t.Overview && t.Url.StartsWith("http") && !t.Url.Contains(Pages.Host)) _closed.Push(t.Url);
        bool wasCur = i == _cur;
        _tabs.RemoveAt(i);
        foreach (var o in _tabs) if (o.Opener == t) o.Opener = null;
        try { t.C.Close(); } catch { }
        if (!_tabs.Any(x => !x.Overview)) { foreach (var o in _tabs.ToList()) { try { o.C.Close(); } catch { } } _tabs.Clear(); _cur = -1; _ = NewTab(Pages.Start); return; }
        if (i < _cur || (wasCur && _cur >= _tabs.Count)) _cur--;
        _cur = Math.Clamp(_cur, 0, _tabs.Count - 1);
        if (wasCur) { _cur = -1; Select(Math.Min(i, _tabs.Count - 1)); }
        _sessionDirty = true;
        Invalidate();
    }

    void UpdateTitle() => Text = (Cur?.Title ?? "Switcher Browser") + " - Switcher Browser";

    /// <summary>The console-style tab switcher: a full-screen page of big cards (⧉ on the controller).</summary>
    async void ToggleOverview()
    {
        if (Cur?.Overview == true) { CloseOverview(null); return; }
        _overviewFrom = Cur;
        var t = await NewTab(null, false, _tabs.Count);
        t.Overview = true; t.Title = "Tabs";
        t.W.Navigate("https://browser.switcher/tabs");
        Select(_tabs.IndexOf(t));
    }

    void CloseOverview(Tab? pick)
    {
        var ov = _tabs.FirstOrDefault(x => x.Overview);
        var back = pick ?? _overviewFrom;
        _overviewFrom = null;
        if (back != null && _tabs.Contains(back)) Select(_tabs.IndexOf(back));
        if (ov != null) CloseTab(ov);
    }

    bool _started;
    readonly List<string> _waiting = new(); // links that came in while the browser was still starting

    /// <summary>One of the browser's own pages: the tab that shows it already, or a new one that B closes again.</summary>
    async void OpenOwn(string page)
    {
        var url = "https://" + Pages.Host + "/" + page;
        var have = Real.FirstOrDefault(t => t.Url == url);
        if (have != null) { if (have != Cur) { have.Opener = Cur?.Overview == true ? _overviewFrom : Cur; Select(_tabs.IndexOf(have)); } have.W.Reload(); return; }
        var from = Cur?.Overview == true ? _overviewFrom : Cur;
        var nt = await NewTab(url);
        nt.Opener = from != null && _tabs.Contains(from) ? from : null;
    }

    /// <summary>B: back a page, or out of a tab the browser opened for one of its own pages.</summary>
    void GoBack(Tab? t)
    {
        if (t == null) return;
        if (t.W.CanGoBack) { t.W.GoBack(); return; }
        if (t.Opener is not { } to || !_tabs.Contains(to)) return;
        t.Opener = null;
        Select(_tabs.IndexOf(to));
        if (t.Url.Contains(Pages.Host)) CloseTab(t);
    }

    public void OpenFromOutside(string url)
    {
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        if (string.IsNullOrEmpty(url)) return;
        if (_started) _ = NewTab(Store.ToUrl(url)); else _waiting.Add(Store.ToUrl(url));
    }

    // ------------------------------------------------------------------ keys

    [DllImport("user32.dll")] static extern short GetKeyState(int vk);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    static bool Down(int vk) => (GetKeyState(vk) & 0x8000) != 0;

    /// <summary>Ctrl+T: a new tab, ready for you to type where to go.</summary>
    async Task TypeInNewTab()
    {
        var t = await NewTab(Pages.Start);
        if (!IsDisposed && Cur == t) BeginEdit();
    }

    /// <summary>Browser shortcuts; the controller layer sends these. True when handled here.</summary>
    bool Shortcut(int vk)
    {
        bool ctrl = Down(0x11), shift = Down(0x10), alt = Down(0x12);
        var t = Cur;
        if (ctrl && !alt)
        {
            switch (vk)
            {
                case 0x41 when shift: ToggleOverview(); return true;                                     // Ctrl+Shift+A: tab switcher
                case 0x54 when shift: if (_closed.Count > 0) _ = NewTab(_closed.Pop()); return true;   // Ctrl+Shift+T
                case 0x54: _ = TypeInNewTab(); return true;                                              // Ctrl+T
                case 0x57: case 0x73: if (t != null) CloseTab(t); return true;                           // Ctrl+W / Ctrl+F4
                case 0x09: Step(shift ? -1 : 1); return true;  // Ctrl+Tab (LB/RB)
                case 0x22: Step(1); return true;                // Ctrl+PgDn
                case 0x21: Step(-1); return true;               // Ctrl+PgUp
                case 0x4C: BeginEdit(); return true;                                                     // Ctrl+L
                case 0x52: t?.W.Reload(); return true;                                                   // Ctrl+R
                case 0x44: ToggleBookmark(); return true;                                                // Ctrl+D
                case 0x48: OpenOwn("history"); return true;                 // Ctrl+H
                case 0x4A: OpenOwn("downloads"); return true;               // Ctrl+J
                case 0x4F when shift: OpenOwn("bookmarks"); return true;    // Ctrl+Shift+O
                case 0x30: case 0x60: if (t != null) { t.Zoom = Store.Prefs.Zoom; t.C.ZoomFactor = t.Zoom; Toast($"Zoom {t.Zoom * 100:0}%"); } return true;
                case 0xBB: case 0x6B: Zoom(+1); return true;                                             // Ctrl +
                case 0xBD: case 0x6D: Zoom(-1); return true;                                             // Ctrl -
            }
            if (vk >= 0x31 && vk <= 0x39) { Select(vk == 0x39 ? _tabs.Count - 1 : vk - 0x31); return true; }
            return false;
        }
        if (t?.Overview == true && ((alt && vk == 0x25) || vk is 0xA6 or 0x1B)) { CloseOverview(null); return true; } // B leaves the tab switcher
        if (alt && !ctrl)
        {
            if (vk == 0x25) { GoBack(t); return true; }
            if (vk == 0x27) { if (t?.W.CanGoForward == true) t.W.GoForward(); return true; }
            if (vk == 0x44) { BeginEdit(); return true; }
            if (vk == 0x24) { t?.W.Navigate(Pages.Start); return true; }
            return false;
        }
        switch (vk)
        {
            case 0xA6: GoBack(t); return true;    // browser back key
            case 0xA7: if (t?.W.CanGoForward == true) t.W.GoForward(); return true;
            case 0xA8: case 0x74: t?.W.Reload(); return true;                      // F5
            case 0xAC: t?.W.Navigate(Pages.Start); return true;                    // browser home key
            case 0x75: BeginEdit(); return true;                                    // F6
            case 0x7A: _immersive = !_immersive; Relayout(); Toast(_immersive ? "Full screen: open the menu to show the tabs" : ""); return true; // F11
            case 0x1B when t?.Loading == true: t.W.Stop(); return true;
        }
        return false;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        var k = keyData & Keys.KeyCode;
        if (_editing && (k is Keys.Enter or Keys.Escape)) return base.ProcessCmdKey(ref msg, keyData);
        if ((keyData & (Keys.Control | Keys.Alt)) != 0 || k is Keys.F5 or Keys.F6 or Keys.F11 or Keys.BrowserBack or Keys.BrowserForward)
            if (Shortcut((int)k)) return true;
        return base.ProcessCmdKey(ref msg, keyData);
    }

    void Step(int d)
    {
        if (Cur?.Overview == true) CloseOverview(null);
        var list = Real.ToList();
        if (list.Count == 0) return;
        int i = Cur == null ? 0 : list.IndexOf(Cur);
        Select(_tabs.IndexOf(list[((i < 0 ? 0 : i) + d + list.Count) % list.Count]));
    }

    void Zoom(int d)
    {
        var t = Cur; if (t == null) return;
        double[] steps = { 0.5, 0.67, 0.8, 0.9, 1, 1.1, 1.25, 1.5, 1.75, 2, 2.5, 3 };
        int i = Array.FindIndex(steps, z => z >= t.Zoom - 0.01);
        if (i < 0) i = steps.Length - 1;
        i = Math.Clamp(i + d, 0, steps.Length - 1);
        t.Zoom = steps[i]; t.C.ZoomFactor = t.Zoom;
        Toast($"Zoom {t.Zoom * 100:0}%");
    }

    // ------------------------------------------------------------------ address bar

    void BeginEdit()
    {
        _editing = true;
        var u = Cur?.Url ?? "";
        _addr.Text = u.StartsWith("https://" + Pages.Host) ? "" : u;
        _addr.Visible = true;
        Relayout();
        Activate();
        _addr.Focus();
        _addr.SelectAll();
        Invalidate();
    }

    void EndEdit()
    {
        if (!_editing) return;
        _editing = false;
        _addr.Visible = false;
        if (BarH == 0) Relayout();
        Cur?.C.MoveFocus(CoreWebView2MoveFocusReason.Programmatic);
        Invalidate();
    }

    void Go(string text)
    {
        var url = Store.ToUrl(text);
        EndEdit();
        if (url.Length == 0) return;
        if (Cur == null) _ = NewTab(url); else Cur.W.Navigate(url);
    }

    void ToggleBookmark()
    {
        var t = Cur; if (t == null || !t.Url.StartsWith("http") || t.Url.Contains(Pages.Host)) return;
        var have = Store.Bookmarks.FirstOrDefault(b => b.Url == t.Url);
        if (have != null) { Store.Bookmarks.Remove(have); Toast("Bookmark removed"); }
        else { Store.Bookmarks.Insert(0, new Entry { Title = t.Title, Url = t.Url }); Toast("Bookmarked"); }
        Store.SaveBookmarks();
        InvalidateBar();
    }

    // ------------------------------------------------------------------ messages from pages

    void OnMessage(Tab t, string? m)
    {
        if (m == null) return;
        if (m.StartsWith("snap:"))
        {
            // The D-pad picked a link: put the pointer on it so A clicks it.
            if (t != Cur || !ContainsFocusOrForeground()) return;
            var p = m[5..].Split(',');
            double x = double.Parse(p[0], System.Globalization.CultureInfo.InvariantCulture), y = double.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture);
            double k = t.C.ZoomFactor * t.C.RasterizationScale;
            var b = t.C.Bounds;
            if (!b.Contains(b.X + (int)(x * k), b.Y + (int)(y * k))) return; // only ever onto the page itself
            var scr = PointToScreen(new Point(b.X + (int)(x * k), b.Y + (int)(y * k)));
            SetCursorPos(scr.X, scr.Y);
            return;
        }
        if (m.StartsWith("music:")) { OnMusicMessage(m[6..]); return; }
        void Refresh() => t.W.Reload();
        switch (m.Split(':')[0])
        {
            case "address": BeginEdit(); break;
            case "tab": if (int.TryParse(m[4..], out var ti)) { var to = Real.FirstOrDefault(x => x.Id == ti); if (to != null) CloseOverview(to); else Refresh(); } break;
            case "closetab": if (int.TryParse(m[9..], out var xi)) { if (Real.FirstOrDefault(x => x.Id == xi) is { } gone) { if (gone == _overviewFrom) _overviewFrom = null; CloseTab(gone); } if (_tabs.Contains(t)) Refresh(); } break;
            case "newtab": CloseOverview(null); _ = NewTab(Pages.Start); break;
            case "unbookmark": if (Store.Bookmarks.FindIndex(b => b.Url == m[11..]) is >= 0 and var bi) { Store.Bookmarks.RemoveAt(bi); Store.SaveBookmarks(); } Refresh(); break;
            case "clearhistory": Store.History.Clear(); Store.SaveHistorySoon(); Toast("History cleared"); Refresh(); break;
            case "openfile": if (int.TryParse(m[9..], out var oi) && oi < Downloads.Count) Shell(Downloads[oi].Path); break;
            case "showfile": if (int.TryParse(m[9..], out var si) && si < Downloads.Count) { try { Process.Start("explorer.exe", "/select,\"" + Downloads[si].Path + "\""); } catch { } } break;
            case "canceldl": if (int.TryParse(m[9..], out var ci) && ci < Downloads.Count) { try { Downloads[ci].Op?.Cancel(); } catch { } Refresh(); } break;
            case "toggleads": Store.Prefs.AdBlock = !Store.Prefs.AdBlock; Store.SavePrefs(); foreach (var at in _tabs) _ = YouTubeSkipper(at); Refresh(); break;
            case "search": Store.Prefs.Search = m[7..]; Store.SavePrefs(); Refresh(); break;
            case "zoom":
                if (double.TryParse(m[5..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var z))
                { Store.Prefs.Zoom = z; Store.SavePrefs(); foreach (var tt in _tabs) { tt.Zoom = z; tt.C.ZoomFactor = z; } Refresh(); }
                break;
            case "music": _ = ShowMusic(); break;
            case "clearcookies": _ = t.W.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.Cookies | CoreWebView2BrowsingDataKinds.AllDomStorage | CoreWebView2BrowsingDataKinds.DiskCache); Toast("Cookies and cache cleared"); break;
        }
    }

    bool ContainsFocusOrForeground() => GetForegroundWindow() == Handle || _shot != null;
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();

    static void Shell(string path) { try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { } }

    // ------------------------------------------------------------------ music from chat: a now.json in the music folder says what to play

    const string MusicUrl = "https://music.switcher/player.html";
    DateTime _musicStamp;
    string? _pendingMusic;
    int _returnTo = -1;
    long _returnBy;

    void MusicTick()
    {
        var f = Path.Combine(Store.Prefs.MusicFolder, "now.json");
        if (!File.Exists(f)) return;
        var stamp = File.GetLastWriteTimeUtc(f);
        if (stamp == _musicStamp) return;
        try
        {
            var json = File.ReadAllText(f);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            _musicStamp = stamp;
            var id = root.TryGetProperty("id", out var idp) ? idp.GetString() ?? "" : "";
            if (id.Length == 0 || id == Store.Prefs.MusicLastId) return;
            Store.Prefs.MusicLastId = id; Store.SavePrefs();
            var action = root.TryGetProperty("action", out var ap) ? ap.GetString() ?? "play" : "play";
            if (action == "none") return;
            if (!root.TryGetProperty("sentAt", out var sp) || !DateTime.TryParse(sp.GetString(), null, System.Globalization.DateTimeStyles.AdjustToUniversal, out var sent) || DateTime.UtcNow - sent > TimeSpan.FromMinutes(15)) return;
            _ = RunMusic(json, action);
        }
        catch { } // half-written: try again on the next tick
    }

    async Task RunMusic(string json, string action)
    {
        if (action == "play" && Cur?.Overview == true) CloseOverview(null); // it closes anyway: then the place to go back to stays right
        var tab = _tabs.FirstOrDefault(t => t.Music);
        if (action != "play") { if (tab != null) PostMusic(tab, json); return; }
        if (tab == null)
        {
            if (!HasPlayer) return;
            int back = _cur;
            _pendingMusic = json;
            tab = await NewTab(MusicUrl, false, 0, true);
            _returnTo = back + 1;
        }
        else { PostMusic(tab, json); _returnTo = _cur; }
        // Music starts in a visible tab, then the browser goes back to what was showing.
        _returnBy = Environment.TickCount64 + 10000;
        Select(_tabs.IndexOf(tab));
    }

    void PostMusic(Tab t, string json) { try { t.W.PostWebMessageAsJson("{\"musicCmd\":" + json + "}"); } catch { } }

    void OnMusicMessage(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var type = doc.RootElement.GetProperty("type").GetString();
            if (type == "playing") GoBackFromMusic();
            if (type == "openOnYouTube") { _returnTo = -1; _ = NewTab("https://www.youtube.com/watch?v=" + Uri.EscapeDataString(doc.RootElement.GetProperty("id").GetString() ?? "")); }
        }
        catch { }
    }

    void GoBackFromMusic()
    {
        if (_returnTo < 0) return;
        int i = _returnTo; _returnTo = -1;
        if (Cur?.Music == true && i < _tabs.Count) Select(i);
    }

    /// <summary>The music player is a page of your own in the music folder; the browser doesn't come with one.</summary>
    public static bool HasPlayer => File.Exists(Path.Combine(Store.Prefs.MusicFolder, "player.html"));

    async Task ShowMusic()
    {
        if (!HasPlayer) { Toast("No music player in " + Store.Prefs.MusicFolder); return; }
        var tab = _tabs.FirstOrDefault(t => t.Music) ?? await NewTab(MusicUrl, false, 0, true);
        Select(_tabs.IndexOf(tab));
    }

    // ------------------------------------------------------------------ timer

    long _lastSave;

    bool _engineSeen;

    long _dlWrite;
    /// <summary>Tells Switcher OS's Home what's downloading, for its progress bar.</summary>
    void WriteDownloading()
    {
        if (Environment.TickCount64 - _dlWrite < 2000) return;
        _dlWrite = Environment.TickCount64;
        var run = Downloads.Where(d => d.State == "running").ToList();
        var f = Path.Combine(Store.Dir, "downloading.json");
        try
        {
            if (run.Count == 0) { if (File.Exists(f)) File.Delete(f); return; }
            File.WriteAllText(f, System.Text.Json.JsonSerializer.Serialize(run.Select(d => new { name = Path.GetFileName(d.Path), done = d.Received, total = Math.Max(d.Total, d.Received) })));
        }
        catch { }
    }

    void Tick()
    {
        if (_reviving) return;
        WriteDownloading();
        _spin++;
        if (!_engineSeen && AdEngine.Current != null)
        {
            // the lists finished loading after the first pages opened: apply them to those pages now
            _engineSeen = true;
            foreach (var t in _tabs.Where(x => x.PageHost.Length > 0)) { t.ScriptHost = ""; _ = PageScript(t, t.PageHost, true); }
        }
        if (Cur?.Loading == true || _tabs.Any(t => t.Loading)) InvalidateBar();
        if (_toast != null && Environment.TickCount64 > _toastUntil) { _toast = null; InvalidateBar(); ShowNote(); }
        if (_returnTo >= 0 && Environment.TickCount64 > _returnBy) GoBackFromMusic();
        if (_spin % 8 == 0) { MusicTick(); InvalidateBar(); }
        if (_spin % 8 == 4 && Theme.Follow()) // the switcher changed its look
        {
            BackColor = Theme.L.Ink; Relayout();
            foreach (var t in _tabs.Where(t => t.Url.Contains(Pages.Host))) t.W.Reload();
        }
        if (_sessionDirty && Environment.TickCount64 - _lastSave > 2000) { SaveSession(); _lastSave = Environment.TickCount64; }
        Store.Flush();
    }

    void SaveSession()
    {
        if (_shot != null || !_started) return; // closed while starting: the list from last time stays
        _sessionDirty = false;
        var keep = _tabs.Where(t => !t.Music && !t.Overview && t.Url.StartsWith("http")).ToList();
        Store.Prefs.Session = keep.Select(t => t.Url).ToList();
        Store.Prefs.SessionActive = Cur != null ? Math.Max(0, keep.IndexOf(Cur)) : 0;
        Store.SavePrefs();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_reviving) SaveSession();
        Store.Flush(true);
        base.OnFormClosing(e);
    }

    void Toast(string t) { _toast = t.Length == 0 ? null : t; _toastUntil = Environment.TickCount64 + 3200; InvalidateBar(); ShowNote(); }
    readonly Note _note = new();
    /// <summary>With the bar hidden, messages show over the page.</summary>
    void ShowNote() { if (IsHandleCreated && !IsDisposed && _shot == null) _note.Say(this, BarH == 0 ? _toast : null, _s); }
    void InvalidateBar() { if (IsHandleCreated) Invalidate(new Rectangle(0, 0, ClientSize.Width, (int)Math.Max(BarH, 1) + 1)); }

    static string Domain(string url) { try { return new Uri(url).Host.Replace("www.", ""); } catch { return url; } }

    // ------------------------------------------------------------------ drawing

    static bool CanBack(Tab? t) => t?.C?.CoreWebView2?.CanGoBack == true;
    static bool CanForward(Tab? t) => t?.C?.CoreWebView2?.CanGoForward == true;

    protected override void OnPaint(PaintEventArgs e) { if (BarH > 0) PaintBar(e.Graphics); }

    void PaintBar(Graphics g)
    {
        Theme.Setup(g);
        var L = Theme.L; float s = _s, W = ClientSize.Width, d = 38 * s;
        using (var bg = new SolidBrush(L.Panel)) g.FillRectangle(bg, 0, 0, W, BarH);
        var cur = Cur; bool overview = cur?.Overview == true; var shown = overview ? _overviewFrom : cur;

        // the tabs, between the two bumpers
        float cy = 45 * s, x = 36 * s;
        var now = DateTime.Now.ToString("t"); var cf = Theme.H(40 * s); float cw = Theme.Width(g, now, cf);
        Theme.Line(g, now, cf, L.Text, W - 36 * s - cw, cy);
        x += Kit.Button(g, "LB", x, cy - d / 2, d) + 14 * s;
        var real = Real.ToList(); var tf = Theme.T(26 * s, true);
        float room = W - 36 * s - cw - 40 * s - Kit.ButtonWidth(g, "RB", d) - 14 * s - x;
        var want = real.Select(t => Math.Min(400 * s, Theme.Width(g, t.Title, tf) + (84 + (t.Audio ? 38 : 0)) * s)).ToArray();
        float gap = 8 * s, over = want.Sum() + gap * want.Length - room;
        if (over > 0) { float each = Math.Max(64 * s, room / Math.Max(1, want.Length) - gap); for (int i = 0; i < want.Length; i++) want[i] = Math.Min(want[i], each); }
        // still too many: start further along so the open one shows
        int at = Math.Max(0, real.IndexOf(shown!)), first = 0;
        while (first < at && want.Skip(first).Take(at - first + 1).Sum(w => w + gap) > room) first++;
        for (int i = first; i < real.Count; i++)
        {
            var t = real[i]; bool on = t == shown;
            var r = new RectangleF(x, cy - 27 * s, want[i], 54 * s);
            if (i > first && r.Right > W - 36 * s - cw - 40 * s) break;
            if (on) Theme.Fill(g, r, 12 * s * L.Corner, L.Text);
            var ink = on ? L.Ink : L.Mist;
            var ir = new RectangleF(r.X + 20 * s, cy - 15 * s, 30 * s, 30 * s);
            if (t.Loading) { using var pen = new Pen(on ? L.GoDeep : L.Go, 4 * s); g.DrawArc(pen, RectangleF.Inflate(ir, -3 * s, -3 * s), _spin * 40 % 360, 260); }
            else if (t.Icon != null && !t.Music) g.DrawImage(t.Icon, ir);
            else Theme.Pic(g, t.Music ? "\uEC4F" : "\uE774", 30 * s, ink, ir);
            float right = r.Right - 20 * s;
            if (t.Audio) { Theme.Pic(g, "\uE767", 28 * s, ink, new RectangleF(right - 28 * s, cy - 14 * s, 28 * s, 28 * s)); right -= 38 * s; }
            if (right - ir.Right > 30 * s) Theme.Line(g, t.Title, tf, ink, new RectangleF(ir.Right + 12 * s, r.Y, right - ir.Right - 10 * s, r.Height));
            x += want[i] + gap;
        }
        Kit.Button(g, "RB", x + 6 * s, cy - d / 2, d);

        // back, forward, reload, the address
        var pill = PillRect; float ay = pill.Y + pill.Height / 2;
        void Tool(float tx, string glyph, bool on) => Theme.Pic(g, glyph, 34 * s, on ? L.Text : Theme.Fade(L.Mist, 0.4f), new RectangleF(tx * s, ay - 17 * s, 34 * s, 34 * s));
        Tool(36, "\uE72B", CanBack(shown)); Tool(98, "\uE72A", CanForward(shown)); Tool(160, shown?.Loading == true ? "\uE711" : "\uE72C", true);
        float rad = pill.Height / 2 * Math.Min(1, L.Corner * 1.2f);
        Theme.Fill(g, pill, rad, L.Well);
        if (_editing) Theme.Ring(g, pill, rad, L.Edge, 3 * s);
        if (!_editing && cur != null)
        {
            string url = overview ? "" : cur.Url; bool own = overview || url.Contains(Pages.Host) || url.Length == 0, secure = url.StartsWith("https://");
            Theme.Pic(g, overview ? "\uE8A9" : own ? "\uE721" : secure ? "\uE72E" : "\uE7BA", 30 * s, own || secure ? L.Mist : Theme.Warn, new RectangleF(pill.X + 26 * s, ay - 15 * s, 30 * s, 30 * s));
            var tr = new RectangleF(pill.X + 72 * s, pill.Y, pill.Width - 200 * s, pill.Height);
            var ab = Theme.T(27 * s, true); var af = Theme.T(27 * s);
            if (overview) Theme.Line(g, "Your tabs", ab, L.Text, tr);
            else if (own) Theme.Line(g, "Search or type a web address", af, L.Mist, tr);
            else if (Uri.TryCreate(url, UriKind.Absolute, out var u))
            {
                var host = u.Host.StartsWith("www.") ? u.Host[4..] : u.Host; float hw = Math.Min(tr.Width, Theme.Width(g, host, ab) + 1);
                Theme.Line(g, host, ab, L.Text, new RectangleF(tr.X, tr.Y, hw, tr.Height));
                if (u.PathAndQuery != "/" && tr.Width - hw > 60 * s) Theme.Line(g, u.PathAndQuery, af, L.Mist, new RectangleF(tr.X + hw, tr.Y, tr.Width - hw, tr.Height));
            }
            if (!own && Store.IsBookmarked(url)) Theme.Pic(g, "\uE735", 30 * s, Theme.Warn, new RectangleF(pill.Right - 106 * s, ay - 15 * s, 30 * s, 30 * s));
            Kit.Button(g, "Y", pill.Right - 52 * s, ay - d / 2, d);
        }

        var pf = Theme.T(27 * s, true); float rx = pill.Right + 28 * s;
        if (_toast != null)
        {
            var r = new RectangleF(rx - 6 * s, pill.Y, W - 30 * s - rx, pill.Height);
            Theme.Fill(g, r, rad, L.GoDeep);
            Theme.Line(g, _toast, pf, Color.White, new RectangleF(r.X + 24 * s, r.Y, r.Width - 44 * s, r.Height));
        }
        else
        {
            bool on = Store.Prefs.AdBlock; int n = shown?.Blocked ?? 0; var c = on ? L.Go : L.Mist;
            Theme.Pic(g, "\uEA18", 32 * s, c, new RectangleF(rx, ay - 16 * s, 32 * s, 32 * s));
            Theme.Line(g, !on ? "Ads allowed" : n == 1 ? "1 ad blocked" : $"{n} ads blocked", pf, c, rx + 44 * s, ay);
            float mw = Kit.PromptsWidth(g, s, 38, 27, 0, ("Menu", "Menu"));
            Kit.PromptsAt(g, s, W - 36 * s - mw, ay, 38, 27, 0, ("Menu", "Menu"));
        }

        if (shown?.Loading == true)
        {
            float lw = W * 0.25f, lx = _spin * 28 * s % (W + lw) - lw;
            using var lb = new LinearGradientBrush(new RectangleF(lx - 1, 0, lw + 2, 4 * s), Color.FromArgb(0, L.Go), L.Go, 0f);
            g.FillRectangle(lb, lx, BarH - 4 * s, lw, 4 * s);
        }
    }

    /// <summary>For checking the look without the web engine: the bar as a picture and every page as a file.</summary>
    public static void Render(string dir)
    {
        Store.Bookmarks.Clear(); Store.History.Clear();
        foreach (var (t, u) in new[] { ("YouTube", "youtube.com"), ("Twitch", "twitch.tv"), ("Steam Store", "store.steampowered.com"), ("Reddit", "reddit.com"), ("Spotify", "open.spotify.com") }) Store.Bookmarks.Add(new Entry { Title = t, Url = $"https://{u}/" });
        foreach (var (t, u) in new[] { ("PCGamingWiki", "pcgamingwiki.com"), ("How Long to Beat", "howlongtobeat.com") }) Store.History.Add(new Entry { Title = t, Url = $"https://{u}/" });
        foreach (var l in Theme.Looks)
            Theme.With(l, () =>
            {
                var d = Directory.CreateDirectory(Path.Combine(dir, l.Id)).FullName;
                using var f = new BrowserForm(null, null) { Bounds = new Rectangle(0, 0, 1920, 1080) };
                f._s = 1;
                f._tabs.Add(new Tab { Title = "Start", Url = Pages.Start }); f._tabs.Add(new Tab { Title = "YouTube", Url = "https://www.youtube.com/watch?v=abc", Blocked = 13, Audio = true }); f._tabs.Add(new Tab { Title = "Welcome to Steam", Url = "https://store.steampowered.com/", Loading = true });
                f.Downloads.Add(new Download { Path = "C:\\Downloads\\wallpapers.zip", State = "done", Total = 48 << 20 }); f.Downloads.Add(new Download { Path = "C:\\Downloads\\mod-pack.7z", Received = 300 << 20, Total = 900 << 20 });
                for (int i = 0; i < 3; i++)
                {
                    f._cur = i; if (i == 2) f.Toast("Bookmarked");
                    using var bmp = new Bitmap(1920, (int)f.BarH); using (var g = Graphics.FromImage(bmp)) f.PaintBar(g);
                    bmp.Save(Path.Combine(d, $"bar-{i}.png"));
                }
                f._cur = 1;
                foreach (var p in new[] { "start", "tabs", "bookmarks", "history", "downloads", "settings" }) File.WriteAllText(Path.Combine(d, p + ".html"), Pages.Render(p, f));
            });
    }

    // ------------------------------------------------------------------ pictures for checking the look

    async Task TakeShot()
    {
        for (int i = 0; i < 100 && (Cur == null || Cur.Loading || Cur.Url == ""); i++) await Task.Delay(100);
        if (_shot!.EndsWith("-tabs.png"))
        {
            await NewTab("https://www.youtube.com/"); await NewTab("https://store.steampowered.com/"); await Task.Delay(2500);
            Select(1); ToggleOverview(); await Task.Delay(400);
            for (int i = 0; i < 100 && (Cur == null || Cur.Loading); i++) await Task.Delay(100);
        }
        await Task.Delay(3500);
        Invalidate(); Update();
        using var bmp = new Bitmap(ClientSize.Width, ClientSize.Height);
        DrawToBitmap(bmp, ClientRectangle);
        try
        {
            using var ms = new MemoryStream();
            await Cur!.W.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, ms);
            ms.Position = 0;
            using var page = Image.FromStream(ms);
            using var g = Graphics.FromImage(bmp);
            var pr = PageRect();
            g.DrawImage(page, pr.X, pr.Y, pr.Width, pr.Height);
        }
        catch (Exception ex) { Store.Log(ex); }
        bmp.Save(_shot!);
        Close();
    }
}
