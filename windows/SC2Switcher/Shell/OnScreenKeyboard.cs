using System.Drawing.Drawing2D;
using SC2Switcher.Native;
using SC2Switcher.UI;

namespace SC2Switcher.Shell;

/// <summary>
/// The controller's keyboard: staggered QWERTY with number hints on the top row, a symbols page and a wide space bar.
/// D-pad/stick moves, A presses, X deletes, Y space, LB shift (twice = caps lock) or more symbols, RB ?123, ≡ Enter, B closes.
/// In live mode every key goes straight to the app in front (like a real keyboard); otherwise the text is collected
/// and returned when Enter is pressed.
/// </summary>
internal sealed class OnScreenKeyboard
{
    sealed class Key
    {
        public string Label = "", Out = "", Hint = "";
        public float W = 1;      // width in key units
        public bool Fn, Enter;   // function key colouring / accent enter
        public RectangleF R;     // layout, filled in by Paint
    }

    readonly Action _repaint;
    public bool IsOpen { get; private set; }
    /// <summary>Send each key to the app in front as it's pressed.</summary>
    public bool Live { get; set; }
    /// <summary>Show what's typed above the keys (off when the screen has its own box for it).</summary>
    public bool Strip { get; set; } = true;
    /// <summary>Show dots instead of what's typed (a password box).</summary>
    public bool Secret { get; set; }
    /// <summary>Another text box has the focus: what was typed in the last one is gone from the strip.</summary>
    public void NextBox() { _text = ""; _repaint(); }
    /// <summary>What has been typed so far.</summary>
    public string Text => _text;
    string _prompt = "", _text = "";
    int _row, _col;
    bool _shift, _caps, _symbols, _more;
    long _shiftAt;
    List<List<Key>> _rows = new();

    public OnScreenKeyboard(Action repaint) { _repaint = repaint; Build(); }

    /// <param name="capital">Start an empty box with a capital letter (not for a password).</param>
    public void Open(string prompt, string text, bool capital = true)
    {
        _prompt = prompt; _text = text; IsOpen = true;
        _symbols = false; _caps = false; _shift = capital && text.Length == 0 && !Live; _shiftAt = 0; // capitalise the first letter like a phone, for our own boxes
        Build();
        _row = Live ? 2 : 1; _col = 0; _more = false;
    }

    public void Close() => IsOpen = false;

    void Build()
    {
        Key K(string l, string? o = null, string hint = "") => new() { Label = l, Out = o ?? l, Hint = hint };
        var rows = new List<List<Key>>();
        if (Live) // typing into another app: Windows' own panels are one key away
            rows.Add(new List<Key>
            {
                new() { Label = "Emoji", Out = "{emoji}", W = 2.5f, Fn = true },
                new() { Label = "Clipboard", Out = "{clip}", W = 2.5f, Fn = true },
                new() { Label = "Voice typing", Out = "{voice}", W = 2.5f, Fn = true },
                new() { Label = "Tab", Out = "{tab}", W = 2.5f, Fn = true },
            });
        if (!_symbols)
        {
            bool up = _shift || _caps;
            string C(string s) => up ? s.ToUpperInvariant() : s;
            rows.Add("qwertyuiop".Select((ch, i) => K(C(ch.ToString()), null, ((i + 1) % 10).ToString())).ToList());
            rows.Add("asdfghjkl".Select(ch => K(C(ch.ToString()))).ToList());
            var r3 = new List<Key> { new() { Label = _caps ? "⇪" : "⇧", Out = "{shift}", W = 1.5f, Fn = true } };
            r3.AddRange("zxcvbnm".Select(ch => K(C(ch.ToString()))));
            r3.Add(new() { Label = "⌫", Out = "{bksp}", W = 1.5f, Fn = true });
            rows.Add(r3);
        }
        else
        {
            // two pages: together with the letters they hold every character on a US keyboard, so any password can be typed
            rows.Add((_more ? "~`|^=%<>{}" : "1234567890").Select(ch => K(ch.ToString())).ToList());
            rows.Add((_more ? "[]\\£€¥¢§°•" : "@#$_&-+()/").Select(ch => K(ch.ToString())).ToList());
            var r3 = new List<Key> { new() { Label = _more ? "123" : "=\\<", Out = "{more}", W = 1.5f, Fn = true } };
            r3.AddRange((_more ? "©®™×÷¿¡" : "*\"':;!?").Select(ch => K(ch.ToString())));
            r3.Add(new() { Label = "⌫", Out = "{bksp}", W = 1.5f, Fn = true });
            rows.Add(r3);
        }
        rows.Add(new List<Key>
        {
            new() { Label = _symbols ? "ABC" : "?123", Out = "{sym}", W = 1.5f, Fn = true },
            new() { Label = ",", Out = ",", Fn = true },
            new() { Label = "Space", Out = " ", W = 5 },
            new() { Label = ".", Out = ".", Fn = true },
            new() { Label = "⏎", Out = "{enter}", W = 1.5f, Enter = true },
        });
        _rows = rows;
        _row = Math.Clamp(_row, 0, _rows.Count - 1);
        _col = Math.Clamp(_col, 0, _rows[_row].Count - 1);
    }

