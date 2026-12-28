using System.Drawing;
using System.Windows.Forms;
using ClassroomControl.Shared;
using ClassroomControl.UiKit;

namespace ClassroomControl.Server;

// Öğretmen ayarları (design/Ayarlar.dc.html): sınıf bilgisi, kilit açma kodu,
// ekran görüntüsü sıklığı ve uygulamayı hepsinden kaldırma.
public sealed class SettingsForm : Form
{
    public event Action? OnUninstallAll;
    public event Action? OnCancelUninstall;
    public event Action<int>? OnSetCaptureMs;          // ms
    public event Action<bool>? OnSetCleanOnStart;      // açılışta Kürsü klasörünü boşalt
    public event Action? OnCleanNow;                   // bağlı herkesin Kürsü klasörünü şimdi boşalt
    public event Action<int>? OnSetProjectQuality;    // 0 standart, 1 yüksek, 2 çok yüksek
    public event Action<string>? OnSetUnlockCode;      // doğrulanmış yeni kod
    public event Action<int, string>? OnClassInfoChanged; // toplam PC, sınıf adı
    // Seçilen kurulum dosyasıyla güncellemeyi başlat; hata metni döner (null = başladı).
    public Func<string, string?>? OnSendUpdate;
    public event Action<string>? OnClassCodeChanged; // normalize edilmiş kod ("" = kod yok)
    private readonly List<string> _versions;
    private readonly string? _updateInProgress;
    private readonly string _classCode;
    private RoundTextBox _code = null!;

    private readonly ServerSettings _settings;
    private readonly int _online, _seen;
    private readonly Panel _content = new();
    private int _col; // bölüm kartlarının genişliği

    // Sınıf bölümü alanları (pencere kapanınca kaydedilir)
    private RoundTextBox _total = null!;
    private RoundTextBox _className = null!;

    public SettingsForm(ServerSettings settings, int onlineCount, int seenCount, int queuedUninstall,
                        List<string>? versions = null, string? updateInProgress = null, string classCode = "")
    {
        _classCode = classCode;
        _versions = versions ?? new();
        _updateInProgress = updateInProgress;
        _settings = settings;
        _online = onlineCount;
        _seen = seenCount;

        Text = "Ayarlar";
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = Ui.F(14);
        ClientSize = new Size(Ui.Px(760), Math.Min(Ui.Px(820), Screen.PrimaryScreen!.WorkingArea.Height - Ui.Px(80)));
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        Ui.UseDarkTitleBar(this);

        _content.Dock = DockStyle.Fill;
        _content.AutoScroll = true;
        _content.BackColor = Theme.Bg;
        Controls.Add(_content);
        Controls.Add(BuildHeader());

        _col = ClientSize.Width - Ui.Px(48) - SystemInformation.VerticalScrollBarWidth;
        var y = Ui.Px(24);
        y = ClassSection(y);
        y = LoginSection(y);
        y = UnlockCodeSection(y);
        y = CaptureSection(y);
        y = ProjectQualitySection(y);
        y = CleanSection(y);
        if (queuedUninstall > 0) y = QueuedUninstallSection(y, queuedUninstall);
        y = UpdateSection(y);
        y = UninstallSection(y);
        y = AboutSection(y);
        _content.Controls.Add(new Panel { Location = new Point(0, y), Size = new Size(1, Ui.Px(24)), BackColor = Theme.Bg }); // alt boşluk
    }

