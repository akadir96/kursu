using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using ClassroomControl.UiKit;

namespace ClassroomControl.Agent;

// "Ekranımı yansıt" — iki görünüm:
//  - TAM EKRAN (öğretmen tüm ekranı ya da "bölümü tam ekran" paylaşınca): ekranı kaplar, öğrenci
//    bilgisayarını kullanamaz; kilit ekranı gibi Alt+F4 vb. ile kapanmaz.
//  - PENCERE (öğretmen ekranın bir bölümünü paylaşınca, varsayılan): bölümle AYNI BOYUTTA bir pencere,
//    ekranın sağ üstünde, hep üstte. Öğrenci bakıp kendi programında yazabilir; pencereyi taşıyıp
//    büyütebilir ama kapatamaz. Odağı çalmaz.
// Öğretmen durdurunca ya da bağlantı kopunca kapanır.
public sealed class ProjectionForm : Form
{
    private Image? _image;
    private bool _active;
    private readonly bool _windowed;
    private Size _contentSize;
    private static readonly Color BarBg = Ui.Hex("#0D2A1A");
    private static readonly Color BarText = Ui.Hex("#6EE7B7");

    public ProjectionForm(bool windowed = false)
    {
        _windowed = windowed;
        BackColor = Color.Black;
        KeyPreview = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        TopMost = true;

        if (windowed)
        {
            Text = "Öğretmenin paylaştığı bölüm";
            try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); } catch { }
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = false;   // gözden kaybolmasın
            MaximizeBox = true;    // öğrenci büyütebilir
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.Manual;
            MinimumSize = new Size(Ui.Px(240), Ui.Px(160));
        }
        else
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = DesktopGuard.FullScreenPin.Target; // görev çubuğu dahil tüm ekran
            _ = new DesktopGuard.FullScreenPin(this);    // yarım ekrana tutturma / küçültme yok
            ShowInTaskbar = false;
            Deactivate += (_, _) => { if (_active) BeginInvoke(() => { TopMost = true; Activate(); }); };
        }
    }

    public bool IsActive => _active;

    // Pencere modunda kapatma düğmesi (X) de devre dışı.
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            if (_windowed) cp.ClassStyle |= 0x200; // CS_NOCLOSE
            return cp;
        }
    }

    // Pencere açılırken odağı öğrencinin programından çalmasın.
    protected override bool ShowWithoutActivation => _windowed;

    // Tam ekran başlat.
    public void Start()
    {
        _active = true;
        if (!Visible) Show();
        TopMost = true;
        if (!_windowed) Activate();
        Invalidate();
    }

    // Pencere başlat: içerik (paylaşılan bölüm) bu boyutta; ekrana sığmazsa oranı korunarak küçültülür.
    public void StartWindow(int width, int height)
    {
        var first = !_active || _contentSize != new Size(width, height);
        _contentSize = new Size(Math.Max(1, width), Math.Max(1, height));
        if (first)
        {
            var wa = Screen.PrimaryScreen!.WorkingArea;
            var chrome = SizeFromClientSize(new Size(100, 100)) - new Size(100, 100);
            var bar = Ui.Px(30);
            var maxW = (int)(wa.Width * 0.9) - chrome.Width;
            var maxH = (int)(wa.Height * 0.9) - chrome.Height - bar;
            var s = Math.Min(1.0, Math.Min((double)maxW / _contentSize.Width, (double)maxH / _contentSize.Height));
            ClientSize = new Size((int)(_contentSize.Width * s), (int)(_contentSize.Height * s) + bar);
            Location = new Point(wa.Right - Width - Ui.Px(16), wa.Top + Ui.Px(16)); // sağ üst
        }
        Start();
    }

    public void Stop()
    {
        _active = false;
        Hide();
        _image?.Dispose();
        _image = null;
    }

    // Ağdan gelen kare (UI iş parçacığında çağrılır).
    public void SetFrame(Image img)
    {
        var old = _image;
        _image = img;
        old?.Dispose();
        if (_active) Invalidate();
    }

    public void EnsureShown()
    {
        if (!_active) return;
        if (_windowed) { if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; }
        else DesktopGuard.FullScreenPin.Apply(this);
        if (!Visible) Show();
        if (_windowed) { TopMost = true; return; } // pencerede odak çalma
        if (Form.ActiveForm != this) { TopMost = true; Activate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Color.Black);
        var bar = _windowed ? Ui.Px(30) : Ui.Px(40);
        var area = new Rectangle(0, bar, ClientSize.Width, ClientSize.Height - bar);

        if (_image is not null)
        {
            var s = Math.Min((float)area.Width / _image.Width, (float)area.Height / _image.Height);
            var w = _image.Width * s; var h = _image.Height * s;
            // Birebir boyuttaysa hiç ölçekleme (en keskin); değilse yüksek kaliteli ölçekleme.
            g.InterpolationMode = Math.Abs(s - 1f) < 0.01f ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(_image, area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h);
        }
        else
        {
            using var f = Ui.F(_windowed ? 13 : 16);
            TextRenderer.DrawText(g, "Öğretmen ekranı bekleniyor…", f, area, Ui.Hex("#9AA4AF"),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        // Üst şerit
        using (var b = new SolidBrush(BarBg)) g.FillRectangle(b, 0, 0, ClientSize.Width, bar);
        Ui.Smooth(g);
        var d = Ui.Px(8);
        using (var dot = new SolidBrush(Ui.Hex("#22C55E"))) g.FillEllipse(dot, Ui.Px(14), (bar - d) / 2f, d, d);
        using var tf = Ui.FSemi(_windowed ? 12 : 14);
        var title = _windowed ? "Öğretmenin paylaştığı bölüm" : "Öğretmen ekranı yansıtılıyor";
        Ui.DrawText(g, title, tf, BarText, new Rectangle(Ui.Px(30), 0, ClientSize.Width - Ui.Px(40), bar));
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason is not (CloseReason.ApplicationExitCall or CloseReason.WindowsShutDown)) e.Cancel = true;
        base.OnFormClosing(e);
    }
}
