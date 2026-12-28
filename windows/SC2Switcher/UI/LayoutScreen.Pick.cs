using SC2Switcher.Controller;
using SC2Switcher.Mapping;
using SC2Switcher.Shell;

namespace SC2Switcher.UI;

/// <summary>Picking a command, listening for a press, the button that opens the menu, and layouts to load and save.</summary>
internal sealed partial class LayoutScreen
{
    string _pickSlot = ""; int _pickAt, _pickSub, _pickTab, _pickSel; string _pickWas = "";
    static readonly (string Glyph, string Label)[] AllTabs = { ("\uE7FC", "Gamepad"), ("\uE765", "Keyboard"), ("\uE962", "Mouse"), ("\uE7B3", "Camera"), ("\uE8F1", "Action sets"), ("\uE713", "System"), ("\uE776", "Narrator"), ("\uE82F", "Light") };
    (string Glyph, string Label)[] PickTabs => AllTabs.Where(t => !(_keys && t.Label == "Gamepad") && !(_for == For.Home && t.Label == "Action sets")).ToArray();

    void PickCommand(string slot, int at, int sub)
    {
        _pickSlot = slot; _pickAt = at; _pickSub = sub;
        var c = Look(slot).Commands; _pickWas = at < c.Count && sub < c[at].Do.Count ? c[at].Do[sub] : "";
        string tab = _pickWas switch
        {
            "" => PickTabs[0].Label, var w when Commands.Mouse.Contains(w) || w.StartsWith("Mouse") => "Mouse", var w when w.StartsWith("Key:Combo") && Commands.Reader.Any(r => r.What == w) => "Narrator", var w when w.StartsWith("Key:") => "Keyboard", var w when w.StartsWith("Do:") => "System",
            var w when w.StartsWith("Turn:") || w.StartsWith("Face:") || w.StartsWith("Horizon:") => "Camera", var w when w.StartsWith("Light:") => "Light", var w when w.StartsWith("Pad:") || w.StartsWith("Stick:") => "Gamepad", _ => "Action sets",
        };
        _pickTab = Math.Max(0, Array.FindIndex(PickTabs, t => t.Label == tab));
        Push("pick", SlotTitle(slot), () => new()); PickHere();
    }
    void PickHere() { _pickSel = Math.Max(0, PickItems().FindIndex(i => i.What == _pickWas)); }

    /// <summary>The commands of the tab that's open: where each goes (in columns and rows of the tab's grid) and its name.</summary>
    List<(string What, string Text, float X, float Y, float W)> PickItems()
    {
        var l = new List<(string, string, float, float, float)>(); string tab = PickTabs[_pickTab].Label;
        void Grid(IEnumerable<string> what, float y0, int cols) { int i = 0; foreach (var w in what) { l.Add((w, Commands.NameOf(w, _l, Ps), i % cols, y0 + i / cols, 1)); i++; } }
        switch (tab)
        {
            case "Gamepad": Grid(Commands.Pad.Where(p => p != "Pad:Touchpad").Append("Pad:Touchpad"), 0, 5); Grid(Commands.Sticks, (l.Count + 4) / 5 + 0.25f, 4); break;
            case "Keyboard": float y = 0; foreach (var row in Commands.Keyboard) { float x = 0; foreach (var k in row) { l.Add((k.Key, k.Label, x, y, k.W)); x += k.W; } y += 1; } break;
            case "Mouse": Grid(Commands.Mouse.Append("MouseTo:50,50,0").Append("MouseBy:50,0"), 0, 4); break;
            case "Camera": Grid(Commands.Camera, 0, 3); break;
            case "System": Grid(Commands.System.Where(s => s is not "Do:CloseGame" and not "Do:Sleep" and not "Do:Restart" and not "Do:ShutDown"), 0, 4); Grid(new[] { "Do:CloseGame", "Do:Sleep", "Do:Restart", "Do:ShutDown" }, 3.25f, 4); break;
            case "Narrator": Grid(Commands.Reader.Select(r => r.What), 0, 3); for (int i = 0; i < l.Count; i++) l[i] = (l[i].Item1, Commands.Reader[i].Name, l[i].Item3, l[i].Item4, 1); break;
            case "Light": Grid(Commands.Lights.Select(r => r.What), 0, 4); break;
            default:
                var root = _set.Parent ?? _set.Id; var mine = _l.Layers.Where(x => x.Parent == root).ToList();
                Grid(_l.Sets.Where(s => s.Id != root).Select(s => "Set:" + s.Id).Concat(_l.Sets.Count > 1 ? new[] { "Set:Next", "Set:Prev" } : Array.Empty<string>()).Concat(mine.SelectMany(x => new[] { "LayerHold:" + x.Id, "LayerAdd:" + x.Id, "LayerRemove:" + x.Id })), 0, 3); break;
        }
        return l;
    }

