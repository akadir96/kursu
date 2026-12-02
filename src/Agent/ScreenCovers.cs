using System.Drawing;
using System.Windows.Forms;
using ClassroomControl.Shared;
using ClassroomControl.UiKit;

namespace ClassroomControl.Agent;

// İkinci (ve sonraki) monitörler: giriş, kilit ya da yansıtma ekranı açıkken öğrenci diğer
// monitörde çalışmaya devam edemesin diye o ekranları düz bir örtüyle kaplar.
// Örtüler odak almaz (WS_EX_NOACTIVATE), kapatılamaz, her tikte doğru ekrana ve öğrencinin
// baktığı sanal masaüstüne taşınır. Monitör takılıp çıkarılırsa kendiliğinden yeniden kurulur.
internal sealed class ScreenCovers
{
    private readonly List<CoverForm> _covers = new();
    private string _layout = "";

    // top: o an öndeki tam ekran pencere (null ise örtüler gizlenir).
    public void Update(Form? top)
    {
        if (top is null) { HideAll(); return; }

        var own = Screen.FromControl(top);
        var others = Screen.AllScreens.Where(s => s.Bounds != own.Bounds).ToList();
        var layout = string.Join(";", others.Select(s => s.Bounds.ToString()));
        if (layout != _layout) { Rebuild(others); _layout = layout; }

        foreach (var c in _covers)
        {
            c.Fill = top.BackColor;
            if (c.Bounds != c.Target) c.Bounds = c.Target;
            if (!c.Visible) c.Show();
            c.TopMost = true;
            DesktopGuard.KeepOnCurrentDesktop(c, activate: false);
        }
    }

    public void HideAll()
    {
        foreach (var c in _covers) if (c.Visible) c.Hide();
    }

    private void Rebuild(List<Screen> screens)
    {
        foreach (var c in _covers) { c.AllowClose = true; c.Close(); c.Dispose(); }
        _covers.Clear();
        foreach (var s in screens) _covers.Add(new CoverForm(s.Bounds));
    }

    private sealed class CoverForm : Form
    {
        public Rectangle Target { get; }
        public bool AllowClose;
        private Color _fill = Color.Black;

        public CoverForm(Rectangle bounds)
        {
            Target = bounds;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = _fill;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        public Color Fill
        {
            set { if (_fill != value) { _fill = value; BackColor = value; Invalidate(); } }
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                // Araç penceresi (WS_EX_TOOLWINDOW) DEĞİL: onlar sanal masaüstüne taşınamıyor.
                const int WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOPMOST = 0x8;
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.Smooth(g);
            g.Clear(_fill);
            var dark = _fill.GetBrightness() < 0.5f;
            var text = dark ? Color.FromArgb(150, 255, 255, 255) : Color.FromArgb(120, 0, 0, 0);
            using var f = Ui.F(16);
            Ui.DrawText(g, Brand.FullName, f, text, ClientRectangle,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!AllowClose && e.CloseReason is not (CloseReason.ApplicationExitCall or CloseReason.WindowsShutDown)) e.Cancel = true;
            base.OnFormClosing(e);
        }
    }
}
