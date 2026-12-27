using SC2Switcher.UI;

namespace SC2Switcher.Shell;

/// <summary>
/// Background picker for Home. The whole screen previews the highlighted picture as Home would show it.
/// LB/RB (or up/down) change the group, left/right pick, A sets it, B goes back.
/// </summary>
internal sealed class WallpaperScreen : ScreenForm
{
    sealed class Opt { public string Key = ""; public string Title = ""; public Bitmap? Thumb; public bool Browse; }
    sealed class Group { public string Title = ""; public List<Opt> Items = new(); public int Sel; }

    readonly Action<string[], Action<string>> _pickFile;
    readonly List<Group> _groups = new();
    int _g;
    Layer? _preview, _before; string? _previewKey; int _previewGen;
    readonly System.Windows.Forms.Timer _rest = new() { Interval = 200 }; // the big picture follows once the highlight has rested a moment
    readonly List<(RectangleF R, int I)> _hits = new(); RectangleF[] _tabHit = Array.Empty<RectangleF>();

    public WallpaperScreen(Engine engine, Action<string[], Action<string>> pickFile) : base(engine, "Wallpaper")
    {
        _pickFile = pickFile;
        _rest.Tick += (_, _) => { _rest.Stop(); Preview(); };
    }

    protected override bool OnWallpaper => _preview == null;
    protected override void ThemeChanged() { _previewKey = null; if (Visible) Preview(); }

    string Current => _engine.Config.HomeWallpaper;

    void Build()
    {
        foreach (var gr in _groups) foreach (var o in gr.Items) o.Thumb?.Dispose();
        _groups.Clear();
        var dyn = new Group { Title = "Dynamic" };
        dyn.Items.Add(new Opt { Key = Wallpaper.FromTheme, Title = Wallpaper.NameOf(Wallpaper.FromTheme) });
        foreach (var d in Wallpaper.Dynamics) dyn.Items.Add(new Opt { Key = "builtin:" + d.Name, Title = Wallpaper.Shown(d) });
        var col = new Group { Title = "Colours" };
        foreach (var c in Wallpaper.Colours) col.Items.Add(new Opt { Key = Wallpaper.Hex(c.C), Title = c.Name });
        var win = new Group { Title = "Windows pictures" };
        foreach (var p in Wallpaper.WindowsPictures()) win.Items.Add(new Opt { Key = p, Title = Path.GetFileNameWithoutExtension(p) });
        var cap = new Group { Title = "Your pictures" };
        foreach (var p in Wallpaper.Captures()) cap.Items.Add(new Opt { Key = p, Title = Path.GetFileNameWithoutExtension(p) });
        var browse = new Group { Title = "Browse" };
        browse.Items.Add(new Opt { Title = "Find a picture in Files", Browse = true });
        // a custom picture you chose earlier stays at the front of Browse
        if (!Current.StartsWith("builtin:") && !Current.StartsWith("color:") && File.Exists(Current) && !win.Items.Concat(cap.Items).Any(o => o.Key == Current))
            browse.Items.Insert(0, new Opt { Key = Current, Title = Path.GetFileNameWithoutExtension(Current) });
        foreach (var gr in new[] { dyn, col, win, cap, browse }) if (gr.Items.Count > 0) _groups.Add(gr);
        // start on what's set now
        _g = 0;
        for (int i = 0; i < _groups.Count; i++)
        {
            int j = _groups[i].Items.FindIndex(o => o.Key == Current);
            if (j >= 0) { _g = i; _groups[i].Sel = j; break; }
        }
        LoadThumbs();
    }

    void LoadThumbs()
    {
        var todo = _groups.SelectMany(gr => gr.Items).Where(o => !o.Browse).ToList();
        Task.Run(() =>
        {
            foreach (var o in todo)
            {
                Bitmap b;
                try { b = Wallpaper.Render(o.Key, 384, 216, false); } catch { continue; }
                try { BeginInvoke(() => { o.Thumb = b; Invalidate(); }); } catch { b.Dispose(); return; }
            }
        });
    }

