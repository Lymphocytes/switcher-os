using SC2Switcher.Shell.Hub;
using SC2Switcher.UI;

namespace SC2Switcher.Shell;

/// <summary>
/// The strip along the bottom of Home. It scrolls your notifications, or food-for-thought facts and news when there
/// are none; while something downloads it becomes a progress bar, and while music plays it shows the song with its own bar.
/// The View (⧉) button acts on whatever it's showing.
/// </summary>
internal sealed class HomeBanner : System.Windows.Forms.Control
{
    public enum Kind { Ticker, Notifications, Download, Music }
    public Kind Showing { get; private set; } = Kind.Ticker;
    public float Scale = 1;
    bool _awake = true;
    /// <summary>False while something else is in front of Home: nothing scrolls or redraws then.</summary>
    public bool Awake { get => _awake; set { if (_awake == value) return; _awake = value; Run(); } }
    void Run() { if (Visible && _awake) { Refresh2(); _t.Start(); } else _t.Stop(); }
    /// <summary>The look changed.</summary>
    public void Restyle() { BackColor = Theme.L.Panel; _strip?.Dispose(); _strip = null; Invalidate(); }
    readonly System.Windows.Forms.Timer _t = new() { Interval = 33 };
    float _x;                 // marquee offset
    string _text = "";
    int _textW;
    Bitmap? _strip;           // the marquee text, drawn once
    readonly List<string> _feed = new();
    int _feedAt;
    long _feedSince;
    Image? _art; byte[]? _artBytes;

