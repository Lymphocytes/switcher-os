using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using SC2Switcher.Native;
using SC2Switcher.UI;

namespace SC2Switcher.Shell;

/// <summary>
/// A click-through, never-focused window drawn with real transparency (soft shadows, see-through panels),
/// for things that sit on top of Brave without taking the keyboard away from it.
/// </summary>
internal abstract class LayeredWindow : Form
{
    protected LayeredWindow()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
    }

    protected virtual bool ClickThrough => true;
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80 | 0x08000000 | 0x8 | 0x80000 | (ClickThrough ? 0x20 : 0); // TOOLWINDOW NOACTIVATE TOPMOST LAYERED (TRANSPARENT)
            return cp;
        }
    }

    [StructLayout(LayoutKind.Sequential)] struct BLEND { public byte Op, Flags, Alpha, Format; }
    [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct SZ { public int W, H; }
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref PT pos, ref SZ size, IntPtr src, ref PT srcPos, int key, ref BLEND blend, int flags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);

    /// <summary>Puts a 32-bit picture (with alpha) on screen at this position and size.</summary>
    protected void Present(Bitmap bmp, int x, int y, byte opacity = 255)
    {
        if (!IsHandleCreated) CreateHandle();
        IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), hb = IntPtr.Zero, old = IntPtr.Zero;
        try
        {
            hb = bmp.GetHbitmap(Color.FromArgb(0));
            old = SelectObject(mem, hb);
            var size = new SZ { W = bmp.Width, H = bmp.Height };
            var pos = new PT { X = x, Y = y };
            var src = new PT();
            var blend = new BLEND { Op = 0, Flags = 0, Alpha = opacity, Format = 1 };
            UpdateLayeredWindow(Handle, screen, ref pos, ref size, mem, ref src, 0, ref blend, 2);
        }
        finally
        {
            if (old != IntPtr.Zero) SelectObject(mem, old);
            if (hb != IntPtr.Zero) DeleteObject(hb);
            DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen);
        }
    }

    protected void KeepOnTop() => Win.SetWindowPos(Handle, Win.HWND_TOPMOST, 0, 0, 0, 0, Win.SWP_NOMOVE | Win.SWP_NOSIZE | Win.SWP_NOACTIVATE | Win.SWP_SHOWWINDOW);

    protected static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath(); float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }

    /// <summary>A soft drop shadow under a rounded shape.</summary>
    protected static void Shadow(Graphics g, RectangleF r, float rad, float spread, int alpha)
    {
        for (int i = 6; i >= 1; i--)
        {
            float grow = spread * i / 6;
            using var p = Round(RectangleF.Inflate(new RectangleF(r.X, r.Y + spread * 0.35f, r.Width, r.Height), grow, grow), rad + grow);
            using var b = new SolidBrush(Color.FromArgb(alpha / 6, 0, 0, 0));
            g.FillPath(b, p);
        }
    }
}

/// <summary>
/// The Xbox-style pointer for the browser: a soft, see-through disc with a shadow. It grows and turns into a ring
/// over links, shows a text bar over text boxes, and squeezes while A is held. Size changes are animated.
/// </summary>
internal sealed class BrowserCursor : LayeredWindow
{
    bool _link, _text, _down;
    float _grow, _press;     // animated 0..1
    int _x, _y;
    long _last;
    readonly System.Windows.Forms.Timer _anim = new() { Interval = 15 };
    const int Box = 96;

    public BrowserCursor()
    {
        _anim.Tick += (_, _) => Animate();
    }

    float Scale => DeviceDpi / 96f;

    public void ShowAt(int x, int y)
    {
        _x = x; _y = y;
        if (!Visible) Show();
        Draw();
        KeepOnTop();
        _anim.Start();
    }

    /// <summary>Back above the browser window.</summary>
    public void Raise() { if (Visible) KeepOnTop(); }

    public new void Hide() { _anim.Stop(); base.Hide(); }

    public void MoveTo(int x, int y, bool link, bool text, bool down)
    {
        bool changed = link != _link || text != _text || down != _down || x != _x || y != _y;
        _link = link; _text = text; _down = down; _x = x; _y = y;
        if (changed) Draw();
    }

    void Animate()
    {
        long now = Environment.TickCount64;
        float dt = Math.Clamp((now - _last) / 1000f, 0.001f, 0.05f); _last = now;
        float tg = _link ? 1 : 0, tp = _down ? 1 : 0;
        bool dirty = false;
        if (Math.Abs(_grow - tg) > 0.01f) { _grow += (tg - _grow) * Math.Min(1, dt * 16); dirty = true; } else _grow = tg;
        if (Math.Abs(_press - tp) > 0.01f) { _press += (tp - _press) * Math.Min(1, dt * 22); dirty = true; } else _press = tp;
        if (dirty) Draw();
    }

