using SC2Switcher.Controller;
using SC2Switcher.Mapping;

namespace SC2Switcher.UI;

/// <summary>How the layout editor looks, and the mouse.</summary>
internal sealed partial class LayoutScreen
{
    readonly List<(RectangleF R, int I)> _hits = new(), _sideHits = new(), _cellHits = new(); readonly List<int> _map = new();
    RectangleF[] _tabHits = Array.Empty<RectangleF>(); readonly List<(RectangleF R, int I)> _navHits = new(); readonly Dictionary<int, RectangleF> _gearHits = new(), _barHits = new();
    Hue PageHue => Top.Id is "edit" ? Sections[_section].Hue : Top.Id switch { "layouts" or "games" => Hue.Violet, "command" or "timing" => Hue.Amber, "menu" => Hue.Amber, "controller" or "menubutton" or "settings" => Hue.Blue, "app" => Hue.Grey, _ => Hue.Teal };

    protected override void Draw(Graphics g, float u)
    {
        var p = Top; _navHits.Clear(); _cellHits.Clear(); _gearHits.Clear(); _barHits.Clear(); _tabHits = Array.Empty<RectangleF>();
        string? note = p.Id switch { "view" => _l.Name, "edit" => (Games ? WhoseText + ", " : "") + (_set.Parent != null ? "layer " : "") + _set.Name, "settings" or "layouts" when Games => WhoseText, "icon" or "pick" or "command" or "source" or "gates" or "timing" or "menu" when _set.Parent != null || _l.Sets.Count > 1 => "in " + _set.Name, _ => null };
        Kit.Header(g, u, Width, p.Title, _engine, note);
        switch (p.Id)
        {
            case "view": DrawView(g, u); break;
            case "pick": DrawPick(g, u); break;
            case "icon": DrawIcons(g, u); break;
            case "test": DrawTest(g, u); break;
            default: DrawRows(g, u, p); break;
        }
        DrawSide(g, u);
        if (_listen != null) DrawListen(g, u);
        if (_kb.IsOpen)
        {
            using (var db = new SolidBrush(Color.FromArgb(150, Theme.L.Ink))) g.FillRectangle(db, ClientRectangle);
            _kb.Paint(g, ClientRectangle, u);
        }
    }

    // ------------------------------------------------------------------ the whole controller

