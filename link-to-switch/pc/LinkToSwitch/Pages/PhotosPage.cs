using System.Text.Json.Nodes;
using LinkCore;
using LinkToSwitch.UI;

namespace LinkToSwitch;

/// <summary>The phone's pictures: a wall of small ones, and one at a time across the whole screen.</summary>
internal sealed class PhotosPage : Page
{
    sealed record Photo(string Id, string Name, DateTime Time, int W, int H, long Size, string Album);
    public override string Glyph => "\uE91B"; public override string Title => "Photos";
    Phone? _of; Photo?[]? _all; readonly HashSet<int> _asked = new(); int _sel, _gen; ListMotion? _m; readonly List<(RectangleF R, int I)> _hits = new(); bool _big; string _why = ""; int _cols = 6; readonly HashSet<string> _saved = new();
    public override bool Whole => _big;
    const int Chunk = 90;

    public override void News(string what)
    {
        if (what == "all" && !ReferenceEquals(_of, P)) { _of = P; _all = null; _big = false; _sel = 0; _why = ""; } // the same phone after a short break goes on where it was
        if (what is "all" or "photos" && P is { On: true } p && p.Can.Contains("photos")) { _gen++; _asked.Clear(); Load(p, 0, true); }
    }
    async void Load(Phone p, int chunk, bool fresh)
    {
        if (!_asked.Add(chunk)) return; int gen = _gen;
        try
        {
            var a = await p.Ask("photos", new JsonObject { ["from"] = chunk * Chunk, ["max"] = Chunk }, 20000); if (gen != _gen) return;
            int total = (int)Math.Clamp(a.Num("total"), 0, 200_000); var keep = _all != null && _sel < _all.Length ? _all[_sel]?.Id : null; int was = _all?.Length ?? 0;
            if (!fresh && was != total) { _asked.Clear(); _asked.Add(chunk); } // photos came or went: everything else is asked for again
            if (fresh || _all == null || _all.Length != total) _all = new Photo?[total];
            int i = chunk * Chunk; foreach (var x in a.List("list")) if (i < total) _all[i++] = new Photo(x.Str("id"), x.Str("name"), Hub.Time(x), (int)x.Num("w"), (int)x.Num("h"), x.Num("size"), x.Str("album"));
            if (fresh && _sel > 0 && keep != null) { int at = Array.FindIndex(_all, x => x?.Id == keep); if (at >= 0) _sel = at; else if (_sel >= Chunk) _sel += total - was; }
            _sel = Math.Clamp(_sel, 0, Math.Max(0, total - 1)); _why = "";
        }
        catch (Exception e) { if (gen == _gen) { _asked.Remove(chunk); _why = e.Message; _all ??= Array.Empty<Photo?>(); } }
        F.Invalidate();
    }
    Photo? At(int i) { if (_all == null || i < 0 || i >= _all.Length) return null; if (_all[i] == null && P is { On: true } p) Load(p, i / Chunk, false); return _all[i]; }