    void Picked(string what)
    {
        var own = Own(_pickSlot);
        if (_pickAt >= own.Count) own.Add(Command.Of(what));
        else { var d = own[_pickAt].Do; if (_pickSub >= d.Count) d.Add(what); else if (d[_pickSub] != what) d[_pickSub] = what; if (_pickSub == 0) own[_pickAt].Name = null; }
        // A second command that's pressed the same way would only be a sub command: a long press is what's usually meant.
        if (_pickAt > 0 && _pickAt == own.Count - 1 && own[_pickAt].Do.Count == 1 && _pickWas == "" && own.Take(_pickAt).All(c => c.Press != PressKind.Long)) { own[_pickAt].Press = PressKind.Long; Toast("Set to a long press. The gear has other ways"); }
        _pages.RemoveAt(_pages.Count - 1); Changed();
        // These have numbers to set.
        if (_pickWas != what && what.Split(':')[0] is "MouseTo" or "MouseBy" && Top.Id != "command") { PushCommand(_pickSlot, Math.Min(_pickAt, own.Count - 1)); Top.Sel = Math.Max(0, Top.Rows.FindIndex(r => r.Indent)); Invalidate(); }
    }

    void PickNav(NavKey k)
    {
        var items = PickItems();
        switch (k)
        {
            case NavKey.LB: case NavKey.RB: PickTab((_pickTab + (k == NavKey.RB ? 1 : PickTabs.Length - 1)) % PickTabs.Length); Tick(); break;
            case NavKey.Up: case NavKey.Down: case NavKey.Left: case NavKey.Right:
            {
                if (items.Count == 0) break;
                int n = Near(items.Select(i => new RectangleF(i.X, i.Y, i.W, 1)).ToList(), Math.Clamp(_pickSel, 0, items.Count - 1), k); if (n != _pickSel) { _pickSel = n; Tick(); } break;
            }
            case NavKey.A: if (_pickSel < items.Count) { Tick(); Picked(items[_pickSel].What); } break;
            case NavKey.Menu: case NavKey.Y: Listen(ListenFor.Command); break;
            case NavKey.X: if (_pickWas != "") { Tick(); var o = Own(_pickSlot); if (_pickAt < o.Count && _pickSub < o[_pickAt].Do.Count) { o[_pickAt].Do.RemoveAt(_pickSub); if (o[_pickAt].Do.Count == 0) o.RemoveAt(_pickAt); if (o.Count == 0 && _set.Parent == null && !_pickSlot.StartsWith("menu:")) _set.Inputs.Remove(_pickSlot); } _pages.RemoveAt(_pages.Count - 1); if (Top.Id == "command" && (_pickAt >= o.Count || o[_pickAt].Do.Count == 0)) _pages.RemoveAt(_pages.Count - 1); Changed(); } break;
            case NavKey.B: Pop(); break;
        }
    }
    void PickTab(int t) { _pickTab = t; PickHere(); Invalidate(); }

    /// <summary>The nearest box in a direction, one that's straight ahead first.</summary>
    static int Near(List<RectangleF> r, int sel, NavKey k)
    {
        var a = r[sel]; float cx = a.X + a.Width / 2, cy = a.Y + a.Height / 2, best = float.MaxValue; int to = sel; const float e = 0.01f;
        for (int i = 0; i < r.Count; i++)
        {
            if (i == sel) continue; var b = r[i]; float bx = b.X + b.Width / 2, by = b.Y + b.Height / 2, along, off;
            switch (k)
            {
                case NavKey.Up: if (b.Bottom > a.Y + e) continue; along = a.Y - b.Bottom; off = Math.Max(0, Math.Max(b.X - cx, cx - b.Right)); break;
                case NavKey.Down: if (b.Y < a.Bottom - e) continue; along = b.Y - a.Bottom; off = Math.Max(0, Math.Max(b.X - cx, cx - b.Right)); break;
                case NavKey.Left: if (b.Right > a.X + e) continue; along = a.X - b.Right; off = Math.Max(0, Math.Max(b.Y - cy, cy - b.Bottom)) * 50; break;
                default: if (b.X < a.Right - e) continue; along = b.X - a.Right; off = Math.Max(0, Math.Max(b.Y - cy, cy - b.Bottom)) * 50; break;
            }
            float d = along * 4 + off + 0.001f * (Math.Abs(bx - cx) + Math.Abs(by - cy)); if (d < best) { best = d; to = i; }
        }
        return to;
    }

