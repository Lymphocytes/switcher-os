using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SC2Switcher.UI;

/// <summary>
/// Recent Apps: a big live preview of every open app (left/right to pick, A to switch, X or the close button to close),
/// over your Home wallpaper, with CPU, memory, power and temperature readings along the top. The Background tab is the
/// task manager's list of everything else that's running.
/// </summary>
internal sealed class TaskManagerScreen : ScreenForm, IKnowsKeys
{
    sealed class Entry
    {
        public int Pid, Z;
        public bool Hosted; // shown by a Windows program that also shows other apps' windows
        public string Name = "", Title = "", Path = "";
        public IntPtr Window;
        public long Memory;
        public double Cpu;
        public TimeSpan CpuTime;
        public Image? Icon;
    }

    int _tab, _sel;
    List<Entry> _apps = new(), _bg = new();
    readonly Dictionary<int, TimeSpan> _prevCpu = new();
    readonly Dictionary<string, Image?> _icons = new(StringComparer.OrdinalIgnoreCase);
    long _prevSample;
    ulong _prevIdle, _prevKernel, _prevUser;
    double _totalCpu, _memUsedPct; ulong _memUsed, _memTotal;
    int _forceArmedPid = -1; IntPtr _forceArmedWindow; long _forceArmedUntil;
    bool _sampling, _sampled;
    int _beat;
    readonly List<(RectangleF r, Action a)> _hits = new();
    readonly ListMotion _list; readonly List<(RectangleF R, int I)> _rowHits = new();
    readonly Dictionary<IntPtr, IntPtr> _thumbs = new();

    List<Entry> List => _tab == 0 ? _apps : _bg;

    public TaskManagerScreen(Engine engine) : base(engine, "Recent apps") { _list = new ListMotion(M, "background"); }

    public void Open()
    {
        SC2Switcher.Shell.Hub.Sensors.Start();
        _sel = 0; _tab = 0; _list.Reset(); _sampled = false;
        OpenScreen();
        SampleAsync();
    }

    protected override bool Second() { SC2Switcher.Shell.Hub.Sensors.Start(); if (++_beat % 2 == 0) SampleAsync(); return false; }

    /// <summary>For previews: the screen with made-up apps; the live pictures only exist on screen.</summary>
    public void RenderPreview(string file)
    {
        SC2Switcher.Shell.Hub.Sensors.Start();
        if (Sample() is { } r1) { _apps = r1.apps; _bg = r1.bg; }
        _sampling = false; _sampled = true;
        if (_apps.Count < 3) _apps = new() { new Entry { Pid = -1, Name = "BeamNG.drive" }, new Entry { Pid = -2, Name = "Web browser", Title = "Steam Controller review" }, new Entry { Pid = -3, Name = "Discord" } };
        if (_bg.Count < 8) _bg = Enumerable.Range(1, 30).Select(i => new Entry { Pid = -100 - i, Name = "Background helper " + i, Memory = (31 - i) * 23L << 20, Cpu = i % 5 * 0.7 }).ToList();
        _sel = 1; Shot(file);
        _tab = 1; _sel = 3; Shot(file.Replace(".png", "-background.png"));
    }

    public string DebugState => $"apps={_apps.Count} sel={_sel} thumbs={_thumbs.Count} cpuW={SC2Switcher.Shell.Hub.Sensors.CpuWatts:0.0} gpuT={SC2Switcher.Shell.Hub.Sensors.GpuTemp:0} gpuW={SC2Switcher.Shell.Hub.Sensors.GpuWatts:0}";

    public override void CloseScreen()
    {
        ClearThumbs();
        base.CloseScreen();
        lock (_icons) { foreach (var i in _icons.Values) i?.Dispose(); _icons.Clear(); }
        _apps.Clear(); _bg.Clear();
    }

    // live previews draw over anything painted in this window, so messages use the on-screen pill (its own window, on top)
    new void Toast(string t) => Osd.Show(t);

    // ------------------------------------------------------------------ sampling (off the UI thread)

