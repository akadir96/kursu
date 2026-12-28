using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using ClassroomControl.Shared;
using ClassroomControl.UiKit;

namespace ClassroomControl.App;

// Kurulum ekranı: "Öğrenci bilgisayarı" / "Öğretmen bilgisayarı" seçimi, ilerleme ve sonuç.
// Kaldırma modunda ("Uygulamalar"dan açıldığında) onay ve sonuç gösterir.
// Asıl iş Setup.cs'te, yönetici izniyle ayrı süreçte yapılır.
internal sealed class SetupForm : Form
{
    // Gündüz teması (öğrenci ekranlarıyla aynı aile)
    private static readonly Color Bg = Ui.Hex("#F4F6F9");
    private static readonly Color Card = Color.White;
    private static readonly Color Text_ = Ui.Hex("#111827");
    private static readonly Color Muted = Ui.Hex("#4B5563");
    private static readonly Color Subtle = Ui.Hex("#6B7280");
    private static readonly Color Line = Ui.Hex("#E5E7EB");
    private static readonly Color Blue = Ui.Hex("#2563EB");
    private static readonly Color Green = Ui.Hex("#16A34A");
    private static readonly Color Red = Ui.Hex("#DC2626");

    private readonly Panel _body = new() { Dock = DockStyle.Fill };
    private readonly Role? _uninstallRole;
    private bool _showAdvanced;
    private string _classCode = "";

    public SetupForm(Role? role, bool uninstall)
    {
        _uninstallRole = uninstall ? role : null;
        Text = uninstall && role is not null ? $"{role.DisplayName} — Kaldır" : $"{Brand.FullName} — Kurulum";
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        BackColor = Bg;
        Font = Ui.F(14);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(Ui.Px(720), Ui.Px(520));
        DoubleBuffered = true;

        _body.BackColor = Bg;
        _body.Padding = new Padding(Ui.Px(40), Ui.Px(96), Ui.Px(40), Ui.Px(32));
        Controls.Add(_body);
        _body.Paint += (_, e) => DrawBrand(e.Graphics);

        if (_uninstallRole is not null) ShowUninstallConfirm(_uninstallRole);
        else ShowChoose(null);
    }

    // =====================================================================
    // Ekranlar
    // =====================================================================

