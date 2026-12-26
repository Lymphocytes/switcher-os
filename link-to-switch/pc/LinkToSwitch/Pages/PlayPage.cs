using LinkToSwitch.UI;

namespace LinkToSwitch;

/// <summary>For gaming: the phone as a controller, touchpad and keyboard, voices, and where the sound goes.</summary>
internal sealed class PlayPage : Page
{
    public override string Glyph => "\uE7FC"; public override string Title => "Play"; Rows? _r;
    static void Set(Action a) { a(); Settings.Save(); }
    public override void Draw(Graphics g, float u, RectangleF a)
    {
        _r ??= new Rows(M, "play"); var s = Settings.Now; var on = Hub.Phones.Where(p => p.On).ToList(); _r.Clear(); var outs = Sounds.Outputs;
        _r.Head("Sound");
        _r.Add(new RowLook { Glyph = "\uE767", Hue = Hue.Violet, Key = "out", Title = "Play this PC's sound through", Value = outs.FirstOrDefault(d => d.IsDefault)?.Name ?? "Nothing found" }, () => { if (outs.Count > 0) F.Choose("Where should the sound come out?", "For everything on this PC", outs.Select(d => (d.IsDefault ? "\uE73E" : "\uE767", d.Name, d.IsDefault ? Hue.Green : Hue.Violet, (Action)(() => Sounds.Output(d.Id)))).ToArray()); });
        foreach (var p in on) { var it = p; _r.Add(new RowLook { Glyph = "\uE8EA", Hue = Hue.Blue, Key = "hear" + p.Device.Id, Title = "Also play it on " + p.Name, Sub = "Handy with earphones in the phone", On = Sounds.Hears(p) }, () => Sounds.Listen(it, !Sounds.Hears(it))); }
        _r.Head("Voice chat");
        foreach (var p in on) _r.Add(new RowLook { Glyph = "\uE720", Hue = Sounds.Talks(p) ? Hue.Green : Hue.Grey, Key = "talk" + p.Device.Id, Title = p.Name, Sub = Sounds.Talks(p) ? "In the voice chat" : "On the phone: Play, then Voice chat", Level = Sounds.Talks(p) ? MathF.Sqrt(Sounds.Level(p)) : null }, () => { });
        _r.Add(new RowLook { Glyph = "\uE720", Hue = Hue.Teal, Key = "mic", Title = "This PC's microphone joins in", Sub = "Phones that are listening hear it", On = s.PcMic, Level = s.PcMic && (Sounds.InVoice || on.Any(Sounds.Hears)) ? MathF.Sqrt(Sounds.PcLevel) : null }, () => { Set(() => s.PcMic = !s.PcMic); Sounds.Again(); });
        _r.Add(new RowLook { Glyph = "\uE8F2", Hue = Hue.Amber, Key = "to", Title = "Voices from phones come out of", Sub = "Pick a virtual cable to use the phone as a microphone in games", Value = s.TalkTo.Length == 0 ? "Same as the PC's sound" : outs.FirstOrDefault(d => d.Id == s.TalkTo)?.Name ?? "Unplugged, so the usual one" }, () => F.Choose("Where should the voices come out?", "", new (string, string, Hue, Action)[] { ("\uE767", "Same as the PC's sound", Hue.Green, () => To("")) }.Concat(outs.Select(d => ("\uE767", d.Name, Hue.Amber, (Action)(() => To(d.Id))))).ToArray()));
        _r.Head("Phone as a controller");
        _r.Add(new RowLook { Glyph = "\uE7FC", Hue = Hue.Green, Key = "ctl", Title = "Phones may control this PC", Sub = Input_.Driver == false ? "Touchpad and keyboard work. The controller needs the ViGEmBus driver, which Switcher OS brings" : "Controller, touchpad and keyboard", On = s.PhonesControl }, () => { Set(() => s.PhonesControl = !s.PhonesControl); if (!s.PhonesControl) foreach (var p in on) Input_.Pad(p, false); });
        _r.Add(new RowLook { Glyph = "\uE72E", Hue = Hue.Blue, Key = "adm", Title = "Touchpad and keyboard work everywhere", Sub = Hands.Asking ? "Windows is asking for the OK" : Hands.Trouble.Length > 0 ? Hands.Trouble : "Also in Switcher OS Home and programs run as administrator. Windows asks each time", On = Hands.On }, () => { if (Hands.On) Hands.TurnOff(); else Hands.TurnOn(); });
        foreach (var p in on.Where(Input_.PadOn)) _r.Add(new RowLook { Glyph = "\uE73E", Hue = Hue.Green, Key = "pad" + p.Device.Id, Title = p.Name + " is a controller now", Sub = "Games see it as an Xbox-style controller" }, () => { });
        float w = Math.Min(1180 * u, a.Width); _r.Draw(g, u, new RectangleF(a.X, a.Y, w, a.Height), rowH: 90);
        if (a.Width - w > 380 * u) Theme.Para(g, on.Count == 0 ? "Link a phone first. Then it can be a controller, a touchpad, a keyboard, a microphone or an extra speaker." : (Sounds.Trouble.Length > 0 ? Sounds.Trouble + ".\n \n" : "") + "On the phone, open Link to Switch and tap Play. Everyone with a linked phone can join: each phone is its own controller and has its own voice.\n \nUse earphones on the phone while you talk, or the speakers here are heard too.", Theme.T(27 * u), Theme.L.Mist, new RectangleF(a.X + w + 100 * u, a.Y + 46 * u, a.Width - w - 100 * u, 620 * u));
    }
    static void To(string id) { Set(() => Settings.Now.TalkTo = id); Sounds.Again(); }
    public override void Nav(NavKey k) { if (k == NavKey.Up) _r?.Step(-1); else if (k == NavKey.Down) _r?.Step(1); else if (k == NavKey.A) _r?.Go(); }
    public override (string, string?)[] Prompts() => new[] { ("A", "Choose"), ("LB RB", "Tabs"), ("B", (string?)"Close") };
    public override void Click(PointF p) { if (_r != null && _r.Hit(p)) _r.Go(); }
}
