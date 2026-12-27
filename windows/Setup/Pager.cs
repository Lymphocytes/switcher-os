using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace SwitcherOSSetup;

/// <summary>One line on a page: something to choose, a switch, or (Hold) something that needs the button held down.</summary>
sealed class Row
{
    public string Title = "", Sub = "";
    public Func<bool>? Get; public Action<bool>? Set;   // a switch
    public Action? Run;
    public bool Hold;                                   // erasing things: hold the button for two seconds
}

/// <summary>A page: either rows to choose from, or steps of work in progress.</summary>
sealed class Screen
{
    public string Title = "", Sub = "";
    public List<Row> Rows = new();
    public string[]? Steps; public int Step; public int Percent = -1;
    public string Note = "";
    public string? Read; public int Top;                // a long text to read instead of rows, and the line at the top of the page
    public Action? Back;
    public bool NoReport;                               // the report pages themselves
    public int Lit;                                     // how many of the four switches are flipped
}

/// <summary>
/// The setup window. Drawn like Switcher OS itself and driven the same way: controller (Xbox ones directly, others as
/// keyboard through Steam or their own software), arrow keys and Enter, or the mouse.
/// </summary>
sealed class Pager : Form
{
    Screen _s = new(); int _sel; double _hold; bool _okDown, _pad;
    bool _armed;                                        // a Hold row only counts a press that began on it, never one carried over from the page or row before
    readonly System.Windows.Forms.Timer _t = new() { Interval = 33 };
    readonly PrivateFontCollection _fonts = new();
    readonly FontFamily _regular, _bold;
    uint _last; long _repeatAt;
    readonly bool _full;

    static readonly Color Ink = C(0x070d2b), Tile = C(0x1a2766), TextC = C(0xf4f6ff), Mist = C(0xb3bfec), Go = C(0x23d366), GoDeep = C(0x0b8f42), Blue = C(0x1c5ce0), Red = C(0xcf3026), Key = C(0x25337c), Well = C(0x18235c), Dim = C(0x47549a);
    static Color C(int h) => Color.FromArgb(255, (h >> 16) & 255, (h >> 8) & 255, h & 255);