    private void ShowChoose(string? notice)
    {
        Reset();
        var y = StartY();
        y = AddTitle("Kurulum", y);
        y = AddText("Bu bilgisayar sınıfta ne olarak kullanılacak?", 15, Muted, y) + Ui.Px(20);

        var w = (InnerWidth - Ui.Px(16)) / 2;
        var student = new OptionCard(Role.Student, "Öğrenci bilgisayarı",
            "Sınıftaki öğrenci bilgisayarlarına kurulur. Öğretmen bilgisayarı açıkken giriş ekranı gelir; her öğrenci hesabında kendiliğinden açılır.",
            Glyph.Monitor) { Location = new Point(Left0, y), Size = new Size(w, Ui.Px(200)) };
        var teacher = new OptionCard(Role.Teacher, "Öğretmen bilgisayarı",
            "Sınıfı yöneten konsol. Öğretmen masasındaki bilgisayara kurulur; Windows açılınca kendiliğinden açılır, masaüstüne kısayol eklenir.",
            Glyph.Person) { Location = new Point(Left0 + w + Ui.Px(16), y), Size = new Size(w, Ui.Px(200)) };
        student.Click += (_, _) => TryInstall(Role.Student);
        teacher.Click += (_, _) => TryInstall(Role.Teacher);
        _body.Controls.Add(student);
        _body.Controls.Add(teacher);
        y = student.Bottom + Ui.Px(16);

        if (notice is not null)
            y = AddText(notice, 13, Red, y) + Ui.Px(8);

        y = AddText("Kurulum yönetici izni ister. Gerekenler otomatik ayarlanır: güvenlik duvarı izni (yalnız yerel ağ), " +
                    "Başlat menüsü kısayolu ve \"Uygulamalar\" listesinde kaldırma kaydı.", 12, Subtle, y) + Ui.Px(8);

        // Gelişmiş ayarlar: isteğe bağlı sınıf kodu (tıklanmazsa görünmez).
        var adv = new LinkLabel
        {
            Text = _showAdvanced ? "▾ Gelişmiş ayarlar" : "▸ Gelişmiş ayarlar", AutoSize = true, Font = Ui.F(13),
            LinkColor = Blue, ActiveLinkColor = Blue, LinkBehavior = LinkBehavior.HoverUnderline, BackColor = Bg, Location = new Point(Left0, y)
        };
        adv.LinkClicked += (_, _) => { _showAdvanced = !_showAdvanced; ShowChoose(notice); };
        _body.Controls.Add(adv);
        y = adv.Bottom + Ui.Px(8);
        if (_showAdvanced)
        {
            _body.Controls.Add(new Label { Text = "Sınıf kodu (isteğe bağlı)", Font = Ui.FSemi(13), ForeColor = Text_, BackColor = Bg, AutoSize = true, Location = new Point(Left0, y) });
            y += Ui.Px(24);
            var box = new RoundTextBox(Card, Ui.Hex("#D1D5DB"), Text_, 15) { Location = new Point(Left0, y), Width = Ui.Px(200), Text = _classCode };
            box.Box.MaxLength = 32;
            box.Box.PlaceholderText = "ör. LAB1";
            box.Box.AccessibleName = "Sınıf kodu";
            box.Box.TextChanged += (_, _) => _classCode = box.Text;
            _body.Controls.Add(box);
            var hint = new Label
            {
                Text = "Aynı ağda birden fazla sınıf varsa: o sınıfın öğretmen ve öğrenci bilgisayarlarına aynı kodu girin. " +
                       "Kodu bilmeyen başka bir öğretmen konsolu bu bilgisayarlara bağlanamaz. Boş bırakılırsa mevcut ayar korunur.",
                Font = Ui.F(12), ForeColor = Subtle, BackColor = Bg, AutoSize = false,
                Location = new Point(box.Right + Ui.Px(14), y - Ui.Px(2)), Size = new Size(InnerWidth - box.Width - Ui.Px(14), Ui.Px(52))
            };
            _body.Controls.Add(hint);
            y = box.Bottom + Ui.Px(14);
        }

        // Kurulu olanlar için kaldırma bağlantısı
        var x = Left0;
        foreach (var r in Role.All.Where(r => r.IsInstalled))
        {
            var link = new LinkLabel
            {
                Text = $"{(r == Role.Student ? "Öğrenci" : "Öğretmen")} uygulamasını kaldır",
                AutoSize = true, Font = Ui.F(13), LinkColor = Red, ActiveLinkColor = Red,
                LinkBehavior = LinkBehavior.HoverUnderline, BackColor = Bg, Location = new Point(x, y)
            };
            var role = r;
            link.LinkClicked += (_, _) => ShowUninstallConfirm(role);
            _body.Controls.Add(link);
            x = link.Right + Ui.Px(24);
        }
        if (Role.All.Any(r => r.IsInstalled)) y += Ui.Px(24);

        // Pencere içeriğe göre uzasın (Gelişmiş ayarlar açılınca alan kesilmesin).
        var wanted = Math.Max(Ui.Px(520), y + Ui.Px(28));
        if (ClientSize.Height != wanted) ClientSize = new Size(ClientSize.Width, wanted);
    }

    private void ShowWorking(string title, string text)
    {
        Reset();
        var y = StartY() + Ui.Px(40);
        y = AddTitle(title, y, center: true);
        y = AddText(text, 15, Muted, y, center: true) + Ui.Px(24);
        var bar = new ProgressBar { Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 25, Size = new Size(Ui.Px(320), Ui.Px(8)), Location = new Point((ClientSize.Width - Ui.Px(320)) / 2, y) };
        _body.Controls.Add(bar);
    }