    /// <summary>Returns the finished text when Enter is pressed, otherwise null.</summary>
    public string? Nav(NavKey k)
    {
        switch (k)
        {
            case NavKey.Left: _col = (_col - 1 + _rows[_row].Count) % _rows[_row].Count; break;
            case NavKey.Right: _col = (_col + 1) % _rows[_row].Count; break;
            case NavKey.Up: MoveRow(-1); break;
            case NavKey.Down: MoveRow(1); break;
            case NavKey.X: return Press("{bksp}");
            case NavKey.Y: return Press(" ");
            case NavKey.LB: return Press(_symbols ? "{more}" : "{shift}");
            case NavKey.RB: return Press("{sym}");
            case NavKey.Menu: return Press("{enter}");
            case NavKey.B: IsOpen = false; break;
            // Enter on a real keyboard finishes the text, like in any text box; A on the controller presses the key that's lit.
            case NavKey.A: return Press(!Live && SC2Switcher.UI.ListStep.FromKeys ? "{enter}" : _rows[_row][_col].Out);
        }
        _repaint();
        return null;
    }

    /// <summary>Up/down keep the column under the same spot, like a real staggered keyboard.</summary>
    void MoveRow(int d)
    {
        int n = Math.Clamp(_row + d, 0, _rows.Count - 1);
        if (n == _row) return;
        float cx = Center(_row, _col);
        _row = n;
        int best = 0; float bd = float.MaxValue;
        for (int i = 0; i < _rows[n].Count; i++) { float dd = Math.Abs(Center(n, i) - cx); if (dd < bd) { bd = dd; best = i; } }
        _col = best;
    }

    float Center(int r, int c)
    {
        var row = _rows[r];
        float total = row.Sum(k => k.W), x = (10 - total) / 2;
        for (int i = 0; i < c; i++) x += row[i].W;
        return x + row[c].W / 2;
    }

    /// <summary>A letter from a real keyboard goes straight into the text, exactly as typed.</summary>
    public void Type(char c) { if (!IsOpen || Live) return; _text += c; if (_shift && !_caps) { _shift = false; Build(); } _repaint(); }
    /// <summary>Backspace on a real keyboard.</summary>
    public void Erase() { if (!IsOpen || Live) return; DropLast(); _repaint(); }
    /// <summary>Takes away the last character; an emoji is two chars and goes whole.</summary>
    void DropLast() { if (_text.Length > 0) _text = _text[..^(_text.Length > 1 && char.IsSurrogatePair(_text[^2], _text[^1]) ? 2 : 1)]; }

    string? Press(string o)
    {
        switch (o)
        {
            case "{shift}":
                long now = Environment.TickCount64;
                if (_caps) { _caps = false; _shift = false; now = 0; }
                else if (now - _shiftAt < 600) { _caps = true; _shift = false; } // also when the box started with a capital, where the first press turned it off
                else _shift = !_shift;
                _shiftAt = now;
                Build();
                break;
            case "{sym}": _symbols = !_symbols; _more = false; Build(); break;
            case "{more}": _more = !_more; Build(); break;
            case "{emoji}": IsOpen = false; _repaint(); SC2Switcher.Shell.WinTools.Emoji(); return "";
            case "{clip}": IsOpen = false; _repaint(); SC2Switcher.Shell.WinTools.ClipboardHistory(); return "";
            case "{voice}": IsOpen = false; _repaint(); SC2Switcher.Shell.WinTools.VoiceTyping(); return "";
            case "{tab}": if (Live) { Input.Combo(0x09); _text = ""; Secret = true; } break; // dots until it's known what kind of box comes next
            case "{bksp}":
                DropLast();
                if (Live) Input.Combo(0x08);
                break;
            case "{enter}":
                IsOpen = false;
                if (Live) Input.Combo(0x0D);
                _repaint();
                return _text;
            default:
                _text += o;
                if (Live) Input.TypeText(o);
                _shiftAt = 0;
                if (_shift && !_caps && o != " ") { _shift = false; Build(); } // a capital can still follow a space
                break;
        }
        _repaint();
        return null;
    }

    /// <summary>How much of a 1080-high screen the keyboard takes.</summary>
    public const float Units = 480;

