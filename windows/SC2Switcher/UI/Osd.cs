namespace SC2Switcher.UI;

/// <summary>A short message in a pill at the top middle of the screen, over anything (games and apps too). Never takes focus.</summary>
internal static class Osd
{
    sealed class Pill : Form
    {
        public string Text2 = "";
        public Pill()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            BackColor = Color.Black; TransparencyKey = Color.Black; DoubleBuffered = true; TopMost = true;
        }
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x80 | 0x08000000 | 0x20 | 0x8; return cp; } }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Setup(g);
            float u = Kit.Unit(Screen.PrimaryScreen!.Bounds.Size);
            var r = new RectangleF(1, 1, Width - 2, Height - 2);
            Theme.Fill(g, r, r.Height / 2 * Math.Min(1, Theme.L.Corner * 1.2f), Theme.L.Panel);
            Theme.Line(g, Text2, Theme.T(30 * u, true), Theme.L.Text, r, 0);
        }
    }

    static Pill? _pill;
    static readonly System.Windows.Forms.Timer _t = new() { Interval = 2800 };

    public static void Show(string text)
    {
        _pill ??= new Pill();
        _t.Tick -= Hide; _t.Tick += Hide;
        _pill.Text2 = text;
        var b = Screen.PrimaryScreen!.Bounds; float u = Kit.Unit(b.Size);
        using (var g = _pill.CreateGraphics())
        {
            int w = (int)Math.Min(Theme.Width(g, text, Theme.T(30 * u, true)) + 80 * u, b.Width * 0.9f), h = (int)(76 * u);
            _pill.Bounds = new Rectangle(b.Left + (b.Width - w) / 2, b.Top + (int)(44 * u), w, h);
        }
        if (!_pill.Visible) _pill.Show();
        SC2Switcher.Native.Win.SetWindowPos(_pill.Handle, SC2Switcher.Native.Win.HWND_TOPMOST, 0, 0, 0, 0, SC2Switcher.Native.Win.SWP_NOMOVE | SC2Switcher.Native.Win.SWP_NOSIZE | SC2Switcher.Native.Win.SWP_NOACTIVATE | SC2Switcher.Native.Win.SWP_SHOWWINDOW);
        _pill.Invalidate();
        _t.Stop(); _t.Start();
    }

    static void Hide(object? sender, EventArgs e) { _t.Stop(); _pill?.Hide(); }
}