    // ------------------------------------------------------------------ the picture of a command, for on-screen menus

    /// <summary>All of these are in the icon fonts; the program has no others.</summary>
    static readonly string[] Pictures = ("E7FC E768 E769 E892 E893 E767 E74F E720 E765 E962 E713 E90F E80F E721 E8A3 E71F E7B3 E72E E734 E83D E76E E716 E77B E774 E724 E71D E8F1 E8B7 E838 E8A5 E8AC E8C8 E8C6 E74D E710 E711 E73E E72A E72B E74A E74B " +
        "E72C E7A7 E777 E7C2 E8AB E740 E73F E823 E81C E706 E708 E753 E945 E9C8 E82F F028 E839 E7E8 E7BA E7ED EA8F E8BD E789 E91B E714 E8B2 EC4F E7F6 E7F4 E770 E8FC E8EA E771 F009 F010 F00F F02B F026 F029 F00D F021 F022 F02D E946 E719 E8A4 E718 E723 E77F E709 E701 E702").Split(' ').Select(x => ((char)Convert.ToInt32(x, 16)).ToString()).ToArray();
    static readonly Hue[] PictureHues = { Hue.Blue, Hue.Green, Hue.Red, Hue.Amber, Hue.Violet, Hue.Teal, Hue.Pink, Hue.Grey };
    public static Hue HueOf(Command c) => PictureHues[Math.Abs(c.IconColor) % PictureHues.Length];
    int _iconSel; const int IconCols = 14;
    void PushIcon(string slot, int at) { _pickSlot = slot; _pickAt = at; _iconSel = Math.Max(0, Array.IndexOf(Pictures, Look(slot).Commands[at].Icon)); Push("icon", "Picture for " + Say(Look(slot).Commands[at]), () => new()); }
    void IconNav(NavKey k)
    {
        int n = _iconSel;
        switch (k)
        {
            case NavKey.Left: n--; break; case NavKey.Right: n++; break; case NavKey.Up: n -= IconCols; break; case NavKey.Down: n += IconCols; break;
            case NavKey.LB: case NavKey.RB: { var c = Own(_pickSlot)[_pickAt]; c.IconColor = (c.IconColor + (k == NavKey.RB ? 1 : PictureHues.Length - 1)) % PictureHues.Length; Tick(); Changed(); return; }
            case NavKey.A: Tick(); Own(_pickSlot)[_pickAt].Icon = Pictures[_iconSel]; _pages.RemoveAt(_pages.Count - 1); Changed(); return;
            case NavKey.X: Tick(); Own(_pickSlot)[_pickAt].Icon = null; _pages.RemoveAt(_pages.Count - 1); Changed(); return;
            case NavKey.B: Pop(); return;
        }
        if (n >= 0 && n < Pictures.Length && n != _iconSel) { _iconSel = n; Tick(); }
    }

    // ------------------------------------------------------------------ listening for a button

    enum ListenFor { Command, Menu }
    ListenFor? _listen; TritonButtons _heard, _held0; bool _armed;
    readonly System.Windows.Forms.Timer _listenEnds = new() { Interval = 8000 };
    /// <summary>While listening or testing, no button works the screen, and Home doesn't open the menu.</summary>
    public bool TestingNow => _listen != null || _testing;
    bool _testing => _pages.Count > 0 && Top.Id == "test" && Visible;
    TritonState _seen; long _backAt;

    void Listen(ListenFor f) { _held0 = _engine.LastState.Buttons; _heard = 0; _armed = false; _listen = f; _listenEnds.Stop(); _listenEnds.Start(); Tick(); Invalidate(); }
    void StopListening() { _listen = null; _listenEnds.Stop(); Invalidate(); }

