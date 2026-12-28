using SC2Switcher.Shell;

namespace SC2Switcher.UI;

/// <summary>The clips and screenshots that were saved, the newest first: watch one, or delete it.</summary>
internal sealed class ClipsScreen : ScreenForm
{
    const int Cols = 4;
    static ClipsScreen? _one;
    List<Replay.Clip> _clips = new(); bool _loaded; int _sel;
    readonly ListMotion _grid; readonly List<(RectangleF R, int I)> _hits = new();

    ClipsScreen(Engine engine) : base(engine, "My clips")
    {
        _grid = new ListMotion(M, "clips");
        IconCache.Changed += () => Later(Invalidate);
    }

    public static void Open(Engine engine)
    {
        if (_one is not { IsDisposed: false }) _one = new ClipsScreen(engine);
        _one._sel = 0; _one._loaded = false; _one._grid.Reset(); _one.OpenScreen(); _one.Reload();
    }

    void Reload() => Task.Run(Replay.Files).ContinueWith(t => Later(() => { _clips = t.Result; _loaded = true; _sel = Math.Clamp(_sel, 0, Math.Max(0, _clips.Count - 1)); Invalidate(); }));

    Replay.Clip? Cur => _sel < _clips.Count ? _clips[_sel] : null;

    public override void Nav(NavKey k)
    {
        if (AskNav(k)) return;
        int old = _sel, last = Math.Max(0, _clips.Count - 1);
        switch (k)
        {
            case NavKey.Left: _sel = Math.Max(0, _sel - 1); break;
            case NavKey.Right: _sel = Math.Min(last, _sel + 1); break;
            case NavKey.Up: if (_sel - Cols >= 0) _sel -= Cols; break;
            case NavKey.Down: if (_sel / Cols < last / Cols) _sel = Math.Min(last, _sel + Cols); break;
            case NavKey.LB: _sel = Math.Max(0, _sel - Cols * 3); break;
            case NavKey.RB: _sel = Math.Min(last, _sel + Cols * 3); break;
            case NavKey.A: Watch(); return;
            case NavKey.X: AskDelete(); return;
            case NavKey.B: CloseScreen(); return;
        }
        if (old != _sel) { _engine.Haptic(); Invalidate(); }
    }

    void Watch()
    {
        if (Cur == null) return;
        _engine.Haptic();
        ClipPlayer.Play(_engine, this, _clips, _sel, (i, gone) => { _sel = i; if (gone) Reload(); else Invalidate(); });
    }

    void AskDelete()
    {
        if (Cur is not { } c) return;
        _engine.Haptic();
        bool bin = Recycler.HasBin(c.Path);
        Ask(c.Film ? "Delete this clip?" : "Delete this screenshot?", bin ? "It goes to the Recycle Bin" : "It's gone for good", "Delete", () => { Toast(Recycler.Delete(new() { c.Path }, !bin, Handle)); Reload(); });
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        foreach (var (r, i) in _hits) if (r.Contains(e.Location)) { _sel = i; Watch(); return; }
    }
    protected override void OnMouseWheel(MouseEventArgs e) => Nav(e.Delta > 0 ? NavKey.Up : NavKey.Down);

    internal static string When(Replay.Clip c) => (c.At.Date == DateTime.Today ? "Today" : c.At.Date == DateTime.Today.AddDays(-1) ? "Yesterday" : c.At.ToString(c.At.Year == DateTime.Today.Year ? "d MMM" : "d MMM yyyy")) + ", " + c.At.ToString("t");
    static string Size2(long b) => b >= 1L << 30 ? $"{b / (double)(1L << 30):0.0} GB" : $"{Math.Max(1, b >> 20)} MB";

    protected override void Draw(Graphics g, float u)
    {
        Kit.Header(g, u, Width, "My clips", _engine, _clips.Count > 0 ? $"{_sel + 1} of {_clips.Count}" : null);
        if (!_loaded) { Kit.Loading(g, u, new RectangleF(0, 0, Width, Height), "Looking for clips", M); return; }
        if (_clips.Count == 0)
        {
            Kit.Empty(g, u, new RectangleF(0, 0, Width, Height), "No clips yet. Turn on Instant Replay, play, then save the last minutes");
            Kit.Prompts(g, u, 96 * u, Height - 66 * u, ("B", "Back")); return;
        }
        const float w = 412, gap = 26, pic = w * 9 / 16;
        float left = (Width / u - (Cols * (w + gap) - gap)) / 2;
        Kit.Grid(g, u, _grid, M, "clip", new RectangleF(left * u, 190 * u, (Cols * (w + gap) - gap) * u, 760 * u), _clips.Count, _sel, Cols, new SizeF(w, pic + 92), new SizeF(gap, gap), (i, r, f) =>
        {
            var c = _clips[i];
            if (f > 0.01f) Kit.Plate(g, RectangleF.Inflate(r, 10 * u * f, 8 * u * f), u, c.Film ? Hue.Violet : Hue.Teal, f);
            var pr = new RectangleF(r.X, r.Y, r.Width, pic * u);
            Theme.Fill(g, pr, 14 * u, Color.Black);
            if (IconCache.GetFile(c.Path, true) is { } img) Fit(g, img, pr, u);
            if (c.Film) Theme.Pic(g, "\uE768", 54 * u, Color.FromArgb(225, 255, 255, 255), pr);
            Theme.Line(g, c.Name, Theme.T(26 * u, true), Theme.Mix(Theme.L.Text, Theme.L.Lit, f), new RectangleF(r.X + 8 * u, pr.Bottom + 10 * u, r.Width - 16 * u, 36 * u));
            Theme.Line(g, When(c) + ", " + Size2(c.Size), Theme.T(23 * u), Theme.Mix(Theme.L.Mist, Theme.L.Lit, f), new RectangleF(r.X + 8 * u, pr.Bottom + 46 * u, r.Width - 16 * u, 32 * u));
        }, _hits);
        Kit.Prompts(g, u, 96 * u, Height - 66 * u, ("A", Cur is { Film: true } ? "Play" : "Look"), ("X", "Delete"), ("LB RB", "Page"), ("B", "Back"));
    }

    /// <summary>The whole picture inside a box.</summary>
    internal static void Fit(Graphics g, Image img, RectangleF box, float u)
    {
        float k = Math.Min(box.Width / img.Width, box.Height / img.Height), w = img.Width * k, h = img.Height * k;
        try { g.DrawImage(img, new RectangleF(box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h)); } catch { }
    }

    public static void Render(Engine engine, string dir)
    {
        using var s = new ClipsScreen(engine);
        s._loaded = true; s.Shot(Path.Combine(dir, "clips-none.png"));
        s._clips = Enumerable.Range(0, 10).Select(i => new Replay.Clip($@"C:\none\Hades II_replay_2026.12.{27 - i}-21.0{i}.{(i % 4 == 2 ? "png" : "mp4")}", DateTime.Today.AddDays(-i).AddHours(21), (90L + 40 * i) << 20)).ToList();
        s._sel = 1; s.Shot(Path.Combine(dir, "clips.png"));
    }
}