    void DrawView(Graphics g, float u)
    {
        var L = Theme.L; float y = 164 * u, down = 0;
        if (Games) { DrawOnly(g, u, 158 * u); y = 254 * u; down = 1; }
        if (_for is For.Pad or For.Keys) _tabHits = Kit.Tabs(g, u, 96 * u, y, new[] { ("\uE7FC", "As a controller"), ("\uE765", "As keyboard & mouse") }, _for == For.Pad ? 0 : 1, M, "vtab");
        else Theme.Line(g, ForText, Theme.T(29 * u, true), L.Mist, 96 * u, y + 32 * u);
        // The two buttons beside the tabs.
        float bx = Width - 96 * u;
        foreach (var (id, text, glyph) in (Games ? new[] { (-3, "Settings", "\uE713") } : Array.Empty<(int, string, string)>()).Concat(new[] { (-2, "Layouts", "\uE8A5"), (-1, "Edit layout", "\uE8AC") }))
        {
            var f = Theme.T(30 * u, true); float w = Theme.Width(g, text, f) + 112 * u; bx -= w; var r = new RectangleF(bx, y, w, 66 * u); float s = M.To("btn" + id, _over == id ? 1 : 0, 170);
            Theme.Fill(g, r, 33 * u * Math.Min(1, L.Corner * 1.2f), Theme.Mix(L.Tile, L.GoDeep, s)); if (s > 0.01f) Theme.Ring(g, r, 33 * u * Math.Min(1, L.Corner * 1.2f), Theme.Fade(L.Text, s * .8f), 3 * u);
            Theme.Pic(g, glyph, 30 * u, Theme.Mix(L.Text, Color.White, s), new RectangleF(r.X + 28 * u, r.Y + 18 * u, 30 * u, 30 * u)); Theme.Line(g, text, f, Theme.Mix(L.Text, Color.White, s), r.X + 72 * u, r.Y + r.Height / 2);
            _navHits.Add((r, id)); bx -= 16 * u;
        }

        // The drawing in the middle, and what every part does on both sides.
        float aw = 700 * u; var art = PadArt.Box((Width - aw) / 2, (300 + 60 * down) * u, aw); string lit = _over >= 0 ? PartOf(Callouts[_over].Slot) : "", gyro = _over >= 0 ? Callouts[_over].Slot : "";
        PadArt.Draw(g, art, k => M.To("part " + k, Has(lit, k) || gyro == "Gyro" ? 1 : 0, 200));
        int left = Callouts.Count(c => c.Left); float top = (262 + 72 * down) * u, rh = (66 - 8 * down) * u, cw = 490 * u;
        for (int i = 0; i < Callouts.Length; i++)
        {
            var (slot, l) = Callouts[i]; int n = l ? i : i - left; float cy = top + n * rh + (l ? rh : 0); var r = new RectangleF(l ? 80 * u : Width - 80 * u - cw, cy, cw, rh - 6 * u);
            float s = M.To("call" + i, _over == i ? 1 : 0, 170); if (s > 0.01f) Kit.Plate(g, r, u, Hue.Blue, s, 0, 14);
            _navHits.Add((r, i));
            string name = Slots.Sources.Contains(slot) ? SourceName(slot) : SlotName(slot).Split(" (")[0], does = Does(slot); var nf = Theme.T(23 * u); var df = Theme.T(27 * u, true); bool none = does == "\u2014";
            var mist = Theme.Mix(L.Mist, L.Lit, s); var ink = Theme.Fade(Theme.Mix(L.Text, L.Lit, s), none ? .45f : 1); float nw = 158 * u;
            Theme.Line(g, name, nf, mist, new RectangleF(r.X + 18 * u, r.Y, nw, r.Height)); Theme.Line(g, does, df, ink, new RectangleF(r.X + 18 * u + nw, r.Y, r.Width - nw - 34 * u, r.Height));
        }
        if (lit.Length > 0)
        {
            // A line from the row to the part it's about.
            var c = Callouts[_over]; int n = c.Left ? _over : _over - left; float ly = top + n * rh + (c.Left ? rh : 0) + rh / 2 - 3 * u, lx = c.Left ? 80 * u + cw + 10 * u : Width - 90 * u - cw; var to = PadArt.At(art, lit.Split(' ')[0]);
            using var pen = new Pen(Theme.Fade(L.Go, .8f), 3 * u) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round }; float mid = c.Left ? art.X - 10 * u : art.Right + 10 * u;
            g.DrawLines(pen, new[] { new PointF(lx, ly), new PointF(mid, ly), to }); Theme.Dot_(g, lx, ly, 5 * u, L.Go);
        }
        float sy = art.Bottom + (60 - 20 * down) * u; bool here = !Games || Fits(ModeNow, _for);
        Theme.Line(g, Games ? _l.Name : ForText, Theme.T(30 * u, true), L.Text, new RectangleF(art.X - 20 * u, sy, aw + 40 * u, 44 * u), 0);
        string state = !Games ? InUse ? "This layout is on" : "Off. The first change turns it on" : here ? "On in " + ModeName(ModeNow) + " mode" : ModeNow == Mode.Off ? "Steam has the controller now. Change that in Settings" : "Used after you pick " + (_for == For.Keys ? "keyboard & mouse" : "Xbox or PlayStation") + " mode in Settings";
        Theme.Line(g, state, Theme.T(25 * u), here && (Games || InUse) ? L.Mist : Theme.Warn, new RectangleF(art.X - 20 * u, sy + 44 * u, aw + 40 * u, 38 * u), 0);
        if (_l.Sets.Count + _l.Layers.Count > 1) Theme.Line(g, (_set.Parent != null ? "Layer: " : "Action set: ") + _set.Name, Theme.T(27 * u), L.Mist, new RectangleF(art.X, sy + 84 * u, aw, 40 * u), 0);
        Kit.Prompts(g, u, 96 * u, Height - 66 * u, ("A", _over switch { -4 => _exe == null ? "Pick a game" : Only ? "Turn off" : "Turn on", -3 => "Settings", -2 => "Layouts", _ => "Edit" }), ("LB RB", _for is For.Pad or For.Keys ? "Other mode" : null), ("X", "Layouts"), ("Menu", Games ? "Settings" : null), ("Y", _l.Sets.Count + _l.Layers.Count > 1 ? "Sets and layers" : null), ("B", _onClose != null && _leave == null ? "Done" : "Back"));
    }
    static bool Has(string parts, string k) => parts.Length > 0 && (parts == k || (' ' + parts + ' ').Contains(' ' + k + ' '));

    // ------------------------------------------------------------------ a page of rows

    void DrawRows(Graphics g, float u, PageAt p)
    {
        var L = Theme.L; bool edit = p.Id == "edit"; float x = 74 * u, y = 190 * u, w = 1040 * u;
        if (edit)
        {
            // The parts of the controller, down the left.
            for (int i = 0; i < Sections.Length; i++)
            {
                var r = new RectangleF(74 * u, y + i * 72 * u, 330 * u, 66 * u); float s = M.To("sec" + i, i == _section ? 1 : 0, 170); if (s > 0.01f) Theme.Fill(g, r, 33 * u * Math.Min(1, L.Corner * 1.2f), Theme.Fade(L.Text, s));
                var c = Theme.Mix(L.Mist, L.Ink, s); Theme.Pic(g, Sections[i].Glyph, 32 * u, c, new RectangleF(r.X + 24 * u, r.Y + 17 * u, 32 * u, 32 * u)); Theme.Line(g, Sections[i].Name, Theme.T(28 * u, true), c, new RectangleF(r.X + 72 * u, r.Y, r.Width - 80 * u, r.Height)); _navHits.Add((r, 100 + i));
            }
            x = 440 * u; w = 800 * u;
        }
        var rows = new List<RowLook>(); _map.Clear(); int sel = 0; var hue = PageHue;
        for (int i = 0; i < p.Rows.Count; i++)
        {
            var r = p.Rows[i]; if (r.Group != "") { rows.Add(new RowLook { Header = r.Group }); _map.Add(-1); }
            if (i == p.Sel) sel = rows.Count;
            int at = i; string v = ""; try { v = r.Value(); } catch { }
            var it = new RowLook
            {
                Title = r.Label, Sub = r.Note, Glyph = r.Glyph, Hue = hue, Key = p.Id + i + r.Label, On = r.Kind == Kind.Toggle ? r.On?.Invoke() : null, Level = r.Kind == Kind.Slider ? r.Fraction?.Invoke() : null, Slid = b => _barHits[at] = b,
                Value = r.Kind == Kind.Toggle ? "" : v, End = r.Gear != null ? null : r.Options is { Count: > 2 } || r.OptionHelp != null ? "\uE70D" : r.Kind == Kind.Line && v.Length == 0 && r.Glyph != "\uE710" ? "\uE76C" : null,
                Dim = r.Dim && r.Kind != Kind.Input,
            };
            if (r.Gear != null || r.Indent) { var look = it; bool ind = r.Indent, gear = r.Gear != null, faint = r.Dim && r.Kind == Kind.Input; it.Paint = (gg, rr, f) => GearRow(gg, rr, u, look, f, gear, ind, faint, at, p); }
            rows.Add(it); _map.Add(i);
        }
        Kit.List(g, u, p.List, M, new RectangleF(x, y, w, Height - y - 126 * u), rows, sel, _hits, 74, 16, true, 46, 28, 22);

        var cur = p.Sel < p.Rows.Count ? p.Rows[p.Sel] : null;
        float px = edit ? 1300 * u : 1190 * u, pw = Width - px - 96 * u, ty = 210 * u; string part = cur?.Part ?? ""; bool all = part == "" && (edit && _section == 6 || p.Id == "source" && p.Title.StartsWith("Gyro"));
        if (cur?.Bar is { } bars) ty = DrawBars(g, u, new RectangleF(px, 230 * u, pw, 0), bars) + 30 * u;
        else if (p.Id == "menu" && MenuOfPage(p) is { } vm) { var pr = new RectangleF(px, 210 * u, pw, pw * 9 / 16); Theme.Fill(g, pr, 16 * u, Color.FromArgb(150, L.Well)); int pick = cur?.Slot is { } ms && MenuSlot(ms) is { } mm ? mm.At < 0 ? -2 : mm.At : -1; MenuArt.Draw(g, pr, vm, pick, _l, 1); ty = pr.Bottom + 28 * u; }
        else if (p.Id is "layouts" or "games" or "app") ty = 230 * u;
        else
        {
            PadArt.Draw(g, PadArt.Box(px, 210 * u, pw), k => M.To("part " + k, Has(part, k) || all ? 1 : 0, 220), Theme.Knob(hue).GetBrightness() < .4f ? L.Go : Theme.Knob(hue)); ty = 210 * u + pw / 1.7f + 30 * u;
        }
        if (cur != null)
        {
            string name = cur.Slot != null ? SlotTitle(cur.Slot) : cur.Label; Theme.Para(g, name, Theme.H(38 * u), L.Text, new RectangleF(px, ty, pw, 100 * u)); ty += Math.Min(Theme.Tall(g, name, Theme.H(38 * u), pw), 100 * u) + 10 * u;
            if (cur.Kind == Kind.Input && Look(cur.Slot!).Commands is { } cs && cur.At < cs.Count) { var what = Say(cs[cur.At]); Theme.Para(g, what, Theme.T(29 * u, true), Theme.Knob(hue).GetBrightness() < .4f ? L.Go : Theme.Knob(hue), new RectangleF(px, ty, pw, 120 * u)); ty += Math.Min(Theme.Tall(g, what, Theme.T(29 * u, true), pw), 120 * u) + 10 * u; }
            if (cur.Help.Length > 0) Theme.Para(g, cur.Help, Theme.T(27 * u), L.Mist, new RectangleF(px, ty, pw, 300 * u));
        }
        if (_kb.IsOpen || _side != null) return;
        bool g1 = p.Gear && cur?.Gear != null;
        Kit.Prompts(g, u, 96 * u, Height - 66 * u, ("A", cur == null || cur.Kind is Kind.Info or Kind.Slider ? null : g1 ? "More" : cur.Kind == Kind.Toggle ? "Change" : cur.Kind == Kind.Input ? "Pick a command" : cur.Options != null ? "Choose" : "Open"),
            ("Left Right", cur?.Gear != null ? null : cur?.Adjust != null && cur.Kind != Kind.Toggle ? "Change" : null), ("Right", cur?.Gear != null && !g1 ? "More" : null), ("X", cur?.Remove != null ? cur.Kind == Kind.Choice ? "Same as the set" : "Remove" : null),
            ("LB RB", edit ? "Section" : null), ("Y", edit ? _l.Sets.Count + _l.Layers.Count > 1 ? "Other set" : "Action sets" : null), ("B", _pages.Count == 1 && _onClose != null ? "Done" : "Back"));
    }
    VirtualMenu? MenuOfPage(PageAt p) { foreach (var r in p.Rows) if (r.Slot != null && MenuSlot(r.Slot) is { } m) return m.Menu; return null; }

    void GearRow(Graphics g, RectangleF r, float u, RowLook it, float f, bool gear, bool indent, bool faint, int at, PageAt p)
    {
        var L = Theme.L; if (indent) { r.X += 36 * u; r.Width -= 36 * u; }
        float gw = gear ? 68 * u : 0; bool on = p.Gear && at == p.Sel; var body = new RectangleF(r.X, r.Y, r.Width - gw, r.Height);
        if (faint) { var v = it.Value; it.Value = null; Kit.Row(g, body, u, it, f, M, 46, 28, 22); it.Value = v; var vf = Theme.T(27 * u, true); float vw = Math.Min(Theme.Width(g, v ?? "", vf) + 2, body.Width * .5f); Theme.Line(g, v ?? "", vf, Theme.Fade(Theme.Mix(L.Mist, L.Lit, f), .55f), new RectangleF(body.Right - 24 * u - vw, body.Y, vw, body.Height), 1); }
        else Kit.Row(g, body, u, it, f, M, 46, 28, 22);
        if (!gear) return;
        var c = new RectangleF(r.Right - gw - 4 * u, r.Y + r.Height / 2 - 27 * u, 54 * u, 54 * u); float s = M.To("gear " + p.Id + at, on ? 1 : 0, 150); if (s > 0.01f) Theme.Fill(g, c, 27 * u, Theme.Fade(L.Text, s));
        Theme.Pic(g, "\uE713", 28 * u, Theme.Mix(Theme.Mix(L.Mist, L.Lit, f), L.Ink, s), new RectangleF(c.X + 13 * u, c.Y + 13 * u, 28 * u, 28 * u)); _gearHits[at] = c;
    }

    /// <summary>Stretches of time one under the other: the press, and when each command is on.</summary>
    float DrawBars(Graphics g, float u, RectangleF r, (double From, double To, double Most, string Text)[] bars)
    {
        var L = Theme.L; float y = r.Y;
        for (int i = 0; i < bars.Length; i++)
        {
            var b = bars[i]; Theme.Line(g, b.Text, Theme.T(25 * u, i > 0), i == 0 ? L.Mist : L.Text, new RectangleF(r.X, y, r.Width, 36 * u)); y += 40 * u;
            Theme.Fill(g, new RectangleF(r.X, y, r.Width, 26 * u), 13 * u, Color.FromArgb(110, L.Well)); float x0 = (float)(b.From / b.Most) * r.Width, x1 = (float)(b.To / b.Most) * r.Width;
            Theme.Fill(g, new RectangleF(r.X + x0, y, Math.Max(26 * u, x1 - x0), 26 * u), 13 * u, i == 0 ? Theme.Fade(L.Mist, .6f) : Theme.Knob(PictureHues[(i - 1) % PictureHues.Length])); y += 46 * u;
        }
        Theme.Line(g, $"0 to {bars[0].Most / 1000:0.0} seconds, for a press of one second", Theme.T(22 * u), L.Mist, new RectangleF(r.X, y, r.Width, 32 * u)); return y + 40 * u;
    }

    // ------------------------------------------------------------------ picking a command

    void DrawPick(Graphics g, float u)
    {
        var L = Theme.L; _tabHits = Kit.Tabs(g, u, 96 * u, 164 * u, PickTabs, _pickTab, M, "ctab", true); var items = PickItems(); string tab = PickTabs[_pickTab].Label;
        if (items.Count == 0) { Kit.Empty(g, u, new RectangleF(0, 300 * u, Width, 500 * u), "Add another action set or a layer first, under Action sets and Action layers"); }
        else
        {
            float cols = items.Max(i => i.X + i.W), rowsN = items.Max(i => i.Y) + 1, left = 96 * u, wide = Width - 192 * u, gap = 10 * u, cw = wide / cols, ch = Math.Min(82 * u, (Height - 256 * u - 140 * u) / rowsN);
            bool keys = tab == "Keyboard"; _pickSel = Math.Clamp(_pickSel, 0, items.Count - 1);
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i]; var r = new RectangleF(left + it.X * cw, 262 * u + it.Y * ch, it.W * cw - gap, ch - gap); _cellHits.Add((r, i)); float s = M.To($"cell {tab} {i}", i == _pickSel ? 1 : 0, 130); bool now = it.What == _pickWas;
                if (s > 0.01f) r.Inflate(5 * u * s, 5 * u * s); float rad = 14 * u * Math.Min(1.4f, L.Corner * 1.2f); Theme.Fill(g, r, rad, Theme.Mix(L.Tile, Theme.Plate(Hue.Blue), s)); if (now || s > 0.01f) Theme.Ring(g, r, rad, now && s < .5f ? L.Go : Theme.Fade(L.Text, .85f * s), 3 * u);
                float dot = 0; if (it.What.StartsWith("Light:") && int.TryParse(it.What[6..], System.Globalization.NumberStyles.HexNumber, null, out int rgb)) { dot = 44 * u; var c = Color.FromArgb(255, Math.Min(255, (rgb >> 16 & 255) * 3), Math.Min(255, (rgb >> 8 & 255) * 3), Math.Min(255, (rgb & 255) * 3)); Theme.Dot_(g, r.X + 34 * u, r.Y + r.Height / 2, 13 * u, c); }
                var col = Theme.Mix(L.Text, L.Lit, s); string text = tab is "Narrator" or "Light" && it.Text.Contains(": ") ? it.Text[(it.Text.IndexOf(": ") + 2)..] is var t && t.Length > 0 ? char.ToUpperInvariant(t[0]) + t[1..] : it.Text : it.Text;
                float fs = keys ? 25 : 26; var f = Theme.T(fs * u, true); var tr = new RectangleF(r.X + 10 * u + dot, r.Y, r.Width - 20 * u - dot, r.Height); while (fs > 17 && Theme.Width(g, text, f) > tr.Width) f = Theme.T(--fs * u, true); Theme.Line(g, text, f, col, tr, 0);
            }
            string help = tab switch
            {
                "Gamepad" => "What the game sees being pressed.", "Camera" => "For games that turn with the mouse. Set the dots for a full turn first, under Action sets.", "Narrator" => "Windows' own screen reader. Headings and landmarks need its scan mode.", "Light" => "Only controllers with a light bar show it.",
                "Action sets" => "Hold layer is on while the button is held, Add layer stays until it's removed.", "Mouse" => "Mouse to and Mouse by have their own numbers, in the settings that open next.", "System" => "Screenshots, replays and recordings are made by AMD Software, or by Windows when it isn't installed.", _ => "",
            };
            Theme.Line(g, help, Theme.T(26 * u), L.Mist, new RectangleF(left, 262 * u + rowsN * ch + 8 * u, wide, 40 * u));
        }
        Kit.Prompts(g, u, 96 * u, Height - 66 * u, ("A", items.Count > 0 ? "Pick" : null), ("LB RB", "Kind"), ("Y", "Press it instead"), ("X", _pickWas != "" ? "Remove" : null), ("B", "Back"));
    }

    void DrawIcons(Graphics g, float u)
    {
        var L = Theme.L; var c = Look(_pickSlot).Commands is var cs && _pickAt < cs.Count ? cs[_pickAt] : new Command(); var hue = HueOf(c); float cell = 106 * u, x0 = (Width - IconCols * cell) / 2, y0 = 210 * u;
        for (int i = 0; i < Pictures.Length; i++)
        {
            var r = new RectangleF(x0 + i % IconCols * cell + 8 * u, y0 + i / IconCols * cell + 8 * u, cell - 16 * u, cell - 16 * u); float s = M.To("ic" + i, i == _iconSel ? 1 : 0, 130); _cellHits.Add((r, i));
            if (s > 0.01f) Theme.Ring(g, RectangleF.Inflate(r, 6 * u, 6 * u), 24 * u, Theme.Fade(L.Text, s), 4 * u); Kit.Knob(g, r, Pictures[i], i == _iconSel || Pictures[i] == c.Icon ? hue : Hue.Grey);
        }
        Kit.Prompts(g, u, 96 * u, Height - 66 * u, ("A", "Pick"), ("LB RB", "Colour"), ("X", "No picture"), ("B", "Back"));
    }

    // ------------------------------------------------------------------ the list beside, listening, and the test

    void DrawSide(Graphics g, float u)
    {
        if (_side != null) _sideWas = _side; float v = M.To("panel", _side != null ? 1 : 0, 200); _sideHits.Clear(); if (v < 0.01f || _sideWas == null) { _sideWas = null; return; }
        var s = _sideWas; float w = 640 * u, x = Width - w * v; using (var dim = new SolidBrush(Color.FromArgb((int)(140 * v), Theme.L.Ink))) g.FillRectangle(dim, ClientRectangle);
        using (var b = new SolidBrush(Theme.L.Panel)) g.FillRectangle(b, x, 0, w + 2, Height);
        Theme.Line(g, s.Title, Theme.H(42 * u), Theme.L.Text, new RectangleF(x + 60 * u, 110 * u, w - 100 * u, 58 * u));
        var help = s.Help?.Invoke(s.Sel) ?? ""; float hh = s.Help != null ? 150 * u : 0;
        var rows = s.Items.Select((o, i) => new RowLook { Title = o.Text, Glyph = o.Glyph, Hue = PageHue, Key = "side" + i, End = i == s.Now ? "\uE73E" : null }).ToList();
        Kit.List(g, u, s.List, M, new RectangleF(x + 40 * u, 196 * u, w - 96 * u, Height - 320 * u - hh), rows, s.Sel, _sideHits, 70, 16, true, 46, 28, 22);
        if (help.Length > 0) Theme.Para(g, help, Theme.T(26 * u), Theme.L.Mist, new RectangleF(x + 60 * u, Height - 116 * u - hh + 14 * u, w - 110 * u, hh - 14 * u));
        Kit.Prompts(g, u, x + 60 * u, Height - 66 * u, ("A", "Pick"), ("B", "Close"));
    }

    void DrawListen(Graphics g, float u)
    {
        var L = Theme.L; using (var dim = new SolidBrush(Color.FromArgb(190, L.Ink))) g.FillRectangle(dim, ClientRectangle); var r = new RectangleF(Width / 2f - 560 * u, Height / 2f - 170 * u, 1120 * u, 340 * u);
        Theme.Fill(g, r, 28 * u, L.Panel); Theme.Ring(g, r, 28 * u, Theme.Fade(L.Edge, .9f), Math.Max(1, 2 * u)); bool menu = _listen == ListenFor.Menu;
        Theme.Line(g, menu ? "Press the button for the menu" : _keys ? "Press a key on your keyboard" : "Press a button or a key", Theme.H(46 * u), L.Text, new RectangleF(r.X, r.Y + 70 * u, r.Width, 64 * u), 0);
        Theme.Line(g, menu ? "Or two together. It counts when you let go." : "On the controller, or on a keyboard.", Theme.T(29 * u), L.Mist, new RectangleF(r.X, r.Y + 150 * u, r.Width, 44 * u), 0); Theme.Line(g, "Wait a few seconds to leave it as it is", Theme.T(25 * u), L.Mist, new RectangleF(r.X, r.Bottom - 84 * u, r.Width, 40 * u), 0);
    }

    void DrawTest(Graphics g, float u)
    {
        var L = Theme.L; var s = _seen; float aw = 960 * u; var art = PadArt.Box((Width - aw) / 2, 180 * u, aw); PadArt.Draw(g, art, k => PadArt.Pressed(s, k)); float y = art.Bottom + 16 * u;
        // Where the sticks and thumbs are exactly.
        void Spot(string part, short sx, short sy, bool on, float size) { var c = PadArt.At(art, part); if (on) Theme.Dot_(g, c.X + sx / 32767f * size * u, c.Y - sy / 32767f * size * u, 9 * u, Color.White); }
        Spot("L3", s.LeftX, s.LeftY, true, 44); Spot("R3", s.RightX, s.RightY, true, 44); Spot("LP", s.LeftPadX, s.LeftPadY, s.Has(TritonButtons.LeftPadTouch), 76); Spot("RP", s.RightPadX, s.RightPadY, s.Has(TritonButtons.RightPadTouch), 76);
        var cells = new (string Name, string Value, float Level)[]
        {
            ("Left trigger", $"{s.LeftTrigger / 327.67:0} %", s.LeftTrigger / 32767f), ("Right trigger", $"{s.RightTrigger / 327.67:0} %", s.RightTrigger / 32767f), ("Left stick", $"{s.LeftX / 327.67:0}, {s.LeftY / 327.67:0}", -1), ("Right stick", $"{s.RightX / 327.67:0}, {s.RightY / 327.67:0}", -1),
            ("Left grip", s.Has(TritonButtons.LeftGripTouch) ? "Held" : "\u2014", -1), ("Right grip", s.Has(TritonButtons.RightGripTouch) ? "Held" : "\u2014", -1), ("Left stick touch", s.Has(TritonButtons.LeftStickTouch) ? "Touched" : "\u2014", -1), ("Right stick touch", s.Has(TritonButtons.RightStickTouch) ? "Touched" : "\u2014", -1),
            ("Left pad pressure", $"{s.LeftPadPressure / 327.67:0} %", s.LeftPadPressure / 32767f), ("Right pad pressure", $"{s.RightPadPressure / 327.67:0} %", s.RightPadPressure / 32767f), ("Gyro turn", s.HasImu ? $"{-s.GyroZ / 16.384:0}\u00b0/s" : "None", -1), ("Gyro up and lean", s.HasImu ? $"{s.GyroX / 16.384:0}, {s.GyroY / 16.384:0}\u00b0/s" : "None", -1),
        };
        float cw = (Width - 192 * u) / 4, ch = 70 * u;
        for (int i = 0; i < cells.Length; i++)
        {
            var r = new RectangleF(96 * u + i % 4 * cw, y + i / 4 * ch, cw - 24 * u, ch - 8 * u); Theme.Line(g, cells[i].Name, Theme.T(25 * u), L.Mist, new RectangleF(r.X, r.Y, r.Width, 44 * u)); Theme.Line(g, cells[i].Value, Theme.T(26 * u, true), L.Text, new RectangleF(r.X, r.Y, r.Width, 44 * u), 1);
            if (cells[i].Level >= 0) Kit.Slider(g, new RectangleF(r.X, r.Y + 46 * u, r.Width, 8 * u), Math.Min(1, cells[i].Level), 0, false);
        }
        Kit.Prompts(g, u, 96 * u, Height - 66 * u, ("B", "Hold for a second to go back"));
    }

    // ------------------------------------------------------------------ the mouse

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || _listen != null) return;
        if (_kb.IsOpen) { if (_kb.Click(e.Location) && !_kb.IsOpen) { var d = _kbDone; _kbDone = null; d?.Invoke(_kb.Text); } Invalidate(); return; }
        if (_side != null) { foreach (var (r, i) in _sideHits) if (r.Contains(e.Location)) { _side.Sel = i; SideNav(NavKey.A); Invalidate(); return; } if (e.X < Width - 640 * U) { _side = null; Invalidate(); } return; }
        for (int i = 0; i < _tabHits.Length; i++) if (_tabHits[i].Contains(e.Location)) { if (Top.Id == "view") Turn(i == 0 ? For.Pad : For.Keys); else PickTab(i); return; }
        foreach (var (r, i) in _navHits) if (r.Contains(e.Location)) { if (Top.Id == "view") { _over = i; ViewNav(NavKey.A); } else Section(i - 100); Invalidate(); return; }
        foreach (var (r, i) in _cellHits) if (r.Contains(e.Location)) { if (Top.Id == "icon") { _iconSel = i; IconNav(NavKey.A); } else { _pickSel = i; PickNav(NavKey.A); } Invalidate(); return; }
        if (Top.Id is "view" or "pick" or "icon" or "test") return;
        foreach (var (r, i) in _hits)
        {
            if (!r.Contains(e.Location) || i >= _map.Count || _map[i] < 0) continue;
            int at = _map[i]; var row = Top.Rows[at]; Top.Sel = at; Top.Gear = _gearHits.TryGetValue(at, out var gr) && gr.Contains(e.Location);
            if (row.Kind == Kind.Slider) { if (_barHits.TryGetValue(at, out var b) && row.SetFraction != null) row.SetFraction(Math.Clamp((e.X - b.X) / b.Width, 0, 1)); Invalidate(); } else Nav(NavKey.A);
            return;
        }
    }
    protected override void OnMouseWheel(MouseEventArgs e) { if (Top.Id != "test") Nav(e.Delta > 0 ? NavKey.Up : NavKey.Down); }

    // ------------------------------------------------------------------ pictures for checking

    public void Render(string folder)
    {
        void Shoot(string name) => Shot(Path.Combine(folder, "layout-" + name + ".png"));
        var p = Cfg.OwnProfile("racing", "Racing game"); Cfg.SetAppMode("chess", "Chess", Mode.KeyboardMouse); _exe = "racing"; _name = p.Name; Use(p, For.Pad); _l.Name = "My racing layout"; _pages.Clear(); _over = -1; Push("view", "Controller layout", () => new()); Shoot("view"); _over = 16; Shoot("view-part"); _over = -4; Shoot("only-on");
        Cfg.ShareControls(p); Aim("racing", "Racing game"); Use(Target, For.Pad); Shoot("only-off"); Aim(null, null); Shoot("only-every"); PushSettings(); Shoot("settings-every"); Pop(); Aim("racing", "Racing game"); p = Cfg.OwnProfile("racing", "Racing game");
        PushSettings(); Shoot("settings"); Top.Sel = Top.Rows.Count - 1; Shoot("settings-end"); Pop(); PushGames(); Top.Sel = 1; Shoot("games"); Pop(); PushApp(); Shoot("app"); Top.Sel = Top.Rows.Count - 1; Shoot("app-end"); Pop(); Use(p, For.Pad); _l.Name = "My racing layout"; _over = -1;
        _set.Inputs["L4"] = new() { Command.Of("Key:Space"), new Command { Do = { "Do:Screenshot" }, Press = PressKind.Long } }; _set.Inputs["R4"] = new() { new Command { Do = { "Pad:A" }, Turbo = true, Press = PressKind.Chord, With = { "LB" } } };
        _set.Sources["Gyro"] = new Source { Behavior = Behavior.GyroCamera, Out = StickOut.Right, Space = GyroSpace.Player }; _set.Sources["LPad"].Behavior = Behavior.Menu; Fill("LPad", Behavior.Menu, _set.Sources["LPad"]); var ring = _l.Menus[0]; ring.Name = "Weapons"; for (int i = 0; i < 8; i++) { ring.Items[i][0].Icon = Pictures[i * 5]; ring.Items[i][0].IconColor = i; }
        _set.Sources["LStick"].Shifts.Add(new Shift { With = { "L4" }, To = new Source { Behavior = Behavior.FlickStick } }); _l.Sets.Add(new ActionSet { Name = "Driving" }); _l.Layers.Add(new ActionSet { Name = "Aiming", Parent = _set.Id, Inputs = { ["A"] = new() { Command.Of("Key:R") } } });
        Edit(0); for (int s = 0; s < Sections.Length; s++) { Section(s); Top.Sel = Math.Min(s == 1 ? 10 : 1, Top.Rows.Count - 1); Shoot("edit-" + s); }
        Section(1); Top.Sel = Top.Rows.FindIndex(r => r.Slot == "L4"); Top.Gear = true; GearFor("L4", 0); Shoot("gear"); _side = null; PushCommand("L4", 1); Shoot("command"); Pop(); PushTiming("L4"); Shoot("timing"); Pop();
        foreach (var (src, i) in Slots.Sources.Select((x, i) => (x, i))) { PushSource(src); Shoot("source-" + src); Top.Sel = Top.Rows.Count - 3; Shoot("source-" + src + "-end"); Pop(); }
        Section(6); Top.Sel = 0; var b = Top.Rows[0]; Side(b.Label, b.Options!.Select((x, i) => (x, "", (Action)(() => { }))).ToList(), b.Index!(), b.OptionHelp); Shoot("choose"); _side = null;
        PushMenu(ring.Id); Top.Sel = 2; Shoot("menu"); ring.Kind = MenuKind.Touch; Top.Sel = 1; Shoot("menu-touch"); ring.Kind = MenuKind.Hotbar; Shoot("menu-hotbar"); Pop(); PushIcon("L4", 0); Shoot("icon"); Pop();
        PickCommand("L4", 0, 0); for (int t = 0; t < PickTabs.Length; t++) { PickTab(t); Shoot("pick-" + t); } _listen = ListenFor.Command; Shoot("listen"); _listen = null; Pop(); PushLayouts(); Shoot("layouts"); Pop(); PushController(); Shoot("controller"); Pop(); PushMenuButton(); Shoot("menubutton"); Pop();
        Push("test", "Test the controller", () => new()); _seen = new TritonState { Buttons = TritonButtons.A | TritonButtons.LeftPadTouch, LeftPadX = 9000, LeftPadY = 12000, LeftX = -20000, LeftY = 9000, RightTrigger = 21000, HasImu = true, GyroZ = -900 }; Shoot("test"); Pop();
        Use(p, For.Home); _pages.Clear(); _over = -1; Push("view", "While Home is held", () => new()); Shoot("view-home"); Use(p, For.Keys); _pages.Clear(); Push("view", "Controller layout", () => new()); Shoot("view-keys");
    }
}
