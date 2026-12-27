using System.Drawing.Drawing2D;



namespace LinkToSwitch.UI;

/// <summary>
/// The controller's keyboard: staggered QWERTY with number hints on the top row, a symbols page and a wide space bar.
/// D-pad/stick moves, A presses, X deletes, Y space, LB shift (twice = caps lock) or more symbols, RB ?123, LT and RT the cursor, ≡ Enter, B closes.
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
    /// <summary>Show what's typed above the keys (off when the screen has its own box for it).</summary>
    public bool Strip { get; set; } = true;
    /// <summary>What has been typed so far.</summary>
    public string Text => _text;
    string _prompt = "", _text = "";
    int _row, _col, _at; // _at: where in the text the next letter goes
    /// <summary>Where the cursor is in <see cref="Text"/>.</summary>
    public int At => _at;
    bool _shift, _caps, _symbols, _more;
    long _shiftAt;
    List<List<Key>> _rows = new();

    public OnScreenKeyboard(Action repaint) { _repaint = repaint; Build(); }

    public void Open(string prompt, string text)
    {
        _prompt = prompt; _text = text; _at = text.Length; IsOpen = true;
        _symbols = _more = false; _caps = false; _shift = text.Length == 0; // capitalise the first letter like a phone, for our own boxes
        Build();
        _row = 1; _col = 0;
    }

    public void Close() => IsOpen = false;

    void Build()
    {
        Key K(string l, string? o = null, string hint = "") => new() { Label = l, Out = o ?? l, Hint = hint };
        var rows = new List<List<Key>>();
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
            case NavKey.LT: Cursor(-1); return null;
            case NavKey.RT: Cursor(1); return null;
            case NavKey.B: IsOpen = false; break;
            case NavKey.A: return Press(_rows[_row][_col].Out);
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

    /// <summary>The place one whole character before or after the cursor, so an emoji is never cut in two.</summary>
    int Next(int d)
    {
        var e = System.Globalization.StringInfo.ParseCombiningCharacters(_text);
        return d < 0 ? e.LastOrDefault(x => x < _at) : e.Where(x => x > _at).DefaultIfEmpty(_text.Length).First();
    }
    /// <summary>Moves the cursor by one character; int.MinValue and int.MaxValue go to the start and the end.</summary>
    public void Cursor(int d) { _at = d == int.MinValue ? 0 : d == int.MaxValue ? _text.Length : Next(d); _repaint(); }
    /// <summary>Takes away the character after the cursor.</summary>
    public void Delete() { if (_at < _text.Length) _text = _text.Remove(_at, Next(1) - _at); _repaint(); }
    void Put(string s) { _text = _text.Insert(_at, s); _at += s.Length; }

    string? Press(string o)
    {
        switch (o)
        {
            case "{shift}":
                long now = Environment.TickCount64;
                if (_caps) { _caps = false; _shift = false; }
                else if (_shift && now - _shiftAt < 600) { _caps = true; _shift = false; }
                else _shift = !_shift;
                _shiftAt = now;
                Build();
                break;
            case "{sym}": _symbols = !_symbols; _more = false; Build(); break;
            case "{more}": _more = !_more; Build(); break;
            case "{bksp}":
                if (_at > 0) { int a = Next(-1); _text = _text.Remove(a, _at - a); _at = a; }
                break;
            case "{enter}":
                IsOpen = false;
                _repaint();
                return _text;
            default:
                Put(o);
                if (_shift && !_caps) { _shift = false; Build(); }
                break;
        }
        _repaint();
        return null;
    }

    /// <summary>A key on a real keyboard. Returns the finished text on Enter, otherwise null.</summary>
    public string? Typed(char c)
    {
        if (c == '\r') return Press("{enter}");
        if (c == '\b') return Press("{bksp}");
        if (char.IsControl(c)) return null;
        Put(c.ToString()); if (_shift && !_caps) { _shift = false; Build(); }
        _repaint(); return null;
    }
    public void Paste(string s) { Put(s); _repaint(); }

    /// <summary>How much of a 1080-high screen the keyboard takes.</summary>
    public const float Units = 480;

    /// <summary>A mouse click on a key presses it.</summary>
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
            // the part around the cursor, when it's too long for one line
            string shown = _text[.._at], rest = _text[_at..Math.Min(_text.Length, _at + 200)]; float room1 = (rest.Length > 0 ? 1200 : 1600) * u;
            while (shown.Length > 4 && Theme.Width(g, shown, tf) > room1) shown = shown[Math.Max(1, shown.Length / 12)..];
            if (shown.Length > 0) { Theme.Line(g, shown, tf, L.Text, x, my); x += Theme.Width(g, shown, tf) + 3 * u; }
            if (rest.Length > 0) { var st = g.Save(); g.SetClip(new RectangleF(x, my - 30 * u, left + 1626 * u - x, 60 * u), CombineMode.Intersect); Theme.Line(g, rest, tf, L.Text, x + 4 * u, my); g.Restore(st); }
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

        if (Kit.Keys) { Kit.PromptsAt(g, u, left, area.Bottom - 38 * u, 38, 25, 32, ("Enter", "Done"), ("Left Right", "Move the cursor"), ("Esc", "Close")); return; }
        Kit.PromptsAt(g, u, left, area.Bottom - 38 * u, 38, 25, 32, ("A", "Type"), ("X", "Delete"), ("Y", "Space"), ("LB", _symbols ? "Symbols" : "Shift"), ("RB", _symbols ? "Letters" : "Numbers"), ("LT RT", "Cursor"), ("Menu", "Enter"), ("B", "Close"));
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

