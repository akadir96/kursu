using System.Drawing;
using System.Windows.Forms;
using ClassroomControl.Shared;
using ClassroomControl.UiKit;

namespace ClassroomControl.Server;

// Öğretmen konsolu ana penceresi (design/Main.dc.html). Bağlı bilgisayarları ızgarada
// gösterir, kilit/kilit açma/mesaj/sarı kart komutlarını verir, izin isteklerini yönetir.
public sealed partial class MainForm : Form
{
    private readonly AgentRegistry _registry = new();
    private readonly ControlServer _server;
    private readonly ServerAnnouncer _announcer = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly ServerSettings _settings = ServerSettings.Load();

    // Arayüz parçaları
    private readonly Label _subtitle = new();
    private readonly Panel _bannerWrap = new();
    private readonly FlowLayoutPanel _grid = new();
    private readonly Label _empty = new();
    private readonly Label _gridHint = new();
    private readonly Panel _aside = new();
    private readonly RoundPanel _requestsCard = new();
    private readonly RoundPanel _eventsCard = new();
    private readonly Label _footer = new();
    private readonly System.Windows.Forms.Timer _refresh = new();
    private readonly Dictionary<string, PcTile> _tiles = new();
    private readonly ContextMenuStrip _filesMenu = new();
    private readonly FileAssembler _incoming = new();

    // Ekranımı yansıt
    private RoundButton _projectBtn = null!;
    private ProjectionBar? _projectBar;
    private volatile bool _projecting;
    private volatile FrameBox? _frame;                        // en son kare (her ajan en yenisini alır)
    private readonly HashSet<string> _projectLoops = new();   // kare gönderen ajan döngüleri
    private sealed record FrameBox(Frame Frame, int Version);

    // Uzaktan güncelleme: seçilen paket, eski sürümdeki her bilgisayara (bağlanınca da) gönderilir.
    private (string exe, string sigBase64, string version)? _update;
    private readonly HashSet<string> _updating = new();        // şu an gönderilenler
    private readonly HashSet<string> _updateSent = new();      // gönderildi, yeni sürümle bağlanması bekleniyor
    private readonly SemaphoreSlim _updateSlots = new(3, 3);   // aynı anda en çok 3 aktarım (77 MB)