    private Control BuildHeader()
    {
        var h = Ui.Px(73);
        var header = new Panel { Dock = DockStyle.Top, Height = h, BackColor = Theme.Bg };
        header.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = Theme.Border });
        var back = new RoundButton { Glyph = Glyph.Back, Fill = Theme.Panel, Border = Theme.BorderStrong, TextColor = Theme.Text, Radius = 9, Size = new Size(Ui.Px(40), Ui.Px(40)), Location = new Point(Ui.Px(24), (h - Ui.Px(40)) / 2), AccessibleName = "Geri", DialogResult = DialogResult.Cancel };
        CancelButton = back;
        var title = new Label { Text = "Ayarlar", Font = Ui.F(18, FontStyle.Bold), ForeColor = Theme.Text, BackColor = Theme.Bg, AutoSize = true };
        title.Location = new Point(back.Right + Ui.Px(12), (h - title.PreferredHeight) / 2);
        header.Controls.Add(back);
        header.Controls.Add(title);
        return header;
    }

    // ---- Bölüm iskeleti: başlık + açıklama, içerik konumu döner ----

    private (RoundPanel card, int y) Section(int top, string title, string desc, bool danger = false)
    {
        var card = new RoundPanel
        {
            FillColor = Theme.Panel, BorderColor = danger ? Theme.DangerBorder : Theme.Border, Radius = 12,
            Location = new Point(Ui.Px(24), top), Width = _col
        };
        var pad = Ui.Px(20);
        var y = pad;
        card.Controls.Add(new Label { Text = title, Font = Ui.FSemi(16), ForeColor = danger ? Theme.DangerText : Theme.Text, BackColor = Theme.Panel, AutoSize = true, Location = new Point(pad, y) });
        y += Ui.Px(28);
        if (!string.IsNullOrEmpty(desc))
        {
            var size = TextRenderer.MeasureText(desc, Ui.F(13), new Size(_col - pad * 2, 0), TextFormatFlags.WordBreak);
            card.Controls.Add(new Label { Text = desc, Font = Ui.F(13), ForeColor = Theme.Muted, BackColor = Theme.Panel, AutoSize = false, Size = new Size(_col - pad * 2, size.Height + 2), Location = new Point(pad, y) });
            y += size.Height + Ui.Px(16);
        }
        _content.Controls.Add(card);
        return (card, y);
    }

    private static int Finish(RoundPanel card, int contentBottom)
    {
        card.Height = contentBottom + Ui.Px(20);
        return card.Bottom + Ui.Px(16);
    }

    private static Label FieldLabel(string text, Point at)
        => new() { Text = text, Font = Ui.F(13), ForeColor = Theme.TextSoft, BackColor = Theme.Panel, AutoSize = true, Location = at };

    private static RoundTextBox Field(Point at, int widthCss, string value)
        => new(Theme.Bg, Theme.BorderStrong, Theme.Text) { Location = at, Width = Ui.Px(widthCss), Text = value };

    private static void DigitsOnly(TextBox box) => box.KeyPress += (_, e) => { if (!char.IsControl(e.KeyChar) && !char.IsAsciiDigit(e.KeyChar)) e.Handled = true; };

    // ---- Sınıf ----

    private int ClassSection(int top)
    {
        var (card, y) = Section(top, "Sınıf", "Toplam bilgisayar sayısını elle girin. Sistem, kaç bilgisayarın bağlandığını bu sayıya göre karşılaştırır.");
        var x = Ui.Px(20);

        var totalLabel = FieldLabel("Toplam bilgisayar sayısı", new Point(x, y));
        card.Controls.Add(totalLabel);
        _total = Field(new Point(x, y + Ui.Px(24)), 120, _settings.TotalPcs > 0 ? _settings.TotalPcs.ToString() : "");
        _total.Width = Math.Max(_total.Width, totalLabel.PreferredWidth);
        _total.Box.MaxLength = 3;
        _total.Box.PlaceholderText = _seen.ToString();
        _total.Box.AccessibleName = "Toplam bilgisayar sayısı";
        DigitsOnly(_total.Box);

        var x2 = _total.Right + Ui.Px(16);
        card.Controls.Add(FieldLabel("Okul / sınıf adı", new Point(x2, y)));
        _className = Field(new Point(x2, y + Ui.Px(24)), 240, _settings.ClassName);
        _className.Box.MaxLength = 40;
        _className.Box.PlaceholderText = "ör. Bilişim Lab 1";
        _className.Box.AccessibleName = "Okul / sınıf adı";
        card.Controls.Add(_total);
        card.Controls.Add(_className);

        // Sınıf kodu (isteğe bağlı): öğrenci kurulumunda girilen kodla aynı olmalı.
        var x3 = _className.Right + Ui.Px(16);
        card.Controls.Add(FieldLabel("Sınıf kodu (isteğe bağlı)", new Point(x3, y)));
        _code = Field(new Point(x3, y + Ui.Px(24)), 170, _classCode);
        _code.Box.MaxLength = 32;
        _code.Box.PlaceholderText = "ör. LAB1";
        _code.Box.AccessibleName = "Sınıf kodu";
        card.Controls.Add(_code);
        y = _total.Bottom + Ui.Px(8);
        var hint = "İsteğe bağlı. Kodsuz kurulan öğrenci bilgisayarları ağdaki tüm öğretmen bilgisayarlarını görür, öğrenci " +
                   "giriş ekranında seçer. Kurulumda (Gelişmiş ayarlar) bu kod girilen bilgisayarlar yalnız bu kodlu öğretmene " +
                   "bağlanır; kodu bilmeyen başka bir konsol onlara bağlanamaz. Boş: kod yok.";
        var hintSize = TextRenderer.MeasureText(hint, Ui.F(12), new Size(_col - x * 2, 0), TextFormatFlags.WordBreak);
        card.Controls.Add(new Label { Text = hint, Font = Ui.F(12), ForeColor = Theme.Muted, BackColor = Theme.Panel, AutoSize = false, Size = new Size(_col - x * 2, hintSize.Height + 2), Location = new Point(x, y) });
        y += hintSize.Height + Ui.Px(12);

        // Beklenen / Bağlı / Eksik
        var stats = new FlowLayoutPanel { Location = new Point(x, y), AutoSize = true, BackColor = Theme.Panel, WrapContents = false, Margin = Padding.Empty };
        Label Part(string text, Color color, bool strong) => new()
        {
            Text = text, AutoSize = true, BackColor = Theme.Panel, ForeColor = color,
            Font = strong ? Ui.F(13, FontStyle.Bold) : Ui.F(13), Margin = new Padding(0, 0, strong ? Ui.Px(20) : 0, 0)
        };
        var expected = Part("", Theme.Text, true);
        var online = Part(_online.ToString(), Ui.Hex("#4ADE80"), true);
        var missing = Part("", Theme.WarnText, true);
        stats.Controls.AddRange(new Control[] { Part("Beklenen: ", Theme.Muted, false), expected, Part("Bağlı: ", Theme.Muted, false), online, Part("Eksik: ", Theme.Muted, false), missing });
        void updateStats()
        {
            var total = int.TryParse(_total.Text, out var t) && t > 0 ? t : 0;
            expected.Text = total > 0 ? total.ToString() : "—";
            missing.Text = total > 0 ? Math.Max(0, total - _online).ToString() : "—";
        }
        _total.Box.TextChanged += (_, _) => updateStats();
        updateStats();
        card.Controls.Add(stats);
        return Finish(card, y + Ui.Px(20));
    }

    // ---- Öğrenci giriş ekranı: öğretmen adı + sınıf listesi ----

    public event Action? OnEditRoster;
    public event Action<string>? OnTeacherNameChanged;
    private RoundTextBox _teacherName = null!;

    private int LoginSection(int top)
    {
        var (card, y) = Section(top, "Öğrenci giriş ekranı",
            "Öğrenciler giriş ekranında önce öğretmen bilgisayarını, sonra sınıflarını ve adlarını seçer. " +
            "Listede olmayan öğrenci adını yazar; girişini onaylayınca listeye eklenir.");
        var x = Ui.Px(20);
        card.Controls.Add(FieldLabel("Öğrencilerin gördüğü adınız", new Point(x, y)));
        _teacherName = Field(new Point(x, y + Ui.Px(24)), 280, _settings.TeacherName);
        _teacherName.Box.MaxLength = 30;
        _teacherName.Box.PlaceholderText = Environment.MachineName;
        _teacherName.Box.AccessibleName = "Öğrencilerin gördüğü adınız";
        card.Controls.Add(_teacherName);

        var classes = _settings.Roster.Count;
        var students = _settings.Roster.Values.Sum(l => l.Count);
        var edit = new RoundButton { Text = "Sınıf listesini düzenle…", Fill = Color.Transparent, Border = Theme.BorderStrong, TextColor = Theme.Text, Height = Ui.Px(40), Radius = 8, Font = Ui.FSemi(13) }.FitWidth(16);
        edit.Location = new Point(_teacherName.Right + Ui.Px(16), _teacherName.Top + (_teacherName.Height - edit.Height) / 2);
        edit.Click += (_, _) => OnEditRoster?.Invoke();
        card.Controls.Add(edit);
        var count = new Label { Text = classes == 0 ? "Liste boş" : $"{classes} sınıf, {students} öğrenci", Font = Ui.F(13), ForeColor = Theme.Muted, BackColor = Theme.Panel, AutoSize = true };
        count.Location = new Point(edit.Right + Ui.Px(12), edit.Top + (edit.Height - count.PreferredHeight) / 2);
        card.Controls.Add(count);
        return Finish(card, _teacherName.Bottom);
    }

    // ---- Kilit açma kodu ----

    private int UnlockCodeSection(int top)
    {
        var (card, y) = Section(top, "Kilit açma kodu",
            $"Öğrenci giriş ekranını kodla geçmek ve Kürsü'yü öğrenci bilgisayarından elle kaldırmak için. {UnlockCodeRule.MinLength}–{UnlockCodeRule.MaxLength} haneli, yalnızca rakam. Değiştirdiğinizde kod bağlı tüm bilgisayarlara aynı anda gönderilir; çevrimdışı olanlar bağlandığında alır.");
        var x = Ui.Px(20);

        card.Controls.Add(FieldLabel("Yeni kod", new Point(x, y)));
        var code = Field(new Point(x, y + Ui.Px(24)), 160, _settings.UnlockCode);
        code.Box.UseSystemPasswordChar = true;
        code.Box.MaxLength = UnlockCodeRule.MaxLength;
        code.Box.AccessibleName = "Yeni kilit açma kodu";
        DigitsOnly(code.Box);
        card.Controls.Add(code);

        var apply = new RoundButton { Text = "Tüm bilgisayarlara uygula", Fill = Theme.Blue, TextColor = Color.White, Location = new Point(code.Right + Ui.Px(12), code.Top) }.FitWidth();
        card.Controls.Add(apply);
        y = code.Bottom + Ui.Px(12);

        var status = new Label { AutoSize = true, Font = Ui.F(13), BackColor = Theme.Panel, Location = new Point(x, y) };
        void showDefaultWarning()
        {
            var isDefault = _settings.UnlockCode == ServerSettings.DefaultUnlockCode;
            status.Text = isDefault ? $"Kod hâlâ varsayılan ({ServerSettings.DefaultUnlockCode})." : "Kod ayarlandı.";
            status.ForeColor = isDefault ? Theme.WarnText : Theme.Muted;
        }
        showDefaultWarning();
        card.Controls.Add(status);

        apply.Click += (_, _) =>
        {
            var c = code.Text.Trim();
            if (!UnlockCodeRule.IsValid(c))
            {
                status.Text = $"Kod {UnlockCodeRule.MinLength}–{UnlockCodeRule.MaxLength} haneli olmalı ve yalnızca rakam içermeli.";
                status.ForeColor = Theme.DangerText;
                return;
            }
            OnSetUnlockCode?.Invoke(c);
            status.Text = c == ServerSettings.DefaultUnlockCode
                ? $"Gönderildi, ancak kod hâlâ varsayılan ({ServerSettings.DefaultUnlockCode})."
                : $"Yeni kod {_online} bağlı bilgisayara gönderildi.";
            status.ForeColor = c == ServerSettings.DefaultUnlockCode ? Theme.WarnText : Ui.Hex("#4ADE80");
        };
        return Finish(card, y + Ui.Px(20));
    }

    // ---- Ekran görüntüsü sıklığı ----

    // ---- Ekran yansıtma kalitesi ----

    private int ProjectQualitySection(int top)
    {
        var (card, y) = Section(top, "Ekran yansıtma kalitesi",
            "Yüksek kalitede yazılar daha keskin görünür; Wi-Fi zayıfsa ve görüntü takılıyorsa Standart'ı seçin. " +
            "Görüntü yalnız ekran değiştiğinde gönderilir.");
        var options = new (string label, int q)[] { ("Standart", 0), ("Yüksek (önerilen)", 1), ("Çok yüksek", 2) };
        var buttons = new List<RoundButton>();
        var x = Ui.Px(20);
        void select(int q)
        {
            for (var i = 0; i < buttons.Count; i++)
            {
                var on = options[i].q == q;
                buttons[i].Fill = on ? Theme.BlueSoftBg : Color.Transparent;
                buttons[i].Border = on ? Theme.Blue : Theme.BorderStrong;
                buttons[i].TextColor = on ? Theme.BlueSoftText : Theme.Text;
                buttons[i].Font = on ? Ui.FSemi(13) : Ui.F(13);
                buttons[i].AccessibleDescription = on ? "seçili" : null;
                buttons[i].Invalidate();
            }
        }
        foreach (var (label, q) in options)
        {
            var b = new RoundButton { Text = label, Height = Ui.Px(40), Radius = 8, Font = Ui.FSemi(13), Location = new Point(x, y) }.FitWidth(16);
            b.Click += (_, _) => { select(q); OnSetProjectQuality?.Invoke(q); };
            buttons.Add(b);
            card.Controls.Add(b);
            x = b.Right + Ui.Px(8);
        }
        select(_settings.ProjectQuality);
        return Finish(card, y + Ui.Px(40));
    }

    private int CleanSection(int top)
    {
        var (card, y) = Section(top, $"{Brand.Name} klasörünü temizleme",
            $"Öğrenci bilgisayarı açılınca masaüstündeki {Brand.Name} klasörünün içindekilerin hepsi silinir " +
            "(\"Öğretmenden Gelenler\" ve \"Öğretmene Gönder\"); her ders temiz başlar. Ödevleri bilgisayarı kapatmadan önce toplayın.");
        var options = new (string label, bool on)[] { ("Açılışta temizle (önerilen)", true), ("Temizleme", false) };
        var buttons = new List<RoundButton>();
        var x = Ui.Px(20);
        void select(bool on)
        {
            for (var i = 0; i < buttons.Count; i++)
            {
                var sel = options[i].on == on;
                buttons[i].Fill = sel ? Theme.BlueSoftBg : Color.Transparent;
                buttons[i].Border = sel ? Theme.Blue : Theme.BorderStrong;
                buttons[i].TextColor = sel ? Theme.BlueSoftText : Theme.Text;
                buttons[i].Font = sel ? Ui.FSemi(13) : Ui.F(13);
                buttons[i].AccessibleDescription = sel ? "seçili" : null;
                buttons[i].Invalidate();
            }
        }
        foreach (var (label, on) in options)
        {
            var b = new RoundButton { Text = label, Height = Ui.Px(40), Radius = 8, Font = Ui.FSemi(13), Location = new Point(x, y) }.FitWidth(16);
            b.Click += (_, _) => { select(on); OnSetCleanOnStart?.Invoke(on); };
            buttons.Add(b);
            card.Controls.Add(b);
            x = b.Right + Ui.Px(8);
        }
        select(_settings.CleanOnStart);

        var now = new RoundButton { Text = "Şimdi temizle…", Fill = Color.Transparent, Border = Theme.DangerBorder, TextColor = Theme.DangerText, Height = Ui.Px(40), Radius = 8, Font = Ui.FSemi(13) }.FitWidth(16);
        now.Location = new Point(_col - Ui.Px(20) - now.Width, y);
        now.Click += (_, _) => OnCleanNow?.Invoke();
        card.Controls.Add(now);
        return Finish(card, y + Ui.Px(40));
    }

    private int CaptureSection(int top)
    {
        var (card, y) = Section(top, "Ekran görüntüsü sıklığı", "Izgaradaki küçük resimlerin yenilenme hızı. Sık yenileme ağı daha çok kullanır.");
        var options = new (string label, int ms)[] { ("10 saniye (varsayılan)", 10000), ("5 saniye", 5000), ("3 saniye", 3000), ("1 saniye", 1000) };
        var buttons = new List<RoundButton>();
        var x = Ui.Px(20);

        void select(int ms)
        {
            for (var i = 0; i < buttons.Count; i++)
            {
                var on = options[i].ms == ms;
                buttons[i].Fill = on ? Theme.BlueSoftBg : Color.Transparent;
                buttons[i].Border = on ? Theme.Blue : Theme.BorderStrong;
                buttons[i].TextColor = on ? Theme.BlueSoftText : Theme.Text;
                buttons[i].Font = on ? Ui.FSemi(13) : Ui.F(13);
                buttons[i].AccessibleDescription = on ? "seçili" : null;
                buttons[i].Invalidate();
            }
        }

        foreach (var (label, ms) in options)
        {
            var b = new RoundButton { Text = label, Height = Ui.Px(40), Radius = 8, Font = Ui.FSemi(13), Location = new Point(x, y) }.FitWidth(16);
            b.Click += (_, _) => { select(ms); OnSetCaptureMs?.Invoke(ms); };
            buttons.Add(b);
            card.Controls.Add(b);
            x = b.Right + Ui.Px(8);
        }
        select(_settings.CaptureMs);
        return Finish(card, y + Ui.Px(40));
    }

    // ---- Bekleyen kaldırmalar (çevrimdışı olanlar) ----

    private int QueuedUninstallSection(int top, int queued)
    {
        var (card, y) = Section(top, "Kaldırma sürüyor", "", danger: true);
        var pad = Ui.Px(20);
        var row = new RoundPanel { FillColor = Theme.Bg, Radius = 8, Location = new Point(pad, y), Size = new Size(_col - pad * 2, Ui.Px(64)) };
        var t1 = new Label { Text = "Bekleyen bilgisayarlar", Font = Ui.F(14), ForeColor = Theme.Text, BackColor = Theme.Bg, AutoSize = true, Location = new Point(Ui.Px(12), Ui.Px(12)) };
        var t2 = new Label { Text = $"{queued} bilgisayar · bağlanınca otomatik kaldırılacak", Font = Ui.F(12), ForeColor = Theme.Muted, BackColor = Theme.Bg, AutoSize = true, Location = new Point(Ui.Px(12), Ui.Px(34)) };
        var cancel = new RoundButton { Text = "Vazgeç", Fill = Color.Transparent, Border = Theme.BorderStrong, TextColor = Theme.Text, Font = Ui.FSemi(13), Height = Ui.Px(40), Radius = 8 }.FitWidth(16);
        cancel.Location = new Point(row.Width - Ui.Px(12) - cancel.Width, (row.Height - cancel.Height) / 2);
        cancel.Click += (_, _) =>
        {
            OnCancelUninstall?.Invoke();
            t2.Text = "İptal edildi. Bu bilgisayarlardan kaldırılmayacak.";
            cancel.Enabled = false;
        };
        row.Controls.AddRange(new Control[] { t1, t2, cancel });
        card.Controls.Add(row);
        y = row.Bottom + Ui.Px(10);
        card.Controls.Add(new Label { Text = "Bekleyen bilgisayarlar bağlanana kadar vazgeçebilirsiniz.", Font = Ui.F(12), ForeColor = Theme.Muted, BackColor = Theme.Panel, AutoSize = true, Location = new Point(pad, y) });
        return Finish(card, y + Ui.Px(18));
    }

    // ---- Uygulamayı kaldır ----

    // ---- Uzaktan güncelleme ----

    private int UpdateSection(int top)
    {
        var (card, y) = Section(top, "Güncelleme",
            "Bu öğretmen bilgisayarına yeni sürümü kurmanız yeter: konsol açıkken bağlanan, daha eski sürümdeki öğrenci " +
            "bilgisayarları kendiliğinden bu sürüme güncellenir (çevrimdışı olanlar bağlandığında). " +
            "Konsolu güncellemeden başka bir kurulum dosyası göndermek isterseniz buradan seçin.");
        var x = Ui.Px(20);

        var status = new Label { AutoSize = true, Font = Ui.F(13), ForeColor = Theme.Muted, BackColor = Theme.Panel, Location = new Point(x, y) };
        status.Text = "Bu konsol: " + AppVersion.Text +
                      (_versions.Count > 0 ? "   ·   Öğrenciler: " + string.Join(", ", _versions) : "") +
                      (_updateInProgress is null ? "" : $"\nŞu an dağıtılan: {_updateInProgress}");
        card.Controls.Add(status);
        y += status.PreferredHeight + Ui.Px(12);

        var send = new RoundButton { Text = "Yeni sürümü gönder…", Fill = Theme.Blue, TextColor = Color.White, Location = new Point(x, y) }.FitWidth();
        var result = new Label { AutoSize = true, Font = Ui.F(13), BackColor = Theme.Panel, Location = new Point(send.Right + Ui.Px(14), y + Ui.Px(12)) };
        send.Click += (_, _) =>
        {
            using var dlg = new OpenFileDialog { Title = "Yeni sürüm (KursuKurulum.exe)", Filter = "Kürsü kurulum dosyası|*.exe" };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            var error = OnSendUpdate?.Invoke(dlg.FileName);
            result.Text = error is null ? "Dağıtım başladı — ilerlemeyi \"Son olaylar\"da görebilirsiniz." : error.Split('\n')[0];
            result.ForeColor = error is null ? Ui.Hex("#4ADE80") : Theme.DangerText;
            if (error is not null) DarkDialog.Confirm(this, "Güncelleme başlatılamadı", error, "Tamam");
        };
        card.Controls.Add(send);
        card.Controls.Add(result);
        return Finish(card, send.Bottom);
    }

    // ---- Hakkında: sürüm + istek/öneri adresi (Brand.ContactEmail, tek yerde) ----
    private int AboutSection(int top)
    {
        var (card, y) = Section(top, "Hakkında", Brand.AboutText);
        var x = Ui.Px(20);
        var info = new Label
        {
            AutoSize = true, Font = Ui.F(13), ForeColor = Theme.Muted, BackColor = Theme.Panel, Location = new Point(x, y),
            Text = $"{Brand.FullName} · sürüm {AppVersion.Text}\n{Brand.Copyright}\nİstek ve öneriler: {Brand.ContactEmail}"
        };
        card.Controls.Add(info);
        y += info.PreferredHeight + Ui.Px(12);
        var copy = new RoundButton { Text = "Adresi kopyala", Fill = Color.Transparent, Border = Theme.BorderStrong, TextColor = Theme.Text, Font = Ui.FSemi(13), Height = Ui.Px(40), Radius = 8, Location = new Point(x, y) }.FitWidth(16);
        copy.Click += (_, _) => { try { Clipboard.SetText(Brand.ContactEmail); copy.Text = "Kopyalandı"; } catch { } };
        card.Controls.Add(copy);
        return Finish(card, copy.Bottom);
    }

    private int UninstallSection(int top)
    {
        var (card, y) = Section(top, "Uygulamayı kaldır", "Uygulama bağlı ve açık tüm bilgisayarlardan kaldırılır. Çevrimdışı olanlar bağlandığında kaldırılır.", danger: true);
        var btn = new RoundButton { Text = "Hepsinden kaldır…", Fill = Theme.DangerBg, Border = Theme.DangerBorder, TextColor = Theme.DangerText, Location = new Point(Ui.Px(20), y) }.FitWidth();
        btn.Click += (_, _) =>
        {
            var offline = Math.Max(0, _seen - _online);
            var msg = "Uygulama şu bilgisayarlardan kaldırılacak:\n\n" +
                      $"•  {_online} bağlı bilgisayardan hemen\n" +
                      $"•  {offline} çevrimdışı bilgisayardan, bağlandıklarında";
            if (DarkDialog.Confirm(this, "Emin misiniz?", msg, "Evet, kaldır", danger: true))
                OnUninstallAll?.Invoke();
        };
        card.Controls.Add(btn);
        return Finish(card, btn.Bottom);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        var total = int.TryParse(_total.Text, out var t) && t > 0 ? t : 0;
        var name = _className.Text.Trim();
        if (total != _settings.TotalPcs || name != _settings.ClassName)
            OnClassInfoChanged?.Invoke(total, name);
        var code = ClassPairing.Normalize(_code.Text);
        if (code != _classCode) OnClassCodeChanged?.Invoke(code);
        var teacher = _teacherName.Text.Trim();
        if (teacher != _settings.TeacherName) OnTeacherNameChanged?.Invoke(teacher);
        base.OnFormClosing(e);
    }
}