    public HomeBanner()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.L.Panel;
        _t.Tick += (_, _) => Tick();
        Hub.Hub.Changed += () => { if (Visible && _awake) Refresh2(); };
        TabStop = false;
    }

    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); Run(); }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Width > 0 && Height > 0) using (var p = Theme.Round(new RectangleF(0, 0, Width, Height), Height / 2f * Math.Min(1, Theme.L.Corner * 1.2f))) Region = new Region(p);
        _strip?.Dispose(); _strip = null;
    }

    /// <summary>What View (⧉) does right now, for the prompt.</summary>
    public string ActionLabel => Showing switch
    {
        Kind.Download => "Downloads",
        Kind.Music => Media.Current?.Playing == true ? "Pause" : "Play",
        Kind.Notifications => "Notifications",
        _ => "Next",
    };

    void Refresh2()
    {
        var k = Downloads.Active.Count > 0 ? Kind.Download
            : Media.Current is { } m && (m.Playing || m.Ours) ? Kind.Music
            : Notifs.Recent.Count > 0 ? Kind.Notifications : Kind.Ticker;
        if (k != Showing) { Showing = k; _x = 0; _strip?.Dispose(); _strip = null; }
        if (k == Kind.Notifications)
        {
            var t = string.Join("          •          ", Notifs.Recent.Take(6).Select(n => $"{n.App}: {(n.Title == n.App || n.Title.Length == 0 ? "" : n.Title.TrimEnd('.') + ". ")}{n.Body} ({Hub.Hub.Ago(n.At)})"));
            SetText(t);
        }
        else if (k == Kind.Ticker) NextFeed(false);
        Invalidate();
    }

    void SetText(string t)
    {
        if (t == _text && _strip != null) return;
        _text = t; _strip?.Dispose(); _strip = null;
    }

    void BuildFeed()
    {
        _feed.Clear();
        var cfg = Hub.Hub.Engine?.Config;
        var facts = cfg?.BannerFacts != false ? Ticker.Facts.OrderBy(_ => Random.Shared.Next()).Take(12).Select(f => "Food for thought: " + f).ToList() : new();
        var news = cfg?.BannerNews != false ? Ticker.News.Select(n => "News: " + n).ToList() : new();
        // alternate news and facts
        for (int i = 0; i < Math.Max(facts.Count, news.Count); i++)
        {
            if (i < news.Count) _feed.Add(news[i]);
            if (i < facts.Count) _feed.Add(facts[i]);
        }
        if (_feed.Count == 0) _feed.Add(DateTime.Now.ToString("dddd, MMMM d"));
    }

    /// <summary>Moves the ticker to its next item (on its own when an item has scrolled past, or with ⧉).</summary>
    public void NextFeed(bool advance)
    {
        if (_feed.Count == 0 || (advance && _feedAt >= _feed.Count - 1)) { BuildFeed(); _feedAt = 0; }
        else if (advance) _feedAt++;
        _feedAt = Math.Clamp(_feedAt, 0, _feed.Count - 1);
        SetText(_feed[_feedAt]);
        if (advance) { _x = 0; _feedSince = Environment.TickCount64; }
        Invalidate();
    }

    void Tick()
    {
        if (Showing is Kind.Ticker or Kind.Notifications)
        {
            float textArea = Width - TextLeft - 24 * Scale; // a little more than what shows, which only means a short pause
            if (_textW > textArea)
            {
                // Rest at the start, glide until the end shows, rest again. It's never empty that way.
                long now = Environment.TickCount64; float end = _textW - textArea + 48 * Scale;
                if (_x <= 0 && _restUntil == 0) _restUntil = now + 1800;
                if (now < _restUntil) return;
                if (_x >= end) { _x = 0; _restUntil = 0; if (Showing == Kind.Ticker) NextFeed(true); Invalidate(); return; }
                _x = Math.Min(end, _x + 1.6f * Scale);
                if (_x >= end) _restUntil = now + 1800;
                Invalidate(new Rectangle((int)TextLeft, 0, (int)textArea, Height)); // only the words move
            }
            else if (Showing == Kind.Ticker && Environment.TickCount64 - _feedSince > 9000) { NextFeed(true); }
        }
        else if (Environment.TickCount64 - _second >= 1000) { _second = Environment.TickCount64; Invalidate(); }
    }

    long _second, _restUntil;
    float TextLeft => Showing is Kind.Music ? Height + 8 * Scale : 72 * Scale;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Setup(g);
        g.Clear(BackColor);
        float u = Scale, h = Height;
        var tf = Theme.T(27 * u); var bf = Theme.T(27 * u, true); var sf = Theme.T(24 * u);
        // what the View button does, on the right
        float d = 36 * u, cw = Kit.ButtonWidth(g, "View", d) + 10 * u + Theme.Width(g, ActionLabel, sf), right = Width - cw - 24 * u;
        if (e.ClipRectangle.Right > right - 8 * u)
        {
            float bx = right + Kit.Button(g, "View", right, (h - d) / 2, d) + 10 * u;
            Theme.Line(g, ActionLabel, sf, Theme.L.Text, bx, h / 2);
        }
        right -= 20 * u;
        void Two(string line, string info, float frac)
        {
            float iw = Theme.Width(g, info, sf);
            Theme.Line(g, line, bf, Theme.L.Text, new RectangleF(TextLeft, 6 * u, right - TextLeft - iw - 16 * u, h * 0.56f));
            Theme.Line(g, info, sf, Theme.L.Mist, right - iw, 6 * u + h * 0.28f);
            Kit.Slider(g, new RectangleF(TextLeft, h - 18 * u, right - TextLeft, 8 * u), frac, 0, false);
        }

        switch (Showing)
        {
            case Kind.Download when Downloads.Active.Count > 0:
            {
                var dl = Downloads.Active[0];
                float frac = dl.Total > 0 ? Math.Clamp(dl.Done / (float)dl.Total, 0, 1) : 0;
                Glyph(g, "\uE896", Theme.L.Go);
                Two($"Downloading {dl.Name}", (dl.Total > 0 ? $"{frac:P0} of {Downloads.Human(dl.Total)}" : "In progress") + (Downloads.Active.Count > 1 ? $", {Downloads.Active.Count - 1} more" : ""), frac);
                break;
            }
            case Kind.Music when Media.Current is { } m:
            {
                if (Media.Art != _artBytes) { _artBytes = Media.Art; _art?.Dispose(); _art = null; try { if (_artBytes != null) using (var ms = new MemoryStream(_artBytes)) _art = new Bitmap(Image.FromStream(ms)); } catch { } }
                var ar = new RectangleF(8 * u, 8 * u, h - 16 * u, h - 16 * u);
                if (_art != null) { var st = g.Save(); using (var p = Theme.Round(ar, ar.Height / 2 * Math.Min(1, Theme.L.Corner * 1.2f))) g.SetClip(p, System.Drawing.Drawing2D.CombineMode.Intersect); g.DrawImage(_art, ar); g.Restore(st); }
                else Kit.Knob(g, ar, "\uE8D6", Hue.Pink);
                Two(m.Title + (m.Artist.Length > 0 ? ", " + m.Artist : ""), $"{(m.Playing ? "" : "Paused, ")}{Clock(m.Pos)} of {Clock(m.Len)}", m.Len.TotalSeconds > 0 ? (float)Math.Clamp(m.Pos.TotalSeconds / m.Len.TotalSeconds, 0, 1) : 0);
                break;
            }
            default:
            {
                bool notif = Showing == Kind.Notifications;
                Glyph(g, notif ? "\uEA8F" : _text.StartsWith("News") ? "\uE789" : "\uE82F", Theme.L.Knob == KnobShape.Round && Theme.L.Id != "Switcher" ? Theme.L.Mist : Theme.Knob(notif ? Hue.Amber : Hue.Teal));
                if (_strip == null)
                {
                    _textW = (int)Math.Ceiling(Theme.Width(g, _text, tf)) + 2;
                    _strip = new Bitmap(Math.Max(1, _textW + 4), Math.Max(1, (int)(40 * u)));
                    using var sg = Graphics.FromImage(_strip);
                    Theme.Setup(sg);
                    sg.Clear(BackColor);
                    Theme.Line(sg, _text, tf, Theme.L.Text, 0, _strip.Height / 2f);
                    if (_textW <= right - TextLeft) _x = 0;
                }
                var st = g.Save();
                g.SetClip(new RectangleF(TextLeft, 0, right - TextLeft, h));
                g.DrawImageUnscaled(_strip, (int)(TextLeft - _x), (int)((h - _strip.Height) / 2));
                g.Restore(st);
                if (_textW <= right - TextLeft) break;
                // soft edges
                if (_x > 0) using (var lb = new System.Drawing.Drawing2D.LinearGradientBrush(new RectangleF(TextLeft - 1, 0, 24 * u, h), BackColor, Color.FromArgb(0, BackColor), 0f)) g.FillRectangle(lb, TextLeft, 0, 22 * u, h);
                using (var rb = new System.Drawing.Drawing2D.LinearGradientBrush(new RectangleF(right - 23 * u, 0, 24 * u, h), Color.FromArgb(0, BackColor), BackColor, 0f)) g.FillRectangle(rb, right - 22 * u, 0, 22 * u, h);
                break;
            }
        }
    }

    void Glyph(Graphics g, string glyph, Color c) => Theme.Pic(g, glyph, 32 * Scale, c, new RectangleF(24 * Scale, 0, 34 * Scale, Height));

    static string Clock(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");

    /// <summary>For previews: draws the banner as it is now into a bitmap.</summary>
    public void DrawTo(Graphics g, RectangleF r)
    {
        using var bmp = new Bitmap((int)r.Width, (int)r.Height);
        Size = bmp.Size;
        Refresh2();
        using (var bg = Graphics.FromImage(bmp)) OnPaint(new PaintEventArgs(bg, new Rectangle(Point.Empty, bmp.Size)));
        using var p = Theme.Round(r, r.Height / 2);
        var st = g.Save(); g.SetClip(p); g.DrawImage(bmp, r.X, r.Y); g.Restore(st);
    }
}