    // Öğrencilerden toplanan dosyalar: Masaüstü\Kürsü – Gelenler\<PC> - <öğrenci>\
    private static string InboxRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), $"{Brand.Name} – Gelenler");

    // Durum: izin istekleri, çevrimdışı kaldırma kuyruğu, sarı kart bitişleri, olay günlüğü.
    private readonly Dictionary<string, (string name, DateTime atUtc)> _pending = new();
    private readonly HashSet<string> _pendingUninstall = new();
    private readonly Dictionary<string, DateTime> _yellowUntil = new();
    private readonly List<(DateTime at, string text)> _events = new();
    private readonly Dictionary<string, bool> _lastOnline = new();
    private readonly object _lock = new();
    private string _requestsSig = "", _eventsSig = "";

    public MainForm()
    {
        Text = $"{Brand.FullName} – Öğretmen";
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = Ui.F(14);
        WindowState = FormWindowState.Maximized;
        // En küçük boyut ekrandan büyük olmasın: %125-150 ölçekli 1366 px dizüstülerde pencere ekrandan
        // taşıyor, en sağdaki güç / ayarlar düğmeleri görünmez oluyordu.
        var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1366, 728);
        MinimumSize = new Size(Math.Min(Ui.Px(1320), wa.Width), Math.Min(Ui.Px(640), wa.Height));
        DoubleBuffered = true;
        Ui.UseDarkTitleBar(this);

        // Takma adlar (yalnız bu bilgisayarda); değişince kaydet ve ekranı yenile.
        NameAliases.Load(_settings.PcAliases, _settings.StudentAliases);
        NameAliases.Changed += () =>
        {
            _settings.PcAliases = NameAliases.PcSnapshot();
            _settings.StudentAliases = NameAliases.StudentSnapshot();
            _settings.Save();
        };

        ApplyTeacherName(); // öğrencinin giriş ekranında görünen ad

        _server = new ControlServer(_registry);
        _server.OnAccessRequest += OnAccessRequest;
        _server.OnScreenShot += shot => _registry.SetScreenshot(shot.AgentId, Convert.FromBase64String(shot.JpegBase64));
        _server.OnAgentHello += OnAgentHello;
        _server.OnUpdateStatus += (pc, status) => Log($"{pc}: {status}");
        _server.OnFileChunk += OnFileChunk;
        InitExtras();
        // Kodsuz (başka sınıftan) bilgisayar bağlanmaya çalıştı: bir kez bilgi ver.

        ApplyClassCode(CurrentClassCode());
        BuildLayout();
        ApplySettingsToUi();
        try { Directory.CreateDirectory(InboxRoot); } catch { } // "Kürsü – Gelenler" masaüstünde baştan görünsün

        _ = _server.RunAsync(_cts.Token);
        StartAutoUpdate(); // eski sürümlü öğrenciler bağlandıkça bu konsolun sürümüne güncellenir

        _refresh.Interval = 1000; // sarı kart geri sayımı saniyede bir
        _refresh.Tick += (_, _) => RefreshUi();
        _refresh.Start();
        RefreshUi();
    }

    // =====================================================================
    // Yerleşim
    // =====================================================================

    private void BuildLayout()
    {
        var body = BuildBody();
        var header = BuildHeader();
        BuildBanner();
        var footer = BuildFooter();

        // Dock sırası: önce Fill, sonra üstten alta (son eklenen en üste yerleşir).
        Controls.Add(body);
        Controls.Add(_bannerWrap);
        Controls.Add(header);
        Controls.Add(footer);
    }

    private Control BuildHeader()
    {
        var h = Ui.Px(77);
        var header = new Panel { Dock = DockStyle.Top, Height = h, BackColor = Theme.Bg };
        header.Controls.Add(Separator(DockStyle.Bottom));

        var logo = new Panel { Size = new Size(Ui.Px(36), Ui.Px(36)), Location = new Point(Ui.Px(24), (h - Ui.Px(36)) / 2), BackColor = Theme.Bg };
        logo.Paint += (_, e) =>
        {
            Ui.Smooth(e.Graphics);
            Ui.DrawCard(e.Graphics, logo.ClientRectangle, Ui.Px(9), Theme.Blue, Color.Transparent, 0);
            Icons.Draw(e.Graphics, Glyph.Monitor, new RectangleF(Ui.Px(8), Ui.Px(8), Ui.Px(20), Ui.Px(20)), Color.White);
        };

        var tx = logo.Right + Ui.Px(12);
        var title = new Label { Text = Brand.Name, Font = Ui.F(17, FontStyle.Bold), ForeColor = Theme.Text, AutoSize = true, Location = new Point(tx, h / 2 - Ui.Px(22)), BackColor = Theme.Bg };
        _subtitle.Font = Ui.F(13);
        _subtitle.ForeColor = Theme.Muted;
        _subtitle.AutoSize = true;
        _subtitle.BackColor = Theme.Bg;
        _subtitle.Location = new Point(tx, h / 2 + Ui.Px(1));

        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Right, AutoSize = true, WrapContents = false, BackColor = Theme.Bg,
            Padding = new Padding(0, (h - Ui.Px(44)) / 2, Ui.Px(20), 0)
        };
        bar.Controls.Add(ToolButton("Hepsini kilitle", Glyph.Lock, primary: true, LockAll));
        bar.Controls.Add(ToolButton("Kilidi aç", Glyph.Unlock, primary: false, UnlockAll));
        bar.Controls.Add(ToolButton("Mesaj", Glyph.Message, primary: false, SendMessageToAll));
        bar.Controls.Add(ToolButton("Site aç", Glyph.Globe, primary: false, OpenSiteOnAll));
        _projectBtn = ToolButton("Ekranımı yansıt", Glyph.Monitor, primary: false, ToggleProjection);
        BuildProjectMenu();
        bar.Controls.Add(_projectBtn);
        RoundButton files = null!;
        files = ToolButton("Dosyalar", Glyph.Folder, primary: false, () => _filesMenu.Show(files, new Point(0, files.Height + Ui.Px(4))));
        bar.Controls.Add(files);
        BuildFilesMenu();
        bar.Controls.Add(BuildSoundButton());

        // Güç: tüm bilgisayarları kapat / yeniden başlat
        RoundButton power = null!;
        power = ToolButton("", Glyph.Power, primary: false, () => _powerMenu.Show(power, new Point(0, power.Height + Ui.Px(4))));
        power.Width = Ui.Px(44);
        power.AccessibleName = "Bilgisayarları kapat";
        new ToolTip().SetToolTip(power, "Bilgisayarları kapat / yeniden başlat");
        bar.Controls.Add(power);
        BuildPowerMenu();

        var settings = ToolButton("", Glyph.Settings, primary: false, OpenSettings);
        settings.Width = Ui.Px(44);
        settings.AccessibleName = "Ayarlar";
        new ToolTip().SetToolTip(settings, "Ayarlar");
        bar.Controls.Add(settings);

        header.Controls.Add(bar);
        header.Controls.Add(logo);
        header.Controls.Add(title);
        header.Controls.Add(_subtitle);

        // Dar ekranda (ör. 1366 px, %125 ölçek) düğmeler sığmazsa yazılarını gizle, yalnız simge kalsın
        // (adı üzerine gelince görünür). Böylece en sağdaki güç / ayarlar düğmeleri hep ekranda kalır.
        // Yansıtma düğmesi hariç: yazısı duruma göre değişiyor ("Yansıtmayı durdur") ve görünmesi önemli.
        var texts = bar.Controls.OfType<RoundButton>().Where(b => !string.IsNullOrEmpty(b.Text) && b != _projectBtn).Select(b => (b, text: b.Text)).ToList();
        var tips = new ToolTip();
        var compact = false;
        void Fit()
        {
            var avail = header.ClientSize.Width - (Math.Max(title.Right, _subtitle.Right) + Ui.Px(16));
            bool want;
            if (!compact)
                want = bar.PreferredSize.Width > avail;
            else
            {
                // Geri açınca sığar mı? Tam genişliği yazılardan hesapla.
                var full = bar.PreferredSize.Width + texts.Sum(t => TextRenderer.MeasureText(t.text, t.b.Font).Width + Ui.Px(14));
                want = full > avail;
            }
            if (want == compact) return;
            compact = want;
            bar.SuspendLayout();
            foreach (var (b, text) in texts)
            {
                if (compact) { b.Text = ""; b.Width = Ui.Px(44); tips.SetToolTip(b, text); b.AccessibleName = text; }
                else { b.Text = text; b.FitWidth(); tips.SetToolTip(b, null); }
            }
            bar.ResumeLayout();
        }
        header.Resize += (_, _) => Fit();
        header.HandleCreated += (_, _) => BeginInvoke(Fit);
        return header;
    }

    private static RoundButton ToolButton(string text, Glyph glyph, bool primary, Action onClick)
    {
        var b = new RoundButton
        {
            Text = text, Glyph = glyph,
            Fill = primary ? Theme.Blue : Theme.Panel,
            Border = primary ? Color.Transparent : Theme.BorderStrong,
            TextColor = primary ? Color.White : Theme.Text,
        };
        b.FitWidth();
        b.Click += (_, _) => onClick();
        return b;
    }

    // "Kilit açma kodu hâlâ varsayılan" uyarı şeridi.
    private void BuildBanner()
    {
        _bannerWrap.Dock = DockStyle.Top;
        _bannerWrap.Height = Ui.Px(16 + 46);
        _bannerWrap.Padding = new Padding(Ui.Px(24), Ui.Px(16), Ui.Px(24), 0);
        _bannerWrap.BackColor = Theme.Bg;

        var banner = new RoundPanel { Dock = DockStyle.Fill, FillColor = Theme.WarnBg, Radius = 10, Padding = new Padding(Ui.Px(16), 0, Ui.Px(8), 0), Cursor = Cursors.Hand };
        var text = new Label
        {
            Dock = DockStyle.Fill, BackColor = Theme.WarnBg, ForeColor = Theme.WarnText, Font = Ui.F(14), Cursor = Cursors.Hand,
            TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true,
            Text = $"Kilit açma kodu hâlâ varsayılan ({ServerSettings.DefaultUnlockCode}). Ayarlar › Kilit açma kodu bölümünden tüm bilgisayarlar için tek seferde değiştirebilirsiniz."
        };
        text.Click += (_, _) => OpenSettings();
        banner.Click += (_, _) => OpenSettings();
        banner.Controls.Add(text);
        _bannerWrap.Controls.Add(banner);
    }

    private Control BuildBody()
    {
        var body = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg, Padding = new Padding(Ui.Px(24), Ui.Px(16), Ui.Px(24), Ui.Px(24)) };

        // Sağ panel: izin istekleri + son olaylar
        _aside.Dock = DockStyle.Right;
        _aside.Width = Ui.Px(300 + 24);
        _aside.Padding = new Padding(Ui.Px(24), 0, 0, 0);
        _aside.BackColor = Theme.Bg;
        _aside.AutoScroll = true;
        foreach (var card in new[] { _requestsCard, _helpCard, _eventsCard })
        {
            card.FillColor = Theme.Panel; card.BorderColor = Theme.Border; card.Radius = 12;
            _aside.Controls.Add(card);
        }
        _aside.Resize += (_, _) => LayoutAside();

        // Orta: başlık satırı + ızgara
        var main = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
        var titleRow = new Panel { Dock = DockStyle.Top, Height = Ui.Px(34), BackColor = Theme.Bg };
        var gridTitle = new Label { Text = "Bilgisayarlar", Font = Ui.FSemi(16), ForeColor = Theme.Text, AutoSize = true, Location = new Point(0, 0), BackColor = Theme.Bg };
        var hideOffline = new CheckBox
        {
            Text = "Çevrimdışıları gizle", AutoSize = true, Checked = _settings.HideOffline,
            Font = Ui.F(13), ForeColor = Theme.TextSoft, BackColor = Theme.Bg, FlatStyle = FlatStyle.Flat,
            Location = new Point(gridTitle.PreferredWidth + Ui.Px(20), Ui.Px(3)), Cursor = Cursors.Hand
        };
        hideOffline.FlatAppearance.BorderColor = Theme.BorderStrong;
        hideOffline.FlatAppearance.CheckedBackColor = Theme.Blue;
        hideOffline.CheckedChanged += (_, _) =>
        {
            _settings.HideOffline = hideOffline.Checked;
            _settings.Save();
            RefreshUi();
        };
        titleRow.Controls.Add(hideOffline);

        _gridHint.Font = Ui.F(13);
        _gridHint.ForeColor = Theme.Muted;
        _gridHint.BackColor = Theme.Bg;
        _gridHint.Dock = DockStyle.Right;
        _gridHint.AutoSize = true;
        _gridHint.Padding = new Padding(0, Ui.Px(3), 0, 0);
        titleRow.Controls.Add(_gridHint);
        titleRow.Controls.Add(gridTitle);

        _grid.Dock = DockStyle.Fill;
        _grid.AutoScroll = true;
        _grid.BackColor = Theme.Bg;
        _grid.Padding = new Padding(0, Ui.Px(2), 0, 0);

        _empty.Text = "Henüz bağlanan bilgisayar yok.\nÖğrenci bilgisayarları açıldığında burada otomatik görünür.";
        _empty.Font = Ui.F(14);
        _empty.ForeColor = Theme.Muted;
        _empty.BackColor = Theme.Bg;
        _empty.TextAlign = ContentAlignment.MiddleCenter;
        _empty.Dock = DockStyle.Fill;

        main.Controls.Add(_grid);
        main.Controls.Add(_empty);
        main.Controls.Add(titleRow);

        body.Controls.Add(main);
        body.Controls.Add(_aside);
        return body;
    }

    private Control BuildFooter()
    {
        var footer = new Panel { Dock = DockStyle.Bottom, Height = Ui.Px(37), BackColor = Theme.Bg, Padding = new Padding(Ui.Px(24), 0, Ui.Px(24), 0) };
        _footer.Dock = DockStyle.Fill;
        _footer.Font = Ui.F(12);
        _footer.ForeColor = Theme.Muted;
        _footer.BackColor = Theme.Bg;
        _footer.TextAlign = ContentAlignment.MiddleLeft;
        _footer.AutoEllipsis = true;
        footer.Controls.Add(_footer);
        var wrap = new Panel { Dock = DockStyle.Bottom, Height = footer.Height + 1, BackColor = Theme.Bg };
        wrap.Controls.Add(footer);
        wrap.Controls.Add(Separator(DockStyle.Top));
        footer.Dock = DockStyle.Fill;
        return wrap;
    }

    // Tam genişlikte 1 px ayırıcı çizgi (başlık altı, alt bilgi üstü).
    private static Panel Separator(DockStyle dock) => new() { Dock = dock, Height = 1, BackColor = Theme.Border };

    // Ayarlardan gelen bilgileri başlığa/şeride yansıt.
    private void ApplySettingsToUi()
    {
        _bannerWrap.Visible = _settings.UnlockCode == ServerSettings.DefaultUnlockCode;
        var secs = _settings.CaptureMs / 1000;
        _gridHint.Text = $"Görüntüler {secs} sn'de bir yenilenir · büyütmek için tıklayın, komutlar için sağ tıklayın";
        UpdateSubtitle();
    }

    private void UpdateSubtitle()
    {
        var name = string.IsNullOrWhiteSpace(_settings.ClassName) ? "Öğretmen konsolu" : _settings.ClassName;
        var count = _settings.TotalPcs > 0 ? _settings.TotalPcs : _registry.All.Count;
        _subtitle.Text = $"{name} · {count} bilgisayar";
    }

    // =====================================================================
    // Komutlar
    // =====================================================================

    private void Broadcast(Command cmd) => _ = _server.BroadcastAsync(cmd, _cts.Token);
    // Tek bilgisayara komut; gönderilemezse "Son olaylar"da görünsün (sessizce kaybolmasın).
    private void Send(string agentId, Command cmd) => _ = SendLoggedAsync(agentId, cmd);

    private async Task SendLoggedAsync(string agentId, Command cmd)
    {
        bool ok;
        try { ok = await _server.SendAsync(agentId, cmd, _cts.Token); } catch { ok = false; }
        if (!ok && !_cts.IsCancellationRequested)
        {
            var pc = _registry.All.FirstOrDefault(a => a.AgentId == agentId)?.PcName ?? "PC";
            var what = cmd.Action switch
            {
                CmdAction.AccessGranted => "onay", CmdAction.AccessDenied => "ret", CmdAction.Lock => "kilit",
                CmdAction.Unlock => "kilit açma", CmdAction.YellowCard => "sarı kart", CmdAction.Message => "mesaj",
                _ => "komut"
            };
            Log($"{pc}: {what} gönderilemedi (bağlantı yok)");
        }
    }

    private void LockAll()
    {
        foreach (var a in _registry.All.Where(a => a.Online)) SetWantLocked(a.AgentId, true);
        Broadcast(new Command(CmdAction.Lock));
        Log("Tüm bilgisayarlar kilitlendi");
    }

    private void UnlockAll()
    {
        lock (_lock) _yellowUntil.Clear();
        foreach (var a in _registry.All) SetWantLocked(a.AgentId, false);
        Broadcast(new Command(CmdAction.Unlock));
        Log("Tüm kilitler açıldı");
    }

    private void SendMessageToAll()
    {
        var text = DarkDialog.Prompt(this, "Mesaj", "Tüm bilgisayarlara gönderilecek mesaj:");
        if (text is null) return;
        Broadcast(new Command(CmdAction.Message, Text: text));
        Log("Herkese mesaj gönderildi");
    }

    private void OpenSiteOnAll()
    {
        var url = DarkDialog.Prompt(this, "Site aç", "Tüm bilgisayarlarda açılacak site adresi:", "Aç", "ör. eba.gov.tr");
        if (url is null) return;
        Broadcast(new Command(CmdAction.OpenSite, Text: url));
        Log($"Site açıldı: {url}");
    }

    private void OpenSettings()
    {
        var all = _registry.All;
        int queued;
        lock (_lock) queued = _pendingUninstall.Count;
        var versions = all.Where(a => !string.IsNullOrEmpty(a.AppVersion))
            .GroupBy(a => a.AppVersion).OrderByDescending(g => g.Key)
            .Select(g => $"{g.Key}: {g.Count()} bilgisayar").ToList();
        using var dlg = new SettingsForm(_settings, all.Count(a => a.Online), all.Count, queued, versions, _update?.version, CurrentClassCode());
        dlg.OnClassCodeChanged += code =>
        {
            _settings.ClassCode = code;
            _settings.Save();
            ApplyClassCode(code);
            Log(string.IsNullOrEmpty(code) ? "Sınıf kodu kaldırıldı" : "Sınıf kodu değiştirildi");
            UpdateFooterNote();
        };
        dlg.OnSendUpdate = StartUpdate;
        dlg.OnEditRoster += () => OpenRosterEditor(dlg);
        dlg.OnTeacherNameChanged += name =>
        {
            _settings.TeacherName = name;
            _settings.Save();
            ApplyTeacherName();
            Log($"Öğrencilerin gördüğü ad: {_settings.AnnouncedName}");
        };
        dlg.OnUninstallAll += () =>
        {
            // Bağlı olanlara şimdi bir kez gönder; yalnızca ÇEVRİMDIŞI olanları bağlanınca göndermek
            // için sıraya al. (Önceden bağlılar da sıraya giriyordu: kaldıramayan ajan yeniden
            // bağlandıkça komut tekrar gidiyor, öğrenci ekranı sürekli açılıp kapanıyordu.)
            Broadcast(new Command(CmdAction.Uninstall));
            lock (_lock) foreach (var a in _registry.All.Where(a => !a.Online)) _pendingUninstall.Add(a.AgentId);
            Log("Uygulama kaldırma başlatıldı");
        };
        dlg.OnCancelUninstall += () => { lock (_lock) _pendingUninstall.Clear(); Log("Bekleyen kaldırmalar iptal edildi"); };
        dlg.OnSetCaptureMs += ms =>
        {
            _settings.CaptureMs = ms;
            _settings.Save();
            Broadcast(new Command(CmdAction.SetCaptureMs, Text: ms.ToString()));
            ApplySettingsToUi();
        };
        dlg.OnSetCleanOnStart += on =>
        {
            _settings.CleanOnStart = on;
            _settings.Save();
            Broadcast(new Command(CmdAction.SetCleanOnStart, Text: on ? "1" : "0"));
        };
        dlg.OnCleanNow += () => CleanAllFolders(dlg);
        dlg.OnSetProjectQuality += q =>
        {
            _settings.ProjectQuality = q;
            _settings.Save(); // yansıtma sürüyorsa bir sonraki kareden itibaren geçerli
        };
        dlg.OnSetUnlockCode += code =>
        {
            _settings.UnlockCode = code;
            _settings.Save();
            Broadcast(new Command(CmdAction.SetUnlockCode, Text: code));
            ApplySettingsToUi();
            Log("Kilit açma kodu değiştirildi");
        };
        dlg.OnClassInfoChanged += (total, name) =>
        {
            _settings.TotalPcs = total;
            _settings.ClassName = name;
            _settings.Save();
            ApplySettingsToUi();
        };
        dlg.ShowDialog(this);
    }

    private void SendYellow(AgentInfo a, int minutes)
    {
        // Süre saniye olarak gider (öğrenci kendi saatine ekler); bitiş saati yalnız eski sürümler için.
        var until = DateTime.UtcNow.AddMinutes(minutes);
        lock (_lock) _yellowUntil[a.AgentId] = until;
        MarkStateCmd(a.AgentId);
        Send(a.AgentId, new Command(CmdAction.YellowCard, Text: (minutes * 60).ToString(), UntilUtc: until.ToString("o")));
        Log($"{a.PcName} sarı kart ({minutes} dk)");
        RefreshUi();
    }

    // ---- Ekranımı yansıt ----

    private readonly ContextMenuStrip _projectMenu = new();
    private Rectangle? _projectRegion;   // null = tüm ekran
    private RegionFrame? _regionFrame;

    private void BuildProjectMenu()
    {
        _projectMenu.Renderer = Theme.MenuRenderer();
        _projectMenu.BackColor = Theme.Menu;
        _projectMenu.Font = Ui.F(13);
        _projectMenu.ShowImageMargin = false;
        ToolStripMenuItem Item(string text, Action onClick)
        {
            var it = new ToolStripMenuItem(text) { ForeColor = Theme.Text, Padding = new Padding(Ui.Px(4), Ui.Px(5), Ui.Px(4), Ui.Px(5)) };
            it.Click += (_, _) => onClick();
            return it;
        }
        _projectMenu.Items.Add(Item("Tüm ekranı yansıt", () => StartProjection(null)));
        _projectMenu.Items.Add(Item("Bir bölümü pencere olarak yansıt… (öğrenci bakıp yazabilir)", () => _ = PickRegionAndProjectAsync(windowed: true)));
        _projectMenu.Items.Add(Item("Bir bölümü tam ekran yansıt…", () => _ = PickRegionAndProjectAsync(windowed: false)));
    }

    private void ToggleProjection()
    {
        if (_projecting) StopProjection();
        else _projectMenu.Show(_projectBtn, new Point(0, _projectBtn.Height + Ui.Px(4)));
    }

    // Konsolu küçült (arkadaki pencere görünsün), bölümü seçtir, yansıtmayı başlat.
    private async Task PickRegionAndProjectAsync(bool windowed)
    {
        if (!_registry.All.Any(a => a.Online))
        {
            DarkDialog.Confirm(this, "Bağlı bilgisayar yok", "Ekranınızı yansıtacak bağlı bilgisayar yok.", "Tamam");
            return;
        }
        WindowState = FormWindowState.Minimized;
        await Task.Delay(400); // küçülme animasyonu bitsin, seçim ekranı arkadakini göstersin
        using var picker = new RegionPicker();
        if (picker.ShowDialog() == DialogResult.OK && picker.Selected is { } region) StartProjection(region, windowed);
        else WindowState = FormWindowState.Maximized;
    }

    // Öğrenciye giden başlatma komutu: bölüm + pencere ise boyutuyla ("window:G,Y"), aksi hâlde tam ekran.
    private Command _projectStartCmd = new(CmdAction.ProjectStart);

    private void StartProjection(Rectangle? region, bool windowed = false)
    {
        _projectStartCmd = region is { } rr && windowed
            ? new Command(CmdAction.ProjectStart, Text: $"window:{rr.Width},{rr.Height}")
            : new Command(CmdAction.ProjectStart);
        var online = _registry.All.Where(a => a.Online).ToList();
        if (online.Count == 0)
        {
            DarkDialog.Confirm(this, "Bağlı bilgisayar yok", "Ekranınızı yansıtacak bağlı bilgisayar yok.", "Tamam");
            return;
        }
        _projecting = true;
        _frame = null;
        _projectRegion = region;
        _ = Task.Run(CaptureLoopAsync);
        if (region is { } r) { _regionFrame = new RegionFrame(r); _regionFrame.Show(); }
        foreach (var a in online) MarkStateCmd(a.AgentId);
        Broadcast(_projectStartCmd);
        foreach (var a in online) StartFrameLoop(a.AgentId);

        _projectBtn.Text = "Yansıtmayı durdur";
        _projectBtn.Fill = Ui.Hex("#0F3D26"); _projectBtn.Border = Ui.Hex("#16603A"); _projectBtn.TextColor = Ui.Hex("#D1FAE5");
        _projectBtn.FitWidth(); _projectBtn.Invalidate();
        _projectBar = new ProjectionBar();
        _projectBar.OnStop += StopProjection;
        _projectBar.SetRegionMode(region is not null);
        _projectBar.SetCount(online.Count);
        _projectBar.Show();
        Log(region is null ? $"Ekran {online.Count} bilgisayara yansıtılıyor" : $"Ekranın bir bölümü {online.Count} bilgisayara yansıtılıyor");
        WindowState = FormWindowState.Minimized; // öğretmen göstermek istediği pencereye geçsin
    }

    private void StopProjection()
    {
        if (!_projecting) return;
        _projecting = false;
        foreach (var a in _registry.All.Where(a => a.Online)) MarkStateCmd(a.AgentId);
        Broadcast(new Command(CmdAction.ProjectStop));
        _projectBar?.Close(); _projectBar = null;
        _regionFrame?.Close(); _regionFrame = null;
        _projectBtn.Text = "Ekranımı yansıt";
        _projectBtn.Fill = Theme.Panel; _projectBtn.Border = Theme.BorderStrong; _projectBtn.TextColor = Theme.Text;
        _projectBtn.FitWidth(); _projectBtn.Invalidate();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Maximized;
        Activate();
        Log("Ekran yansıtma durduruldu");
    }

    // Ekranı yakala; yalnız değiştiyse yeni kare yayınla (sabit sunumda ağ boşta kalır).
    private async Task CaptureLoopAsync()
    {
        byte[]? last = null;
        var version = 0;
        while (_projecting)
        {
            try
            {
                var (maxWidth, quality) = _settings.ProjectPreset; // Ayarlar'dan; yansıtma sırasında da değişebilir
                var (jpeg, w, h) = ScreenCapture.CaptureJpeg(_projectRegion, maxWidth, quality, drawCursor: true);
                if (last is null || !jpeg.AsSpan().SequenceEqual(last))
                {
                    last = jpeg;
                    _frame = new FrameBox(new Frame(Convert.ToBase64String(jpeg), w, h), ++version);
                }
            }
            catch { }
            await Task.Delay(250); // ~4 kare/sn (yalnız değişenler gider)
        }
    }

    // Bir öğrenciye kare gönderen döngü: her zaman EN SON kareyi yollar; yavaş ağda aradakiler atlanır.
    private void StartFrameLoop(string agentId)
    {
        lock (_lock) { if (!_projectLoops.Add(agentId)) return; }
        _ = Task.Run(async () =>
        {
            var sent = -1;
            try
            {
                while (_projecting && !_cts.IsCancellationRequested)
                {
                    var f = _frame;
                    if (f is not null && f.Version != sent)
                    {
                        if (!await _server.SendFrameAsync(agentId, f.Frame, _cts.Token)) break; // koptu
                        sent = f.Version;
                    }
                    else await Task.Delay(60);
                }
            }
            catch { }
            finally { lock (_lock) _projectLoops.Remove(agentId); }
        });
    }

    // ---- Sınıf kodu ----

    private void UpdateFooterNote() => RefreshUi();

    private string CurrentClassCode()
        => ClassPairing.Normalize(_settings.ClassCode ?? ClassPairing.LoadTeacherCode(Path.GetDirectoryName(Environment.ProcessPath)!) ?? "");

    // Kod varsa: duyuruda etiket yayınla, bağlanan öğrencilere imzayla kanıt ver.
    private void ApplyClassCode(string code)
    {
        var old = _server.ClassKey;
        if (string.IsNullOrEmpty(code))
        {
            _server.ClassKey = null;
            _announcer.ClassTag = null;
        }
        else
        {
            var key = ClassPairing.DeriveKey(code);
            _server.ClassKey = key;
            _announcer.ClassTag = ClassPairing.Tag(key.ExportSubjectPublicKeyInfo());
        }
        old?.Dispose();
    }

    // ---- Uzaktan güncelleme ----

    // Seçilen KursuKurulum.exe ile dağıtımı başlat. Hata metni döner (null = başladı).
    // 1.3.3'ten itibaren İMZA GEREKMEZ (kullanıcı kararı: risk kabul edildi). Yalnız dosyanın bir Kürsü
    // kurulum dosyası olduğu (ürün adı + sürüm) denetlenir — yanlış dosya kazara gitmesin.
    // Geçiş: 1.3.2 ve öncesi öğrenciler imza ister; exe'nin yanında GEÇERLİ bir .sig varsa o da gönderilir.
    // Otomatik güncelleme (1.4.7+): öğretmen konsolu (KursuOgretmen.exe) kurulum dosyasının ta kendisidir.
    // Konsol açılınca kendi sürümünü "dağıtılacak sürüm" yapar: bağlanan her öğrenci bilgisayarı daha eski
    // sürümdeyse otomatik güncellenir. Öğretmenin yalnız kendi bilgisayarına yeni sürümü kurması yeter.
    private void StartAutoUpdate()
    {
        try
        {
            var self = Environment.ProcessPath;
            if (self is null || _update is not null) return;
            var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(self);
            if (info.ProductName != Brand.FullName) return; // geliştirme (Server.exe): kurulum dosyası değil
            StartUpdate(self, quiet: true);
        }
        catch { }
    }

    private string? StartUpdate(string exePath) => StartUpdate(exePath, quiet: false);

    private string? StartUpdate(string exePath, bool quiet)
    {
        System.Diagnostics.FileVersionInfo info;
        try { info = System.Diagnostics.FileVersionInfo.GetVersionInfo(exePath); }
        catch (Exception ex) { return "Dosya okunamadı: " + ex.Message; }
        if (info.ProductName != Brand.FullName || !Version.TryParse(info.FileVersion, out var v))
            return $"Bu dosya bir Kürsü kurulum dosyası değil:\n{Path.GetFileName(exePath)}\n\nProje klasöründeki dist\\KursuKurulum.exe dosyasını seçin.";
        var version = v.ToString(3);

        // İsteğe bağlı imza (eski öğrenci sürümleri için). Yoksa ya da bu exe'ye ait değilse gönderilmez.
        var sigBase64 = "";
        try
        {
            var sigPath = exePath + ".sig";
            if (File.Exists(sigPath))
            {
                var sig = File.ReadAllBytes(sigPath);
                if (UpdateCrypto.Verify(File.ReadAllBytes(exePath), sig, EmbeddedKey.PublicPem)) sigBase64 = Convert.ToBase64String(sig);
            }
        }
        catch { }
        if (sigBase64.Length == 0 && !quiet)
            Log("Not: imza yok — 1.3.2 ve öncesi öğrenciler bu güncellemeyi alamaz (onlara elle kurun)");

        _update = (exePath, sigBase64, version);
        if (quiet)
        {
            // Açılışta: yalnız eski sürümlü bilgisayarlara (bağlandıkça) gönderilir; gereksiz kayıt yazma.
            foreach (var a in _registry.All.Where(a => a.Online)) MaybeSendUpdate(a.AgentId);
            return null;
        }
        Log($"Güncelleme {version} dağıtılıyor");
        var online = _registry.All.Where(a => a.Online).ToList();
        if (online.Count == 0) Log("Bağlı öğrenci yok: güncelleme, bilgisayarlar bağlanınca gönderilecek");
        var upToDate = online.Count(a => !AppVersion.IsNewer(version, a.AppVersion));
        if (upToDate > 0)
            Log($"{upToDate} bilgisayar zaten {version} ya da daha yeni: onlara gönderilmedi (sürüm numarasını artırın)");
        foreach (var a in online) MaybeSendUpdate(a.AgentId);
        return null;
    }

    private void MaybeSendUpdate(string agentId)
    {
        var pkg = _update;
        var a = _registry.All.FirstOrDefault(x => x.AgentId == agentId);
        if (pkg is null || a is null) return;
        if (!AppVersion.IsNewer(pkg.Value.version, a.AppVersion))
        {
            // Güncelleme sonrası yeni sürümle bağlandıysa öğretmene bildir (bir kez).
            bool wasSent;
            lock (_lock) wasSent = _updateSent.Remove(agentId);
            if (wasSent) Log($"{a.PcName}: güncellendi ✓ ({a.AppVersion})");
            return;
        }
        lock (_lock) { if (!_updating.Add(agentId)) return; }

        _ = Task.Run(async () =>
        {
            await _updateSlots.WaitAsync(_cts.Token);
            try
            {
                var ok = await _server.SendFileAsync(agentId, pkg.Value.exe, _cts.Token, FilePurpose.Update)
                         && await SendOk(agentId, new Command(CmdAction.ApplyUpdate, Text: pkg.Value.sigBase64));
                if (ok) lock (_lock) _updateSent.Add(agentId);
                Log(ok ? $"{a.PcName}: güncelleme {pkg.Value.version} gönderildi, kuruluyor (1-2 dk)…" : $"{a.PcName}: güncelleme gönderilemedi (bağlanınca tekrar)");
            }
            catch { }
            finally
            {
                _updateSlots.Release();
                lock (_lock) _updating.Remove(agentId);
            }
        });
    }

    private Task<bool> SendOk(string agentId, Command cmd) => _server.SendAsync(agentId, cmd, _cts.Token);

    // ---- Güç: hepsini kapat / yeniden başlat ----

    private readonly ContextMenuStrip _powerMenu = new();

    private void BuildPowerMenu()
    {
        _powerMenu.Renderer = Theme.MenuRenderer();
        _powerMenu.BackColor = Theme.Menu;
        _powerMenu.Font = Ui.F(13);
        _powerMenu.ShowImageMargin = false;
        ToolStripMenuItem Item(string text, Action onClick, Color? color = null)
        {
            var it = new ToolStripMenuItem(text) { ForeColor = color ?? Theme.Text, Padding = new Padding(Ui.Px(4), Ui.Px(5), Ui.Px(4), Ui.Px(5)) };
            it.Click += (_, _) => onClick();
            return it;
        }
        _powerMenu.Items.Add(Item("Tümünü aç (kapalı olanları uyandır)", WakeAll));
        _powerMenu.Items.Add(new ToolStripSeparator());
        _powerMenu.Items.Add(Item("Tümünü kapat (1 dakika sonra, uyarılı)", () => PowerAll(restart: false, seconds: 60)));
        _powerMenu.Items.Add(Item("Tümünü hemen kapat", () => PowerAll(restart: false, seconds: 0), Theme.DangerText));
        _powerMenu.Items.Add(new ToolStripSeparator());
        _powerMenu.Items.Add(Item("Tümünü yeniden başlat (1 dakika sonra, uyarılı)", () => PowerAll(restart: true, seconds: 60)));
    }

    private void PowerAll(bool restart, int seconds)
    {
        var online = _registry.All.Count(a => a.Online);
        if (online == 0)
        {
            DarkDialog.Confirm(this, "Bağlı bilgisayar yok", "Kapatılacak bağlı bilgisayar yok.", "Tamam");
            return;
        }
        var verb = restart ? "yeniden başlatılacak" : "kapatılacak";
        var when = seconds > 0
            ? $"Öğrencilere \"çalışmanızı kaydedin\" uyarısı gösterilir; {seconds / 60} dakika sonra {verb}."
            : "Hemen kapanır: kaydedilmemiş çalışmalar kaybolabilir.";
        if (!DarkDialog.Confirm(this, restart ? "Tümü yeniden başlatılsın mı?" : "Tümü kapatılsın mı?",
                $"Bağlı {online} öğrenci bilgisayarı {verb}. {when}\nBu öğretmen bilgisayarı etkilenmez.",
                restart ? "Yeniden başlat" : "Kapat", danger: true))
            return;
        Broadcast(new Command(restart ? CmdAction.Restart : CmdAction.Shutdown, Text: seconds.ToString()));
        Log($"{online} bilgisayar {(seconds > 0 ? $"{seconds / 60} dk sonra " : "")}{verb}");
    }

    // ---- Dosyalar (paylaşılan klasör) ----

    private void BuildFilesMenu()
    {
        _filesMenu.Renderer = Theme.MenuRenderer();
        _filesMenu.BackColor = Theme.Menu;
        _filesMenu.Font = Ui.F(13);
        _filesMenu.ShowImageMargin = false;
        ToolStripMenuItem Item(string text, Action onClick)
        {
            var it = new ToolStripMenuItem(text) { ForeColor = Theme.Text, Padding = new Padding(Ui.Px(4), Ui.Px(5), Ui.Px(4), Ui.Px(5)) };
            it.Click += (_, _) => onClick();
            return it;
        }
        _filesMenu.Items.Add(Item("Herkese dosya gönder…", () => SendFiles(null)));
        _filesMenu.Items.Add(Item("Öğrencilerden dosyaları topla", () => CollectFiles(null)));
        _filesMenu.Items.Add(Item($"{Brand.Name} klasörlerini şimdi temizle…", () => CleanAllFolders()));
        _filesMenu.Items.Add(new ToolStripSeparator());
        _filesMenu.Items.Add(Item("Gelen dosyalar klasörünü aç", () => OpenFolder(InboxRoot)));
    }

    // Dosya seç ve gönder. agentId null ise bağlı herkese.
    private void SendFiles(string? agentId)
    {
        var targets = agentId is null
            ? _registry.All.Where(a => a.Online).ToList()
            : _registry.All.Where(a => a.AgentId == agentId && a.Online).ToList();
        if (targets.Count == 0)
        {
            DarkDialog.Confirm(this, "Bağlı bilgisayar yok", "Dosya gönderilecek bağlı bilgisayar yok.", "Tamam");
            return;
        }

        using var dlg = new OpenFileDialog { Multiselect = true, Title = agentId is null ? "Herkese gönderilecek dosyalar" : $"{targets[0].PcName} bilgisayarına gönderilecek dosyalar" };
        if (dlg.ShowDialog(this) != DialogResult.OK || dlg.FileNames.Length == 0) return;
        var paths = dlg.FileNames;
        var tooBig = paths.Where(p => new FileInfo(p).Length > FileTransfer.MaxFileBytes).ToList();
        if (tooBig.Count > 0)
        {
            DarkDialog.Confirm(this, "Dosya çok büyük", $"En çok {FileTransfer.MaxFileBytes / 1024 / 1024} MB'lık dosyalar gönderilebilir:\n{string.Join("\n", tooBig.Select(Path.GetFileName))}", "Tamam");
            return;
        }

        var who = agentId is null ? $"{targets.Count} bilgisayara" : $"{targets[0].PcName} bilgisayarına";
        var names = string.Join(", ", paths.Take(3).Select(Path.GetFileName)) + (paths.Length > 3 ? $" ve {paths.Length - 3} dosya daha" : "");
        var (go, clean) = DarkDialog.ConfirmWithOption(this, "Dosya gönder",
            $"{names} → {who}. Dosyalar öğrencinin masaüstündeki \"{Brand.Name}\" klasörüne gelir.",
            "Gönder",
            $"Önce {Brand.Name} klasöründeki her şeyi sil",
            "Eski dosyalar ve toplanmamış ödevler silinir, geri alınamaz. Öğrenci yalnız yeni gönderilenleri görür.",
            "Sil ve gönder");
        if (!go) return;

        Log($"{paths.Length} dosya {who} gönderiliyor" + (clean ? $" (önce {Brand.Name} klasörü temizleniyor)…" : "…"));
        _ = Task.Run(async () =>
        {
            var ok = 0;
            foreach (var a in targets)
            {
                // Temizlik komutu dosyalardan ÖNCE aynı bağlantıdan gider; öğrenci sırayla işler.
                if (clean)
                    try { await _server.SendAsync(a.AgentId, new Command(CmdAction.CleanFolders), _cts.Token); } catch { }
                var all = true;
                foreach (var p in paths)
                    try { all &= await _server.SendFileAsync(a.AgentId, p, _cts.Token); } catch { all = false; }
                if (all) ok++;
            }
            Log(ok == targets.Count ? $"{paths.Length} dosya {who} gönderildi" : $"Dosya gönderimi: {ok}/{targets.Count} bilgisayar tamam");
        });
    }

    // Bağlı tüm öğrencilerin masaüstündeki Kürsü klasörünün içindekileri sil (onaylı).
    internal void CleanAllFolders(IWin32Window? owner = null)
    {
        var online = _registry.All.Count(a => a.Online);
        if (online == 0) { DarkDialog.Confirm(owner ?? this, "Bağlı bilgisayar yok", "Temizlenecek bağlı öğrenci bilgisayarı yok.", "Tamam"); return; }
        if (!DarkDialog.Confirm(owner ?? this, $"{Brand.Name} klasörleri temizlensin mi?",
                $"{online} bilgisayarda masaüstündeki {Brand.Name} klasörünün içindeki HER ŞEY silinecek " +
                "(\"Öğretmenden Gelenler\" ve \"Öğretmene Gönder\"). Toplanmamış ödevler de silinir; geri alınamaz.",
                "Evet, temizle", danger: true)) return;
        Broadcast(new Command(CmdAction.CleanFolders));
        Log($"{online} bilgisayarda {Brand.Name} klasörü temizlendi");
    }

    // Öğrencilerin "Öğretmene Gönder" klasöründekileri iste. agentId null ise herkesten.
    private void CollectFiles(string? agentId)
    {
        var cmd = new Command(CmdAction.CollectFiles);
        if (agentId is null) Broadcast(cmd); else Send(agentId, cmd);
        Directory.CreateDirectory(InboxRoot);
        Log(agentId is null ? "Herkesten dosyalar istendi" : $"{_registry.All.FirstOrDefault(a => a.AgentId == agentId)?.PcName} dosyaları istendi");
    }

    // Öğrenciden gelen dosya parçası (ağ iş parçacığında çağrılır).
    private void OnFileChunk(string agentId, FileChunk chunk)
    {
        if (chunk.Purpose == FilePurpose.Activity) { OnActivityChunk(agentId, chunk); return; }
        var a = _registry.All.FirstOrDefault(x => x.AgentId == agentId);
        var folder = FileTransfer.SafeName(a is null ? agentId
            : string.IsNullOrWhiteSpace(a.StudentName) ? a.PcName : $"{a.PcName} - {a.StudentName}");
        try
        {
            var done = _incoming.Add(chunk, Path.Combine(InboxRoot, folder), overwrite: true);
            if (done is not null) Log($"{a?.PcName ?? "PC"}: {Path.GetFileName(done)} alındı");
        }
        catch (Exception ex) { Log($"Dosya alınamadı: {ex.Message}"); }
    }

    private static void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch { }
    }

    // ---- Durum doğrulama: kilit ve yansıtma komutları gerçekten uygulandı mı? ----
    // Konsol her bilgisayarın OLMASI GEREKEN durumunu tutar; bilgisayar kalp atışında gerçek durumunu
    // bildirir (komuttan hemen sonra da). Fark varsa komut kaybolmuş/gecikmiştir: yeniden gönderilir.
    private readonly Dictionary<string, bool> _wantLocked = new();
    private readonly Dictionary<string, DateTime> _stateCmdAt = new();

    private void MarkStateCmd(string agentId) { lock (_lock) _stateCmdAt[agentId] = DateTime.UtcNow; }
    private void SetWantLocked(string agentId, bool locked) { lock (_lock) { _wantLocked[agentId] = locked; _stateCmdAt[agentId] = DateTime.UtcNow; } }

    private static bool Supports(AgentInfo a, string minVersion)
        => Version.TryParse(a.AppVersion, out var v) && v >= Version.Parse(minVersion);

    private void ReconcileStates(List<AgentInfo> agents, DateTime now)
    {
        foreach (var a in agents.Where(a => a.Online && a.LastStateUtc != default))
        {
            bool wantLocked, yellowActive; DateTime yellowUntil;
            lock (_lock)
            {
                var sentAt = _stateCmdAt.GetValueOrDefault(a.AgentId);
                // Komuttan sonra uygulaması için zaman tanı ve yalnız komuttan SONRAKİ bildirime bak.
                if (now - sentAt < TimeSpan.FromSeconds(4) || a.LastStateUtc < sentAt.AddMilliseconds(300)) continue;
                if (!_wantLocked.TryGetValue(a.AgentId, out wantLocked))
                {
                    // İlk kez görülen (ya da konsol yeniden açıldı): bilgisayarın mevcut durumunu benimse;
                    // konsolu kapatıp açmak kilitli bilgisayarları kendiliğinden açmasın.
                    _wantLocked[a.AgentId] = wantLocked = a.Locked;
                }
                yellowActive = _yellowUntil.TryGetValue(a.AgentId, out yellowUntil) && yellowUntil > now;
            }

            var shouldLock = wantLocked || yellowActive;
            if (a.Locked != shouldLock)
            {
                if (!shouldLock) Send(a.AgentId, new Command(CmdAction.Unlock));
                else if (yellowActive) Send(a.AgentId, new Command(CmdAction.YellowCard, Text: ((int)(yellowUntil - now).TotalSeconds).ToString()));
                else Send(a.AgentId, new Command(CmdAction.Lock));
                MarkStateCmd(a.AgentId);
                Log($"{a.PcName}: {(shouldLock ? "kilit" : "kilit açma")} yeniden gönderildi");
                continue;
            }

            // Ses durumu (yalnız 1.4+ bildirir).
            if (Supports(a, "1.4.0") && a.Muted != WantMuted(a.AgentId))
            {
                Send(a.AgentId, new Command(WantMuted(a.AgentId) ? CmdAction.MuteOn : CmdAction.MuteOff));
                MarkStateCmd(a.AgentId);
                Log($"{a.PcName}: ses komutu yeniden gönderildi");
                continue;
            }

            // Yansıtma durumu (yalnız 1.3.4+ bildirir).
            if (Supports(a, "1.3.4") && a.Projecting != _projecting)
            {
                if (_projecting) { Send(a.AgentId, _projectStartCmd); StartFrameLoop(a.AgentId); }
                else Send(a.AgentId, new Command(CmdAction.ProjectStop));
                MarkStateCmd(a.AgentId);
                Log($"{a.PcName}: yansıtma {(_projecting ? "başlatma" : "durdurma")} yeniden gönderildi");
            }
        }
    }

    // Onay garantisi: onaydan sonraki 2 dk içinde bilgisayar hâlâ (ya da yeniden) giriş ekranındaysa
    // onay kaybolmuş demektir (bağlantı tam o an yenilendi, program yeniden başladı…): yeniden gönder.
    // Süre sınırlı: sonradan oturum açan başka bir öğrenci izinsiz geçmesin.
    private readonly Dictionary<string, DateTime> _approvedAt = new();
    private readonly Dictionary<string, DateTime> _resentAt = new();
    private static readonly TimeSpan ApprovalGrace = TimeSpan.FromMinutes(2);

    private void ResendLostApprovals(List<AgentInfo> agents, DateTime now)
    {
        foreach (var a in agents.Where(a => a.Online && a.WaitingLogin))
        {
            lock (_lock)
            {
                if (_pending.ContainsKey(a.AgentId)) continue;                        // yeni istek var: öğretmen karar versin
                if (!_approvedAt.TryGetValue(a.AgentId, out var at) || now - at > ApprovalGrace) continue;
                if (_resentAt.TryGetValue(a.AgentId, out var last) && now - last < TimeSpan.FromSeconds(8)) continue;
                _resentAt[a.AgentId] = now;
            }
            Send(a.AgentId, new Command(CmdAction.AccessGranted));
            Log($"{a.PcName}: onay yeniden gönderildi");
        }
    }

    private void Approve(string agentId)
    {
        string? name = null, cls = null;
        lock (_lock)
        {
            if (_pending.Remove(agentId, out var p)) name = p.name;
            _pendingClass.Remove(agentId, out cls);
            _approvedAt[agentId] = DateTime.UtcNow;
        }
        Send(agentId, new Command(CmdAction.AccessGranted));
        var info = _registry.All.FirstOrDefault(x => x.AgentId == agentId);
        if (info is not null && name is not null) { info.StudentName = name; info.ClassName = cls ?? ""; }
        Log($"{info?.PcName ?? "PC"} girişi onaylandı{(name is null ? "" : $" ({NameAliases.StudentDisplay(name)}{(cls is null ? "" : $", {cls}")})")}");
        // Öğrenci listede yoksa ekle: bir sonraki derste listeden seçebilsin.
        if (name is not null && cls is not null && AddToRoster(cls, name))
        {
            RosterChanged();
            Log($"Sınıf listesine eklendi: {RosterText.Student(name)} ({RosterText.Class(cls)})");
        }
        RefreshUi();
    }

    private void Deny(string agentId)
    {
        lock (_lock) { _pending.Remove(agentId); _pendingClass.Remove(agentId); }
        Send(agentId, new Command(CmdAction.AccessDenied));
        RefreshUi();
    }

    private void ApproveAll()
    {
        List<string> ids;
        lock (_lock) ids = _pending.Keys.ToList();
        foreach (var id in ids) Approve(id);
    }

    private void Log(string text)
    {
        lock (_lock)
        {
            _events.Insert(0, (DateTime.Now, text));
            if (_events.Count > 6) _events.RemoveAt(_events.Count - 1);
        }
    }

    // =====================================================================
    // Sunucu olayları
    // =====================================================================

    private void OnAccessRequest(AccessRequest req)
    {
        // Öğretmen yokken adla açılmış bilgisayar: yalnız adı göster (bilgisayar zaten açık, onay beklemiyor).
        if (req.Offline)
        {
            var n = RosterText.Student(req.StudentName);
            if (n.Length > 40) n = n[..40];
            var c = RosterText.Class(req.ClassName);
            var info = _registry.All.FirstOrDefault(x => x.AgentId == req.AgentId);
            if (info is null || n.Length == 0) return;
            info.StudentName = n;
            info.ClassName = c.Length is > 0 and <= 16 ? c : "";
            Log($"{info.PcName}: öğretmen bilgisayarı yokken açılmış ({NameAliases.StudentDisplay(n)}{(info.ClassName.Length > 0 ? ", " + info.ClassName : "")})");
            return;
        }
        lock (_lock)
        {
            // Ad ve sınıf, ağdan gelen metin: yazımı düzelt, boyunu sınırla.
            var name = RosterText.Student(req.StudentName);
            _pending[req.AgentId] = (name.Length > 40 ? name[..40] : name, DateTime.UtcNow);
            var cls = RosterText.Class(req.ClassName);
            if (cls.Length is > 0 and <= 16) _pendingClass[req.AgentId] = cls; else _pendingClass.Remove(req.AgentId);
        }
    }

    private void OnAgentHello(string agentId) => _ = SyncNewAgentAsync(agentId);

    // Yeni bağlanan ajana gerekenleri SIRAYLA gönder (aynı akışa eşzamanlı yazma olmasın).
    private async Task SyncNewAgentAsync(string agentId)
    {
        try
        {
            // Güncel kilit açma kodu (çevrimdışıyken değiştirildiyse de böylece eşitlenir).
            await _server.SendAsync(agentId, new Command(CmdAction.SetUnlockCode, Text: _settings.UnlockCode), _cts.Token);
            await _server.SendAsync(agentId, new Command(CmdAction.SetCleanOnStart, Text: _settings.CleanOnStart ? "1" : "0"), _cts.Token);
            // Giriş ekranı için sınıf listesi (boş olsa da gönder: öğrenci sınıfını yazsın diye).
            await _server.SendRosterAsync(agentId, BuildRoster(), _cts.Token);
            if (_settings.CaptureMs != ServerSettings.DefaultCaptureMs)
                await _server.SendAsync(agentId, new Command(CmdAction.SetCaptureMs, Text: _settings.CaptureMs.ToString()), _cts.Token);

            // Ses kapalı olmalıysa yeni bağlanan da sessize alınsın.
            if (WantMuted(agentId)) await _server.SendAsync(agentId, new Command(CmdAction.MuteOn), _cts.Token);

            // Yansıtma sürüyorsa yeni bağlanan da katılsın.
            if (_projecting)
            {
                await _server.SendAsync(agentId, _projectStartCmd, _cts.Token);
                StartFrameLoop(agentId);
            }

            // Bekleyen güncelleme varsa ve bu bilgisayar eski sürümdeyse gönder.
            MaybeSendUpdate(agentId);

            // Sıradaki kaldırmayı BİR KEZ gönder ve sıradan çıkar.
            bool queued;
            lock (_lock) queued = _pendingUninstall.Remove(agentId);
            if (queued) await _server.SendAsync(agentId, new Command(CmdAction.Uninstall), _cts.Token);
        }
        catch { /* bağlantı koptuysa bir sonraki bağlanışta tekrar denenir */ }
    }

    // =====================================================================
    // Arayüz yenileme
    // =====================================================================

    private (PcStatus status, string text) StatusOf(AgentInfo a, DateTime nowUtc)
    {
        if (!a.Online) return (PcStatus.Offline, "Çevrimdışı");
        lock (_lock)
        {
            if (_pending.ContainsKey(a.AgentId)) return (PcStatus.Waiting, "İzin bekliyor");
            if (_help.ContainsKey(a.AgentId)) return (PcStatus.Help, "Yardım istiyor");
            if (_yellowUntil.TryGetValue(a.AgentId, out var until))
            {
                var left = until - nowUtc;
                if (left > TimeSpan.Zero) return (PcStatus.YellowCard, $"Sarı kart {(int)left.TotalMinutes:00}:{left.Seconds:00}");
                _yellowUntil.Remove(a.AgentId);
            }
        }
        return a.Locked ? (PcStatus.Locked, "Kilitli") : (PcStatus.Online, "Bağlı");
    }

    private void RefreshUi()
    {
        var now = DateTime.UtcNow;
        var agents = _registry.All.OrderBy(a => a.PcName, StringComparer.CurrentCultureIgnoreCase).ToList();

        // Bağlantı değişikliklerini olay günlüğüne yaz.
        foreach (var a in agents)
        {
            if (_lastOnline.TryGetValue(a.AgentId, out var was) && was != a.Online)
                Log(a.Online ? $"{a.PcName} bağlandı" : $"{a.PcName} bağlantı koptu");
            else if (!_lastOnline.ContainsKey(a.AgentId))
                Log($"{a.PcName} bağlandı");
            _lastOnline[a.AgentId] = a.Online;
        }

        // Izgara: kutuları yerinde güncelle, gerekirse ekle/sırala.
        var counts = new Dictionary<PcStatus, int>();
        var order = new List<PcTile>();
        foreach (var a in agents)
        {
            if (!_tiles.TryGetValue(a.AgentId, out var tile))
            {
                tile = new PcTile(a.AgentId);
                var agentId = a.AgentId;
                tile.Click += (_, _) => ShowBig(agentId);
                tile.ContextMenuStrip = BuildTileMenu(agentId);
                _tiles[a.AgentId] = tile;
            }
            var (st, text) = StatusOf(a, now);
            counts[st] = counts.GetValueOrDefault(st) + 1;
            tile.Update(a, st, text);
            if (!(_settings.HideOffline && st == PcStatus.Offline)) order.Add(tile);
        }
        var sameOrder = _grid.Controls.Count == order.Count && order.Select((t, i) => _grid.Controls[i] == t).All(x => x);
        if (!sameOrder)
        {
            _grid.SuspendLayout();
            _grid.Controls.Clear();
            _grid.Controls.AddRange(order.ToArray());
            _grid.ResumeLayout();
        }
        _empty.Text = agents.Count == 0
            ? "Henüz bağlanan bilgisayar yok.\nÖğrenci bilgisayarları açıldığında burada otomatik görünür."
            : "Bağlı bilgisayar yok.\nÇevrimdışı olanlar gizli (\"Çevrimdışıları gizle\").";
        _empty.Visible = order.Count == 0;
        _grid.Visible = order.Count > 0;

        ResendLostApprovals(agents, now);
        ReconcileStates(agents, now);
        RefreshRequests();
        RefreshHelp();
        RefreshEvents();
        UpdateSubtitle();

        int pendingCount;
        lock (_lock) pendingCount = _pending.Count;
        var online = agents.Count(a => a.Online);
        var parts = new List<string>
        {
            $"Bağlı: {online}",
            $"Kilitli: {counts.GetValueOrDefault(PcStatus.Locked)}",
            $"Sarı kart: {counts.GetValueOrDefault(PcStatus.YellowCard)}",
            $"Giriş bekliyor: {pendingCount}",
            $"Çevrimdışı: {counts.GetValueOrDefault(PcStatus.Offline)}",
        };
        if (_settings.TotalPcs > 0) parts.Add($"Eksik: {Math.Max(0, _settings.TotalPcs - online)}");
        parts.Add("Sunucu: bu bilgisayar (otomatik bulunur)");
        parts.Add(_server.ClassKey is null ? "Sınıf kodu: yok" : "Sınıf kodu: ayarlı (yalnız bu sınıfın bilgisayarları)");
        _footer.Text = string.Join("       ", parts);
        if (_projecting) _projectBar?.SetCount(online);
    }

    // ---- Sağ panel: izin istekleri ----

    private void RefreshRequests()
    {
        List<KeyValuePair<string, (string name, DateTime atUtc)>> pend;
        Dictionary<string, string> classes;
        lock (_lock) { pend = _pending.OrderBy(p => p.Value.atUtc).ToList(); classes = new(_pendingClass); }
        var pcNames = _registry.All.ToDictionary(a => a.AgentId, a => a.PcName);
        string who(string id, string name) => NameAliases.StudentDisplay(name) + (classes.TryGetValue(id, out var c) ? $" · {c}" : "");

        // Yalnızca içerik (veya "x dk önce" metni) değişince yeniden kur.
        var sig = string.Join("|", pend.Select(p => $"{p.Key}:{who(p.Key, p.Value.name)}:{Ago(p.Value.atUtc)}:{pcNames.GetValueOrDefault(p.Key)}"));
        if (sig == _requestsSig && _requestsCard.Controls.Count > 0) return;
        _requestsSig = sig;

        var card = _requestsCard;
        card.SuspendLayout();
        foreach (Control c in card.Controls.Cast<Control>().ToList()) c.Dispose();
        card.Controls.Clear();

        var pad = Ui.Px(16);
        var w = card.Width - pad * 2;
        var y = pad;

        var title = new Label { Text = "İzin istekleri", Font = Ui.FSemi(16), ForeColor = Theme.Text, BackColor = Theme.Panel, AutoSize = true, Location = new Point(pad, y) };
        card.Controls.Add(title);
        if (pend.Count > 0)
        {
            var badge = new Chip { BackColor = Theme.Panel };
            badge.Set(pend.Count.ToString(), Theme.WarnBg, Theme.WarnText);
            badge.Location = new Point(title.Right + Ui.Px(8), y + Ui.Px(2));
            card.Controls.Add(badge);
        }
        y += Ui.Px(34);

        if (pend.Count == 0)
        {
            var none = new Label { Text = "Bekleyen istek yok.", Font = Ui.F(13), ForeColor = Theme.Muted, BackColor = Theme.Panel, AutoSize = true, Location = new Point(pad, y) };
            card.Controls.Add(none);
            y += Ui.Px(24);
        }

        foreach (var (agentId, (name, atUtc)) in pend)
        {
            var item = new RoundPanel { FillColor = Theme.Bg, Radius = 10, Location = new Point(pad, y), Size = new Size(w, Ui.Px(118)) };
            var ip = Ui.Px(12);
            item.Controls.Add(new Label { Text = who(agentId, name), Font = Ui.FSemi(14), ForeColor = Theme.Text, BackColor = Theme.Bg, AutoSize = false, AutoEllipsis = true, Location = new Point(ip, ip), Size = new Size(w - ip * 2, Ui.Px(22)) });
            item.Controls.Add(new Label { Text = $"{pcNames.GetValueOrDefault(agentId, "PC")} · {Ago(atUtc)}", Font = Ui.F(12), ForeColor = Theme.Muted, BackColor = Theme.Bg, AutoSize = false, Location = new Point(ip, ip + Ui.Px(22)), Size = new Size(w - ip * 2, Ui.Px(18)) });

            var bw = (w - ip * 2 - Ui.Px(8)) / 2;
            var ok = new RoundButton { Text = "Onayla", Fill = Theme.GreenButton, TextColor = Color.White, Font = Ui.FSemi(13), Radius = 8, Size = new Size(bw, Ui.Px(44)), Location = new Point(ip, ip + Ui.Px(50)) };
            var no = new RoundButton { Text = "Reddet", Fill = Color.Transparent, Border = Theme.BorderStrong, TextColor = Theme.Text, Font = Ui.FSemi(13), Radius = 8, Size = new Size(bw, Ui.Px(44)), Location = new Point(ok.Right + Ui.Px(8), ok.Top) };
            ok.AccessibleName = $"{name} girişini onayla";
            no.AccessibleName = $"{name} girişini reddet";
            var id = agentId;
            ok.Click += (_, _) => Approve(id);
            no.Click += (_, _) => Deny(id);
            item.Controls.Add(ok);
            item.Controls.Add(no);
            card.Controls.Add(item);
            y += item.Height + Ui.Px(10);
        }

        if (pend.Count >= 2)
        {
            var all = new RoundButton { Text = "Hepsini onayla", Fill = Color.Transparent, TextColor = Theme.Link, Font = Ui.FSemi(13), Size = new Size(w, Ui.Px(40)), Location = new Point(pad, y) };
            all.Click += (_, _) => ApproveAll();
            card.Controls.Add(all);
            y += all.Height;
        }

        card.Height = y + pad;
        card.ResumeLayout();
        LayoutAside();
    }

    private static string Ago(DateTime utc)
    {
        var m = (int)(DateTime.UtcNow - utc).TotalMinutes;
        return m < 1 ? "az önce" : $"{m} dk önce";
    }

    // ---- Sağ panel: son olaylar ----

    private void RefreshEvents()
    {
        List<(DateTime at, string text)> evs;
        lock (_lock) evs = _events.ToList();
        var sig = string.Join("|", evs.Select(e => e.at.Ticks + e.text));
        if (sig == _eventsSig && _eventsCard.Controls.Count > 0) return;
        _eventsSig = sig;

        var card = _eventsCard;
        card.SuspendLayout();
        foreach (Control c in card.Controls.Cast<Control>().ToList()) c.Dispose();
        card.Controls.Clear();

        var pad = Ui.Px(16);
        var y = pad;
        card.Controls.Add(new Label { Text = "Son olaylar", Font = Ui.FSemi(16), ForeColor = Theme.Text, BackColor = Theme.Panel, AutoSize = true, Location = new Point(pad, y) });
        y += Ui.Px(34);

        if (evs.Count == 0)
        {
            card.Controls.Add(new Label { Text = "Henüz olay yok.", Font = Ui.F(13), ForeColor = Theme.Muted, BackColor = Theme.Panel, AutoSize = true, Location = new Point(pad, y) });
            y += Ui.Px(22);
        }
        foreach (var (at, text) in evs)
        {
            var time = new Label { Text = at.ToString("HH:mm"), Font = Ui.F(13), ForeColor = Theme.Muted, BackColor = Theme.Panel, AutoSize = true, Location = new Point(pad, y) };
            card.Controls.Add(time);
            card.Controls.Add(new Label { Text = "· " + text, Font = Ui.F(13), ForeColor = Theme.TextSoft, BackColor = Theme.Panel, AutoSize = false, AutoEllipsis = true, Location = new Point(time.Right, y), Size = new Size(card.Width - pad - time.Right, Ui.Px(20)) });
            y += Ui.Px(26);
        }
        card.Height = y + pad - Ui.Px(6);
        card.ResumeLayout();
        LayoutAside();
    }

    private void LayoutAside()
    {
        var x = _aside.Padding.Left;
        var w = _aside.ClientSize.Width - x;
        var y = -_aside.VerticalScroll.Value;
        foreach (var card in new[] { _requestsCard, _helpCard, _eventsCard })
        {
            if (card.Width != w) { card.Width = w; if (card == _requestsCard) _requestsSig = ""; else if (card == _helpCard) _helpSig = ""; else _eventsSig = ""; }
            card.Location = new Point(x, y);
            y += card.Height + Ui.Px(16);
        }
    }

    // ---- Kutu menüsü ----

    private ContextMenuStrip BuildTileMenu(string agentId)
    {
        AgentInfo? A() => _registry.All.FirstOrDefault(x => x.AgentId == agentId);

        var m = new ContextMenuStrip { Renderer = Theme.MenuRenderer(), BackColor = Theme.Menu, ForeColor = Theme.Text, Font = Ui.F(13), ShowImageMargin = false };
        ToolStripMenuItem Item(string text, Action onClick, Color? color = null)
        {
            var it = new ToolStripMenuItem(text) { ForeColor = color ?? Theme.Text, Padding = new Padding(Ui.Px(4), Ui.Px(5), Ui.Px(4), Ui.Px(5)) };
            it.Click += (_, _) => onClick();
            return it;
        }

        m.Items.Add(Item("Tam ekran izle", () => ShowBig(agentId)));
        m.Items.Add(Item("Ekranı kilitle", () => { SetWantLocked(agentId, true); Send(agentId, new Command(CmdAction.Lock)); Log($"{A()?.PcName} kilitlendi"); }));
        m.Items.Add(Item("Kilidi aç", () => { lock (_lock) _yellowUntil.Remove(agentId); SetWantLocked(agentId, false); Send(agentId, new Command(CmdAction.Unlock)); RefreshUi(); }));
        m.Items.Add(Item("Mesaj gönder", () =>
        {
            var a = A(); if (a is null) return;
            var t = DarkDialog.Prompt(this, "Mesaj", $"{a.PcName} için mesaj:");
            if (t is not null) Send(agentId, new Command(CmdAction.Message, Text: t));
        }));
        m.Items.Add(Item("Site aç…", () =>
        {
            var a = A(); if (a is null) return;
            var url = DarkDialog.Prompt(this, "Site aç", $"{a.PcName} bilgisayarında açılacak site adresi:", "Aç", "ör. eba.gov.tr");
            if (url is null) return;
            Send(agentId, new Command(CmdAction.OpenSite, Text: url));
            Log($"{a.PcName}: site açıldı ({url})");
        }));

        m.Items.Add(Item("Etkinlik kaydı…", () => OpenActivity(agentId)));
        m.Items.Add(Item("Adını değiştir…", () => RenameAgent(agentId)));
        m.Items.Add(Item("Dosya gönder…", () => SendFiles(agentId)));
        m.Items.Add(Item("Dosyalarını topla", () => CollectFiles(agentId)));

        var yellow = new ToolStripMenuItem("Sarı kart") { ForeColor = Theme.WarnText, Font = Ui.FSemi(13), Padding = new Padding(Ui.Px(4), Ui.Px(5), Ui.Px(4), Ui.Px(5)) };
        yellow.DropDown.BackColor = Theme.Menu;
        ((ToolStripDropDownMenu)yellow.DropDown).ShowImageMargin = false;
        yellow.DropDown.Renderer = Theme.MenuRenderer();
        yellow.DropDownItems.Add(Item("3 dakika", () => { if (A() is { } a) SendYellow(a, 3); }));
        yellow.DropDownItems.Add(Item("5 dakika", () => { if (A() is { } a) SendYellow(a, 5); }));
        m.Items.Add(yellow);

        AddExtraTileItems(m, agentId);

        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(Item("Yeniden başlat", () =>
        {
            var a = A(); if (a is null) return;
            if (DarkDialog.Confirm(this, "Yeniden başlatılsın mı?", $"{a.PcName} yeniden başlatılacak. Kaydedilmemiş çalışmalar kaybolabilir.", "Yeniden başlat"))
                Send(agentId, new Command(CmdAction.Restart));
        }));
        m.Items.Add(Item("Kapat", () =>
        {
            var a = A(); if (a is null) return;
            if (DarkDialog.Confirm(this, "Bilgisayar kapatılsın mı?", $"{a.PcName} kapatılacak. Kaydedilmemiş çalışmalar kaybolabilir.", "Kapat", danger: true))
                Send(agentId, new Command(CmdAction.Shutdown));
        }, Theme.DangerText));
        return m;
    }

    // Bilgisayara ve (giriş yaptıysa) öğrenciye takma ad ver. Yalnız bu konsolda görünür.
    private void RenameAgent(string agentId)
    {
        var a = _registry.All.FirstOrDefault(x => x.AgentId == agentId);
        if (a is null) return;
        var typed = a.RealStudentName;
        var r = DarkDialog.Rename(this, a.RealPcName, a.PcName,
            string.IsNullOrWhiteSpace(typed) ? null : typed,
            string.IsNullOrWhiteSpace(typed) ? null : a.StudentName);
        if (r is null) return;
        NameAliases.SetPc(agentId, r.Value.pc, a.RealPcName);
        if (!string.IsNullOrWhiteSpace(typed)) NameAliases.SetStudent(typed, r.Value.student);
        Log($"{a.RealPcName}: görünen ad \"{a.PcName}\"" + (string.IsNullOrWhiteSpace(typed) ? "" : $", öğrenci \"{a.StudentName}\""));
        RefreshUi();
    }

    // Büyük görüntü: anlık görüntü ister, geldikçe yeniler.
    private void ShowBig(string agentId)
    {
        var a = _registry.All.FirstOrDefault(x => x.AgentId == agentId);
        if (a is null) return;
        Send(agentId, new Command(CmdAction.Screenshot));

        var f = new Form { Text = $"{a.PcName} — ekran", BackColor = Theme.Bg, Size = new Size(Ui.Px(1000), Ui.Px(640)), StartPosition = FormStartPosition.CenterParent };
        Ui.UseDarkTitleBar(f);
        var pic = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Theme.Bg };
        var wait = new Label { Text = "Görüntü bekleniyor…", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Theme.Muted, Font = Ui.F(14), BackColor = Theme.Bg };
        f.Controls.Add(pic);
        f.Controls.Add(wait);

        var shown = DateTime.MinValue;
        void load()
        {
            if (a.LastJpeg is null || a.LastShotUtc == shown) return;
            try
            {
                using var ms = new MemoryStream(a.LastJpeg);
                var old = pic.Image;
                pic.Image = Image.FromStream(ms);
                old?.Dispose();
                shown = a.LastShotUtc;
                wait.Visible = false;
            }
            catch { }
        }
        load();
        var t = new System.Windows.Forms.Timer { Interval = 500 };
        t.Tick += (_, _) => load();
        t.Start();
        f.FormClosed += (_, _) => { t.Dispose(); pic.Image?.Dispose(); };
        f.Show(this);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Yanlışlıkla kapatılmasın: bağlı bilgisayar varken onay iste (Windows kapanırken sorma).
        var online = _registry.OnlineCount;
        if (e.CloseReason is CloseReason.UserClosing or CloseReason.None && online > 0 &&
            !DarkDialog.Confirm(this, "Konsol kapatılsın mı?",
                $"Kapatırsanız {online} bilgisayar izlenmez ve komut gönderilemez. " +
                "Kilitli bilgisayarlar kilitli kalır; ekran yansıtma durur. Konsolu yeniden açınca bilgisayarlar kendiliğinden bağlanır.",
                "Kapat", danger: true))
        {
            e.Cancel = true;
            return;
        }
        if (_projecting) StopProjection();
        _cts.Cancel();
        _announcer.Dispose();
        base.OnFormClosing(e);
    }
}
