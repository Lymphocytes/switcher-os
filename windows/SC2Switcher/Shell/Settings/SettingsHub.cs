using SC2Switcher.UI;

namespace SC2Switcher.Shell;

/// <summary>
/// Console-style settings covering what the Windows Settings app does, all driven by the controller.
/// Categories on the left; pages on the right, with toggles, sliders, pickers and sub-pages.
/// The few things Windows only lets its own app change open the matching Windows page (keyboard &amp; mouse turns on there).
/// </summary>
internal sealed partial class SettingsHub : ScreenForm
{
    internal sealed class Item
    {
        public string Title = "", Sub = "";
        public string? Header;                          // a section label, not selectable
        public string? Id;                              // tells it apart when the title can change or repeat
        public string? Glyph;                           // optional icon on the left
        public Image? Image;                            // optional picture on the left
        public Func<string>? Value;                     // text on the right
        public Func<bool>? Get; public Action<bool>? Set;               // toggle
        public Func<float>? Level; public Action<int>? Adjust;          // slider (Left/Right)
        public Func<string[]>? Options; public Func<int>? Index; public Action<int>? Choose;   // picker
        public Action? Run;                             // A
        public Func<Page>? Open;                        // sub-page
        public bool Danger;                             // press A twice
        public bool External;                           // opens a Windows page
        public bool Async;                              // Set/Choose/Run is slow: run it in the background
        public Func<bool, (string Title, string Sub, string Yes)?>? Sure; // a toggle that asks first, given what it would become
        public string? Busy;                            // message while an Async action runs
        public bool Mark, Plain;                               // the picked one in a list
        public Hue? Hue;

        // What's shown on the right, read once when the page loads and after a change (some of these ask Windows).
        internal string? V; internal bool? O; internal float? L;
        internal RectangleF Bar;                        // where its slider was drawn
        internal void Read()
        {
            try { V = Value?.Invoke(); } catch { V = null; }
            if (Get != null) try { O = Get(); } catch { O = null; }
            if (Level != null) try { L = Math.Clamp(Level(), 0, 1); } catch { L = 0; }
        }
    }

    internal sealed class Page
    {
        public string Title = "";
        public Func<List<Item>> Build = () => new();
        public bool Slow;                               // build in the background (shows Loading…)
        public bool Live;                               // rebuild every couple of seconds
        public string? Empty;                           // shown when there are no items
        public List<Item> Items = new();
        public int Sel = -1;
        public bool Loading;
        public long Asked;                              // when loading started
        public string Wait = "Loading"; public int Patience = 15000; // what to say meanwhile, and how long before saying it takes long
        public Action? Again;                           // look again from scratch (X)
        public int Gen;
        public bool Told;                               // X was pressed: say so once it's really been read again
    }

    sealed class Category { public string Title = "", Glyph = ""; public Hue Hue; public Func<Page> Make = null!; }

    readonly Action _openControllerSettings;
    readonly List<Category> _cats = new();
    readonly List<Page> _stack = new();
    readonly OnScreenKeyboard _kb;
    Action<string>? _kbDone;
    int _cat;
    bool _inItems;
    readonly ListMotion _catList, _list; readonly List<(RectangleF R, int I)> _catHits = new(), _hits = new();
    Item? _armed; long _armedUntil;
    // "Keep these display settings?" countdown
    string? _keepText; long _keepUntil; Action? _revert;
    long _lastLive, _quietUntil;
    readonly System.Windows.Forms.Timer _peek = new() { Interval = 220 }; // shows the page beside the category you rest on

    public SettingsHub(Engine engine, Action openControllerSettings) : base(engine, "Settings")
    {
        _openControllerSettings = openControllerSettings;
        _catList = new ListMotion(M, "cats"); _list = new ListMotion(M, "items");
        _kb = new OnScreenKeyboard(Invalidate);
        _peek.Tick += (_, _) => { _peek.Stop(); if (Visible && !_inItems) Peek(); };
        BuildCategories();
    }