    private void ShowInstalled(Role role)
    {
        Reset();
        var y = StartY();
        y = AddStatusIcon(Glyph.Check, Green, y);
        y = AddTitle("Kurulum tamamlandı", y);
        y = AddText(role.DisplayName + " bu bilgisayara kuruldu.", 15, Muted, y) + Ui.Px(16);

        var items = new List<string> { $"Program: {role.InstallDir}" };
        items.Add(role == Role.Student
            ? "Güvenlik duvarı: öğretmen bilgisayarını bulmak için UDP 47000 (yalnız yerel ağ)"
            : "Güvenlik duvarı: öğrenci bağlantıları için TCP 47001 (yalnız yerel ağ)");
        if (role.StartWithWindows) items.Add(role == Role.Student ? "Her öğrenci hesabında Windows açılınca kendiliğinden başlar" : "Windows açılınca kendiliğinden açılır");
        items.Add(role.DesktopShortcut ? "Masaüstü ve Başlat menüsü kısayolu" : "Başlat menüsü kısayolu");
        items.Add(role == Role.Student
            ? "Kaldırmak için: bu kurulum dosyasını açın, \"Öğrenci uygulamasını kaldır\" (kilit açma kodunu ister)"
            : "Kaldırmak için: Ayarlar › Uygulamalar › " + role.DisplayName);
        foreach (var it in items) y = AddBullet(it, y);
        y += Ui.Px(20);

        var start = Primary("Şimdi başlat", Blue, new Point(Left0, y));
        start.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(role.InstalledExe) { UseShellExecute = true, WorkingDirectory = role.InstallDir }); } catch { }
            Close();
        };
        var close = Secondary("Kapat", new Point(start.Right + Ui.Px(10), y));
        close.Click += (_, _) => Close();
        AcceptButton = start;
    }

    private void ShowFailed(string title, Action back)
    {
        Reset();
        var y = StartY();
        y = AddStatusIcon(Glyph.Close, Red, y);
        y = AddTitle(title, y);
        y = AddText("Bir sorun oluştu. Ayrıntılar kurulum günlüğünde:", 15, Muted, y);
        y = AddText(Setup.LogPath, 13, Subtle, y) + Ui.Px(20);
        var open = Primary("Günlüğü aç", Blue, new Point(Left0, y));
        open.Click += (_, _) => { try { Process.Start(new ProcessStartInfo("notepad.exe", $"\"{Setup.LogPath}\"")); } catch { } };
        var b = Secondary("Geri", new Point(open.Right + Ui.Px(10), y));
        b.Click += (_, _) => back();
    }

    private void ShowUninstallConfirm(Role role, string? error = null)
    {
        Reset();
        var y = StartY();
        y = AddTitle($"{(role == Role.Student ? "Öğrenci" : "Öğretmen")} uygulaması kaldırılsın mı?", y);
        y = AddText($"{role.DisplayName} bu bilgisayardan kaldırılacak: program dosyaları, güvenlik duvarı izni, " +
                    "kısayollar" + (role.StartWithWindows ? " ve açılışta başlama ayarı." : "."), 15, Muted, y) + Ui.Px(24);
        // Öğrenci uygulaması konsoldaki kilit açma koduyla kaldırılır.
        var label = RemovalCode.Exists() ? "Kilit açma kodu (öğretmeninizde)" : "Öğretmen kurulum şifresi";
        RoundTextBox? box = null;
        if (role == Role.Student)
        {
            y = AddText(label, 13, Text_, y - Ui.Px(8)) + Ui.Px(6);
            box = new RoundTextBox(Card, Ui.Hex("#D1D5DB"), Text_, 15) { Location = new Point(Left0, y), Width = Ui.Px(260) };
            box.Box.UseSystemPasswordChar = true;
            box.Box.MaxLength = 64;
            box.Box.AccessibleName = label;
            _body.Controls.Add(box);
            y = box.Bottom + Ui.Px(10);
            if (error is not null) y = AddText(error, 13, Red, y) + Ui.Px(4);
            y += Ui.Px(10);
        }
        var remove = Primary("Kaldır", Red, new Point(Left0, y));
        remove.Click += (_, _) =>
        {
            if (box is not null && !TeacherPassword.CheckRemoval(box.Text)) { ShowUninstallConfirm(role, "Kod yanlış."); return; }
            _ = UninstallAsync(role, box?.Text);
        };
        if (box is not null) { AcceptButton = remove; ActiveControl = box.Box; } // pencere henüz açılmamış olabilir: BeginInvoke olmaz
        var cancel = Secondary("Vazgeç", new Point(remove.Right + Ui.Px(10), y));
        cancel.Click += (_, _) => { if (_uninstallRole is not null) Close(); else ShowChoose(null); };
    }

    private void ShowUninstalled(Role role)
    {
        Reset();
        var y = StartY();
        y = AddStatusIcon(Glyph.Check, Green, y);
        y = AddTitle("Kaldırıldı", y);
        y = AddText($"{role.DisplayName} bu bilgisayardan kaldırıldı.", 15, Muted, y) + Ui.Px(24);
        var close = Primary("Kapat", Blue, new Point(Left0, y));
        close.Click += (_, _) => { if (_uninstallRole is not null) Close(); else ShowChoose(null); };
        AcceptButton = close;
    }

    // =====================================================================
    // İşler
    // =====================================================================

    // Diğer rol kuruluysa kurma, nedenini göster.
    private void TryInstall(Role role)
    {
        var why = role.BlockedReason;
        if (why is not null) { ShowChoose(why); return; }
        if (role == Role.Teacher && TeacherPassword.Required) { ShowPassword(null); return; }
        _ = InstallAsync(role);
    }

    // Öğretmen kurulum şifresi.
    private void ShowPassword(string? error)
    {
        Reset();
        var y = StartY();
        y = AddTitle("Öğretmen şifresi", y);
        y = AddText("Öğretmen uygulamasını kurmak için şifreyi girin.", 15, Muted, y) + Ui.Px(16);
        var box = new RoundTextBox(Card, Ui.Hex("#D1D5DB"), Text_, 15) { Location = new Point(Left0, y), Width = Ui.Px(260) };
        box.Box.UseSystemPasswordChar = true;
        box.Box.MaxLength = 64;
        box.Box.AccessibleName = "Öğretmen şifresi";
        _body.Controls.Add(box);
        y = box.Bottom + Ui.Px(10);
        if (error is not null) y = AddText(error, 13, Red, y) + Ui.Px(4);
        y += Ui.Px(10);

        void Submit()
        {
            var pw = box.Text;
            if (!TeacherPassword.Check(pw)) { ShowPassword("Şifre yanlış."); return; }
            _ = InstallAsync(Role.Teacher, pw);
        }
        var next = Primary("Kur", Blue, new Point(Left0, y));
        next.Click += (_, _) => Submit();
        var back = Secondary("Geri", new Point(next.Right + Ui.Px(10), y));
        back.Click += (_, _) => ShowChoose(null);
        AcceptButton = next;
        BeginInvoke(() => box.Box.Focus());
    }

    private async Task InstallAsync(Role role, string? password = null)
    {
        ShowWorking("Kuruluyor…", "Yönetici izni penceresi açılırsa \"Evet\"e basın.");
        // Sınıf kodu ve şifre komut satırında görünmesin: geçici dosyayla aktar (kurulum okuyup siler).
        var args = $"--do-install {role.Id}";
        if (password is not null) args += $" --password-file \"{TeacherPassword.WriteTempFile(password)}\"";
        var code = ClassPairing.Normalize(_classCode);
        if (code.Length > 0)
        {
            var codeFile = Path.Combine(Path.GetTempPath(), $"kursu-kod-{Guid.NewGuid():N}.txt");
            File.WriteAllText(codeFile, code);
            args += $" --code-file \"{codeFile}\"";
        }
        var result = await Setup.RunElevatedAsync(args);
        switch (result)
        {
            case Setup.Outcome.Ok: ShowInstalled(role); break;
            case Setup.Outcome.Cancelled: ShowChoose("Yönetici izni verilmediği için kurulum yapılmadı."); break;
            default: ShowFailed("Kurulum tamamlanamadı", () => ShowChoose(null)); break;
        }
    }

    private async Task UninstallAsync(Role role, string? password = null)
    {
        ShowWorking("Kaldırılıyor…", "Yönetici izni penceresi açılırsa \"Evet\"e basın.");
        var args = $"--do-uninstall {role.Id} --keep {Environment.ProcessId}";
        var passwordFile = password is null ? null : TeacherPassword.WriteTempFile(password);
        if (passwordFile is not null) args += $" --password-file \"{passwordFile}\"";
        var result = await Setup.RunElevatedAsync(args);
        TeacherPassword.ReadAndDelete(passwordFile); // yönetici izni verilmediyse dosya kalmasın
        switch (result)
        {
            case Setup.Outcome.Ok: ShowUninstalled(role); break;
            case Setup.Outcome.Cancelled: ShowUninstallConfirm(role); break;
            default: ShowFailed("Kaldırma tamamlanamadı", () => ShowUninstallConfirm(role)); break;
        }
    }

    // =====================================================================
    // Küçük yerleşim yardımcıları
    // =====================================================================

    private int Left0 => _body.Padding.Left;
    private int InnerWidth => ClientSize.Width - _body.Padding.Horizontal;
    private int StartY() => _body.Padding.Top;

    private void Reset()
    {
        AcceptButton = null;
        foreach (Control c in _body.Controls.Cast<Control>().ToList()) c.Dispose();
        _body.Controls.Clear();
        _body.Invalidate();
    }

    private void DrawBrand(Graphics g)
    {
        Ui.Smooth(g);
        var x = Left0; var y = Ui.Px(32); var s = Ui.Px(44);
        Ui.DrawCard(g, new Rectangle(x, y, s, s), Ui.Px(12), Blue, Color.Transparent, 0);
        Icons.Draw(g, Glyph.Monitor, new RectangleF(x + Ui.Px(11), y + Ui.Px(11), Ui.Px(22), Ui.Px(22)), Color.White);
        using var f = Ui.F(18, FontStyle.Bold);
        using var t = Ui.F(12);
        Ui.DrawText(g, Brand.Name, f, Text_, new Rectangle(x + s + Ui.Px(12), y, Ui.Px(400), Ui.Px(26)));
        Ui.DrawText(g, Brand.Tagline, t, Subtle, new Rectangle(x + s + Ui.Px(12), y + Ui.Px(24), Ui.Px(400), Ui.Px(20)));
        using var pen = new Pen(Line);
        g.DrawLine(pen, 0, Ui.Px(96) - Ui.Px(16), ClientSize.Width, Ui.Px(96) - Ui.Px(16));
    }

    private int AddTitle(string text, int y, bool center = false)
        => AddText(text, 22, Text_, y, center, FontStyle.Bold) + Ui.Px(6);

    private int AddText(string text, float size, Color color, int y, bool center = false, FontStyle style = FontStyle.Regular)
    {
        var font = Ui.F(size, style);
        var h = TextRenderer.MeasureText(text, font, new Size(InnerWidth, 0), TextFormatFlags.WordBreak).Height;
        var l = new Label
        {
            Text = text, Font = font, ForeColor = color, BackColor = Bg, AutoSize = false,
            Location = new Point(Left0, y), Size = new Size(InnerWidth, h + 2),
            TextAlign = center ? ContentAlignment.TopCenter : ContentAlignment.TopLeft
        };
        _body.Controls.Add(l);
        return l.Bottom;
    }

    private int AddBullet(string text, int y)
    {
        var dot = new Panel { Location = new Point(Left0 + Ui.Px(2), y + Ui.Px(5)), Size = new Size(Ui.Px(16), Ui.Px(16)), BackColor = Bg };
        dot.Paint += (_, e) => Icons.Draw(e.Graphics, Glyph.Check, new RectangleF(0, 0, Ui.Px(16), Ui.Px(16)), Green, 2.4f);
        _body.Controls.Add(dot);
        var font = Ui.F(14);
        var w = InnerWidth - Ui.Px(26);
        var h = TextRenderer.MeasureText(text, font, new Size(w, 0), TextFormatFlags.WordBreak).Height;
        _body.Controls.Add(new Label { Text = text, Font = font, ForeColor = Text_, BackColor = Bg, AutoSize = false, Location = new Point(Left0 + Ui.Px(26), y), Size = new Size(w, h + 2) });
        return y + h + Ui.Px(8);
    }

    private int AddStatusIcon(Glyph glyph, Color color, int y)
    {
        var p = new Panel { Location = new Point(Left0, y), Size = new Size(Ui.Px(48), Ui.Px(48)), BackColor = Bg };
        p.Paint += (_, e) =>
        {
            Ui.Smooth(e.Graphics);
            using var b = new SolidBrush(Color.FromArgb(30, color));
            e.Graphics.FillEllipse(b, 0, 0, p.Width - 1, p.Height - 1);
            Icons.Draw(e.Graphics, glyph, new RectangleF(Ui.Px(12), Ui.Px(12), Ui.Px(24), Ui.Px(24)), color, 2.4f);
        };
        _body.Controls.Add(p);
        return p.Bottom + Ui.Px(14);
    }

    private RoundButton Primary(string text, Color fill, Point at)
    {
        var b = new RoundButton { Text = text, Fill = fill, TextColor = Color.White, Location = at, Margin = Padding.Empty }.FitWidth(22);
        _body.Controls.Add(b);
        return b;
    }

    private RoundButton Secondary(string text, Point at)
    {
        var b = new RoundButton { Text = text, Fill = Card, Border = Ui.Hex("#D1D5DB"), TextColor = Text_, Location = at, Margin = Padding.Empty }.FitWidth(22);
        _body.Controls.Add(b);
        return b;
    }

    // Büyük tıklanabilir seçenek kartı (simge, başlık, açıklama, "Kurulu" etiketi).
    private sealed class OptionCard : Button
    {
        private readonly Role _role;
        private readonly string _title, _desc;
        private readonly Glyph _glyph;
        private bool _hover;

        public OptionCard(Role role, string title, string desc, Glyph glyph)
        {
            _role = role; _title = title; _desc = desc; _glyph = glyph;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            AccessibleName = title + (role.IsInstalled ? " (kurulu, yeniden kur)" : role.BlockedReason is not null ? " (kurulamaz)" : "");
            AccessibleDescription = desc;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Bg);
            Ui.Smooth(g);
            var active = _hover || Focused;
            Ui.DrawCard(g, ClientRectangle, Ui.Px(16), Card, active ? Blue : Line, Math.Max(1, Ui.Scale * (active ? 2 : 1)));

            var pad = Ui.Px(22);
            var d = Ui.Px(48);
            using (var b = new SolidBrush(Ui.Hex("#DBEAFE"))) g.FillEllipse(b, pad, pad, d, d);
            Icons.Draw(g, _glyph, new RectangleF(pad + Ui.Px(12), pad + Ui.Px(12), Ui.Px(24), Ui.Px(24)), Ui.Hex("#1D4ED8"));

            if (_role.IsInstalled)
            {
                using var cf = Ui.FSemi(12);
                var tw = TextRenderer.MeasureText("Kurulu", cf).Width + Ui.Px(12);
                var chip = new Rectangle(Width - pad - tw, pad + Ui.Px(12), tw, Ui.Px(24));
                Ui.DrawCard(g, chip, chip.Height / 2f, Ui.Hex("#ECFDF3"), Color.Transparent, 0);
                TextRenderer.DrawText(g, "Kurulu", cf, chip, Ui.Hex("#15803D"), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            else if (_role.BlockedReason is not null)
            {
                using var cf = Ui.FSemi(12);
                var tw = TextRenderer.MeasureText("Kurulamaz", cf).Width + Ui.Px(12);
                var chip = new Rectangle(Width - pad - tw, pad + Ui.Px(12), tw, Ui.Px(24));
                Ui.DrawCard(g, chip, chip.Height / 2f, Ui.Hex("#FEF2F2"), Color.Transparent, 0);
                TextRenderer.DrawText(g, "Kurulamaz", cf, chip, Ui.Hex("#B91C1C"), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }

            using var tf = Ui.F(17, FontStyle.Bold);
            Ui.DrawText(g, _title, tf, Text_, new Rectangle(pad, pad + d + Ui.Px(14), Width - pad * 2, Ui.Px(28)));
            using var df = Ui.F(13);
            TextRenderer.DrawText(g, _desc, df, new Rectangle(pad, pad + d + Ui.Px(46), Width - pad * 2, Height - pad - d - Ui.Px(46) - Ui.Px(12)), Muted,
                TextFormatFlags.WordBreak | TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis);
        }
    }
}
