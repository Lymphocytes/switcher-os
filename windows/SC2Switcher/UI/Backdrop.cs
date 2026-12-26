namespace SC2Switcher.UI;

/// <summary>The darkened wallpaper behind every screen: made once per size, look and picture, in the background, and shared.</summary>
internal static class Backdrop
{
    static readonly object _lock = new();
    static Layer? _l; static string _key = ""; static string _making = "";
    /// <summary>Raised on a background thread when a new picture is ready.</summary>
    public static event Action? Ready;

    static string KeyOf(string wall, Size s) => $"{SC2Switcher.Shell.Wallpaper.Resolve(wall)}|{Theme.L.Id}|{s.Width}x{s.Height}";

    static Layer Make(string wall, Size s, Color ink) => new(s.Width, s.Height, g =>
    {
        using (var b = SC2Switcher.Shell.Wallpaper.Render(wall, s.Width, s.Height, false)) g.DrawImage(b, 0, 0, s.Width, s.Height);
        using var sh = new SolidBrush(Color.FromArgb(200, ink));
        g.FillRectangle(sh, 0, 0, s.Width, s.Height);
    });

    /// <summary>Makes the picture ahead of time, so the first screen that needs it doesn't wait.</summary>
    public static void Prepare(Size s, string wall)
    {
        if (s.Width <= 0 || s.Height <= 0) return;
        lock (_lock)
        {
            var key = KeyOf(wall, s); var ink = Theme.L.Ink;
            if (_key == key && _l != null || _making == key) return;
            _making = key;
            Task.Run(() =>
            {
                Layer? b = null; try { b = Make(wall, s, ink); } catch (Exception e) { Program.Trace("backdrop: " + e.Message); }
                bool ok = false;
                lock (_lock) { if (_making == key) { if (b != null) { _l?.Dispose(); _l = b; _key = key; b = null; ok = true; } _making = ""; } }
                b?.Dispose();
                if (ok) Ready?.Invoke();
            });
        }
    }

    /// <summary>Fills the screen with the backdrop. Until it's ready the look's own colour stands in.</summary>
    public static void Draw(Graphics g, Size s, string wall, bool wait = false)
    {
        if (s.Width <= 0 || s.Height <= 0) return;
        lock (_lock)
        {
            var key = KeyOf(wall, s);
            if (_key != key && wait) { _l?.Dispose(); _l = Make(wall, s, Theme.L.Ink); _key = key; }
            if (_key == key && _l != null) { _l.Put(g); return; }
        }
        g.Clear(Theme.L.Ink);
        Prepare(s, wall);
    }
}