    protected override bool Second()
    {
        long now = Environment.TickCount64;
        if (_keepText != null)
        {
            if (now > _keepUntil) { var r = _revert; _keepText = null; _revert = null; try { r?.Invoke(); } catch { } Toast("Changed back"); Reload(); }
            return true;
        }
        if (_jobs.Count > 0 && (Toasted == null || _jobs.Contains(Toasted))) Toast(_jobs[^1], 5000); // other messages get their turn
        // Windows sometimes never answers. Say so instead of loading forever; the page still fills in if the answer comes late.
        if (Top is { Loading: true } slow && now - slow.Asked > slow.Patience)
        {
            slow.Loading = false; slow.Sel = 0;
            slow.Items = new() { new() { Title = "Windows is taking a while to answer", Sub = "This page fills in as soon as it does. Pick this to ask again.", Run = () => { slow.Items = new(); Reload(); Invalidate(); } } };
            Invalidate();
        }
        if (_inItems && Top is { Live: true } p && !p.Loading && !_kb.IsOpen && now - _lastLive > 1800) { _lastLive = now; Load(p, keepSel: true); }
        return false;
    }

    public void Open()
    {
        OpenScreen();
        if (_inItems && Top != null) Load(Top, keepSel: true); else Peek();
    }

    /// <summary>Opens straight into a section, e.g. "Bluetooth & devices" or "Sound".</summary>
    public void OpenSection(string title)
    {
        int i = _cats.FindIndex(c => c.Title.StartsWith(title, StringComparison.OrdinalIgnoreCase));
        if (i >= 0) { _cat = i; _stack.Clear(); _inItems = false; }
        Open();
        if (i >= 0) { _inItems = true; Invalidate(); }
    }

    public override void CloseScreen()
    {
        // leaving without answering "keep this?" puts the old display settings back
        if (_keepText != null) { var r = _revert; _keepText = null; _revert = null; try { r?.Invoke(); } catch { } }
        _peek.Stop();
        _kb.Close(); _kbDone = null;
        base.CloseScreen();
    }

    /// <summary>Loads the page of the category you're on, without going into it.</summary>
    void Peek() { _stack.Clear(); var p = Cat.Make(); _stack.Add(p); _list.Reset(); Load(p, keepSel: false); }

    // ------------------------------------------------------------------ helpers the pages use

    readonly List<string> _jobs = new(); // what's running, the newest last

    /// <summary>Runs slow work in the background with a message, then shows its result and refreshes the page.</summary>
    void Work(string busy, Func<string?> work, bool reload = true)
    {
        _jobs.Add(busy); Toast(busy, 5000);
        Task.Run(() => { try { return work(); } catch (Exception ex) { return "Didn't work: " + ex.Message; } }).ContinueWith(t =>
        {
            if (IsDisposed) return;
            BeginInvoke(() =>
            {
                _jobs.Remove(busy);
                if (!string.IsNullOrEmpty(t.Result)) Toast(t.Result!, 3500); else ClearToast();
                if (reload) Reload();
            });
        });
    }

    /// <summary>Asks for text with the controller keyboard.</summary>
    void Ask(string prompt, string start, Action<string> done, bool capital = true) { _kb.Open(prompt, start, capital); _kbDone = done; Invalidate(); }

    /// <summary>Applies a display change and asks to keep it; changes back by itself after 15 seconds.</summary>
    void KeepOrRevert(string text, Action revert) { _keepText = text; _keepUntil = Environment.TickCount64 + 15000; _revert = revert; Invalidate(); }

    Page? Top => _stack.Count > 0 ? _stack[^1] : null;

    void Push(Page p) { _stack.Add(p); _inItems = true; _list.Reset(); Load(p, keepSel: p.Sel >= 0); }

    void Pop()
    {
        if (_stack.Count > 1) { _stack.RemoveAt(_stack.Count - 1); _list.Reset(); Load(Top!, keepSel: true); }
        else _inItems = false;
    }

    void Reload() { if (Top != null) Load(Top, keepSel: true); }