    void Draw()
    {
        float s = Scale;
        int size = (int)(Box * s);
        using var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            float c = size / 2f;
            float d = (22 + 18 * _grow) * s * (1 - 0.18f * _press);
            var r = new RectangleF(c - d / 2, c - d / 2, d, d);
            // shadow
            for (int i = 5; i >= 1; i--)
            {
                float gr = 2.2f * i * s;
                using var sb = new SolidBrush(Color.FromArgb(14, 0, 0, 0));
                g.FillEllipse(sb, RectangleF.Inflate(new RectangleF(r.X, r.Y + 2 * s, r.Width, r.Height), gr, gr));
            }
            // body: solid light disc normally, a see-through ring over links
            int fillA = (int)(235 - 150 * _grow);
            using (var fill = new SolidBrush(Color.FromArgb(fillA, 245, 245, 245))) g.FillEllipse(fill, r);
            using (var ring = new Pen(Color.FromArgb(255, 255, 255, 255), (2 + 1.5f * _grow) * s)) g.DrawEllipse(ring, r);
            using (var inner = new Pen(Color.FromArgb((int)(120 * (1 - _grow)), 20, 20, 20), 1.2f * s)) g.DrawEllipse(inner, RectangleF.Inflate(r, -2.2f * s, -2.2f * s));
            if (_grow > 0.5f)
            {
                using var dot = new SolidBrush(Color.FromArgb((int)(255 * (_grow - 0.5f) * 2), 255, 255, 255));
                g.FillEllipse(dot, c - 3 * s, c - 3 * s, 6 * s, 6 * s);
            }
            if (_text)
            {
                using var p = new Pen(Color.FromArgb(230, 20, 20, 20), 2.2f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLine(p, c, c - d * 0.28f, c, c + d * 0.28f);
            }
        }
        Present(bmp, _x - size / 2, _y - size / 2);
    }
}

/// <summary>
/// The browser's own controller menu: a box to search or type an address, and a tile for everything a browser's toolbar does.
/// It's drawn over the page and never takes focus, so the keys it sends land in the browser.
/// </summary>
internal sealed class BrowserMenu : LayeredWindow
{
    public sealed record Btn(string Title, string Glyph, Hue Hue, Action Run);

    /// <summary>In the corner: fewer, wider tiles that leave out what there's no room for.</summary>
    bool Compact => Kit.Unit(_area.Size) < 0.55f * Kit.Unit(Screen.PrimaryScreen!.Bounds.Size);
    int Cols => Compact ? 3 : 5;
    Btn[] _items = Array.Empty<Btn>(); // the first one is the search box
    int _sel;
    string _page = "";
    Rectangle _area;
    Bitmap? _bmp;

    public void Open(string pageTitle, Rectangle area, Btn[] items)
    {
        _page = pageTitle; _area = area; _items = items; _sel = 0;
        if (!Visible) Show();
        Draw();
        KeepOnTop();
    }

    public bool IsOpen => Visible;
    public new void Close() { if (Visible) Hide(); _bmp?.Dispose(); _bmp = null; }

    /// <summary>True when the key was used by the menu.</summary>
    public bool Nav(NavKey k)
    {
        if (!Visible) return false;
        int was = _sel, tiles = _items.Length - 1, t = _sel - 1;
        switch (k)
        {
            case NavKey.Left: if (t > 0 && t % Cols > 0) _sel--; break;
            case NavKey.Right: if (t >= 0 && t % Cols < Cols - 1 && t < tiles - 1) _sel++; break;
            case NavKey.Up: if (t >= 0) _sel = t < Cols ? 0 : _sel - Cols; break;
            case NavKey.Down: if (t < 0) _sel = 1; else if (t / Cols < (tiles - 1) / Cols) _sel = Math.Min(_sel + Cols, tiles); break;
            case NavKey.A: { var b = _items[_sel]; Close(); b.Run(); return true; }
            case NavKey.B: case NavKey.Menu: Close(); UiSound.Back(); return true;
        }
        if (_sel != was) { UiSound.Move(); Draw(); }
        return true;
    }

    void Draw()
    {
        if (_bmp == null || _bmp.Size != _area.Size) { _bmp?.Dispose(); _bmp = new Bitmap(_area.Width, _area.Height, PixelFormat.Format32bppPArgb); }
        using (var g = Graphics.FromImage(_bmp)) Paint(g);
        Present(_bmp, _area.X, _area.Y);
    }