    /// <summary>A mouse click on a key presses it. When that was Enter the keyboard is closed and <see cref="Text"/> is what was typed.</summary>
    public bool Click(PointF p)
    {
        for (int r = 0; r < _rows.Count; r++) for (int c = 0; c < _rows[r].Count; c++) if (_rows[r][c].R.Contains(p)) { _row = r; _col = c; Press(_rows[r][c].Out); return true; }
        return false;
    }

    /// <summary>Paints the keyboard along the bottom of <paramref name="area"/>.</summary>
    public void Paint(Graphics g, Rectangle area, float u)
    {
        var L = Theme.L;
        float top = area.Bottom - Units * u, left = area.X + (area.Width - 1626 * u) / 2;
        using (var bg = new SolidBrush(L.Panel)) g.FillRectangle(bg, area.X, top, area.Width, Units * u + 1);

        float y0 = top + 34 * u;
        if (Strip)
        {
            // what you're typing: the box itself may be hidden behind the keyboard
            float my = top + 38 * u, x = left;
            var pf = Theme.T(26 * u); var tf = Theme.T(32 * u, true);
            if (_text.Length == 0) { Theme.Line(g, _prompt, pf, L.Mist, x + 14 * u, my); }
            string shown = Secret ? new string('\u2022', _text.Length) : _text;
            while (shown.Length > 4 && Theme.Width(g, shown, tf) > 1600 * u) shown = shown[Math.Max(1, shown.Length / 12)..];
            if (shown.Length > 0) { Theme.Line(g, shown, tf, L.Text, x, my); x += Theme.Width(g, shown, tf) + 3 * u; }
            using (var cb = new SolidBrush(L.Go)) g.FillRectangle(cb, x, my - 20 * u, 4 * u, 40 * u);
            y0 = top + 72 * u;
        }

        // a key is 150 by 76 units with 14 between; five rows, or a strip above, make them a little lower
        const float uw = 150, gap = 14;
        float room = area.Bottom - 82 * u - y0, gy = (_rows.Count > 4 ? 9 : gap) * u, keyH = Math.Min(76 * u, (room - (_rows.Count - 1) * gy) / _rows.Count);
        Key? picked = null;
        for (int r = 0; r < _rows.Count; r++)
        {
            var row = _rows[r];
            float x = left + (10 - row.Sum(k => k.W)) / 2 * (uw + gap) * u, y = y0 + r * (keyH + gy);
            for (int c = 0; c < row.Count; c++)
            {
                var k = row[c];
                float w = (k.W * uw + (k.W - 1) * gap) * u;
                k.R = new RectangleF(x, y, w, keyH); x += w + gap * u;
                if (r == _row && c == _col) picked = k; else DrawKey(g, k, k.R, u, false);
            }
        }
        if (picked != null) DrawKey(g, picked, RectangleF.Inflate(picked.R, 9 * u, 6 * u), u, true);

        if (Live && Kit.Keys)                  // a real keyboard's keys go to the app, so only the mouse and Esc do something here
            Kit.PromptsAt(g, u, left, area.Bottom - 38 * u, 38, 25, 32, ("A", Kit.Mouse ? "Type" : null), ("B", "Close"));
        else if (!Live && Kit.Keys && !Kit.Mouse)   // a real keyboard is in use: it types by itself, and Enter finishes
            Kit.PromptsAt(g, u, left, area.Bottom - 38 * u, 38, 25, 32, ("A", "Done"), ("B", "Close"));
        else Kit.PromptsAt(g, u, left, area.Bottom - 38 * u, 38, 25, 32, ("A", "Type"), ("X", "Delete"), ("Y", "Space"), ("LB", !_symbols ? "Shift" : _more ? "Numbers" : "More symbols"), ("RB", _symbols ? "Letters" : "Numbers"), ("Menu", "Enter"), ("B", "Close"));
    }

    void DrawKey(Graphics g, Key k, RectangleF r, float u, bool sel)
    {
        var L = Theme.L; float rad = 14 * u * L.Corner;
        bool held = k.Out == "{shift}" && (_shift || _caps);
        if (sel) Kit.Plate(g, r, u, Theme.Plate(Hue.Blue), 1, 0, 14); else Theme.Fill(g, r, rad, k.Enter ? L.GoDeep : k.Fn ? L.Well : L.Key);
        var ink = sel || k.Enter ? L.Lit : held ? L.Go : L.Text;
        string? pic = k.Out switch { "{shift}" => _caps ? "\uF012" : "\uF003", "{bksp}" => "\uF002", "{enter}" => "\uF00C", _ => null };
        if (pic != null) Theme.Pic(g, pic, 38 * u, ink, r);
        else Theme.Line(g, k.Label, Theme.T((k.Label.Length > 1 ? 27 : 38) * u, true), k.Label == "Space" && !sel ? L.Mist : ink, r, 0);
        if (k.Hint.Length > 0) Theme.Line(g, k.Hint, Theme.T(22 * u, true), sel ? L.Lit : L.Mist, new RectangleF(r.Right - 34 * u, r.Y + 4 * u, 26 * u, 28 * u), 0);
    }
}