    public override void Draw(Graphics g, float u, RectangleF a)
    {
        var L = Theme.L; if (!Blank.Ok(g, u, a, P, "photos", "photos")) return; var p = P!;
        if (_all == null) { Kit.Loading(g, u, a, "Getting your photos…", M); return; }
        if (_all.Length == 0) { Kit.Empty(g, u, a, _why.Length > 0 ? _why : "No photos on the phone yet"); return; }
        if (_big) { Big(g, u, a, p); return; }
        _m ??= new ListMotion(M, "photos"); _cols = Math.Max(4, (int)((a.Width / u + 20) / 288)); float cell = (a.Width / u - (_cols - 1) * 20) / _cols;
        var view = new RectangleF(a.X, a.Y + 58 * u, a.Width, a.Height - 58 * u); var now = At(_sel);
        Theme.Line(g, now != null ? now.Time.ToString("dddd d MMMM yyyy") + (now.Album.Length > 0 ? "   " + now.Album : "") : "", Theme.T(28 * u, true), L.Mist, new RectangleF(a.X, a.Y - 4 * u, a.Width - 300 * u, 44 * u)); Theme.Line(g, $"{_sel + 1} of {_all.Length}", Theme.T(26 * u), L.Mist, new RectangleF(a.Right - 300 * u, a.Y - 4 * u, 300 * u, 44 * u), 1);
        // Only the rows on screen are drawn, so a phone with 20,000 photos is as quick as one with 20.
        float rh = (cell + 20) * u; int rows = (_all.Length + _cols - 1) / _cols; _m.Show(_sel / _cols * rh, cell * u, view.Height, rows * rh - 20 * u, _sel / _cols < rows - 1 ? 20 * u : 0); float sc = _m.Now; _hits.Clear();
        var st = g.Save(); g.SetClip(new RectangleF(view.X - 30 * u, view.Y - 14 * u, view.Width + 60 * u, view.Height + 28 * u), System.Drawing.Drawing2D.CombineMode.Intersect);
        RectangleF R(int i) => new(view.X + i % _cols * rh, view.Y + i / _cols * rh - sc, cell * u, cell * u);
        for (int i = Math.Max(0, (int)(sc / rh) * _cols); i < _all.Length; i++) { var r = R(i); if (r.Y > view.Bottom + 14 * u) break; _hits.Add((r, i)); if (i != _sel) Cell(g, u, r, At(i), p, 0); }
        Cell(g, u, RectangleF.Inflate(R(_sel), 7 * u, 7 * u), now, p, 1); g.Restore(st);
    }
    void Cell(Graphics g, float u, RectangleF r, Photo? x, Phone p, float f)
    {
        var b = x == null ? null : Pics.Get(p, "thumb", x.Id, 360);
        if (b == null) Theme.Fill(g, r, 12 * u, Theme.L.Tile);
        else { float s = Math.Min(b.Width, b.Height); var st = g.Save(); using (var c = Theme.Round(r, 12 * u * Theme.L.Corner)) g.SetClip(c, System.Drawing.Drawing2D.CombineMode.Intersect); g.DrawImage(b, r, new RectangleF((b.Width - s) / 2, (b.Height - s) / 2, s, s), GraphicsUnit.Pixel); g.Restore(st); }
        if (x != null && _saved.Contains(x.Id)) { var d = new RectangleF(r.Right - 50 * u, r.Y + 10 * u, 40 * u, 40 * u); Theme.Dot_(g, d.X + 20 * u, d.Y + 20 * u, 20 * u, Theme.L.GoDeep); Theme.Pic(g, "\uE73E", 26 * u, Color.White, d); }
        if (f > 0) Kit.CoverEdge(g, r, u, f, 12);
    }
    int _dir = 1;
    void Big(Graphics g, float u, RectangleF a, Phone p)
    {
        g.Clear(Color.Black); var x = At(_sel); if (x == null) { Kit.Loading(g, u, a, "Opening…", M); return; }
        int size = (int)Math.Clamp(Math.Max(a.Width, a.Height), 800, 3840); var b = Pics.Get(p, "photo", x.Id, size); var t = b ?? Pics.Get(p, "thumb", x.Id, 360);
        float w = b?.Width ?? (x.W > 0 ? x.W : 4), h = b?.Height ?? (x.H > 0 ? x.H : 3), k = Math.Min(a.Width / w, a.Height / h); if (b != null) k = Math.Min(k, 2 * u); w *= k; h *= k; var r = new RectangleF((a.Width - w) / 2, (a.Height - h) / 2, w, h);
        if (t != null) g.DrawImage(t, r); if (b == null) M.Keep(); else if (At(_sel + _dir) is { } nx) Pics.Get(p, "photo", nx.Id, size); // the next one is ready before it's asked for
        using (var sh = new System.Drawing.Drawing2D.LinearGradientBrush(new RectangleF(0, a.Bottom - 171 * u, a.Width, 172 * u), Color.Transparent, Color.FromArgb(200, 0, 0, 0), 90f)) g.FillRectangle(sh, 0, a.Bottom - 170 * u, a.Width, 170 * u);
        Kit.Prompts(g, u, 96 * u, a.Bottom - 62 * u, ("Left Right", "Browse"), ("X", _saved.Contains(x.Id) ? "Save again" : "Save on this PC"), ("Y", b != null ? "Copy" : null), ("B", "Back"));
        Theme.Line(g, x.Time.ToString("d MMM yyyy") + "  " + x.Time.ToString("t"), Theme.T(27 * u), Color.White, new RectangleF(a.Right - 696 * u, a.Bottom - 90 * u, 600 * u, 56 * u), 1);
    }
    void Save() { if (At(_sel) is { } x && P is { } p) F.Try(async () => { await p.Ask("sendphoto", new JsonObject { ["id"] = x.Id }, 600_000); _saved.Add(x.Id); }); }
    void Copy() { if (At(_sel) is { } x && Pics.Get(P, "photo", x.Id, (int)Math.Clamp(Math.Max(F.ClientSize.Width, F.ClientSize.Height), 800, 3840)) is { } b) { using var c = new Bitmap(b.Width, b.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb); using (var g = Graphics.FromImage(c)) g.DrawImage(b, 0, 0, b.Width, b.Height); if (Clips.Put(() => Clipboard.SetImage(c))) F.Toast("Copied"); } }
    void Move(int d) { if (_all is not { Length: > 0 }) return; _dir = Math.Sign(d); _sel = Math.Abs(d) == 1 ? ListStep.Step(_sel, d, _all.Length) : _sel + d >= 0 && _sel + d < _all.Length ? _sel + d : d > 0 && _sel / _cols < (_all.Length - 1) / _cols ? _all.Length - 1 : _sel; }
    public override void Nav(NavKey k)
    {
        if (_big) switch (k) { case NavKey.Left: case NavKey.LB: Move(-1); break; case NavKey.Right: case NavKey.RB: Move(1); break; case NavKey.B: case NavKey.A: _big = false; break; case NavKey.X: Save(); break; case NavKey.Y: Copy(); break; }
        else switch (k) { case NavKey.Left: Move(-1); break; case NavKey.Right: Move(1); break; case NavKey.Up: Move(-_cols); break; case NavKey.Down: Move(_cols); break; case NavKey.A: _big = _all is { Length: > 0 }; break; case NavKey.X: Save(); break; case NavKey.Y: Win.Open(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Link to Switch")); break; case NavKey.LT: for (int i = 0; i < 4; i++) Move(-_cols); break; case NavKey.RT: for (int i = 0; i < 4; i++) Move(_cols); break; }
    }
    public override bool KeepsBumpers => _big;
    public override void Wheel(int d) => Move(_big ? d > 0 ? -1 : 1 : d > 0 ? -_cols : _cols);
    public override void Click(PointF p) { if (_big) { Move(p.X < F.ClientSize.Width / 2f ? -1 : 1); return; } foreach (var (r, i) in _hits) if (r.Contains(p)) { if (_sel == i) _big = true; else _sel = i; return; } }
    public override void Hidden() => _big = false;
    public override (string, string?)[] Prompts() => _all is not { Length: > 0 } || P is not { On: true } ? new[] { ("Y", "Open the folder"), ("LB RB", "Tabs"), ("B", (string?)"Close") } : new[] { ("A", "Look"), ("X", "Save on this PC"), ("Y", "Open the folder"), ("LT RT", "Faster"), ("B", (string?)"Close") };
}