    void Paint(Graphics g)
    {
        g.Clear(Color.FromArgb(242, Theme.L.Ink)); // the page still shows through a little
        Theme.Setup(g);
        if (Compact) { PaintSmall(g); return; }
        float u = Kit.Unit(_area.Size), w = _area.Width;
        float right = Kit.Clock(g, u, w, null) - 40 * u;
        Theme.Line(g, _page.Length > 0 ? _page : "Web browser", Theme.H(72 * u), Theme.L.Text, new RectangleF(96 * u, 54 * u, right - 96 * u, 92 * u));
        Kit.Field(g, new RectangleF(96 * u, 176 * u, w - 192 * u, 92 * u), u, "", _items[0].Title, _sel == 0 ? 1 : 0);
        for (int pass = 0; pass < 2; pass++) // the picked tile last, over its neighbours
            for (int i = 1; i < _items.Length; i++)
            {
                if ((i == _sel) != (pass == 1)) continue;
                int c = (i - 1) % Cols, row = (i - 1) / Cols; float f = pass;
                var r = new RectangleF((96 + c * 351) * u, (322 + row * 215) * u, 322 * u, 186 * u);
                if (f > 0) r.Inflate(10 * u, 6 * u);
                Theme.Fill(g, r, 16 * u * Theme.L.Corner, Theme.L.Tile);
                if (f > 0) Kit.Plate(g, r, u, _items[i].Hue);
                float d = 58 * u;
                Theme.Pic(g, _items[i].Glyph, d, f > 0 ? Theme.L.Lit : Kit.OnTile(_items[i].Hue), new RectangleF(r.X + 26 * u, r.Y + 26 * u, d, d));
                Theme.Line(g, _items[i].Title, Theme.T(31 * u, true), f > 0 ? Theme.L.Lit : Theme.L.Text, new RectangleF(r.X + 26 * u, r.Bottom - 66 * u, r.Width - 42 * u, 46 * u));
            }
        Kit.Prompts(g, u, 96 * u, _area.Height - 66 * u, ("A", "Select"), ("LB RB", "Switch tab"), ("B", "Close"));
    }

    void PaintSmall(Graphics g)
    {
        int rows = (_items.Length + 1) / 3;
        float hu = 138 + rows * 116 + 22, u = Math.Min(_area.Width / 1133f, _area.Height / hu);
        float x0 = (_area.Width - 1133 * u) / 2, y0 = (_area.Height - hu * u) / 2;
        Kit.Field(g, new RectangleF(x0 + 40 * u, y0 + 30 * u, 1053 * u, 84 * u), u, "", _items[0].Title, _sel == 0 ? 1 : 0);
        for (int pass = 0; pass < 2; pass++)
            for (int i = 1; i < _items.Length; i++)
            {
                if ((i == _sel) != (pass == 1)) continue;
                var r = new RectangleF(x0 + (40 + (i - 1) % 3 * 356) * u, y0 + (138 + (i - 1) / 3 * 116) * u, 341 * u, 102 * u);
                if (pass > 0) r.Inflate(6 * u, 4 * u);
                Theme.Fill(g, r, 16 * u * Theme.L.Corner, Theme.L.Tile);
                if (pass > 0) Kit.Plate(g, r, u, _items[i].Hue);
                float d = 42 * u, cy = r.Y + r.Height / 2;
                Theme.Pic(g, _items[i].Glyph, d, pass > 0 ? Theme.L.Lit : Kit.OnTile(_items[i].Hue), new RectangleF(r.X + 22 * u, cy - d / 2, d, d));
                Theme.Line(g, _items[i].Title, Theme.T(29 * u, true), pass > 0 ? Theme.L.Lit : Theme.L.Text, new RectangleF(r.X + 80 * u, cy - 23 * u, r.Width - 92 * u, 46 * u));
            }
    }

    /// <summary>For previews: the menu over a picture, without showing anything on screen.</summary>
    public void RenderPreview(string pageTitle, Rectangle area, Btn[] items, Image backdrop, string file, int sel)
    {
        _page = pageTitle; _area = area; _items = items; _sel = sel;
        using var menu = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(menu)) Paint(g);
        using var bmp = new Bitmap(area.Width, area.Height);
        using (var g = Graphics.FromImage(bmp)) { g.DrawImage(backdrop, 0, 0, area.Width, area.Height); g.DrawImageUnscaled(menu, 0, 0); }
        bmp.Save(file);
    }
}

/// <summary>A strip of button prompts along the bottom of the browser that fades away after a few seconds.</summary>
internal sealed class BrowserHints : LayeredWindow
{
    readonly System.Windows.Forms.Timer _t = new() { Interval = 30 };
    long _until; float _alpha;
    Rectangle _area;
    Bitmap? _strip; // drawn once, then only faded

    public BrowserHints() { _t.Tick += (_, _) => Step(); }

    public void Flash(Rectangle area, bool own, int ms = 5000)
    {
        _area = area;
        _until = Environment.TickCount64 + ms;
        _strip?.Dispose(); _strip = Strip(area, own);
        if (!Visible) Show();
        Put();
        KeepOnTop();
        _t.Start();
    }

