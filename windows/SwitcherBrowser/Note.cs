using SC2Switcher.UI;

namespace SwitcherBrowser;

/// <summary>A short message over the page, for when the bar that normally shows it is hidden. Never takes focus or clicks.</summary>
internal sealed class Note : Form
{
    string _text = "";
    float _s = 1;

    public Note()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        DoubleBuffered = true;
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle |= 0x08000000 /*NOACTIVATE*/ | 0x80 /*TOOLWINDOW*/ | 0x20 /*TRANSPARENT: clicks go through*/; return p; }
    }

    /// <summary>Shows the text at the top of the browser window, or takes it away.</summary>
    public void Say(Form browser, string? text, float s)
    {
        if (text == null || browser.WindowState == FormWindowState.Minimized) { if (Visible) Hide(); return; }
        _text = text; _s = s;
        using var probe = Graphics.FromHwnd(IntPtr.Zero);
        var on = browser.RectangleToScreen(browser.ClientRectangle);
        int w = (int)Math.Min(on.Width - 40 * s, Theme.Width(probe, text, Theme.T(27 * s, true)) + 56 * s), h = (int)(64 * s);
        Bounds = new Rectangle(on.X + (on.Width - w) / 2, on.Y + (int)(28 * s), w, h);
        using (var path = Theme.Round(new RectangleF(0, 0, w, h), 16 * s * Theme.L.Corner + 1)) { var old = Region; Region = new Region(path); old?.Dispose(); }
        BackColor = Theme.L.GoDeep;
        if (!Visible) Show(browser);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Setup(e.Graphics);
        Theme.Line(e.Graphics, _text, Theme.T(27 * _s, true), Color.White, new RectangleF(26 * _s, 0, Width - 46 * _s, Height));
    }
}
