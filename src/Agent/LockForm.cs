using ClassroomControl.Shared;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using ClassroomControl.UiKit;

namespace ClassroomControl.Agent;

// Tam ekran kilit penceresi. Açık uygulamaları kapatmaz, sadece üstlerini kaplar
// ve kullanımı engeller. İki görünüm:
//  - Süresiz kilit: gündüz tema, kilit simgesi.
//  - Sarı kart (design/SariKart.dc.html): eğik sarı kart, kalan süre, ilerleme çubuğu.
// Not: Yönetici yetkisi olmadan Ctrl+Alt+Del engellenemez; bu pencere yalnızca
// kendi üstünlüğünü korur (odak kaçarsa öne gelir).
public sealed class LockForm : Form
{
    private readonly System.Windows.Forms.Timer _tick = new();
    private DateTime? _untilUtc;
    private double _totalSeconds;
    private bool _active; // kilit ya da sarı kart sürüyor mu

    public LockForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = DesktopGuard.FullScreenPin.Target; // görev çubuğu dahil tüm ekran
        _ = new DesktopGuard.FullScreenPin(this);    // yarım ekrana tutturma / küçültme yok
        TopMost = true;
        ShowInTaskbar = false;
        BackColor = Day.Bg;
        KeyPreview = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);

        _tick.Interval = 1000;
        _tick.Tick += (_, _) => OnTick();
        _tick.Start();

        // Odak kaçarsa geri al (uygulama değiştirmeyi zorlaştırır).
        Deactivate += (_, _) => { if (Visible) BeginInvoke(() => { TopMost = true; Activate(); }); };
    }

    private bool IsYellow => _untilUtc is not null;

    // Süresiz kilit.
    public void ShowLock()
    {
        _active = true;
        _untilUtc = null;
        BackColor = Day.Bg;
        ShowOverlay();
    }

    // Sarı kart: untilUtc dolunca kendi kendine açılır.
    public void ShowYellowCard(DateTime untilUtc)
    {
        _active = true;
        _untilUtc = untilUtc;
        _totalSeconds = Math.Max(1, (untilUtc - DateTime.UtcNow).TotalSeconds);
        BackColor = Day.YellowBg;
        ShowOverlay();
    }

    public void HideLock()
    {
        _active = false;
        _untilUtc = null;
        Hide();
    }

    private void ShowOverlay()
    {
        if (!Visible) Show();
        TopMost = true;
        Activate();
        Invalidate();
    }

    private void OnTick()
    {
        if (_untilUtc is null) return;
        if (_untilUtc.Value <= DateTime.UtcNow)
        {
            HideLock();
            LockState.IsLocked = false;
            return;
        }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Ui.Smooth(g);
        g.Clear(BackColor);
        Day.DrawBrand(g, new Point(Ui.Px(32), Ui.Px(24)), Day.Text);

        if (IsYellow) PaintYellow(g); else PaintLock(g);

        using var f = Ui.F(13);
        var fy = ClientSize.Height - Ui.Px(40);
        var muted = IsYellow ? Day.StoneMuted : Day.Subtle;
        Ui.DrawText(g, Environment.MachineName, f, muted, new Rectangle(Ui.Px(32), fy, Ui.Px(400), Ui.Px(24)));
        Ui.DrawText(g, Brand.FullName, f, muted, new Rectangle(ClientSize.Width - Ui.Px(432), fy, Ui.Px(400), Ui.Px(24)),
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    private const TextFormatFlags Center = TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;

    // Ortalanmış metin çizer, kullandığı yüksekliği döner.
    private int CenteredText(Graphics g, string text, Font font, Color color, int y, int maxWidthCss)
    {
        var w = Math.Min(ClientSize.Width - Ui.Px(64), Ui.Px(maxWidthCss));
        var h = TextRenderer.MeasureText(g, text, font, new Size(w, 0), Center).Height;
        TextRenderer.DrawText(g, text, font, new Rectangle((ClientSize.Width - w) / 2, y, w, h), color, Center);
        return h;
    }

    private void PaintLock(Graphics g)
    {
        var cx = ClientSize.Width / 2;
        var blockH = Ui.Px(96 + 28 + 56 + 12 + 56 + 16 + 24);
        var y = (ClientSize.Height - blockH) / 2;

        var d = Ui.Px(96);
        using (var b = new SolidBrush(Ui.Hex("#DBEAFE"))) g.FillEllipse(b, cx - d / 2, y, d, d);
        Icons.Draw(g, Glyph.Lock, new RectangleF(cx - Ui.Px(24), y + Ui.Px(24), Ui.Px(48), Ui.Px(48)), Day.BlueHover, 1.8f);
        y += d + Ui.Px(28);

        using var title = Ui.F(40, FontStyle.Bold);
        y += CenteredText(g, "Bilgisayar kilitli", title, Day.Text, y, 900) + Ui.Px(12);
        using var sub = Ui.F(18);
        y += CenteredText(g, "Öğretmeniniz bilgisayarı kilitledi. Açık pencereleriniz kapanmaz.", sub, Day.Muted, y, 560) + Ui.Px(16);
        using var note = Ui.F(14);
        CenteredText(g, "Öğretmeniniz kilidi açtığında kaldığınız yerden devam edebilirsiniz.", note, Day.Subtle, y, 560);
    }

    private void PaintYellow(Graphics g)
    {
        var left = _untilUtc!.Value - DateTime.UtcNow;
        if (left < TimeSpan.Zero) left = TimeSpan.Zero;
        var minutes = Math.Max(1, (int)Math.Round(_totalSeconds / 60));

        var cx = ClientSize.Width / 2;
        var blockH = Ui.Px(132 + 28 + 56 + 20 + 56 + 28 + 170 + 20 + 24);
        var y = Math.Max(Ui.Px(88), (ClientSize.Height - blockH) / 2);

        // Eğik sarı kart (gölgeli)
        var cw = Ui.Px(96); var ch = Ui.Px(132);
        var state = g.Save();
        g.TranslateTransform(cx, y + ch / 2f);
        g.RotateTransform(-8);
        // Yumuşak gölge (CSS: 0 10px 24px rgba(180,120,0,.3)): giderek büyüyen soluk katmanlar.
        for (var i = 8; i >= 1; i--)
        {
            var spread = Ui.Px(i * 1.5f);
            using var sp = Ui.RoundRect(new RectangleF(-cw / 2f - spread, -ch / 2f + Ui.Px(10) - spread, cw + spread * 2, ch + spread * 2), Ui.Px(10) + spread);
            using var sb = new SolidBrush(Color.FromArgb(9, 180, 120, 0));
            g.FillPath(sb, sp);
        }
        using (var cp = Ui.RoundRect(new RectangleF(-cw / 2f, -ch / 2f, cw, ch), Ui.Px(10)))
        using (var cb = new SolidBrush(Day.YellowCard))
            g.FillPath(cb, cp);
        g.Restore(state);
        y += ch + Ui.Px(28);

        using var title = Ui.F(40, FontStyle.Bold);
        y += CenteredText(g, "Sarı kart", title, Day.Text, y, 900) + Ui.Px(12);
        using var sub = Ui.F(18);
        y += CenteredText(g, $"Bilgisayarınız öğretmeniniz tarafından {minutes} dakikalığına kilitlendi.", sub, Day.Stone, y, 520) + Ui.Px(28);

        // Kalan süre kutusu
        var boxW = Ui.Px(340); var boxH = Ui.Px(170);
        var box = new Rectangle(cx - boxW / 2, y, boxW, boxH);
        Ui.DrawCard(g, box, Ui.Px(16), Color.White, Day.YellowBorder, Math.Max(1, Ui.Scale));
        using var small = Ui.F(14);
        TextRenderer.DrawText(g, "Kalan süre", small, new Rectangle(box.X, box.Y + Ui.Px(20), boxW, Ui.Px(22)), Day.StoneMuted, Center);
        using var big = Ui.F(64, FontStyle.Bold);
        var time = $"{(int)left.TotalMinutes:00}:{left.Seconds:00}";
        TextRenderer.DrawText(g, time, big, new Rectangle(box.X, box.Y + Ui.Px(42), boxW, Ui.Px(84)), Day.YellowAccent, Center);

        var track = new RectangleF(cx - Ui.Px(130), box.Bottom - Ui.Px(32), Ui.Px(260), Ui.Px(8));
        using (var tp = Ui.RoundRect(track, Ui.Px(4)))
        using (var tb = new SolidBrush(Day.YellowTrack))
            g.FillPath(tb, tp);
        var pct = (float)Math.Clamp(left.TotalSeconds / _totalSeconds, 0, 1);
        if (pct > 0.01f)
        {
            using var fp = Ui.RoundRect(new RectangleF(track.X, track.Y, Math.Max(track.Height, track.Width * pct), track.Height), Ui.Px(4));
            using var fb = new SolidBrush(Day.YellowCard);
            g.FillPath(fb, fp);
        }
        y = box.Bottom + Ui.Px(20);

        using var note = Ui.F(14);
        CenteredText(g, "Süre bitince bilgisayarınız otomatik olarak açılır. Açık pencereleriniz kapanmaz.", note, Day.StoneMuted, y, 640);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Kullanıcı kapatamasın (Alt+F4 dahil); kilidi yalnızca öğretmen ya da süre açar.
        // Alt+F4 (UserClosing), dışarıdan kapat mesajı (None), Görev Yöneticisi: hepsi engellenir.
        if (e.CloseReason is not (CloseReason.ApplicationExitCall or CloseReason.WindowsShutDown)) e.Cancel = true;
        base.OnFormClosing(e);
    }

    public bool IsActive => _active;

    // Koruma: kilit sürerken ekran gizlendiyse ya da küçültüldüyse geri getir.
    public void EnsureShown()
    {
        if (!_active) return;
        DesktopGuard.FullScreenPin.Apply(this);
        if (!Visible) ShowOverlay();
        else if (Form.ActiveForm != this) { TopMost = true; Activate(); }
    }
}