    /// <summary>On the controller's thread. A press counts once everything is let go again, so two buttons can be pressed together.</summary>
    public void Test(ref TritonState s)
    {
        if (_listen is not { } f)
        {
            if (!_testing) return;
            // Everything lights up here, so only holding B for a second leaves.
            _seen = s; bool b1 = s.Has(TritonButtons.B); long now = Environment.TickCount64;
            if (!b1) _backAt = 0; else if (_backAt == 0) _backAt = now; else if (_backAt > 0 && now - _backAt > 1000) { _backAt = -1; Later(() => { if (_testing) Pop(); }); }
            s = default; return;
        }
        var b = s.Buttons & ~(TritonButtons.LeftStickTouch | TritonButtons.RightStickTouch | TritonButtons.LeftGripTouch | TritonButtons.RightGripTouch | TritonButtons.LeftPadTouch | TritonButtons.RightPadTouch);
        if (s.LeftTrigger > 16000) b |= TritonButtons.LeftTriggerClick; if (s.RightTrigger > 16000) b |= TritonButtons.RightTriggerClick;
        _held0 &= b; b &= ~_held0; // what was down already doesn't count
        s = default;
        if (b != 0) { _heard |= b; _armed = true; return; }
        if (!_armed) return;
        var got = _heard; _heard = 0; _armed = false;
        Later(() => { if (_listen == f) Heard(f, got); });
    }

    void Heard(ListenFor f, TritonButtons got)
    {
        StopListening();
        if (f == ListenFor.Menu) { HeardMenu(got); return; }
        string? what = null; var held = MenuButton.Held(got);
        if ((got & TritonButtons.LeftTriggerClick) != 0) what = "Pad:LT"; else if ((got & TritonButtons.RightTriggerClick) != 0) what = "Pad:RT";
        else if (held.Contains(Control.Steam)) what = "Pad:Guide";
        else foreach (var c in held) if (Profile.DefaultButtonMap().TryGetValue(c, out var pb) && pb != PadButton.None) { what = "Pad:" + pb; break; }
        if (_keys && what != null) { Toast("There's no controller for the game here. Press a key on a keyboard"); return; }
        if (what == null) { Toast("That button isn't one a game knows"); return; }
        Picked(what);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (_listen == null) { base.OnKeyDown(e); return; }
        e.Handled = e.SuppressKeyPress = true;
        if (_listen == ListenFor.Menu) { if (e.KeyCode == Keys.Escape) StopListening(); return; }
        int code = e.KeyCode switch { Keys.ShiftKey => (int)Keys.LShiftKey, Keys.ControlKey => (int)Keys.LControlKey, Keys.Menu => (int)Keys.LMenu, var k => (int)k };
        var key = Commands.Keyboard.SelectMany(r => r).FirstOrDefault(k => Enum.TryParse<Keys>(k.Key[4..], true, out var v) && (int)v == code).Key;
        if (key != null) { StopListening(); Picked(key); }
    }

    // ------------------------------------------------------------------ the button for the controller menu

    static string PressText(MenuPress p) => p switch { MenuPress.Press => "Press", MenuPress.Hold => "Hold for half a second", _ => "Double press" };
    static string ButtonsText(MenuButton m) => string.Join(" + ", m.Buttons.Select(ControlName));
    string MenuButtonText() => MenuButtonText(_engine);
    public static string MenuButtonText(Engine e) { var m = e.MenuButtonNow.Button; return m.Press == MenuPress.Press ? ButtonsText(m) : (m.Press == MenuPress.Hold ? "Hold " : "Double press ") + ButtonsText(m); }