    public Pager(bool fullScreen)
    {
        _full = fullScreen;
        Text = "Switcher OS Setup";
        try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); } catch { }
        BackColor = Ink; DoubleBuffered = true; KeyPreview = true;
        AutoScaleMode = AutoScaleMode.None;
        if (fullScreen)
        {
            // The whole screen, taskbar included: on a first sign-in Windows opens its Start menu and taskbar over a merely maximized window.
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; Bounds = System.Windows.Forms.Screen.PrimaryScreen!.Bounds; TopMost = true;
            Shown += (_, _) => { Bounds = System.Windows.Forms.Screen.PrimaryScreen!.Bounds; Activate(); };
        }
        else
        {
            var wa = System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea;
            // Bigger on a big screen: a 4K TV is read from the couch.
            int h = Math.Min(wa.Height - 80, Math.Max(900, wa.Height * 4 / 5)), w = Math.Min(wa.Width - 80, h * 16 / 9);
            ClientSize = new Size(w, w * 9 / 16); StartPosition = FormStartPosition.CenterScreen; MinimumSize = new Size(960, 540);
        }
        foreach (var name in new[] { "main-r.ttf", "main-b.ttf" })
        {
            using var st = typeof(Pager).Assembly.GetManifestResourceStream(name);
            if (st == null) continue;
            var bytes = new byte[st.Length]; st.ReadExactly(bytes);
            var mem = Marshal.AllocCoTaskMem(bytes.Length); Marshal.Copy(bytes, 0, mem, bytes.Length);
            _fonts.AddMemoryFont(mem, bytes.Length);
        }
        _regular = _fonts.Families.FirstOrDefault(f => f.IsStyleAvailable(FontStyle.Regular)) ?? new FontFamily("Segoe UI");
        _bold = _fonts.Families.FirstOrDefault(f => f.IsStyleAvailable(FontStyle.Bold)) ?? _regular;
        _t.Tick += (_, _) => Tick(); _t.Start();
        Resize += (_, _) => Invalidate();
    }

    /// <summary>Shows a page. Safe from any thread.</summary>
    public void Show(Screen s)
    {
        if (!InvokeRequired && Instead?.Invoke(s) == true) return;
        if (InvokeRequired) { BeginInvoke(() => Show(s)); return; }
        _s = s; _sel = 0; _first = 0; _hold = 0; _armed = false; Invalidate();
    }
    /// <summary>"Report a problem": there on every page (X on a controller, F1 on a keyboard, or a click on its hint).</summary>
    public Action? Report;
    public Screen Now => _s;
    /// <summary>True while setup is changing things: closing the window then asks first.</summary>
    public Func<bool>? Busy;
    bool _leaving;
    /// <summary>Closes the window without asking.</summary>
    public void Leave() { _leaving = true; Close(); }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_leaving && e.CloseReason == CloseReason.UserClosing && Busy?.Invoke() == true)
            e.Cancel = MessageBox.Show(this, "Setup is still working. If you close it now, things are left half done.\n\nClose it anyway?", "Switcher OS Setup", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes;
        base.OnFormClosing(e);
    }
    RectangleF _reportHint;
    public void Redraw() { if (IsHandleCreated) BeginInvoke(Invalidate); }

    // ------------------------------------------------------------------ input

    [StructLayout(LayoutKind.Sequential)] struct XState { public uint Packet; public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
    [DllImport("xinput1_4.dll")] static extern uint XInputGetState(uint index, out XState state);

    uint PadBits()
    {
        uint bits = 0;
        try
        {
            for (uint i = 0; i < 4; i++)
                if (XInputGetState(i, out var st) == 0)
                {
                    if ((st.Buttons & 1) != 0 || st.LY > 16000) bits |= 1;
                    if ((st.Buttons & 2) != 0 || st.LY < -16000) bits |= 2;
                    if ((st.Buttons & 0x1000) != 0) bits |= 4;
                    if ((st.Buttons & 0x2000) != 0) bits |= 8;
                    if ((st.Buttons & 0x4000) != 0) bits |= 16;
                }
        }
        catch { }
        return bits;
    }

    void Tick()
    {
        uint bits = ContainsFocus || _full ? PadBits() : 0;
        if (bits != 0 && !_pad) { _pad = true; Invalidate(); }
        uint fresh = bits & ~_last; long now = Environment.TickCount64;
        if ((fresh & 1) != 0) { Move(-1); _repeatAt = now + 400; }
        else if ((fresh & 2) != 0) { Move(1); _repeatAt = now + 400; }
        else if ((bits & 3) != 0 && now > _repeatAt) { Move((bits & 1) != 0 ? -1 : 1); _repeatAt = now + 130; }
        if (_s.Read != null && (bits & 3) != 0 && ((fresh & 3) != 0 || now >= _scrollAt)) { Scroll((bits & 1) != 0 ? -1 : 1); _scrollAt = now + ((fresh & 3) != 0 ? 400 : 60); }
        if ((fresh & 8) != 0) _s.Back?.Invoke();
        if ((fresh & 16) != 0) Report?.Invoke();
        var row = Current;
        bool held = (bits & 4) != 0 || _okDown;
        if (row is { Hold: true })
        {
            if (!held && (ContainsFocus || _full)) _armed = true;
            if (held && _armed) { _hold += 1.7; Invalidate(); if (_hold >= 100) { _hold = 0; _okDown = false; row.Run?.Invoke(); } }
            else if (_hold > 0) { _hold = 0; Invalidate(); }
        }
        else { _armed = false; if ((fresh & 4) != 0) Choose(); }
        _last = bits;
    }

    Row? Current => _sel >= 0 && _sel < _s.Rows.Count ? _s.Rows[_sel] : null;
    void Move(int by) { if (_s.Rows.Count == 0) return; _sel = Math.Clamp(_sel + by, 0, _s.Rows.Count - 1); _hold = 0;
        _first = Math.Clamp(_first, Math.Max(0, _sel - Rooms + 1), _sel); Invalidate(); }
    void Choose()
    {
        var r = Current; if (r == null || r.Hold) return;
        if (r.Set != null && r.Get != null) r.Set(!r.Get()); else r.Run?.Invoke();
        Invalidate();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (_pad) { _pad = false; Invalidate(); }
        switch (e.KeyCode)
        {
            case Keys.Up: Move(-1); Scroll(-1); break;
            case Keys.Down: Move(1); Scroll(1); break;
            case Keys.Enter: case Keys.Space: if (Current is { Hold: true }) _okDown = true; else if (!_okDown) { _okDown = true; Choose(); } break;
            case Keys.Escape: case Keys.Back: _s.Back?.Invoke(); break;
            case Keys.F1: Report?.Invoke(); break;
        }
        e.Handled = true;
    }
    protected override void OnKeyUp(KeyEventArgs e) { if (e.KeyCode is Keys.Enter or Keys.Space) _okDown = false; }
    protected override bool IsInputKey(Keys k) => true;

    protected override void OnMouseMove(MouseEventArgs e) { int i = RowAt(e.Location); if (i >= 0 && i != _sel) { _sel = i; _hold = 0; Invalidate(); } }
    protected override void OnMouseDown(MouseEventArgs e) { if (_reportHint.Contains(e.Location)) { Report?.Invoke(); return; } if (_backHint.Contains(e.Location)) { _s.Back?.Invoke(); return; } int i = RowAt(e.Location); if (i < 0) return; _sel = i; if (_s.Rows[i].Hold) _okDown = true; else Choose(); }
    protected override void OnMouseUp(MouseEventArgs e) => _okDown = false;
    protected override void OnMouseWheel(MouseEventArgs e) { if (e.Delta != 0) Move(e.Delta > 0 ? -1 : 1); }
    /// <summary>Another window came in front: it gets the key or button going up, so a hold ends here and has to begin again.</summary>
    protected override void OnDeactivate(EventArgs e) { _okDown = false; _armed = false; _hold = 0; Invalidate(); base.OnDeactivate(e); }

    // ------------------------------------------------------------------ drawing

    float S => Math.Min(ClientSize.Width / 1920f, ClientSize.Height / 1080f);
    float P(float v) => v * S;
    const int Rooms = 6;                                // rows that fit on a page
    int _first;                                         // the topmost row on screen. Only choosing with the buttons or the wheel scrolls: a list that scrolls under the mouse can't be clicked
    int First => _first;
    bool Tight => _s.Rows.Count > 5;                    // six rows end above the key hints only when they sit closer together
    RectangleF RowRect(int i) => new(P(140), P(320) + (i - First) * P(Tight ? 106 : 116), ClientSize.Width - P(280), P(Tight ? 98 : 104));
    int RowAt(Point p) { for (int i = First; i < _s.Rows.Count && i < First + Rooms; i++) if (RowRect(i).Contains(p)) return i; return -1; }

    static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath(); float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure();
        return p;
    }
    static void Fill(Graphics g, RectangleF r, float rad, Color c) { using var p = Round(r, rad); using var b = new SolidBrush(c); g.FillPath(b, p); }
    Font F(float size, bool bold = false) => new(bold ? _bold : _regular, P(size), bold && _bold == _regular || bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
    void Txt(Graphics g, string s, Font f, Color c, RectangleF r, StringAlignment h = StringAlignment.Near, bool wrap = false)
    {
        using var b = new SolidBrush(c);
        using var sf = new StringFormat { Alignment = h, LineAlignment = wrap ? StringAlignment.Near : StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
        if (!wrap) sf.FormatFlags |= StringFormatFlags.NoWrap;
        g.DrawString(s, f, b, r, sf); f.Dispose();
    }

    RectangleF _backHint; long _scrollAt;
    /// <summary>Asked before a page is shown: true when it's kept for later instead.</summary>
    public Func<Screen, bool>? Instead;

    /// <summary>Moves through a text to read. Nothing to do on other pages.</summary>
    void Scroll(int by) { if (_s.Read == null) return; _s.Top = Math.Max(0, _s.Top + by * 2); Invalidate(); }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x020A && _s.Read != null) { Scroll(-Math.Sign((short)(m.WParam.ToInt64() >> 16))); return; }   // the wheel
        base.WndProc(ref m);
    }

    List<string> _lines = new(); (string?, float) _linesFor;

    /// <summary>A text to read, from the line at the top of the page on, with a bar that shows where you are.</summary>
    void PaintText(Graphics g, Screen s, RectangleF r)
    {
        using var f = F(24); float high = P(34);
        if (_linesFor != (s.Read, r.Width)) { _lines = Wrap(g, s.Read!, f, r.Width - P(40)); _linesFor = (s.Read, r.Width); }
        int fit = Math.Max(1, (int)(r.Height / high)), last = Math.Max(0, _lines.Count - fit);
        s.Top = Math.Min(s.Top, last);
        for (int i = 0; i < fit && s.Top + i < _lines.Count; i++) Txt(g, _lines[s.Top + i], F(24), TextC, new RectangleF(r.X, r.Y + i * high, r.Width - P(20), high));
        if (last == 0) return;
        float bar = Math.Max(P(40), r.Height * fit / _lines.Count);
        Fill(g, new RectangleF(r.Right - P(8), r.Y + (r.Height - bar) * s.Top / last, P(8), bar), P(4), Mist);
    }

    /// <summary>The text in lines that fit, broken at spaces where it can be.</summary>
    static List<string> Wrap(Graphics g, string text, Font f, float width)
    {
        var l = new List<string>();
        foreach (var raw in text.Replace("\r\n", "\n").Replace('\t', ' ').Split('\n'))
        {
            var rest = raw.TrimEnd();
            while (rest.Length > 0 && g.MeasureString(rest, f).Width > width)
            {
                int lo = 1, hi = rest.Length;
                while (lo < hi) { int mid = (lo + hi + 1) / 2; if (g.MeasureString(rest[..mid], f).Width <= width) lo = mid; else hi = mid - 1; }
                int cut = rest.LastIndexOf(' ', lo - 1);
                if (cut < lo / 2) cut = lo;
                l.Add(rest[..cut]); rest = "    " + rest[cut..].TrimStart();
            }
            l.Add(rest);
        }
        return l;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(Ink);
        float w = ClientSize.Width, x = P(140);
        // the four switches from the logo
        float sw = P(46), sh = P(96), gap = P(14), sx = w - P(140) - (4 * sw + 3 * gap), sy = P(96);
        Fill(g, new RectangleF(sx - P(18), sy - P(18), 4 * sw + 3 * gap + P(36), sh + P(36)), P(11), Well);
        for (int i = 0; i < 4; i++)
        {
            bool lit = i < _s.Lit;
            Fill(g, new RectangleF(sx + i * (sw + gap), sy, sw, sh), P(6), lit ? GoDeep : Key);
            Fill(g, new RectangleF(sx + i * (sw + gap) + P(6), lit ? sy + P(6) : sy + sh - P(46), sw - P(12), P(40)), P(4), lit ? Go : Mist);
        }
        Txt(g, _s.Title, F(64, true), TextC, new RectangleF(x, P(90), w - P(560), P(96)));
        Txt(g, _s.Sub, F(27), Mist, new RectangleF(x, P(196), w - P(620), P(110)), wrap: true);

        if (_s.Read != null) PaintText(g, _s, new RectangleF(x, P(210), w - P(280), ClientSize.Height - P(350)));
        else if (_s.Steps == null && _s.Note.Length > 0 && _s.Rows.Count <= 4)
        {
            float ny = P(320) + _s.Rows.Count * P(116) + P(20);
            Txt(g, _s.Note, F(23), Mist, new RectangleF(x, ny, w - P(280), ClientSize.Height - P(130) - ny), wrap: true);
        }

        if (_s.Steps != null)
        {
            for (int i = 0; i < _s.Steps.Length; i++)
            {
                float y = P(320) + i * P(84);
                Fill(g, new RectangleF(x, y + P(14), P(36), P(36)), P(18), i < _s.Step ? Go : i == _s.Step ? Blue : Key);
                string t = _s.Steps[i] + (i == _s.Step && _s.Percent >= 0 ? $"   {_s.Percent}%" : "");
                Txt(g, t, F(i == _s.Step ? 34 : 27, i == _s.Step), i < _s.Step ? Go : i == _s.Step ? TextC : Dim, new RectangleF(x + P(64), y, w - P(400), P(64)));
            }
            Txt(g, _s.Note, F(23), Dim, new RectangleF(x, P(320) + _s.Steps.Length * P(84) + P(20), w - P(280), P(200)), wrap: true);
        }
        for (int i = First; i < _s.Rows.Count && i < First + Rooms; i++)
        {
            var r = _s.Rows[i]; var rc = RowRect(i); bool on = i == _sel;
            Fill(g, rc, P(11), r.Hold ? C(0x47201c) : on ? Blue : Tile);
            if (r.Hold && on && _hold > 0) { g.SetClip(new RectangleF(rc.X, rc.Y, rc.Width * (float)_hold / 100, rc.Height)); Fill(g, rc, P(11), Red); g.ResetClip(); }
            if (r.Hold && on) { using var pen = new Pen(TextC, P(3)); using var path = Round(rc, P(11)); g.DrawPath(pen, path); }
            float tw = rc.Width - P(72) - (r.Get != null ? P(130) : 0);
            if (r.Sub.Length > 0)
            {
                Txt(g, r.Title, F(34, true), TextC, new RectangleF(rc.X + P(36), rc.Y + P(12), tw, P(48)));
                Txt(g, r.Sub, F(25), on ? TextC : Mist, new RectangleF(rc.X + P(36), rc.Y + P(56), tw, P(40)));
            }
            else Txt(g, r.Title, F(34, true), TextC, new RectangleF(rc.X + P(36), rc.Y, tw, rc.Height), r.Hold ? StringAlignment.Center : StringAlignment.Near);
            if (r.Get != null)
            {
                bool v = r.Get(); var track = new RectangleF(rc.Right - P(140), rc.Y + P(28), P(96), P(48));
                Fill(g, track, P(24), v ? GoDeep : Key); Fill(g, new RectangleF(v ? track.Right - P(44) : track.X + P(4), track.Y + P(4), P(40), P(40)), P(20), v ? Go : Mist);
            }
        }
        // what the buttons do
        float hx = x, hy = ClientSize.Height - P(110);
        void Hint(string key, string label)
        {
            float d = _pad ? P(44) : P(key.Length > 3 ? 92 : 70);
            Fill(g, new RectangleF(hx, hy, d, P(44)), _pad ? P(22) : P(6), Key);
            Txt(g, key, F(24, true), TextC, new RectangleF(hx, hy, d, P(44)), StringAlignment.Center);
            using var f = F(27); float lw = g.MeasureString(label, f).Width;
            Txt(g, label, F(27), Mist, new RectangleF(hx + d + P(12), hy, lw + 8, P(44)));
            hx += d + P(12) + lw + P(40);
        }
        if (_s.Rows.Count > 0) Hint(_pad ? "A" : "Enter", Current is { Hold: true } ? "Hold" : Current?.Get != null ? "Switch" : "Choose");
        if (_s.Read != null) Hint(_pad ? "+" : "\u2191\u2193", "Scroll");
        if (_s.Back != null) { float from = hx; Hint(_pad ? "B" : "Esc", "Back"); _backHint = new RectangleF(from, hy, hx - from, P(44)); } else _backHint = RectangleF.Empty;
        if (Report != null && !_s.NoReport) { float from = hx; Hint(_pad ? "X" : "F1", "Report a problem"); _reportHint = new RectangleF(from, hy, hx - from, P(44)); } else _reportHint = RectangleF.Empty;
    }
}