/// <summary>
/// The controller keyboard as its own always-on-top panel that never takes focus, so keys go to the app underneath.
/// One instance is shared by Brave and by text boxes in any other app.
/// </summary>
internal sealed class ControllerKeyboard : Form, ITypesInApps, INavigable, IOverlayNav
{
    public static ControllerKeyboard? Instance;
    readonly Engine _engine;
    readonly OnScreenKeyboard _kb;
    public event Action? Closed;

    public bool NavOpen => Visible;
    public bool HoldX => true;

    public ControllerKeyboard(Engine engine)
    {
        _engine = engine;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        BackColor = Theme.L.Panel;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Opaque, true);
        SetStyle(ControlStyles.StandardDoubleClick, false); // the same key twice quickly is two letters
        _kb = new OnScreenKeyboard(Invalidate) { Live = true };
        _look.Tick += (_, _) => Look();
    }

    // While it's open: is it a password box, and is it still the same box? Asked here because the pop-up can be off or the box picked by the browser controls.
    readonly System.Windows.Forms.Timer _look = new() { Interval = 250 };
    int _asking, _opened; bool _placed; string _box = "";

    void Look()
    {
        if (Interlocked.Exchange(ref _asking, 1) != 0) return; // the last question isn't answered yet
        int opened = _opened;
        Task.Run(() =>
        {
            try
            {
                var (_, pid, key) = Uia.FocusInfo();
                bool secret = Uia.FocusIsPassword; var rect = Uia.LastFocusRect;
                if (pid != 0 && pid != Environment.ProcessId) BeginInvoke(() => { if (Visible && opened == _opened) Looked(key, secret, rect); });
            }
            catch { }
            finally { Volatile.Write(ref _asking, 0); }
        });
    }

    void Looked(string key, bool secret, Rectangle rect)
    {
        if (_box.Length > 0 && key != _box) _kb.NextBox();
        _box = key;
        if (_kb.Secret != secret) { _kb.Secret = secret; Invalidate(); }
        if (!_placed) { _placed = true; var at = Place(rect); if (at != Bounds) Bounds = at; }
    }

    /// <summary>Along the bottom, or at the top when the text box is low on the screen and would be hidden.</summary>
    Rectangle Place(Rectangle box)
    {
        var b = Screen.PrimaryScreen!.Bounds; int h = (int)(OnScreenKeyboard.Units * _u);
        bool top = box.Height > 0 && box.Height < b.Height / 2 && box.Bottom > b.Bottom - h - 10 && box.Top > b.Top + h;
        return top ? new Rectangle(b.Left, b.Top, b.Width, h) : new Rectangle(b.Left, b.Bottom - h, b.Width, h);
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x80 | 0x08000000 | 0x8; return cp; }
    }

    public void Open(string prompt)
    {
        _u = Kit.Unit(Screen.PrimaryScreen!.Bounds.Size);
        // With the pop-up off nobody has kept track of the box: Look finds it and moves the keyboard if needed.
        Bounds = Place(_engine.Config.AutoKeyboard ? Uia.LastFocusRect : Rectangle.Empty);
        _opened++; _placed = false; _box = ""; _kb.Secret = false;
        _kb.Open(prompt, "");
        if (!Visible) Show();
        Win.SetWindowPos(Handle, Win.HWND_TOPMOST, 0, 0, 0, 0, Win.SWP_NOMOVE | Win.SWP_NOSIZE | Win.SWP_NOACTIVATE | Win.SWP_SHOWWINDOW);
        _engine.PushNav(this);
        Invalidate();
        Look(); _look.Start();
    }

    public void CloseKeyboard()
    {
        if (!Visible) return;
        _look.Stop();
        _kb.Close();
        _engine.PopNav(this);
        Hide();
        Closed?.Invoke();
    }

    public void Nav(NavKey k)
    {
        _kb.Nav(k);
        if (!_kb.IsOpen) CloseKeyboard();
        else Invalidate();
    }

    float _u = 1;
    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Setup(e.Graphics);
        _kb.Paint(e.Graphics, new Rectangle(0, 0, Width, Height), _u);
    }
    protected override void OnMouseClick(MouseEventArgs e) { if (e.Button == MouseButtons.Right) { CloseKeyboard(); return; } if (_kb.Click(e.Location) && !_kb.IsOpen) CloseKeyboard(); }
}
