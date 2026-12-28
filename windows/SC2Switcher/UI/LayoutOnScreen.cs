using System.Diagnostics;
using System.Runtime.InteropServices;
using SC2Switcher.Mapping;
using SC2Switcher.Shell;

namespace SC2Switcher.UI;

/// <summary>What a layout does outside the controller: its menus on top of the game, its messages, and the commands that are the switcher's own.</summary>
internal sealed class LayoutOnScreen
{
    readonly Engine _engine; Glass? _glass; MenuLook? _shown;

    public Action ShowMenu = () => { }, ShowHome = () => { }, ShowModes = () => { }, ShowKeyboard = () => { };

    public LayoutOnScreen(Engine engine)
    {
        _engine = engine;
        engine.LayoutMenu += Menu; engine.LayoutCommand += Run;
        engine.LayoutNote += (say, beep) => { if (say != null) Osd.Show(say); if (beep) UiSound.Beep(); };
    }

    void Menu(MenuLook? m)
    {
        _shown = m;
        if (m == null) { _glass?.Hide(); return; }
        try { Put(m); } catch (Exception e) { Program.Trace("layout menu: " + e.Message); }
    }

    void Put(MenuLook m)
    {
        var screen = Screen.PrimaryScreen!.Bounds; var at = Rectangle.Round(RectangleF.Inflate(MenuArt.Place(screen, m.Menu), 24, 24)); at.Intersect(screen);
        if (at.Width < 1 || at.Height < 1) return;
        using var pic = new Bitmap(at.Width, at.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(pic)) { Theme.Setup(g); g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; g.TranslateTransform(-at.X, -at.Y); MenuArt.Draw(g, screen, m.Menu, m.Picked, _engine.PlayingLayout, (float)Math.Clamp(m.Menu.Opacity, 5, 100) / 100); }
        _glass ??= new Glass();
        _glass.Put(pic, at.Location);
        if (!_glass.Visible) _glass.Show();
        Native.Win.SetWindowPos(_glass.Handle, Native.Win.HWND_TOPMOST, 0, 0, 0, 0, Native.Win.SWP_NOMOVE | Native.Win.SWP_NOSIZE | Native.Win.SWP_NOACTIVATE);
    }

    void Run(string what)
    {
        Program.Trace("layout command: " + what); var c = _engine.Config;
        switch (what)
        {
            case "Menu": ShowMenu(); break;
            case "Home": ShowHome(); break;
            case "Modes": ShowModes(); break;
            case "Keyboard": ShowKeyboard(); break;
            case "Screenshot": Task.Run(() => Capture.Screenshot(c)); break;
            case "Replay": ReplayMenu.Open(_engine); break;
            case "SaveReplay": ReplayMenu.Save(_engine); break;
            case "Record": Task.Run(() => Capture.ToggleRecording(c)); break;
            case "Magnifier":
                var open = Process.GetProcessesByName("Magnify");
                if (open.Length == 0) Shell.Settings.Sys.Open("magnify.exe"); else foreach (var p in open) using (p) try { p.Kill(); } catch { }
                break;
            case "CloseGame": if (OverlayMenu.FrontApp() is var (h, name, _)) Foreground.CloseApp(h, name, Osd.Show, c, "use the same button again"); break;
            case "BrightDown": case "BrightUp":
                try { Shell.Hub.QuickSettings.Brightness ??= Shell.Settings.DisplayApi.Brightness(); } catch { }
                if (Shell.Hub.QuickSettings.Brightness == null) Osd.Show("This screen's brightness can't be changed from here"); else { Shell.Hub.QuickSettings.AdjustBrightness(what == "BrightUp" ? 1 : -1); Osd.Show($"Brightness {Shell.Hub.QuickSettings.Brightness * 100:0} %"); }
                break;
            case "Sleep": ShellMode.Sleep(); break;
            case "Restart": ShellMode.Restart(); break;
            case "ShutDown": ShellMode.ShutDown(); break;
        }
    }

    /// <summary>A window made only of its picture, see-through where the picture is. Never takes the focus or a click.</summary>
    sealed class Glass : Form
    {
        public Glass() { FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Text = "Controller layout menu"; }
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000 | 0x8; return cp; } }
        public void Put(Bitmap pic, Point at)
        {
            IntPtr dc = CreateCompatibleDC(IntPtr.Zero), bmp = pic.GetHbitmap(Color.FromArgb(0)), old = SelectObject(dc, bmp);
            try { var size = pic.Size; var from = Point.Empty; uint blend = 0x01FF0000; if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref at, ref size, dc, ref from, 0, ref blend, 2)) Program.Trace("layout menu: window error " + Marshal.GetLastWin32Error()); }
            finally { SelectObject(dc, old); DeleteObject(bmp); DeleteDC(dc); }
        }
    }
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr screen, ref Point at, ref Size size, IntPtr dc, ref Point from, uint key, ref uint blend, uint flags);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
}