    void Load(Page p, bool keepSel)
    {
        int gen = ++p.Gen;
        void Done(List<Item> items)
        {
            if (gen != p.Gen) return;
            var was = ReferenceEquals(p, Top) ? CurItem : null; bool waited = p.Loading;
            var picked = keepSel && p.Sel >= 0 && p.Sel < p.Items.Count ? p.Items[p.Sel].Id ?? p.Items[p.Sel].Title : null;
            p.Items = items; p.Loading = false;
            if (p.Told) { p.Told = false; if (ReferenceEquals(p, Top)) Toast("Refreshed", 1000); }
            if (!p.Slow) foreach (var it in items) it.Read();
            if (!keepSel || p.Sel < 0) p.Sel = FirstSelectable(p, 0, 1);
            else { p.Sel = Math.Clamp(p.Sel, 0, Math.Max(0, p.Items.Count - 1)); if (p.Items.Count > 0 && p.Items[p.Sel].Header != null) p.Sel = FirstSelectable(p, p.Sel, 1); }
            // The picked one stays picked when something above it came or went.
            if (picked != null && p.Items.Count > 0 && (p.Items[p.Sel].Id ?? p.Items[p.Sel].Title) != picked) { int at = p.Items.FindIndex(i => i.Header == null && (i.Id ?? i.Title) == picked); if (at >= 0) p.Sel = at; }
            // Something new just landed under the cursor: a press meant for what was there before must not start it.
            if ((p.Slow || p.Live) && ReferenceEquals(p, Top) && _inItems && (waited || (was?.Id ?? was?.Title) != (CurItem?.Id ?? CurItem?.Title))) _quietUntil = Environment.TickCount64 + 800;
            Invalidate();
        }
        List<Item> SafeBuild()
        {
            try { var l = p.Build(); if (p.Slow) foreach (var it in l) it.Read(); return l; }
            catch (Exception ex) { return new List<Item> { new() { Title = "Couldn't load this page", Sub = ex.Message } }; }
        }
        if (p.Slow)
        {
            p.Loading = p.Items.Count == 0; p.Asked = Environment.TickCount64;
            Task.Run(SafeBuild).ContinueWith(t => { if (!IsDisposed && IsHandleCreated) try { BeginInvoke(() => Done(t.Result)); } catch { } });
        }
        else Done(SafeBuild());
    }

    static int FirstSelectable(Page p, int from, int dir)
    {
        for (int i = from; i >= 0 && i < p.Items.Count; i += dir) if (p.Items[i].Header == null) return i;
        for (int i = from; i >= 0 && i < p.Items.Count; i -= dir) if (p.Items[i].Header == null) return i;
        return p.Items.Count > 0 ? 0 : -1;
    }

    /// <summary>A list of options to pick from, with a check on the current one. It opens on that one, so a second press changes nothing.</summary>
    Page Picker(string title, string[] options, int current, Action<int> choose, bool async = false, string? busy = null) => new()
    {
        Title = title, Sel = current,
        Build = () => options.Select((o, i) => new Item
        {
            Title = o, Mark = i == current, Plain = true,
            Run = () =>
            {
                Pop();
                if (async) Work(busy ?? "Working…", () => { choose(i); return null; });
                else { try { choose(i); } catch (Exception ex) { Toast("Didn't work: " + ex.Message); } Reload(); }
            },
        }).ToList(),
    };

    // ------------------------------------------------------------------ navigation

    Category Cat => _cats[_cat];
    Item? CurItem => _inItems && Top is { } p && p.Sel >= 0 && p.Sel < p.Items.Count ? p.Items[p.Sel] : null;

    void EnterCategory()
    {
        _peek.Stop();
        if (_stack.Count == 1 && Top!.Title == Cat.Title) { _inItems = true; return; } // already showing beside the list
        _stack.Clear();
        Push(Cat.Make());
    }

    void CategoryChanged() { _engine.Haptic(); _stack.Clear(); _list.Reset(); _peek.Stop(); _peek.Start(); }

    protected override OnScreenKeyboard? Typing => _kb;