    void PushMenuButton() => Push("menubutton", "Menu button", () =>
    {
        var (key, m) = _engine.MenuButtonNow; var rows = new List<Row>();
        if (key.Length == 0) { rows.Add(new Row { Kind = Kind.Info, Label = "No controller is connected", Help = "Turn on the controller you want to change. Every kind of controller has its own menu button.", Part = "Steam" }); return rows; }
        string kind = _engine.ControllerKind.Length > 0 ? _engine.ControllerKind : "controller", home = PadArt.NameOf("Steam");
        MenuButton Copy() => new() { Buttons = m.Buttons.ToList(), Press = m.Press, HomeToo = m.HomeToo };
        void Set(MenuButton b) { _engine.SetMenuButton(key, b); Rebuild(); Invalidate(); }
        rows.Add(Tag(Line("Menu button", "Press the button you want, or two together. It then only opens the menu: games don't get it.", () => ButtonsText(m), () => Listen(ListenFor.Menu)), "On your " + kind));
        bool must = m.Buttons.Count == 1 && MenuButton.NeededInMenus(m.Buttons[0]);
        rows.Add(Pick("How to press it", must ? "The menus use this button, so it has to be held or pressed twice." : "With hold or double press, a normal press still reaches the game.", () => m.Press, v => { var c = Copy(); c.Press = v; Set(c); }, must ? new[] { MenuPress.Hold, MenuPress.Double } : Enum.GetValues<MenuPress>(), PressText, () => { }));
        if (!m.IsHome) rows.Add(Flip(home + " opens it too", "Off: only the button above does. Ctrl+Alt+Home on a keyboard always works.", () => m.HomeToo, v => { var c = Copy(); c.HomeToo = v; Set(c); }, () => { }));
        if (!m.IsHome) rows.Add(Line("Back to " + home, "As it was.", () => "", () => { _engine.SetMenuButton(key, null); Toast("The menu button is " + home + " again"); Rebuild(); Invalidate(); }));
        foreach (var r in rows) r.Part = string.Join(' ', m.Buttons.Select(b => PartOf(Templates.SlotOf(b))));
        return rows;
    });

    void HeardMenu(TritonButtons got)
    {
        var c = MenuButton.Held(got);
        if (c.Count == 0) { Toast("The triggers can't open the menu. Pick a button"); return; }
        if (c.Count > 3) { Toast("Three buttons at most"); return; }
        var (key, was) = _engine.MenuButtonNow;
        var m = new MenuButton { Buttons = c, Press = was.IsHome ? MenuPress.Press : was.Press, HomeToo = was.HomeToo };
        if (!m.Works) { m.Press = MenuPress.Hold; Toast($"The menus use {ControlName(c[0])}, so hold it to open the menu", 4000); }
        else Toast(m.IsHome ? "The menu button is " + PadArt.NameOf("Steam") : (m.Press == MenuPress.Press ? "" : PressText(m.Press) + ": ") + ButtonsText(m) + " opens the menu now");
        _engine.SetMenuButton(key, m); Rebuild(); Invalidate();
    }

    // ------------------------------------------------------------------ layouts to load, and saving

    static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Switcher OS layouts");
    string Sort => _keys ? "keys" : "pad"; // which kind a saved one is

