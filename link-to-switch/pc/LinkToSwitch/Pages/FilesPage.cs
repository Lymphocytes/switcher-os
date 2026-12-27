using LinkToSwitch.UI;

namespace LinkToSwitch;

/// <summary>Files and the clipboard, both ways.</summary>
internal sealed class FilesPage : Page
{
    public override string Glyph => "\uE8B7"; public override string Title => "Files";
    Rows? _r;
    public override void Draw(Graphics g, float u, RectangleF a)
    {
        _r ??= new Rows(M, "files"); var L = Theme.L; var p = P; bool on = p is { On: true }; _r.Clear();
        _r.Add(new RowLook { Glyph = "\uE74A", Hue = Hue.Blue, Key = "send", Title = "Send files to the phone", Sub = on ? "They land in its Downloads" : "Works when the phone is linked", Dim = !on }, () => F.Put(new FileView(f => Hub.Give(p!, f))));
        _r.Add(new RowLook { Glyph = "\uE77F", Hue = Hue.Violet, Key = "clip", Title = "Send what's copied here", Sub = "Text or files on this PC's clipboard", Dim = !on }, Copied);
        _r.Add(new RowLook { Glyph = "\uE8AB", Hue = Hue.Teal, Key = "auto", Title = "Send every copied text by itself", Sub = "Passwords from password managers stay here", On = Settings.Now.SendClipboard }, () => { Settings.Now.SendClipboard = !Settings.Now.SendClipboard; Settings.Save(); });
        _r.Add(new RowLook { Glyph = "\uE8B7", Hue = Hue.Amber, Key = "folder", Title = "Open the folder with received files", Sub = Settings.Now.Files }, () => { if (!Win.Open(Settings.Now.Files)) F.Toast("Windows couldn't open the folder"); });
        if (Hub.Files.Count > 0) _r.Head("Lately");
        foreach (var f in Hub.Files)
        {
            var it = f; var (gl, h) = FileView.Kind(f.Name); var way = f.ToPhone ? "To the phone" : "From the phone"; var size = f.Size >= 0 ? FileView.Size(f.Size) : "";
            _r.Add(new RowLook { Glyph = f.State == 2 ? "\uE7BA" : gl, Hue = f.State == 2 ? Hue.Red : h, Key = "f" + f.At.Ticks + f.Name, Title = f.Name, Sub = f.State switch { 0 => $"{way}, {FileView.Size(f.Done)}{(size.Length > 0 ? " of " + size : "")}", 1 => $"{way}, {size}", _ => $"{way}, not finished. {f.Why}" }, Level = f.State == 0 && f.Size > 0 ? f.Part : null, Value = f.State == 0 ? f.Size > 0 ? $"{f.Part * 100:0}%" : "" : MainForm.Ago(f.At) }, () =>
            {
                if (it.State == 0) F.Ask((it.ToPhone ? "Stop sending " : "Stop receiving ") + it.Name + "?", "What already arrived is thrown away.", "Stop", () => it.Stop = true, "Go on");
                else if (it.State == 2 && it.ToPhone && it.Path.Length > 0) F.Choose(it.Name, it.Why, ("\uE72C", "Send it again", Hue.Blue, () => { if (P is { } q) Hub.Give(q, new[] { it.Path }); }));
                else if (it.State == 1 && it.Path.Length > 0) F.Choose(it.Name, way, ("\uE8A5", "Show it in its folder", Hue.Blue, () => Show(it.Path)), ("\uE74A", "Send it to the phone", Hue.Teal, () => { if (P is { } q) Hub.Give(q, new[] { it.Path }); }));
            });
        }
        float w = Math.Min(1200 * u, a.Width); _r.Draw(g, u, new RectangleF(a.X, a.Y, w, a.Height), rowH: 92);
        if (a.Width - w > 380 * u) Theme.Para(g, "You can also drop files on this window, or press Ctrl V here.\n\nOn the phone, use Share in any app and pick Link to Switch. Photos, links and text come over the same way.", Theme.T(27 * u), L.Mist, new RectangleF(a.X + w + 90 * u, a.Y + 10 * u, a.Width - w - 90 * u, 500 * u));
    }
    static void Show(string path) { if (File.Exists(path)) try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = false })?.Dispose(); } catch { } }
    void Copied()
    {
        if (P is not { On: true } p) return; try { if (Clipboard.ContainsFileDropList()) { Hub.Give(p, Clipboard.GetFileDropList().Cast<string>().ToList()); return; } } catch { }
        if (Clips.Text() is { Length: > 0 } t) F.Try(() => Clips.Send(p, t), "Copied to the phone"); else F.Toast("There's nothing copied on this PC");
    }
    public override void Nav(NavKey k) { if (k == NavKey.Up) _r?.Step(-1); else if (k == NavKey.Down) _r?.Step(1); else if (k == NavKey.A) _r?.Go(); }
    public override (string, string?)[] Prompts() => new[] { ("A", "Choose"), ("LB RB", "Tabs"), ("B", (string?)"Close") };
    public override void Click(PointF p) { if (_r != null && _r.Hit(p)) _r.Go(); }
}