    public override void Nav(NavKey k)
    {
        if (AskNav(k)) return;
        if (_kb.IsOpen)
        {
            var r = _kb.Nav(k);
            if (r != null) { _kb.Close(); Typed(r); }
            Invalidate(); return;
        }
        if (_keepText != null)
        {
            if (k == NavKey.A) { _keepText = null; _revert = null; Toast("Kept"); }
            else if (k == NavKey.B) { var r = _revert; _keepText = null; _revert = null; try { r?.Invoke(); } catch { } Toast("Changed back"); Reload(); }
            Invalidate(); return;
        }

        if (k is NavKey.LB or NavKey.RB)
        {
            int c = Math.Clamp(_cat + (k == NavKey.RB ? 1 : -1), 0, _cats.Count - 1);
            if (c != _cat) { _cat = c; CategoryChanged(); if (_inItems) { _inItems = false; EnterCategory(); } }
            Invalidate(); return;
        }

        if (!_inItems)
        {
            switch (k)
            {
                case NavKey.Up: case NavKey.Down: { int c = Kit.Step(_cat, k == NavKey.Down ? 1 : -1, _cats.Count); if (c != _cat) { _cat = c; CategoryChanged(); } } break;
                case NavKey.Right: case NavKey.A: _engine.Haptic(); EnterCategory(); break;
                case NavKey.B: CloseScreen(); return;
            }
            Invalidate(); return;
        }

        var p = Top!;
        var it = CurItem;
        switch (k)
        {
            case NavKey.Up: case NavKey.Down: { int n = Kit.Step(p.Sel, k == NavKey.Down ? 1 : -1, p.Items.Count, i => p.Items[i].Header == null); if (n != p.Sel) { p.Sel = n; _engine.Haptic(); } } break;
            case NavKey.Left:
                if (it?.Adjust != null) { try { it.Adjust(-1); } catch { } it.Read(); }
                else Pop();
                break;
            case NavKey.Right:
                if (it?.Adjust != null) { try { it.Adjust(1); } catch { } it.Read(); }
                else if (it?.Open != null) Push(it.Open());
                break;
            case NavKey.B: Pop(); break;
            case NavKey.X: p.Again?.Invoke(); if (p.Again != null) p.Items = new(); p.Told = true; Load(p, keepSel: true); break;
            case NavKey.A: if (it != null && Environment.TickCount64 >= _quietUntil) { _engine.Haptic(); Activate(it); } break;
        }
        Invalidate();
    }

    /// <summary>Enter on the on-screen keyboard, from the controller, a real keyboard or the mouse.</summary>
    void Typed(string text) { var d = _kbDone; _kbDone = null; try { d?.Invoke(text); } catch (Exception ex) { Toast("Didn't work: " + ex.Message); } }