    public void Open()
    {
        Build();
        OpenScreen();
        Preview();
    }

    public override void CloseScreen()
    {
        _rest.Stop(); base.CloseScreen();
        _preview?.Dispose(); _before?.Dispose(); _preview = _before = null; _previewKey = null;
    }

    Group G => _groups[_g];
    Opt? Sel => _groups.Count == 0 ? null : G.Items[Math.Clamp(G.Sel, 0, G.Items.Count - 1)];

    void Preview()
    {
        var o = Sel;
        if (o == null || o.Browse || o.Key == _previewKey) return;
        _previewKey = o.Key;
        int gen = ++_previewGen, w = Width, h = Height; var key = o.Key;
        Task.Run(() => new Layer(w, h, g => { using var b = Wallpaper.Render(key, w, h, true); g.DrawImage(b, 0, 0, w, h); })).ContinueWith(t =>
        {
            if (!t.IsCompletedSuccessfully) return;
            try { BeginInvoke(() => { if (gen != _previewGen || !Visible) { t.Result.Dispose(); return; } _before?.Dispose(); _before = _preview; _preview = t.Result; M.From("show", 0); Invalidate(); }); } catch { t.Result.Dispose(); }
        });
    }

    public override void Nav(NavKey k)
    {
        if (_groups.Count == 0) { if (k == NavKey.B) CloseScreen(); return; }
        switch (k)
        {
            case NavKey.Left: if (G.Sel > 0) { G.Sel--; Moved(); } break;
            case NavKey.Right: if (G.Sel < G.Items.Count - 1) { G.Sel++; Moved(); } break;
            case NavKey.Up: case NavKey.LB: case NavKey.Down: case NavKey.RB: { int n = Kit.Step(_g, k is NavKey.Down or NavKey.RB ? 1 : -1, _groups.Count); if (n != _g) { _g = n; Moved(); } } break;
            case NavKey.A: Choose(); break;
            case NavKey.B: CloseScreen(); return;
        }
        Invalidate();
    }

    void Moved() { _rest.Stop(); _rest.Start(); _engine.Haptic(); }

    void Choose()
    {
        var o = Sel;
        if (o == null) return;
        _engine.Haptic();
        if (o.Browse)
        {
            _pickFile(Wallpaper.PictureExts, path =>
            {
                Set(path);
                Open();
            });
            return;
        }
        Set(o.Key);
    }

    void Set(string key)
    {
        if (!Wallpaper.Opens(key)) { Toast("That picture can't be opened. Try another one"); return; }
        _engine.Config.HomeWallpaper = key;
        _engine.Config.Save();
        Wallpaper.RaiseChanged();
        Toast("Wallpaper set to " + Wallpaper.NameOf(key));
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        int t = Array.FindIndex(_tabHit, r => r.Contains(e.Location)); if (t >= 0) { _g = t; Moved(); Invalidate(); return; }
        foreach (var (r, i) in _hits) if (r.Contains(e.Location)) { if (G.Sel == i) Choose(); else { G.Sel = i; Moved(); } Invalidate(); return; }
    }
    protected override void OnMouseWheel(MouseEventArgs e) => Nav(e.Delta > 0 ? NavKey.Left : NavKey.Right);

    // ------------------------------------------------------------------ drawing