    void PushLayouts() => Push("layouts", "Layouts", () =>
    {
        var rows = new List<Row>(); var saved = _engine.Config.SavedLayouts;
        void Load(PadLayout l, bool ask, string? says = null) { void Do() { _l = l.Clone(); _set = _l.Sets[0]; while (_pages.Count > 1) _pages.RemoveAt(_pages.Count - 1); Changed(); Toast(says ?? l.Name + " is on"); } if (ask) Ask($"Use {l.Name}?", "It takes the place of the layout you have here now.", "Use it", Do); else Do(); }
        rows.Add(Tag(Flip(UseName, UseHelp, () => InUse, v => { Hand(); InUse = v; Commit(); }, () => { Rebuild(); Invalidate(); }), _l.Name));
        rows.Add(new Row { Kind = Kind.Line, Label = "Rename it", Value = () => _l.Name, Glyph = "\uE8AC", Run = () => Name("Name this layout", _l.Name, t => { _l.Name = t; Changed(); }) });
        rows.Add(new Row { Kind = Kind.Line, Label = "Save it to your layouts", Help = "Then it can be used for other games too.", Glyph = "\uE734", Run = () => Name("Name this layout", _l.Name, t => { _l.Name = t; var c = _l.Clone(); c.About = Sort; saved.RemoveAll(x => x.Name == t && x.About == c.About); saved.Add(c); _engine.Config.Save(); Changed(); Toast("Saved " + t); }) });
        rows.Add(new Row { Kind = Kind.Line, Label = "Save it to a file", Help = "In Documents, Switcher OS layouts. To keep it safe or give it to someone.", Glyph = "\uE896", Run = SaveFile });
        rows.Add(new Row { Kind = Kind.Line, Label = "Undo all changes", Help = "Back to how it was when you opened this screen.", Glyph = "\uE7A7", Dim = _l.ToText() == _before, Run = () =>
        {
            if (_l.ToText() == _before) { Toast("Nothing was changed"); return; }
            Ask("Undo all changes?", "The layout goes back to how it was when you opened this screen.", "Undo them", () => { _l = PadLayout.FromText(_before)!; _set = _l.Sets[0]; Changed(); InUse = _wasUsed; Commit(); Rebuild(); Toast("As it was"); });
        } });
        int first = rows.Count;
        foreach (var t in _for == For.Home ? new (string Name, string About, Func<PadLayout> Make)[] { ("While Home is held", "Mouse on the right side, volume and brightness on the D-pad, screenshot, magnifier and keyboard.", Templates.HomeKeys) } : _keys ? Templates.ForKeys : Templates.ForPads) { var make = t.Make; rows.Add(new Row { Kind = Kind.Line, Label = t.Name, Help = t.About, Glyph = "\uE8A5", Run = () => Load(make(), InUse) }); }
        rows[first].Group = "Start from";
        if (_for is For.Pad or For.Keys) rows.Add(new Row { Kind = Kind.Line, Label = "As it was at first", Help = "The buttons, sticks and trackpads from before anything was changed here.", Glyph = "\uE713", Run = () => Load(Templates.FromProfile(_p, _keys), InUse) });
        first = rows.Count;
        foreach (var s in saved.Where(s => s.About == Sort))
        {
            var one = s;
            void Gone() => Ask($"Delete {one.Name}?", "Games that already use it keep their own copy.", "Delete", () => { saved.Remove(one); _engine.Config.Save(); Rebuild(); });
            rows.Add(new Row { Kind = Kind.Line, Label = s.Name, Help = "Saved by you.", Glyph = "\uE734", Run = () => Load(one, InUse), Remove = Gone, Gear = () => Side(one.Name, new() { ("Use it", "\uE73E", () => Load(one, InUse)), ("Rename", "\uE8AC", () => Name("Name this layout", one.Name, t => { one.Name = t; _engine.Config.Save(); Rebuild(); Invalidate(); })), ("Delete", "\uE74D", Gone) }) });
        }
        // Layouts of other games, and the one for every game.
        if (_for != For.Home) foreach (var p in Cfg.Profiles.Where(p => !p.SharesControls && (!ReferenceEquals(p, _p) || _for == For.Desktop)))
        {
            var other = p.LayoutFor(_keys ? Mode.KeyboardMouse : Mode.Xbox) ?? Templates.FromProfile(p, _keys); string from = ReferenceEquals(p, Cfg.Default) ? "Every game" : p.Name;
            rows.Add(new Row { Kind = Kind.Line, Label = other.Name, Note = "From " + from, Help = "A copy of the layout of " + (ReferenceEquals(p, Cfg.Default) ? "every game" : p.Name) + ".", Glyph = "\uE8C8", Run = () => Load(other, InUse) });
        }
        rows.Add(new Row { Kind = Kind.Line, Label = "Load one from a file", Help = "A layout file you or someone else saved.", Glyph = "\uE838", Run = () => ShellMode.PickFile?.Invoke("Pick a controller layout", new[] { ".json" }, Directory.Exists(Folder) ? Folder : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), f =>
        {
            PadLayout? l = null; try { if (new FileInfo(f).Length < 4_000_000) l = PadLayout.FromText(File.ReadAllText(f)); } catch { }
            if (l == null) Toast("That file isn't a controller layout"); else Load(l, InUse);
            Invalidate();
        }) });
        rows[first].Group = "Your layouts";
        return rows;
    });

    string UseName => Games ? "Use your changes" : "Use this layout";
    string UseHelp => !InUse ? "The first change you make also turns it on." : Games ? "Off: everything works as it did before you changed it here. Your changes are kept." : "Off brings back the usual one. The layout is kept.";

    void SaveFile()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var bad = Path.GetInvalidFileNameChars(); var name = new string(_l.Name.Select(c => bad.Contains(c) ? '-' : c).ToArray()).Trim(' ', '.'); if (name.Length == 0) name = "Layout";
            var file = Path.Combine(Folder, name + ".json"); for (int i = 2; File.Exists(file); i++) file = Path.Combine(Folder, $"{name} {i}.json");
            File.WriteAllText(file, _l.ToText()); Toast("Saved in Documents, Switcher OS layouts, as " + Path.GetFileName(file), 5000);
        }
        catch (Exception e) { Toast("Couldn't save it: " + e.Message, 4000); }
    }
}