    public void HideNow() { _t.Stop(); _alpha = 0; if (Visible) Hide(); _strip?.Dispose(); _strip = null; }

    void Step()
    {
        float target = Environment.TickCount64 < _until ? 1 : 0, was = _alpha;
        _alpha += (target - _alpha) * 0.18f;
        if (target == 0 && _alpha < 0.02f) { HideNow(); return; }
        if (target == 1 && _alpha > 0.99f) _alpha = 1;
        if (_alpha != was) Put();
    }

    void Put() { if (_strip != null) Present(_strip, _area.X, _area.Bottom - _strip.Height, (byte)(255 * Math.Clamp(_alpha, 0, 1))); }

    static Bitmap Strip(Rectangle area, bool own)
    {
        float u = Kit.Unit(area.Size); int w = area.Width, h = (int)(170 * u);
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);
        using (var bg = new LinearGradientBrush(new RectangleF(0, -1, w, h + 2), Color.FromArgb(0, Theme.L.Ink), Color.FromArgb(240, Theme.L.Ink), 90f) { Blend = new Blend { Positions = new[] { 0f, .45f, 1f }, Factors = new[] { 0f, .85f, 1f } } }) g.FillRectangle(bg, 0, 0, w, h);
        Theme.Setup(g);
        Kit.PromptsAt(g, u, 60 * u, h - 56 * u, 42, 27, 32, ("A", "Click"), ("B", "Back"), ("X", "Right-click"), ("Y", "Search or address"), ("Menu", "Browser menu"), ("LB RB", "Tabs"), ("View", own ? "All tabs" : "Show these again"));
        return bmp;
    }

    /// <summary>For checking the look.</summary>
    public static void RenderPreview(Image backdrop, string file)
    {
        using var bmp = new Bitmap(backdrop, 1920, 1080); using var st = Strip(new Rectangle(0, 0, 1920, 1080), true);
        using (var g = Graphics.FromImage(bmp)) g.DrawImageUnscaled(st, 0, 1080 - st.Height);
        bmp.Save(file);
    }
}

/// <summary>A small card over the browser window while you size or place it.</summary>
internal sealed class PipHint : LayeredWindow
{
    static PipHint? _f;
    string _title = ""; (string, string?)[] _keys = Array.Empty<(string, string?)>(); string _stick = "";

    public static void Show(Rectangle pip, string title, string stick, params (string, string?)[] keys)
    {
        _f ??= new PipHint();
        _f._title = title; _f._stick = stick; _f._keys = keys;
        if (!_f.Visible) _f.Show();
        Move(pip);
    }

    public static void Move(Rectangle pip)
    {
        if (_f is not { Visible: true }) return;
        var scr = Screen.FromRectangle(pip).Bounds;
        using var bmp = _f.Card(Kit.Unit(scr.Size));
        // over the window, but always on the screen
        int x = Math.Clamp(pip.Left + (pip.Width - bmp.Width) / 2, scr.Left, scr.Right - bmp.Width), y = Math.Clamp(pip.Top + (pip.Height - bmp.Height) / 2, scr.Top, scr.Bottom - bmp.Height);
        _f.Present(bmp, x, y);
        _f.KeepOnTop();
    }

    public new static void Hide() { if (_f is { Visible: true }) ((Form)_f).Hide(); }

    Bitmap Card(float u)
    {
        var bmp = new Bitmap((int)(560 * u), (int)(236 * u), PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent); Theme.Setup(g);
        var r = new RectangleF(4 * u, 4 * u, bmp.Width - 8 * u, bmp.Height - 8 * u);
        Theme.Fill(g, r, 18 * u * Theme.L.Corner, Color.FromArgb(244, Theme.L.Panel));
        Theme.Ring(g, r, 18 * u * Theme.L.Corner, Theme.L.Edge, 3 * u);
        Theme.Line(g, _title, Theme.H(44 * u), Theme.L.Text, new RectangleF(36 * u, 26 * u, 490 * u, 56 * u));
        Theme.Line(g, _stick, Theme.T(27 * u), Theme.L.Mist, new RectangleF(36 * u, 88 * u, 490 * u, 40 * u));
        Kit.PromptsAt(g, u, 36 * u, 178 * u, 44, 28, 30, _keys);
        return bmp;
    }

    /// <summary>For checking the look.</summary>
    public static void RenderPreview(string file)
    {
        using var h = new PipHint { _title = "Resize", _stick = "Left stick changes the size", _keys = new (string, string?)[] { ("A", "Keep it"), ("B", "Cancel") } };
        using var bmp = h.Card(1); bmp.Save(file);
    }
}