    void SampleAsync()
    {
        if (_sampling) return;
        _sampling = true;
        Task.Run(Sample).ContinueWith(t =>
        {
            _sampling = false;
            if (t.Result is { } r) Later(() => { _sampled = true; Apply(r.apps, r.bg); });
        });
    }

    (List<Entry> apps, List<Entry> bg)? Sample()
    {
        try
        {
            long now = Stopwatch.GetTimestamp();
            double elapsed = _prevSample == 0 ? 0 : (now - _prevSample) / (double)Stopwatch.Frequency;
            _prevSample = now;
            int cores = Environment.ProcessorCount;
            var windows = TopLevelWindows();
            var apps = new List<Entry>(); var bg = new List<Entry>();
            var seen = new HashSet<int>();
            int self = Environment.ProcessId;
            foreach (var p in Process.GetProcesses())
            {
                using (p)
                {
                    if (p.Id == self || p.Id <= 4) continue;
                    var e = new Entry { Pid = p.Id, Name = p.ProcessName };
                    try { e.Memory = p.WorkingSet64; } catch { }
                    try
                    {
                        e.CpuTime = p.TotalProcessorTime;
                        if (elapsed > 0 && _prevCpu.TryGetValue(p.Id, out var prev))
                            e.Cpu = Math.Clamp((e.CpuTime - prev).TotalSeconds / elapsed / cores * 100, 0, 100);
                    }
                    catch { }
                    seen.Add(p.Id);
                    if (windows.TryGetValue(p.Id, out var ws) && Hosts.Contains(p.ProcessName))
                    {
                        // one program showing several apps' windows: each app is listed by itself, under its window's name
                        foreach (var hw in ws)
                            apps.Add(new Entry { Pid = p.Id, Hosted = true, Window = hw.hwnd, Name = hw.title, Title = hw.title, Memory = e.Memory, CpuTime = e.CpuTime, Cpu = e.Cpu, Z = hw.z });
                    }
                    else if (ws != null)
                    {
                        var w = ws[0]; e.Z = w.z;
                        e.Window = w.hwnd; e.Title = w.title;
                        try { e.Path = p.MainModule?.FileName ?? ""; } catch { }
                        try { if (e.Path != "") { var d = FileVersionInfo.GetVersionInfo(e.Path).FileDescription; if (!string.IsNullOrWhiteSpace(d)) e.Name = d!; } } catch { }
                        apps.Add(e);
                    }
                    else bg.Add(e);
                }
            }
            lock (_prevCpu)
            {
                _prevCpu.Clear();
                foreach (var e in apps.Concat(bg)) _prevCpu[e.Pid] = e.CpuTime;
            }
            foreach (var e in apps)
            {
                if (e.Path == "") continue;
                lock (_icons)
                {
                    if (!_icons.TryGetValue(e.Path, out var img))
                    {
                        try { img = System.Drawing.Icon.ExtractAssociatedIcon(e.Path)?.ToBitmap(); } catch { img = null; }
                        _icons[e.Path] = img;
                    }
                    e.Icon = img;
                }
            }
            // whole-system CPU and memory
            if (GetSystemTimes(out var idle, out var kernel, out var user))
            {
                ulong di = idle - _prevIdle, dk = kernel - _prevKernel, du = user - _prevUser;
                if (_prevKernel != 0 && dk + du > 0) _totalCpu = Math.Clamp((1.0 - (double)di / (dk + du)) * 100, 0, 100);
                _prevIdle = idle; _prevKernel = kernel; _prevUser = user;
            }
            var ms = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (GlobalMemoryStatusEx(ref ms)) { _memTotal = ms.ullTotalPhys; _memUsed = ms.ullTotalPhys - ms.ullAvailPhys; _memUsedPct = ms.dwMemoryLoad; }

            apps = apps.OrderBy(a => a.Z).ToList(); // most recently used first
            bg = bg.OrderByDescending(b => b.Memory).Take(300).ToList();
            return (apps, bg);
        }
        catch { return null; }
    }