    protected override void Draw(Graphics g, float u)
    {
        if (_preview != null)
        {
            float a = M.To("show", 1, 260);
            if (a < 1) { if (_before != null) _before.Put(g); else g.Clear(Theme.L.Ink); }
            _preview.Put(g, 0, 0, a);
        }
        // a dark band under the picker, and the top corner, so words read over any picture
        var ink = Theme.L.Ink;
        var low = new RectangleF(0, 560 * u, Width, Height - 560 * u);
        using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(new RectangleF(low.X, low.Y - 1, low.Width, low.Height + 2), Color.FromArgb(0, ink), Color.FromArgb(245, ink), 90f)) g.FillRectangle(b, low);
        using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(new RectangleF(0, -1, Width, 222 * u), Color.FromArgb(190, ink), Color.FromArgb(0, ink), 90f)) g.FillRectangle(b, 0, 0, Width, 220 * u);
        Kit.Header(g, u, Width, "Wallpaper", _engine, "Now: " + Wallpaper.NameOf(Current));
        if (_groups.Count == 0) return;

        _tabHit = Kit.Tabs(g, u, 96 * u, 640 * u, _groups.Select(x => ("", x.Title)).ToArray(), _g, M);
        const float tw = 290, th = 163, gap = 28;
        var gr = G; float room = Width / u - 192;
        float want = Math.Clamp(gr.Sel * (tw + gap) - room / 2 + tw / 2, 0, Math.Max(0, gr.Items.Count * (tw + gap) - gap - room));
        float x = 96 - M.To("scroll" + _g, want, 240);
        _hits.Clear();
        for (int i = 0; i < gr.Items.Count; i++, x += tw + gap)
        {
            var o = gr.Items[i];
            float f = M.To($"pic {_g} {i}", i == gr.Sel ? 1 : 0, 170);
            var r = new RectangleF(x * u, 742 * u, tw * u, th * u);
            if (r.Right < -40 * u || r.X > Width + 40 * u) continue;
            _hits.Add((r, i));
            r = RectangleF.Inflate(r, r.Width * 0.04f * f, r.Height * 0.04f * f);
            if (o.Browse) Kit.Tile(g, r, u, f, Hue.Amber, "\uE8B7", null, 0.5f);
            else
            {
                Theme.Fill(g, r, 10 * u * Theme.L.Corner, Theme.Tile);
                if (o.Thumb != null)
                {
                    var st = g.Save(); using (var p = Theme.Round(r, 10 * u * Theme.L.Corner)) g.SetClip(p, System.Drawing.Drawing2D.CombineMode.Intersect);
                    g.DrawImage(o.Thumb, r); g.Restore(st);
                }
                Kit.CoverEdge(g, r, u, f);
                if (o.Key == Current) Kit.Knob(g, new RectangleF(r.Right - 56 * u, r.Y + 14 * u, 42 * u, 42 * u), "\uE73E", Hue.Green);
            }
            Theme.Line(g, o.Title, Theme.T(26 * u, true), Theme.Mix(Theme.L.Mist, Theme.L.Text, f), new RectangleF(x * u - 6 * u, 918 * u, (tw + 12) * u, 38 * u), 0);
        }
        Kit.Prompts(g, u, 96 * u, Height - 66 * u, ("A", Sel?.Browse == true ? "Open Files" : "Set as wallpaper"), ("LB RB", "Change group"), ("B", "Back"));
    }

    /// <summary>For checking the look without a screen: the picker over a few backgrounds.</summary>
    public void Render(string folder)
    {
        Build();
        foreach (var gr in _groups) foreach (var o in gr.Items) if (!o.Browse && o.Thumb == null) o.Thumb = Wallpaper.Render(o.Key, 384, 216, false);
        int n = 0;
        foreach (var (gi, si) in new[] { (0, 0), (0, 3), (1, 0) })
        {
            if (gi >= _groups.Count) continue;
            _g = gi; G.Sel = Math.Min(si, G.Items.Count - 1);
            var key = G.Items[G.Sel].Key;
            _preview?.Dispose(); _preview = new Layer(1920, 1080, g => { using var b = Wallpaper.Render(key, 1920, 1080, true); g.DrawImage(b, 0, 0, 1920, 1080); });
            Shot(Path.Combine(folder, $"wallpaper-{++n}.png"));
        }
        _preview?.Dispose(); _preview = null;
    }
}
