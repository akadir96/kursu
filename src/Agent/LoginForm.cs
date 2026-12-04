using ClassroomControl.Shared;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using ClassroomControl.UiKit;

namespace ClassroomControl.Agent;

// Açılış giriş ekranı (design/Giris.dc.html). Sunucuya (öğretmen bilgisayarına) bağlıyken
// görünür. Öğrenci adını yazar (en fazla 13 karakter) ve öğretmenden izin ister.
// Kilit açma kodu ile de geçilebilir. Sunucu yoksa bu ekran hiç gösterilmez.
public sealed class LoginForm : Form
{
    private const int MaxNameLength = 13;

    private readonly Label _clock = new();
    private readonly Label _date = new();
    private readonly Label _leftHint = new();

    private readonly RoundPanel _card = new();
    private readonly Label _title = new();
    private readonly Label _hint = new();
    private readonly Chip _connected = new();
    private readonly Label _nameLabel = new();
    private readonly Label _countLabel = new();
    private readonly RoundTextBox _name = new(Day.Card, Day.InputBorder, Day.Text);
    private readonly RoundButton _request = new();
    private readonly RoundPanel _sent = new();
    private readonly Label _status = new();
    private readonly Panel _divider = new();
    private readonly LinkLabel _codeToggle = new();
    private readonly RoundTextBox _code = new(Day.Card, Day.InputBorder, Day.Text);
    private readonly RoundButton _codeBtn = new();

    private readonly RoundButton _infoBtn = new();
    private readonly RoundPanel _info = new();
    private readonly System.Windows.Forms.Timer _tick = new();

    private bool _requested, _showCode;

    // Öğretmen konsolundan yeni kod gelince güncellenir (SetUnlockCode komutu).
    public string UnlockCode { get; set; }

    // Öğrenci izin istediğinde tetiklenir (ad parametresiyle).
    public event Action<string>? OnRequestAccess;
    // Doğru kilit açma kodu girildiğinde tetiklenir.
    public event Action? OnUnlocked;

    public LoginForm(string unlockCode)
    {
        UnlockCode = unlockCode;

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = DesktopGuard.FullScreenPin.Target; // görev çubuğu dahil tüm ekran
        _ = new DesktopGuard.FullScreenPin(this);    // yarım ekrana tutturma / küçültme yok
        TopMost = true;
        ShowInTaskbar = false;
        BackColor = Day.Bg;
        Font = Ui.F(14);
        KeyPreview = true;
        DoubleBuffered = true;

        BuildLeft();
        BuildCard();
        BuildInfo();

        Resize += (_, _) => LayoutAll();
        Shown += (_, _) => { LayoutAll(); _name.Box.Focus(); };

        _tick.Interval = 1000;
        _tick.Tick += (_, _) => UpdateClock();
        _tick.Start();
        UpdateClock();

        // Odak kaçarsa geri al.
        Deactivate += (_, _) => { if (Visible) BeginInvoke(() => { TopMost = true; Activate(); }); };
    }

    // ---- Sol: saat / tarih ----

    private void BuildLeft()
    {
        foreach (var l in new[] { _clock, _date, _leftHint })
        {
            l.BackColor = Day.Bg;
            l.AutoSize = false;
            Controls.Add(l);
        }
        _clock.Font = Ui.F(96, FontStyle.Bold);
        _clock.ForeColor = Day.Text;
        _date.Font = Ui.F(20);
        _date.ForeColor = Day.Muted;
        _leftHint.Font = Ui.F(15);
        _leftHint.ForeColor = Day.Subtle;
        _leftHint.Text = "Ders başlamadan bilgisayarı açmak için öğretmeninizin onayı gerekir.";
    }

    private void UpdateClock()
    {
        var now = DateTime.Now;
        _clock.Text = now.ToString("HH:mm");
        var tr = CultureInfo.GetCultureInfo("tr-TR");
        _date.Text = tr.TextInfo.ToTitleCase(now.ToString("dddd, d MMMM", tr));
    }

    // ---- Sağ: giriş kartı ----