    void Activate(Item it)
    {
        if (it.Danger)
        {
            long now = Environment.TickCount64;
            var next = ConfirmRule.Press(_armed == it, _armedUntil, now);
            if (next == ConfirmRule.Next.Ignore) return;
            if (next == ConfirmRule.Next.Ask) { _armed = it; _armedUntil = now + ConfirmRule.StandsMs; Toast($"Press {Kit.Say("A")} again: {it.Title}"); return; }
            _armed = null;
        }
        try
        {
            if (it.Open != null) { Push(it.Open()); return; }
            if (it.Set != null && it.Get != null)
            {
                bool to = !it.Get();
                void Go()
                {
                    if (it.Async) Work(it.Busy ?? "Working…", () => { it.Set(to); return null; });
                    else { it.Set(to); Reload(); }
                }
                if (it.Sure?.Invoke(to) is { } q) Ask(q.Title, q.Sub, q.Yes, Go); else Go();
                return;
            }
            if (it.Choose != null && it.Options != null)
            {
                var opts = it.Options();
                Push(Picker(it.Title, opts, it.Index?.Invoke() ?? -1, it.Choose, it.Async, it.Busy));
                return;
            }
            if (it.Run != null)
            {
                if (it.Async) Work(it.Busy ?? "Working…", () => { it.Run(); return null; });
                else { it.Run(); if (Visible && !it.External) Reload(); }
            }
        }
        catch (Exception ex) { Toast("Didn't work: " + ex.Message); }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.F5) Nav(NavKey.X); else base.OnKeyDown(e);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (_kb.IsOpen)
        {
            if (_kb.Click(e.Location) && !_kb.IsOpen) Typed(_kb.Text);
            Invalidate(); return;
        }
        if (_keepText != null)
        {
            if (e.Button == MouseButtons.Left) { if (_keepHit.Contains(e.Location)) Nav(NavKey.A); else if (_revertHit.Contains(e.Location)) Nav(NavKey.B); }
            return;
        }
        foreach (var (r, i) in _catHits) if (r.Contains(e.Location)) { if (_cat != i) { _cat = i; CategoryChanged(); } _inItems = false; EnterCategory(); Invalidate(); return; }
        if (Top is { } p) foreach (var (r, i) in _hits) if (r.Contains(e.Location)) 
        {
            _inItems = true; p.Sel = i; var it = p.Items[i];
            float grab = 18 * U;
            if (it.Adjust != null && it.Level != null && e.X >= it.Bar.X - grab && e.X <= it.Bar.Right + grab) SlideTo(it, Math.Clamp((e.X - it.Bar.X) / it.Bar.Width, 0, 1));
            else Activate(it);
            Invalidate(); return;
        }
    }

    /// <summary>A click on a slider: the same small steps as Left and Right, as many as it takes to get there.</summary>
    static void SlideTo(Item it, float want)
    {
        it.Read();
        for (int i = 0; i < 130 && it.L is { } at; i++)
        {
            try { it.Adjust!(want > at ? 1 : -1); } catch { }
            it.Read();
            if (it.L is not { } now || now == at) return;                                   // the end, or nothing listens
            if ((want > at) == (want > now) && now != want) continue;
            if (Math.Abs(at - want) < Math.Abs(now - want)) { try { it.Adjust!(want > at ? -1 : 1); } catch { } it.Read(); } // one step too far
            return;
        }
    }
    RectangleF _keepHit, _revertHit;
    protected override void OnMouseWheel(MouseEventArgs e) => Nav(e.Delta > 0 ? NavKey.Up : NavKey.Down);

    // ------------------------------------------------------------------ paint

    RowLook Look(Item it)
    {
        if (it.Header != null) return new RowLook { Header = it.Header };
        return new RowLook
        {
            Title = it.Title, Sub = ReferenceEquals(it, _armed) && Environment.TickCount64 < _armedUntil ? $"Press {Kit.Say("A")} again to confirm" : it.Sub,
            Glyph = it.Glyph ?? "", Image = it.Image, Hue = it.Danger ? Hue.Red : it.Hue ?? Cat.Hue, Key = it.Title, On = it.O, Level = it.L, Fixed = it.Adjust == null, Slid = it.Adjust == null ? null : r => it.Bar = r, Value = it.V ?? "",
            End = it.Mark ? "\uE73E" : it.Plain ? null : it.Choose != null ? "\uE70D" : it.Open != null ? "\uE76C" : it.External ? "\uE8A7" : it.Run != null && !it.Danger && it.Level == null && it.V == null && it.O == null ? "\uE76C" : null,
        };
    }

    protected override void Draw(Graphics g, float u)
    {
        Kit.Header(g, u, Width, "Settings", _engine);

        // categories: the one you're in stays marked while you're on its page
        float dim = M.To("in", _inItems ? 1 : 0, 180);
        var cats = _cats.Select((c, i) =>
        {
            var look = new RowLook { Title = c.Title, Glyph = c.Glyph, Hue = c.Hue, Key = c.Title };
            var drawn = look; bool here = i == _cat;
            look.Paint = (gg, r, f) =>
            {
                if (here && _inItems) Theme.Fill(gg, RectangleF.Inflate(r, 0, -3 * u), 16 * u * Theme.L.Corner, Theme.Fade(Theme.L.Well, dim));
                drawn.Dim = dim > 0.5f && !here;
                Kit.Row(gg, r, u, drawn, f, M, 50, 28, 23);
            };
            return look;
        }).ToList();
        Kit.List(g, u, _catList, M, new RectangleF(70 * u, 180 * u, 470 * u, Height - 304 * u), cats, _cat, _catHits, 74, 16, !_inItems);

        var page = Top;
        string title = page == null || _stack.Count == 1 ? Cat.Title : page.Title;
        Theme.Line(g, title, Theme.H(46 * u), Theme.L.Text, new RectangleF(662 * u, 172 * u, Width - 758 * u, 58 * u));
        var view = new RectangleF(640 * u, 240 * u, Width - 736 * u, Height - 364 * u);
        _hits.Clear();
        if (page == null || page.Loading) Kit.Loading(g, u, view, page?.Wait ?? "Loading", M);
        else if (page.Items.Count == 0) Kit.Empty(g, u, view, page.Empty ?? "Nothing here");
        else Kit.List(g, u, _list, M, view, page.Items.Select(Look).ToList(), Math.Max(0, page.Sel), _hits, 86, 16, _inItems, 52, 29, 23);

        var cur = CurItem;
        if (!_kb.IsOpen)
            Kit.Prompts(g, u, 96 * u, Height - 66 * u, ("A", !_inItems ? "Open" : cur?.O != null || cur?.Choose != null ? "Change" : cur?.Run != null || cur?.Open != null ? "Open" : null),
                ("Left Right", cur?.Adjust != null ? "Change" : null), ("LB RB", "Category"), ("X", _inItems ? "Refresh" : null), ("B", "Back"));

        if (_keepText != null)
        {
            using (var db = new SolidBrush(Color.FromArgb(200, Theme.L.Ink))) g.FillRectangle(db, ClientRectangle);
            int left = (int)Math.Ceiling(Math.Max(0, _keepUntil - Environment.TickCount64) / 1000.0);
            var box = new RectangleF(Width / 2f - 480 * u, Height / 2f - 170 * u, 960 * u, 340 * u);
            Theme.Fill(g, box, 24 * u * Theme.L.Corner, Theme.L.Panel);
            Theme.Line(g, _keepText, Theme.H(50 * u), Theme.L.Text, new RectangleF(box.X + 56 * u, box.Y + 46 * u, box.Width - 112 * u, 66 * u));
            Theme.Line(g, $"It changes back by itself in {left} second{(left == 1 ? "" : "s")}.", Theme.T(30 * u), Theme.L.Mist, new RectangleF(box.X + 56 * u, box.Y + 122 * u, box.Width - 112 * u, 44 * u));
            Kit.Slider(g, new RectangleF(box.X + 56 * u, box.Y + 192 * u, box.Width - 112 * u, 12 * u), left / 15f, 0, false);
            Kit.Prompts(g, u, box.X + 56 * u, box.Bottom - 64 * u, ("A", "Keep it"), ("B", "Change back"));
            float keep = Kit.PromptsWidth(g, u, 44, 28, 40, ("A", "Keep it")), back = Kit.PromptsWidth(g, u, 44, 28, 40, ("B", "Change back"));
            _keepHit = new RectangleF(box.X + 40 * u, box.Bottom - 104 * u, keep + 36 * u, 80 * u);
            _revertHit = new RectangleF(_keepHit.Right, _keepHit.Y, back + 36 * u, 80 * u);
        }

        if (_kb.IsOpen)
        {
            using (var db = new SolidBrush(Color.FromArgb(150, Theme.L.Ink))) g.FillRectangle(db, ClientRectangle);
            _kb.Paint(g, ClientRectangle, u);
        }
    }

    // ------------------------------------------------------------------ pictures for checking the look

    /// <summary>Draws each category's first page to PNG files in a folder. Reads settings only; changes nothing.</summary>
    public void RenderAll(string folder)
    {
        for (int i = 0; i < _cats.Count; i++)
        {
            _cat = i; _stack.Clear(); var p = _cats[i].Make(); _stack.Add(p); _inItems = i > 0; _list.Reset();
            try { p.Items = p.Build(); } catch (Exception ex) { p.Items = new() { new Item { Title = "Couldn't load", Sub = ex.Message } }; }
            foreach (var it in p.Items) it.Read();
            p.Sel = FirstSelectable(p, Math.Min(1, p.Items.Count - 1), 1);
            Shot(Path.Combine(folder, $"settings-{i:00}.png"));
        }
        {
            var p = WindowsPartsPage(); _stack.Add(p); _inItems = true; _list.Reset();
            p.Items = p.Build(); foreach (var it in p.Items) it.Read();
            p.Sel = FirstSelectable(p, 0, 1); Shot(Path.Combine(folder, "settings-windows.png")); _stack.Remove(p);
        }
        KeepOrRevert("Keep this resolution?", () => { });
        Shot(Path.Combine(folder, "settings-keep.png")); _keepText = null;
        Push(Picker("Refresh rate", new[] { "30 Hz", "50 Hz", "60 Hz" }, 2, _ => { })); Shot(Path.Combine(folder, "settings-pick.png"));
    }
}