    void Apply(List<Entry> apps, List<Entry> bg)
    {
        // keep the selection on the same process across refreshes
        var (pid, win) = List.Count > _sel && _sel >= 0 ? (List[_sel].Pid, List[_sel].Hosted ? List[_sel].Window : IntPtr.Zero) : (-1, IntPtr.Zero);
        _apps = apps; _bg = bg;
        // previews of windows that went away
        foreach (var h in _thumbs.Keys.Where(h => !_apps.Any(a => a.Window == h)).ToList()) { DwmUnregisterThumbnail(_thumbs[h]); _thumbs.Remove(h); }
        int idx = List.FindIndex(e => e.Pid == pid && (win == IntPtr.Zero || e.Window == win));
        _sel = idx >= 0 ? idx : Math.Clamp(_sel, 0, Math.Max(0, List.Count - 1));
        Invalidate();
    }

    /// <summary>Windows' programs that show other apps' windows: Store apps and Android apps.</summary>
    static readonly HashSet<string> Hosts = new(StringComparer.OrdinalIgnoreCase) { "ApplicationFrameHost", "WsaClient" };

    /// <summary>Each program's windows, the one used last first.</summary>
    static Dictionary<int, List<(IntPtr hwnd, string title, int z)>> TopLevelWindows()
    {
        var result = new Dictionary<int, List<(IntPtr, string, int)>>();
        int z = 0;
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h) || GetWindow(h, 4 /*GW_OWNER*/) != IntPtr.Zero) return true;
            long ex = GetWindowLongPtr(h, -20).ToInt64();
            if ((ex & 0x80) != 0) return true; // tool windows
            if (DwmGetWindowAttribute(h, 14 /*DWMWA_CLOAKED*/, out int cloaked, 4) == 0 && cloaked != 0) return true;
            int len = GetWindowTextLength(h);
            if (len == 0) return true;
            var sb = new System.Text.StringBuilder(len + 1);
            GetWindowText(h, sb, sb.Capacity);
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == Environment.ProcessId) return true;
            if (!result.TryGetValue((int)pid, out var l)) result[(int)pid] = l = new();
            l.Add((h, sb.ToString(), z++));
            return true;
        }, IntPtr.Zero);
        return result;
    }

    // ------------------------------------------------------------------ actions

    Entry? Current => List.Count > 0 && _sel >= 0 && _sel < List.Count ? List[_sel] : null;

    void SwitchTo(Entry e)
    {
        if (e.Window == IntPtr.Zero) { Toast("That one has no window to switch to"); return; }
        CloseScreen();
        if (IsIconic(e.Window)) ShowWindow(e.Window, 9 /*SW_RESTORE*/);
        SetForegroundWindow(e.Window);
    }

    void EndTask(Entry e)
    {
        try
        {
            using var p = Process.GetProcessById(e.Pid);
            if (e.Window != IntPtr.Zero)
            {
                // Same close as Home used: makes sure it really ends (background leftovers, Android subsystem).
                SC2Switcher.Shell.Foreground.CloseApp(e.Window, e.Name, m => { if (!IsDisposed) Toast(m); });
            }
            else Toast($"{e.Name} can't be closed politely. Press {Kit.Say("Y")} twice to force quit.");
        }
        catch { Toast("It already closed"); }
        SampleAsync();
    }

    void ForceQuit(Entry e)
    {
        long now = Environment.TickCount64;
        if (PartOfWindows(e.Pid)) { Toast($"{e.Name} is part of Windows. Ending it could sign you out or stop the PC"); return; }
        if (_forceArmedPid != e.Pid || _forceArmedWindow != e.Window || now > _forceArmedUntil)
        {
            _forceArmedPid = e.Pid; _forceArmedWindow = e.Window; _forceArmedUntil = now + 3000;
            Toast($"Press {Kit.Say("Y")} again to force quit {e.Name}");
            return;
        }
        _forceArmedPid = -1;
        int pid = e.Pid;
        if (e.Hosted)
        {
            // Ending the program that shows the window would close every Store or Android app: only this app is ended.
            pid = AppBehind(e.Window, e.Pid);
            if (pid == 0) { SC2Switcher.Shell.Foreground.Close(e.Window); Toast($"Asked {e.Name} to close"); SampleAsync(); return; }
        }
        try { using var p = Process.GetProcessById(pid); p.Kill(); Toast($"Force quit {e.Name}"); }
        catch (Exception ex) { Toast("Couldn't force quit: " + ex.Message); }
        SampleAsync();
    }

    /// <summary>The app whose content a Store app's window shows, or 0 when that can't be told.</summary>
    static int AppBehind(IntPtr window, int host)
    {
        int found = 0;
        EnumChildWindows(window, (h, _) =>
        {
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == 0 || pid == host) return true;
            found = (int)pid; return false;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>The programs Windows can't do without: ending one signs you out, restarts the PC or leaves it unusable.</summary>
    static readonly HashSet<string> Needed = new(StringComparer.OrdinalIgnoreCase)
    {
        "csrss", "wininit", "winlogon", "services", "lsass", "LsaIso", "smss", "svchost", "dwm", "fontdrvhost", "sihost", "LogonUI", "Registry", "Memory Compression", "Secure System",
    };

    static bool PartOfWindows(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return Needed.Contains(p.ProcessName) || (IsProcessCritical(p.Handle, out bool critical) && critical);
        }
        catch { return false; } // gone, or Windows won't let it be opened: ending it then fails with Windows' own message
    }

    // ------------------------------------------------------------------ navigation

    /// <summary>Nothing open, or already at the end: no sound.</summary>
    public bool Does(NavKey k) => k switch
    {
        NavKey.Up => _tab == 1 && List.Count > 1,
        NavKey.Down => _tab == 1 && List.Count > 1,
        NavKey.Left => _tab == 0 && List.Count > 1,
        NavKey.Right => _tab == 0 && List.Count > 1,
        NavKey.LB => _tab != 0,
        NavKey.RB => _tab != 1,
        NavKey.A or NavKey.X or NavKey.Y => Current != null,
        _ => true,
    };

    public override void Nav(NavKey k)
    {
        var e = Current;
        switch (k)
        {
            case NavKey.Up: if (_tab == 1) Move(-1); break;
            case NavKey.Down: if (_tab == 1) Move(1); break;
            case NavKey.Left: if (_tab == 0) Move(-1); break;
            case NavKey.Right: if (_tab == 0) Move(1); break;
            case NavKey.LB: SetTab(0); break;
            case NavKey.RB: SetTab(1); break;
            case NavKey.A: if (e != null) { _engine.Haptic(); SwitchTo(e); } break;
            case NavKey.X: if (e != null) { _engine.Haptic(); EndTask(e); } break;
            case NavKey.Y: if (e != null) { _engine.Haptic(); ForceQuit(e); } break;
            case NavKey.B: CloseScreen(); return;
        }
        Invalidate();
    }

    void Move(int d)
    {
        int n = Kit.Step(_sel, d, List.Count);
        if (n != _sel) { _sel = n; _engine.Haptic(); }
    }

    void SetTab(int t)
    {
        if (t == _tab) return;
        _tab = t; _sel = 0; _list.Reset(); M.Forget("strip");
        if (t != 0) HideThumbs();
        _engine.Haptic();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Tab) Nav(_tab == 0 ? NavKey.RB : NavKey.LB); else if (e.KeyCode == Keys.End) Nav(NavKey.Y); else base.OnKeyDown(e);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        foreach (var (r, a) in _hits.ToList()) if (r.Contains(e.Location)) { a(); Invalidate(); return; }
        foreach (var (r, i) in _rowHits) if (r.Contains(e.Location)) { _sel = i; Invalidate(); return; }
    }

    protected override void OnMouseWheel(MouseEventArgs e) { Move(e.Delta > 0 ? -1 : 1); Invalidate(); }

    // ------------------------------------------------------------------ paint

    static string Mem(long b) => b >= 1L << 30 ? $"{b / (double)(1L << 30):0.0} GB" : $"{b / (double)(1L << 20):0} MB";

    double _topWatts = 65;
    float Meter(Graphics g, float u, float x, string name, string value, double part, bool hot = false)
    {
        var nf = Theme.T(26 * u, true); float w = Math.Max(300 * u, Theme.Width(g, name, nf) + Theme.Width(g, value, nf) + 40 * u);
        Theme.Line(g, name, nf, Theme.L.Mist, new RectangleF(x, 166 * u, w, 40 * u));
        Theme.Line(g, value, nf, hot ? Theme.Warn : Theme.L.Text, new RectangleF(x, 166 * u, w, 40 * u), 1);
        Kit.Slider(g, new RectangleF(x, 212 * u, w, 12 * u), (float)part, 0, false);
        return x + w + 56 * u;
    }

    protected override void Draw(Graphics g, float u)
    {
        _hits.Clear(); _rowHits.Clear();
        Kit.Header(g, u, Width, _tab == 0 ? "Recent apps" : "Background processes", _engine);

        float x = 96 * u;
        x = Meter(g, u, x, "Processor", $"{_totalCpu:0}%", _totalCpu / 100, _totalCpu > 90);
        x = Meter(g, u, x, "Memory", _memTotal > 0 ? $"{_memUsed / (double)(1L << 30):0.0} of {Mem((long)_memTotal)}" : "", _memUsedPct / 100, _memUsedPct > 90);
        if (SC2Switcher.Shell.Hub.Sensors.GpuTemp is double gt) x = Meter(g, u, x, "Graphics", $"{gt:0}\u00b0C{(SC2Switcher.Shell.Hub.Sensors.GpuWatts is double gw ? $", {gw:0} watts" : "")}", gt / 100, gt >= 85);
        if (SC2Switcher.Shell.Hub.Sensors.CpuWatts is double cw) Meter(g, u, x, "Power", $"{cw:0} watts", cw / (_topWatts = Math.Max(_topWatts, cw))); // against the most it has used: every processor's limit is different

        if (_tab == 0) Cards(g, u);
        else if (_bg.Count == 0) Kit.Loading(g, u, new RectangleF(0, 300 * u, Width, 500 * u), "Looking", M);
        else
            Kit.List(g, u, _list, M, new RectangleF(74 * u, 270 * u, Width - 170 * u, Height - 400 * u),
                _bg.Select(e => new RowLook { Title = e.Name, Sub = "", Glyph = "\uE7C4", Hue = Hue.Grey, Key = e.Pid.ToString(), Value = $"{(e.Cpu >= 0.1 ? $"{e.Cpu:0.0}%, " : "")}{Mem(e.Memory)}" }).ToList(), _sel, _rowHits, 72, 16, true, 48, 28, 23);

        Kit.Prompts(g, u, 96 * u, Height - 66 * u, ("A", _tab == 0 && _apps.Count > 0 ? "Switch to it" : null), ("X", List.Count > 0 && _tab == 0 ? "Close" : null), ("Y", List.Count > 0 ? "Force quit" : null),
            (_tab == 0 ? "RB" : "LB", _tab == 0 ? "Background processes" : "Recent apps"), ("B", "Back"));
    }

    /// <summary>One big live picture of each app in a row, the picked one in the middle.</summary>
    void Cards(Graphics g, float u)
    {
        if (_apps.Count == 0)
        {
            var r = new RectangleF(0, 320 * u, Width, 480 * u);
            if (!_sampled) Kit.Loading(g, u, r, "Looking for your apps", M); else Kit.Empty(g, u, r, "Nothing is open");
            HideThumbs();
            return;
        }
        float at = M.To("strip", _sel, 320);
        for (int i = 0; i < _apps.Count; i++)
        {
            var e = _apps[i]; float d = i - at, f = Math.Clamp(1 - Math.Abs(d), 0, 1), k = .82f + .18f * f;
            float w = 960 * u * k, h = 540 * u * k, cx = Width / 2f + d * 900 * u, cy = 320 * u + 270 * u;
            var pr = new RectangleF(cx - w / 2, cy - h / 2, w, h);
            if (pr.Right < 0 || pr.X > Width) { SetThumb(e.Window, Rectangle.Empty, false); continue; }
            Theme.Fill(g, pr, 16 * u, Theme.L.Panel);
            if (e.Icon != null) { float s = 110 * u * k; g.DrawImage(e.Icon, cx - s / 2, cy - s / 2, s, s); } // shows if the app is minimised
            else Theme.Pic(g, "\uE71D", 110 * u * k, Theme.L.Well, pr);
            SetThumb(e.Window, Rectangle.Round(pr), true, (byte)(255 * (.55f + .45f * f)));
            if (f > 0) Kit.CoverEdge(g, pr, u, f, 6);
            float ty = pr.Bottom + 26 * u, a = .55f + .45f * f;
            var kr = new RectangleF(pr.X, ty, 56 * u, 56 * u);
            if (e.Icon != null) g.DrawImage(e.Icon, kr); else Kit.Knob(g, kr, "\uE71D", Hue.Teal);
            Theme.Line(g, e.Name, Theme.H(38 * u), Theme.Fade(Theme.L.Text, a), new RectangleF(kr.Right + 18 * u, ty - 6 * u, w - 80 * u, 46 * u));
            string more = $"{(e.Title.Length > 0 && e.Title != e.Name ? e.Title + ", " : "")}{Mem(e.Memory)}";
            Theme.Line(g, more, Theme.T(24 * u), Theme.Fade(Theme.L.Mist, a), new RectangleF(kr.Right + 18 * u, ty + 36 * u, w - 80 * u, 32 * u));
            int ci = i;
            _hits.Add((pr, () => { if (_sel == ci && Current is { } c) SwitchTo(c); else _sel = ci; }));
        }
    }

    /// <summary>Shows a window's live picture (from Windows' compositor) in a rectangle of this screen, keeping its shape.</summary>
    void SetThumb(IntPtr src, Rectangle dest, bool visible, byte opacity = 255)
    {
        if (src == IntPtr.Zero) return;
        if (!_thumbs.TryGetValue(src, out var th))
        {
            if (!visible) return;
            if (DwmRegisterThumbnail(Handle, src, out th) != 0) return;
            _thumbs[src] = th;
        }
        var p = new DWM_THUMBNAIL_PROPERTIES { dwFlags = 0x1 | 0x4 | 0x8 | 0x10 /*DEST, OPACITY, VISIBLE, SOURCECLIENTAREAONLY*/, opacity = opacity, fVisible = visible, fSourceClientAreaOnly = false };
        if (visible && DwmQueryThumbnailSourceSize(th, out var sz) == 0 && sz.cx > 0 && sz.cy > 0)
        {
            float k = Math.Min(dest.Width / (float)sz.cx, dest.Height / (float)sz.cy);
            int w = (int)(sz.cx * k), h = (int)(sz.cy * k);
            p.rcDestination = new RECT { Left = dest.X + (dest.Width - w) / 2, Top = dest.Y + (dest.Height - h) / 2, Right = dest.X + (dest.Width - w) / 2 + w, Bottom = dest.Y + (dest.Height - h) / 2 + h };
        }
        else p.rcDestination = new RECT { Left = dest.Left, Top = dest.Top, Right = dest.Right, Bottom = dest.Bottom };
        DwmUpdateThumbnailProperties(th, ref p);
    }

    void HideThumbs() { foreach (var src in _thumbs.Keys.ToList()) SetThumb(src, Rectangle.Empty, false); }
    void ClearThumbs() { foreach (var th in _thumbs.Values) DwmUnregisterThumbnail(th); _thumbs.Clear(); }

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential)]
    struct DWM_THUMBNAIL_PROPERTIES { public int dwFlags; public RECT rcDestination; public RECT rcSource; public byte opacity; [MarshalAs(UnmanagedType.Bool)] public bool fVisible; [MarshalAs(UnmanagedType.Bool)] public bool fSourceClientAreaOnly; }
    [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);
    [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr thumb);
    [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref DWM_THUMBNAIL_PROPERTIES p);
    [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr thumb, out SIZE size);

    // ------------------------------------------------------------------ interop
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern IntPtr GetWindowLongPtr(IntPtr h, int idx);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, System.Text.StringBuilder sb, int max);
    [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr l);
    [DllImport("kernel32.dll")] static extern bool IsProcessCritical(IntPtr process, out bool critical);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    [StructLayout(LayoutKind.Sequential)]
    struct MEMORYSTATUSEX { public uint dwLength, dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
}