    private void BuildCard()
    {
        _card.FillColor = Day.Card;
        _card.Radius = 18;
        _card.Width = Ui.Px(420);
        Controls.Add(_card);

        _title.Text = "Hoş geldiniz";
        _title.Font = Ui.F(24, FontStyle.Bold);
        _title.ForeColor = Day.Text;

        _hint.Text = "Bilgisayarı kullanmak için adınızı yazıp öğretmeninizden izin isteyin.";
        _hint.Font = Ui.F(14);
        _hint.ForeColor = Day.Muted;

        _connected.BackColor = Day.Card;
        _connected.Font = Ui.F(13);
        _connected.Set("Öğretmen bilgisayarına bağlı", Day.OkBg, Day.OkText, Day.OkDot);

        _nameLabel.Text = "Adınız";
        _nameLabel.Font = Ui.FSemi(14);
        _nameLabel.ForeColor = Day.Text;
        _countLabel.Font = Ui.F(12);
        _countLabel.ForeColor = Day.Subtle;
        _countLabel.TextAlign = ContentAlignment.MiddleRight;
        _countLabel.Text = $"0/{MaxNameLength}";

        _name.Height = Ui.Px(48);
        _name.Box.MaxLength = MaxNameLength;
        _name.Box.PlaceholderText = "Adınızı yazın";
        _name.Box.AccessibleName = "Adınız";
        _name.Box.TextChanged += (_, _) => _countLabel.Text = $"{_name.Text.Length}/{MaxNameLength}";
        _name.Box.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; RequestAccess(); } };

        _request.Text = "Öğretmenden izin iste";
        _request.Font = Ui.FSemi(16);
        _request.Fill = Day.Blue;
        _request.TextColor = Color.White;
        _request.Height = Ui.Px(50);
        _request.Margin = Padding.Empty;
        _request.Click += (_, _) => RequestAccess();

        _sent.FillColor = Day.InfoBg;
        _sent.Radius = 12;
        _sent.Controls.Add(new Label { Text = "İstek gönderildi", Font = Ui.F(15, FontStyle.Bold), ForeColor = Day.InfoTitle, BackColor = Day.InfoBg, AutoSize = true, Location = new Point(Ui.Px(18), Ui.Px(18)) });
        _sent.Controls.Add(new Label { Text = "Öğretmeninizin onayı bekleniyor…", Font = Ui.F(14), ForeColor = Day.InfoText, BackColor = Day.InfoBg, AutoSize = true, Location = new Point(Ui.Px(18), Ui.Px(46)) });
        _sent.Height = Ui.Px(84);

        _status.Font = Ui.F(13);
        _status.ForeColor = Day.Error;

        _divider.BackColor = Day.Line;
        _divider.Height = 1;

        _codeToggle.Text = "Kilit açma kodu ile giriş";
        _codeToggle.Font = Ui.FSemi(14);
        _codeToggle.LinkColor = Day.Blue;
        _codeToggle.ActiveLinkColor = Day.BlueHover;
        _codeToggle.LinkBehavior = LinkBehavior.HoverUnderline;
        _codeToggle.AutoSize = true;
        _codeToggle.LinkClicked += (_, _) => { _showCode = !_showCode; LayoutCard(); if (_showCode) _code.Box.Focus(); };

        _code.Height = Ui.Px(48);
        _code.Box.UseSystemPasswordChar = true;
        _code.Box.PlaceholderText = "Kilit açma kodu";
        _code.Box.AccessibleName = "Kilit açma kodu";
        _code.Box.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; TryCode(); } };

        _codeBtn.Text = "Aç";
        _codeBtn.Fill = Day.Dark;
        _codeBtn.TextColor = Color.White;
        _codeBtn.Height = Ui.Px(48);
        _codeBtn.Width = Ui.Px(72);
        _codeBtn.Margin = Padding.Empty;
        _codeBtn.Click += (_, _) => TryCode();

        foreach (Control c in new Control[] { _title, _hint, _nameLabel, _countLabel, _status })
        {
            c.BackColor = Day.Card;
            if (c is Label l) l.AutoSize = false;
        }
        _codeToggle.BackColor = Day.Card;
        _card.Controls.AddRange(new Control[] { _title, _hint, _connected, _nameLabel, _countLabel, _name, _request, _sent, _status, _divider, _codeToggle, _code, _codeBtn });
    }

    // Kart içi yerleşim: görünen parçalara göre yukarıdan aşağı dizilir, kart yüksekliği ayarlanır.
    private void LayoutCard()
    {
        var pad = Ui.Px(32);
        var w = _card.Width - pad * 2;
        var gap = Ui.Px(18);
        var y = pad;

        int place(Control c, int height, int x = -1, int width = -1)
        {
            c.Location = new Point(x < 0 ? pad : x, y);
            c.Size = new Size(width < 0 ? w : width, height);
            return c.Bottom;
        }
        int textHeight(Label l) => TextRenderer.MeasureText(l.Text, l.Font, new Size(w, 0), TextFormatFlags.WordBreak).Height;

        y = place(_title, Ui.Px(34)) + Ui.Px(6);
        y = place(_hint, textHeight(_hint)) + gap;
        _connected.Location = new Point(pad, y);
        y = _connected.Bottom + gap;

        _nameLabel.Visible = _countLabel.Visible = _name.Visible = _request.Visible = !_requested;
        _sent.Visible = _requested;
        if (!_requested)
        {
            place(_nameLabel, Ui.Px(22));
            place(_countLabel, Ui.Px(22), pad + w - Ui.Px(60), Ui.Px(60));
            y += Ui.Px(28);
            y = place(_name, Ui.Px(48)) + Ui.Px(14);
            y = place(_request, Ui.Px(50)) + gap;
        }
        else
        {
            y = place(_sent, Ui.Px(84)) + gap;
        }

        _status.Visible = !string.IsNullOrEmpty(_status.Text);
        if (_status.Visible) y = place(_status, textHeight(_status)) + Ui.Px(12);

        y = place(_divider, 1) + Ui.Px(8);
        _codeToggle.Location = new Point(pad, y + Ui.Px(10));
        y += Ui.Px(44);

        _code.Visible = _codeBtn.Visible = _showCode;
        if (_showCode)
        {
            y += Ui.Px(4);
            place(_codeBtn, Ui.Px(48), pad + w - _codeBtn.Width, _codeBtn.Width);
            y = place(_code, Ui.Px(48), pad, w - _codeBtn.Width - Ui.Px(10));
        }
        _card.Height = y + pad - Ui.Px(8);
        LayoutAll();
    }

    // Ekran yerleşimi: solda saat, sağda kart, ikisi birlikte ortalanır.
    private void LayoutAll()
    {
        if (ClientSize.Width == 0) return;
        var top = Ui.Px(24 + 44 + 24);
        var bottom = ClientSize.Height - Ui.Px(48);
        var side = Math.Max(Ui.Px(48), (ClientSize.Width - Ui.Px(1040)) / 2);

        _card.Left = ClientSize.Width - side - _card.Width;
        _card.Top = top + Math.Max(0, (bottom - top - _card.Height) / 2);

        var leftW = Math.Max(Ui.Px(200), _card.Left - side - Ui.Px(48));
        var clockH = Ui.Px(116);
        var dateH = Ui.Px(30);
        var hintH = TextRenderer.MeasureText(_leftHint.Text, _leftHint.Font, new Size(Math.Min(leftW, Ui.Px(360)), 0), TextFormatFlags.WordBreak).Height;
        var blockH = clockH + dateH + Ui.Px(24) + hintH;
        var ly = top + Math.Max(0, (bottom - top - blockH) / 2);
        _clock.SetBounds(side - Ui.Px(6), ly, leftW, clockH);
        _date.SetBounds(side, ly + clockH, leftW, dateH);
        _leftHint.SetBounds(side, ly + clockH + dateH + Ui.Px(24), Math.Min(leftW, Ui.Px(360)), hintH);

        _infoBtn.Location = new Point(ClientSize.Width - Ui.Px(32) - _infoBtn.Width, Ui.Px(24));
        _info.Location = new Point(ClientSize.Width - Ui.Px(32) - _info.Width, Ui.Px(80));
        Invalidate();
    }

    // ---- "!" bilgilendirme (KVKK aydınlatma metni) ----

    private void BuildInfo()
    {
        _infoBtn.Text = "!";
        _infoBtn.Font = Ui.F(20, FontStyle.Bold);
        _infoBtn.Fill = Day.WarnBg;
        _infoBtn.Border = Day.WarnBorder;
        _infoBtn.TextColor = Day.WarnText;
        _infoBtn.Size = new Size(Ui.Px(44), Ui.Px(44));
        _infoBtn.Radius = 22;
        _infoBtn.AccessibleName = "Bilgilendirme";
        _infoBtn.Click += (_, _) => ToggleInfo();
        Controls.Add(_infoBtn);

        _info.FillColor = Day.Card;
        _info.BorderColor = Day.Line;
        _info.Radius = 14;
        _info.Width = Ui.Px(400);
        _info.Visible = false;

        var pad = Ui.Px(20);
        var w = _info.Width - pad * 2;
        var y = pad;
        var head = new Label { Text = "Bilgilendirme", Font = Ui.F(15, FontStyle.Bold), ForeColor = Day.Text, BackColor = Day.Card, AutoSize = true, Location = new Point(pad, y + Ui.Px(4)) };
        var close = new RoundButton { Text = "×", Font = Ui.F(18), Fill = Color.Transparent, TextColor = Day.Subtle, Size = new Size(Ui.Px(32), Ui.Px(32)), Location = new Point(_info.Width - pad - Ui.Px(28), y), AccessibleName = "Kapat", Radius = 8 };
        close.Click += (_, _) => ToggleInfo();
        _info.Controls.Add(head);
        _info.Controls.Add(close);
        y += Ui.Px(40);

        string[] paragraphs =
        {
            "Bu bilgisayar, okulun sınıf yönetim sistemi (" + Brand.Name + ") ile yönetilmektedir.",
            "Ders sırasında sınıf öğretmeni ekranınızı ve öndeki uygulamanın adını görebilir; bilgisayarı kilitleyebilir, sesini kapatabilir, kendi ekranını yansıtabilir, sizinle mesajlaşabilir ve gerektiğinde uzaktan kontrol edebilir. Uzaktan kontrol sırasında ekranınızda bunu belirten bir uyarı görünür.",
            "Öğretmen, masaüstünüzdeki paylaşılan klasöre dosya gönderebilir ve oradaki dosyaları toplayabilir. Giriş ekranına yazdığınız ad, öğretmenin listesinde görünür.",
            "Bu bilgiler yalnızca okulun yerel ağında, ders düzenini sağlamak için kullanılır; internete ya da başka bir sunucuya gönderilmez. Kişisel verileriniz 6698 sayılı Kişisel Verilerin Korunması Kanunu kapsamında işlenir.",
            "Ayrıntılı bilgi ve haklarınız için sınıf öğretmeninize veya okul yönetimine başvurabilirsiniz."
        };
        using var f = Ui.F(13);
        foreach (var p in paragraphs)
        {
            var h = TextRenderer.MeasureText(p, f, new Size(w, 0), TextFormatFlags.WordBreak).Height;
            _info.Controls.Add(new Label { Text = p, Font = Ui.F(13), ForeColor = Day.TextBody, BackColor = Day.Card, AutoSize = false, Size = new Size(w, h + 2), Location = new Point(pad, y) });
            y += h + Ui.Px(8);
        }
        _info.Height = y + pad - Ui.Px(8);
        Controls.Add(_info);
    }

    private void ToggleInfo()
    {
        _info.Visible = !_info.Visible;
        if (_info.Visible) _info.BringToFront();
    }

    // ---- Davranış ----

    // Yeni bağlantıda çağrılır (TrayApp). Yansıtma/kilit sonrası yeniden göründüğünde ÇAĞRILMAZ:
    // öğrencinin "İstek gönderildi" durumu korunur.
    public void ResetForNewSession()
    {
        _requested = false;
        _status.Text = "";
        _code.Text = "";
        LayoutCard();
    }

    private void RequestAccess()
    {
        var name = _name.Text.Trim();
        if (string.IsNullOrEmpty(name)) { SetStatus("Önce adınızı yazın."); _name.Box.Focus(); return; }
        _requested = true;
        _status.Text = "";
        LayoutCard();
        OnRequestAccess?.Invoke(name);
    }

    private void TryCode()
    {
        if (_code.Text == UnlockCode)
        {
            _code.Text = "";
            OnUnlocked?.Invoke();
        }
        else
        {
            SetStatus("Kod hatalı.");
            _code.Text = "";
            _code.Box.Focus();
        }
    }

    private void SetStatus(string text)
    {
        _status.Text = text;
        LayoutCard();
    }

    // Öğretmen reddederse çağrılır.
    public void ShowDenied(string? reason)
    {
        _requested = false;
        SetStatus(string.IsNullOrWhiteSpace(reason) ? "İsteğiniz reddedildi. Öğretmeninize danışın." : $"Reddedildi: {reason}");
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        Day.DrawBrand(g, new Point(Ui.Px(32), Ui.Px(24)), Day.Text);
        using var f = Ui.F(13);
        var fy = ClientSize.Height - Ui.Px(40);
        Ui.DrawText(g, Environment.MachineName, f, Day.Subtle, new Rectangle(Ui.Px(32), fy, Ui.Px(400), Ui.Px(24)));
        Ui.DrawText(g, Brand.FullName, f, Day.Subtle, new Rectangle(ClientSize.Width - Ui.Px(432), fy, Ui.Px(400), Ui.Px(24)),
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Alt+F4 / kapat: hiçbir şey yapma. (Önceden ekran gizleniyordu ve öğrenci izinsiz geçiyordu.)
        // Ekranı yalnızca uygulama kapatır: izin, doğru kod ya da öğretmen onayı ile.
        // Yalnız uygulamanın kendisi (Application.Exit) ve Windows kapanırken izin ver. Alt+F4
        // "UserClosing", dışarıdan gönderilen kapat mesajı (ör. taskkill) "None", Görev Yöneticisi
        // "TaskManagerClosing" gelir; hepsi engellenir.
        if (e.CloseReason is not (CloseReason.ApplicationExitCall or CloseReason.WindowsShutDown)) e.Cancel = true;
        base.OnFormClosing(e);
    }

    // Koruma: izin yokken ekran herhangi bir yolla gizlendiyse ya da küçültüldüyse geri getir.
    public void EnsureShown()
    {
        DesktopGuard.FullScreenPin.Apply(this);
        if (!Visible) Show();
        TopMost = true;
        if (Form.ActiveForm != this) Activate();
    }
}
