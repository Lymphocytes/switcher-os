using LinkToSwitch.UI;

namespace LinkToSwitch;

internal sealed class SettingsPage : Page
{
    public override string Glyph => "\uE713"; public override string Title => "Settings";
    Rows? _r; bool? _boot;
    public override void Shown() { _boot = Startup.On; Firewall.Look(); }
    static void Set(Action a) { a(); Settings.Save(); }
    public override void Draw(Graphics g, float u, RectangleF a)
    {
        _r ??= new Rows(M, "settings"); _boot ??= Startup.On; var s = Settings.Now; _r.Clear();
        _r.Head("Phones");
        foreach (var p in Hub.Phones) { var it = p; _r.Add(new RowLook { Glyph = "\uE8EA", Hue = p.On ? Hue.Green : Hue.Grey, Key = p.Device.Id, Title = p.Name, Sub = (p.On ? "Linked" : "Not linked, last seen " + MainForm.Ago(p.Device.LastSeen.ToLocalTime())) + (p.Device.Model.Length > 0 && p.Device.Model != p.Name ? ", " + p.Device.Model : "") }, () => F.Choose(it.Name, "", ("\uE8EA", "Use this one on the screens", Hue.Green, () => { Set(() => s.Phone = it.Device.Id); F.Follow(); if (!it.On) F.Toast(it.Name + " is used as soon as it's linked again"); }), ("\uE74D", "Remove it", Hue.Red, () => F.Ask("Remove " + it.Name + "?", "It can't connect to this PC anymore until you pair it again.", "Remove", () => { Hub.Forget(it); F.Follow(); }, "Keep it")))); }
        _r.Add(new RowLook { Glyph = "\uED14", Hue = Hue.Blue, Key = "add", Title = "Add a phone", Sub = "Shows one code that brings the app and pairs it" }, F.Pair);
        _r.Head("On this PC");
        _r.Add(new RowLook { Glyph = "\uE7E8", Hue = Hue.Green, Key = "boot", Title = "Start with Windows", Sub = "Quietly, next to the clock", On = _boot }, () => { Startup.On = _boot != true; _boot = Startup.On; });
        _r.Add(new RowLook { Glyph = "\uEA8F", Hue = Hue.Amber, Key = "pop", Title = "Show notifications as they come", Sub = "In the corner, also over games in borderless mode", On = s.Popups }, () => Set(() => s.Popups = !s.Popups));
        _r.Add(new RowLook { Glyph = "\uE767", Hue = Hue.Violet, Key = "snd", Title = "Button sounds", On = s.Sounds }, () => Set(() => s.Sounds = !s.Sounds));
        _r.Add(new RowLook { Glyph = "\uE740", Hue = Hue.Teal, Key = "full", Title = "Full screen", Sub = "F11 does the same", On = F.IsFull }, () => { F.Full(!F.IsFull); Set(() => s.FullScreen = F.IsFull); });
        var look = Theme.Looks.FirstOrDefault(l => l.Id == s.Look);
        _r.Add(new RowLook { Glyph = Theme.GlyphPalette, Hue = Hue.Pink, Key = "look", Title = "Look", Sub = "The phone follows it", Value = look?.Name ?? "Same as Switcher OS" }, () => F.Choose("Look", "", new (string, string, Hue, Action)[] { ("\uE8AB", "Same as Switcher OS", Hue.Blue, () => Looks.Choose("")) }.Concat(Theme.Looks.Select(l => (Theme.GlyphPalette, l.Name, Hue.Violet, (Action)(() => Looks.Choose(l.Id))))).ToArray()));
        _r.Add(new RowLook { Glyph = "\uE72E", Hue = Hue.Red, Key = "wall", Title = "Windows Firewall", Sub = "Only your own network can reach this PC, and only this app", Value = Firewall.Allowed switch { true => "Lets phones in", false => "Blocks phones", _ => "Not sure" } }, () => { if (Firewall.Allowed == true) F.Toast("Nothing to do here"); else F.Try(async () => { if (!await Firewall.Ask()) throw new Exception("Not changed"); }, "Phones on your network can reach this PC now"); });
        _r.Head("About");
        _r.Add(new RowLook { Glyph = "\uE895", Hue = Hue.Green, Key = "upd", Title = Updater.Ready is { } nv ? $"Update to {nv} now" : "Updates", Sub = Updater.Status, Value = Updater.WithSwitcher ? "" : s.AutoUpdate ? "By themselves" : "Only when I say so" }, () => { if (Updater.WithSwitcher) F.Toast(Updater.Status); else F.Choose("Updates", Updater.Status,
            Updater.Ready != null ? ("\uE896", "Put it in now", Hue.Green, () => Updater.Put(true)) : ("\uE72C", "Look for one now", Hue.Green, () => _ = Updater.Look()),
            ("\uE895", s.AutoUpdate ? "Ask me first from now on" : "Let them go in by themselves", Hue.Blue, () => Set(() => s.AutoUpdate = !s.AutoUpdate))); });
        _r.Add(new RowLook { Glyph = "\uE8BD", Hue = Hue.Pink, Key = "bug", Title = "Report a problem", Sub = "Sends us an issue on GitHub. You see all of it first" }, () => Report.Begin(F));
        _r.Add(new RowLook { Glyph = "\uE946", Hue = Hue.Grey, Key = "about", Title = "Link to Switch " + typeof(SettingsPage).Assembly.GetName().Version!.ToString(3), Sub = "Your phone and this PC talk over your own network only. No accounts, no statistics" }, () => F.Ask("Link to Switch", "Made from scratch for Switcher OS. Phone and PC talk straight to each other, encrypted, and check each other's identity from the moment you pair them. It isn't made by or connected to Microsoft, Google or any phone maker.", "OK", () => { }, "Close"));
        _r.Draw(g, u, new RectangleF(a.X, a.Y, Math.Min(1300 * u, a.Width), a.Height), rowH: 90);
    }
    public override void Nav(NavKey k) { if (k == NavKey.Up) _r?.Step(-1); else if (k == NavKey.Down) _r?.Step(1); else if (k == NavKey.A) _r?.Go(); }
    public override (string, string?)[] Prompts() => new[] { ("A", "Choose"), ("LB RB", "Tabs"), ("B", (string?)"Close") };
    public override void Click(PointF p) { if (_r != null && _r.Hit(p)) _r.Go(); }
}
