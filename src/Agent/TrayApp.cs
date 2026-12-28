using ClassroomControl.UiKit;
using System.Drawing;
using System.Windows.Forms;
using ClassroomControl.Shared;

namespace ClassroomControl.Agent;

// Tepsi (tray) uygulaması. Görünür bir simge olarak çalışır (şeffaflık ilkesi),
// bağlantıyı yürütür ve gelen komutları arayüzde uygular.
public sealed class TrayApp : ApplicationContext
{
    private readonly NotifyIcon _tray;
    private readonly LockForm _lock = new();
    private readonly ProjectionForm _projection = new();                    // tam ekran
    private readonly ProjectionForm _projectionWin = new(windowed: true);   // bölüm, pencere olarak
    private readonly StudentChatForm _chat = new();
    private readonly RemoteBanner _remoteBanner = new();
    private ToolStripMenuItem _helpItem = null!;
    private bool _helpRequested;
    private volatile bool _remote;   // öğretmen uzaktan kontrol ediyor
    private int _muteTick;
    private LoginForm _login; // yok edilirse (beklenmedik kapanma) koruma döngüsü yenisini kurar
    private readonly AgentConnection _conn;
    private readonly AgentSettings _settings = AgentSettings.Load();
    private readonly CancellationTokenSource _cts = new();
    private bool _granted; // bu oturumda izin verildi mi / kodla açıldı mı
    // Öğrenci giriş ekranında başka öğretmen seçti: yeni bağlantı kurulana kadar (en çok 20 sn)
    // giriş ekranı açık kalsın (en çok 30 sn); yoksa geçiş sırasında masaüstü birkaç saniye serbest kalırdı.
    private DateTime _switchingUntil = DateTime.MinValue;
    // Giriş ekranı öğretmene bağlı olmasa da çıkar (1.4.9+): bağlıysa öğretmenden izin istenir; öğretmen
    // bilgisayarı bir süredir bulunamıyorsa (ağ yok / öğretmen kapalı) öğrenci adını yazar, bilgisayar açılır.
    private bool NeedLogin => !_granted;
    // Öğretmene en son bağlı olunan an (açılışta: başlangıç). Bundan bu kadar sonra "öğretmen yok" sayılır.
    private DateTime _lastConnectedUtc = DateTime.UtcNow;
    private static readonly TimeSpan OfflineAfter = TimeSpan.FromSeconds(20);
    private (string name, string? cls)? _offlineWho; // öğretmen yokken girilen ad (bağlanınca öğretmene bildirilir)
    private volatile int _captureMs = 10_000; // otomatik ekran görüntüsü aralığı (öğretmen ayarlar)
    // Komutlar arka plan iş parçacığından gelir; UI'ya bu kontrolle sıçrarız.
    private readonly Control _ui = new();
    private readonly FileAssembler _files = new();
    private int _collecting; // "Dosyaları topla" aynı anda iki kez çalışmasın

    public TrayApp()
    {
        _ = _ui.Handle; // UI handle'ını oluştur (BeginInvoke için)

        // Giriş ekranı: sunucuya bağlanınca gösterilir, izin/kod ile kapanır.
        _login = CreateLogin();

        _tray = new NotifyIcon
        {
            // Kürsü simgesi (tek exe'nin kendi ikonu); öğrenci neyin çalıştığını görsün.
            Icon = TryAppIcon() ?? SystemIcons.Application,
            Visible = true,
            Text = $"{Brand.Name} - bağlanıyor"
        };
        var menu = new ContextMenuStrip();
        menu.Items.Add("Durum: bağlanıyor…").Enabled = false;
        menu.Items.Add($"{Brand.Name} klasörünü aç", null, (_, _) => OpenFolder(StudentFolders.Root));
        menu.Items.Add("Öğretmene yaz", null, (_, _) => { _chat.ShowQuietly(); _chat.Activate(); });
        _helpItem = new ToolStripMenuItem("Yardım istiyorum (el kaldır)");
        _helpItem.Click += (_, _) => ToggleHelp();
        menu.Items.Add(_helpItem);
        _tray.ContextMenuStrip = menu;

        var agentId = AgentIdentity.LoadOrCreate();
        // Sınıf kodu (isteğe bağlı): kurulum program klasörüne açık anahtarı yazar.
        var classKey = ClassPairing.LoadStudentKey(Path.GetDirectoryName(Environment.ProcessPath)!);
        _conn = new AgentConnection(agentId, Environment.MachineName, classKey);
        _conn.OnCommand += HandleCommand;

        // Sunucuya bağlanınca giriş ekranını göster (izin alınana kadar).
        // Sunucu yoksa bu hiç tetiklenmez; bilgisayar kodsuz açık kalır.
        _conn.OnConnected += () => _ui.BeginInvoke(() =>
        {
            _switchingUntil = DateTime.MinValue;
            _login.SetRoster(null); // yeni öğretmenin listesi birazdan gelir
            _login.SetServers(_conn.Finder.Current(), _conn.Current);
            if (!_granted) { _login.ResetForNewSession(); ApplyOverlayOrder(); }
            // Öğretmen yokken adla açılmıştı: öğretmen kimin oturduğunu görsün (izin istenmez).
            else if (_offlineWho is { } w) _ = _conn.SendAccessRequestAsync(w.name, w.cls, _cts.Token, offline: true);
        });
        // Giriş ekranı: ağdaki öğretmen bilgisayarları ve seçilen öğretmenin sınıf listesi.
        _conn.Finder.Changed += () => _ui.BeginInvoke(() => _login.SetServers(_conn.Finder.Current(), _conn.Current));
        _conn.OnRoster += r => _ui.BeginInvoke(() => _login.SetRoster(r));

        // İmzalı güncelleme geldiğinde doğrula ve uygula.
        _conn.OnUpdate += pkg => _ui.BeginInvoke(() => UpdateApplier.Apply(pkg));

        // Paylaşılan klasör: masaüstünde "Kürsü" klasörü; öğretmenden gelen dosyalar buraya.
        DesktopGuard.SnapBlocker.RestoreAfterCrash(); // önceki çalışma tutturmayı kapalı bıraktıysa geri aç
        CleanFoldersOnBoot();
        StudentFolders.Ensure();
        _conn.OnFileChunk += OnFileChunk;
        // Sohbet, uzaktan kontrol
        _chat.OnSend += text => _ = _conn.SendChatAsync(text, _cts.Token);
        _conn.OnChat += m => _ui.BeginInvoke(() =>
        {
            _chat.Append("Öğretmen", m.Text, Day.OkText);
            _chat.ShowQuietly();
            Notify("Öğretmenden mesaj", m.Text.Length > 80 ? m.Text[..80] + "…" : m.Text);
        });
        _conn.OnInput += e => { if (_remote) RemoteInput.Apply(e); };

        _conn.OnDisconnected += () =>
        {
            _files.AbortAll();
            // Öğretmen gidince öğrenci sessiz ya da kontrol altında kalmasın.
            _remote = false;
            LockState.Muted = false;
            _ui.BeginInvoke(() => { _remoteBanner.Hide(); AudioMute.Enforce(false); });
            _ui.BeginInvoke(() =>
            {
                if (_projectionWin.IsActive) _projectionWin.Stop();
                if (_projection.IsActive) { _projection.Stop(); ApplyOverlayOrder(); }
            }); // takılı kalmasın
        };

        // Ekranımı yansıt: kareyi ağ iş parçacığında çöz, UI'da göster.
        _conn.OnFrame += frame =>
        {
            try
            {
                var img = Image.FromStream(new MemoryStream(Convert.FromBase64String(frame.JpegBase64)));
                _ui.BeginInvoke(() =>
                {
                    if (_projection.IsActive) _projection.SetFrame(img);
                    else if (_projectionWin.IsActive) _projectionWin.SetFrame(img);
                    else img.Dispose();
                });
            }
            catch { }
        };
        _tray.BalloonTipClicked += (_, _) => OpenFolder(StudentFolders.Root);
        _tray.DoubleClick += (_, _) => OpenFolder(StudentFolders.Root);

        _desktopTimer.Tick += (_, _) => DesktopTick();
        _desktopTimer.Start();

        // Etkinlik kaydı: bu bilgisayarda, 30 gün (öğretmen konsoldan ister).
        ActivityLog.Cleanup();
        ActivityLog.Write("sistem", $"{Brand.Name} başladı (Windows kullanıcısı: {Environment.UserName})");
        _ = Task.Run(() => new ActivityTracker().RunAsync(_cts.Token));
        Microsoft.Win32.SystemEvents.SessionEnding += (_, e) =>
            ActivityLog.Write("sistem", e.Reason == Microsoft.Win32.SessionEndReasons.SystemShutdown ? "Bilgisayar kapatılıyor" : "Windows oturumu kapatılıyor");
        _conn.OnConnected += () => ActivityLog.Write("sistem", $"Öğretmen bilgisayarına bağlandı: {TeacherName(_conn.Current)}");

        _ = _conn.RunForeverAsync(_cts.Token);
        _ = UpdateTrayLoopAsync();
        _ = AutoScreenshotLoopAsync();
    }

    // Bağlıyken 10 saniyede bir küçük ekran görüntüsü gönder (konsoldaki ızgara için).
    private async Task AutoScreenshotLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            // Uzaktan kontrol sürerken küçük görüntü göndermeyiz: konsol aynı "son görüntü"yü
            // kullandığı için bulanık küçük kare net uzaktan kontrol görüntüsünün üstüne yazılıyordu.
            if (_conn.IsConnected && !_remote)
            {
                try
                {
                    var (jpeg, w, h) = ScreenCapture.CaptureJpeg(maxWidth: 480, quality: 40);
                    await _conn.SendScreenShotAsync(jpeg, w, h, _cts.Token);
                }
                catch { }
            }
            try { await Task.Delay(Math.Max(40, _captureMs), _cts.Token); } catch { break; }
        }
    }

    // Bağlantı durumunu tepsi ipucunda göster.
    private async Task UpdateTrayLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            try { ShowConnectionState(); } catch { }
            // Watchdog öldürülmüşse yeniden ayağa kaldır (karşılıklı izleme).
            Watchdog.EnsureWatchdogRunning();

            // Koruma: kilit sürüyorsa ya da izin alınmadıysa ekran kaybolduğunda geri getir
            // (Alt+F4 artık işe yaramıyor; küçültme, başka bir yolla gizleme vb. için ikinci önlem).
            // Hata olsa bile döngü durmasın.
            try { ApplyOverlayOrder(); } catch { }

            // Uzaktan güncelleme: program dosyası değiştiyse yeni sürümle yeniden başla
            // (izleyici bizi ~5 sn içinde yeni dosyadan açar).
            if (ExeReplaced()) { Application.Exit(); return; }
            UpdateApplier.CheckStuck();
            try { await Task.Delay(3000, _cts.Token); } catch { break; }
        }
    }

    private void HandleCommand(Command cmd)
    {
        // Klasör temizliği HEMEN (alma iş parçacığında) yapılır: "önce temizle, sonra gönder"de
        // arkasından gelen dosya parçaları da bu iş parçacığında yazılır; sıra korunur, yeni dosya silinmez.
        if (cmd.Action == CmdAction.CleanFolders)
        {
            var n = StudentFolders.Clear();
            _ui.BeginInvoke(() => Notify($"{Brand.Name} klasörü temizlendi",
                n > 0 ? $"Öğretmen {Brand.Name} klasörünü boşalttı ({n} öğe silindi)." : $"{Brand.Name} klasörü zaten boştu."));
            return;
        }

        if (cmd.Action == CmdAction.GetActivity)
        {
            _ = SendActivityAsync(cmd.Text);
            return;
        }

        // Her komutu UI iş parçacığında uygula.
        _ui.BeginInvoke(() =>
        {
            LogCommand(cmd);
            switch (cmd.Action)
            {
                case CmdAction.Lock:
                    LockState.IsLocked = true;
                    _lock.ShowLock();
                    ApplyOverlayOrder(); // yansıtma sürüyorsa kilit onun altında bekler
                    break;

                case CmdAction.Unlock:
                    LockState.IsLocked = false;
                    _lock.HideLock();
                    ApplyOverlayOrder();
                    break;

                case CmdAction.YellowCard:
                    // Yeni: text = süre (saniye); bitiş BU bilgisayarın saatine göre hesaplanır.
                    // Öğretmen ve öğrenci bilgisayarının saati farklıysa eski yöntem (bitiş saati)
                    // cezayı uzatıyordu (3 dk -> 5 dk gibi).
                    DateTime? until = null;
                    if (int.TryParse(cmd.Text, out var secs) && secs > 0 && secs <= 24 * 3600)
                        until = DateTime.UtcNow.AddSeconds(secs);
                    else if (DateTime.TryParse(cmd.UntilUtc, null,
                            System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal,
                            out var u))
                        until = u;
                    if (until is not null)
                    {
                        LockState.IsLocked = true;
                        _lock.ShowYellowCard(until.Value);
                        ApplyOverlayOrder();
                    }
                    break;

                case CmdAction.CollectFiles:
                    _ = SendOutgoingFilesAsync();
                    break;


                case CmdAction.SetCleanOnStart:
                    var on = cmd.Text == "1";
                    if (_settings.CleanOnStart != on) { _settings.CleanOnStart = on; _settings.Save(); }
                    break;

                case CmdAction.ProjectStart:
                    // text "window:G,Y" = bölüm, pencere olarak (G×Y piksel); boş = tam ekran.
                    if (TryParseWindow(cmd.Text, out var ww, out var wh))
                    {
                        if (_projection.IsActive) _projection.Stop();
                        _projectionWin.StartWindow(ww, wh);
                    }
                    else
                    {
                        if (_projectionWin.IsActive) _projectionWin.Stop();
                        _projection.Start();
                    }
                    ApplyOverlayOrder();
                    break;

                case CmdAction.ProjectStop:
                    _projection.Stop();
                    _projectionWin.Stop();
                    ApplyOverlayOrder(); // altta bekleyen kilit / giriş ekranı hemen geri gelsin
                    break;

                case CmdAction.MuteOn:
                    LockState.Muted = true;
                    AudioMute.Enforce(true);
                    break;

                case CmdAction.MuteOff:
                    LockState.Muted = false;
                    AudioMute.Open(); // sessizi kaldır, sesi orta seviyeye (%50) getir
                    break;

                case CmdAction.HelpDone:
                    _helpRequested = false;
                    _helpItem.Text = "Yardım istiyorum (el kaldır)";
                    break;

                case CmdAction.RemoteStart:
                    if (!_remote)
                    {
                        _remote = true;
                        _remoteBanner.Show();
                        _ = RemoteScreenLoopAsync();
                    }
                    break;

                case CmdAction.RemoteStop:
                    _remote = false;
                    _remoteBanner.Hide();
                    break;

                case CmdAction.ApplyUpdate:
                    UpdateApplier.ApplyReceived(cmd.Text);
                    break;

                case CmdAction.Message:
                    new MessageForm(cmd.Text ?? "").Show();
                    break;

                case CmdAction.OpenSite:
                    TryOpenSite(cmd.Text);
                    break;

                case CmdAction.Screenshot:
                    _ = SendScreenshotAsync();
                    break;

                case CmdAction.Shutdown:
                case CmdAction.Restart:
                    PowerAction(cmd.Action == CmdAction.Restart, cmd.Text);
                    break;

                case CmdAction.AccessGranted:
                    _granted = true;
                    LockState.WaitingLogin = false;
                    if (!_login.IsDisposed) _login.Hide();
                    ApplyOverlayOrder();
                    break;

                case CmdAction.AccessDenied:
                    _login.ShowDenied(cmd.Text);
                    break;

                case CmdAction.SetCaptureMs:
                    if (int.TryParse(cmd.Text, out var ms) && ms >= 40) _captureMs = ms;
                    break;

                case CmdAction.SetUnlockCode:
                    if (UnlockCodeRule.IsValid(cmd.Text) && !Watchdog.Disabled) RemovalCode.Save(cmd.Text!); // elle kaldırma da bu kodu sorar
                    // Geçersiz kod gelirse eskisi korunur; aynıysa diske yazmaya gerek yok.
                    if (UnlockCodeRule.IsValid(cmd.Text) && cmd.Text != _settings.UnlockCode)
                    {
                        _settings.UnlockCode = cmd.Text!;
                        _settings.Save();
                        _login.UnlockCode = cmd.Text!;
                    }
                    break;

                case CmdAction.Uninstall:
                    UninstallApplier.Apply();
                    break;
            }

            // Durumu (kilit / yansıtma / giriş) hemen öğretmene bildir: konsol komutun uygulandığını
            // doğrular, uygulanmadıysa yeniden gönderir.
            if (cmd.Action is CmdAction.Lock or CmdAction.Unlock or CmdAction.YellowCard
                or CmdAction.ProjectStart or CmdAction.ProjectStop or CmdAction.AccessGranted
                or CmdAction.MuteOn or CmdAction.MuteOff)
                ReportStateNow();
        });
    }

    // Kapat / yeniden başlat. text = gecikme (sn): 0 ya da boş = hemen; >0 ise Windows öğrenciye
    // "öğretmen kapatıyor, çalışmanızı kaydedin" uyarısı gösterir ve süre dolunca uygular.
    // --test modunda geliştiricinin bilgisayarı kapanmasın: yalnız mesaj gösterilir.
    private void PowerAction(bool restart, string? text)
    {
        var secs = int.TryParse(text, out var s) ? Math.Clamp(s, 0, 600) : 0;
        var what = restart ? "yeniden başlatılacak" : "kapatılacak";
        if (Watchdog.Disabled)
        {
            new MessageForm($"TEST: Bilgisayar {(secs > 0 ? $"{secs} sn sonra " : "")}{what} (test modunda uygulanmadı).").Show();
            return;
        }
        var msg = secs > 0
            ? $"Öğretmen bilgisayarları {(restart ? "yeniden başlatıyor" : "kapatıyor")}. Bilgisayar {secs / 60.0:0.#} dakika sonra {what}; çalışmanızı kaydedin."
            : "";
        // Windows 11 shutdown /c uyarısını yalnız köşede küçük bir bildirim olarak gösteriyor: kendi
        // penceremizle de göster ki öğrenci görsün.
        if (secs > 0) { try { new MessageForm(msg).Show(); } catch { } }

        var label = restart ? "Yeniden başlatma" : "Kapatma";
        _ = Task.Run(async () =>
        {
            // Önceden zamanlanmış kapatma varsa iptal et: yoksa yeni komut "zaten zamanlanmış" (1190) diye reddedilir.
            RunWait("shutdown", "/a");
            // Hemen kapatmada /f: kaydedilmemiş dosyası olan programlar kapatmayı durdurmasın
            // (öğretmen "kaydedilmemiş çalışmalar kaybolabilir" uyarısını onayladı). Gecikmelide /t>0 zaten zorlar.
            var args = $"{(restart ? "/r" : "/s")} /t {secs}" + (secs == 0 ? " /f" : $" /c \"{msg}\"");
            var code = RunWait("shutdown", args);
            if (code == 0)
            {
                UpdateStatus.Write($"{label} komutu alındı" + (secs > 0 ? $" ({secs / 60.0:0.#} dk sonra)" : ""));
                return;
            }
            // Öğrenci hesabının kapatma yetkisi yok (okul imajı) ya da başka bir engel: yönetici görevine bırak.
            UpdateStatus.Write($"{label}: Windows izin vermedi (kod {code}), yönetici görevine bırakılıyor (en geç 1 dk)");
            if (secs > 0) await Task.Delay(TimeSpan.FromSeconds(secs));
            try
            {
                Directory.CreateDirectory(MachinePaths.DataDir);
                File.WriteAllText(restart ? MachinePaths.RestartRequest : MachinePaths.PowerOffRequest, DateTime.Now.ToString("O"));
            }
            catch (Exception ex) { UpdateStatus.Write($"HATA: {label.ToLowerInvariant()} yapılamadı: {ex.Message}"); }
        });
    }

    // Komutu penceresiz çalıştırır, çıkış kodunu döner (-1: çalıştırılamadı / zaman aşımı).
    private static int RunWait(string file, string args)
    {
        try
        {
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = file, Arguments = args, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
            });
            if (p is null) return -1;
            _ = p.StandardOutput.ReadToEndAsync(); _ = p.StandardError.ReadToEndAsync();
            return p.WaitForExit(15_000) ? p.ExitCode : -1;
        }
        catch { return -1; }
    }

    private bool _codeWarned;

    // Tepsi ipucu ve menüdeki "Durum" satırı: bağlı olunan öğretmen ya da neden bağlanılamadığı.
    private void ShowConnectionState()
    {
        string tip, status;
        if (_conn.IsConnected)
        {
            var who = TeacherName(_conn.Current);
            tip = $"{Brand.Name} - bağlı: {who}";
            status = $"Durum: bağlı ({who})";
        }
        else if (_conn.Finder.OtherCodeCount > 0)
        {
            tip = $"{Brand.Name} - sınıf kodu farklı";
            status = "Durum: öğretmen bilgisayarı bulundu ama sınıf kodu farklı";
            if (!_codeWarned)
            {
                _codeWarned = true;
                Notify($"{Brand.Name}: sınıf kodu farklı",
                    "Ağda öğretmen bilgisayarı var ama sınıf kodu bu bilgisayarınkiyle aynı değil. " +
                    (_conn.Finder.HasClassCode
                        ? "Kürsü'yü öğretmenin sınıf koduyla yeniden kurun (Gelişmiş ayarlar)."
                        : "Bu bilgisayar kodsuz kurulmuş: Kürsü'yü öğretmenin sınıf koduyla yeniden kurun (Gelişmiş ayarlar)."));
            }
        }
        else
        {
            tip = $"{Brand.Name} - öğretmen bilgisayarı bulunamadı";
            status = "Durum: öğretmen bilgisayarı bulunamadı";
        }
        if (tip.Length > 120) tip = tip[..120];
        _tray.Text = tip;
        if (_tray.ContextMenuStrip?.Items.Count > 0) _tray.ContextMenuStrip.Items[0].Text = status;
    }

    private static string TeacherName(ServerAnnouncement? s) => s is null ? "?" : string.IsNullOrWhiteSpace(s.Name) ? s.Ip : s.Name!;

    // Öğretmen işlemlerini etkinlik kaydına yaz. Konsol kaybolan komutları yeniden gönderdiğinden yalnız
    // durumu gerçekten değiştirenler yazılır (ör. zaten kilitliyken gelen "kilitle" yazılmaz).
    private void LogCommand(Command cmd)
    {
        string? text = cmd.Action switch
        {
            CmdAction.Lock when !LockState.IsLocked => "Öğretmen bilgisayarı kilitledi",
            CmdAction.Unlock when LockState.IsLocked => "Öğretmen kilidi açtı",
            CmdAction.YellowCard when !LockState.IsLocked => $"Öğretmen sarı kart verdi ({(int.TryParse(cmd.Text, out var s) ? $"{s / 60} dk" : "süreli")})",
            CmdAction.Message => $"Öğretmen mesaj gönderdi: {Short(cmd.Text)}",
            CmdAction.OpenSite => $"Öğretmen site açtırdı: {Short(cmd.Text)}",
            CmdAction.CollectFiles => "Öğretmen dosyaları topladı",
            CmdAction.ProjectStart when !_projection.IsActive && !_projectionWin.IsActive => "Öğretmen ekranını yansıtmaya başladı",
            CmdAction.ProjectStop when _projection.IsActive || _projectionWin.IsActive => "Öğretmen ekran yansıtmayı bitirdi",
            CmdAction.MuteOn when !LockState.Muted => "Öğretmen sesi kapattı",
            CmdAction.MuteOff when LockState.Muted => "Öğretmen sesi açtı",
            CmdAction.RemoteStart when !_remote => "Öğretmen uzaktan kontrol başlattı",
            CmdAction.RemoteStop when _remote => "Öğretmen uzaktan kontrolü bitirdi",
            CmdAction.Shutdown => "Öğretmen bilgisayarı kapattı",
            CmdAction.Restart => "Öğretmen bilgisayarı yeniden başlattı",
            CmdAction.AccessGranted when !_granted => $"Giriş onaylandı: {_loginWho}",
            CmdAction.AccessDenied => $"Giriş reddedildi: {_loginWho}",
            _ => null,
        };
        if (text is not null) ActivityLog.Write(cmd.Action is CmdAction.AccessGranted or CmdAction.AccessDenied ? "giris" : "ogretmen", text);
    }

    private static string Short(string? s) { s = (s ?? "").Trim(); return s.Length > 120 ? s[..120] + "…" : s; }

    private string _loginWho = "";

    // Öğretmenin istediği günün kaydını gönder.
    private async Task SendActivityAsync(string? day)
    {
        try
        {
            var d = DateTime.TryParseExact(day, "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out var x) ? x : DateTime.Today;
            var file = ActivityLog.FileToSend(d);
            try { await _conn.SendFileAsync(file, _cts.Token, FilePurpose.Activity); }
            finally { try { File.Delete(file); } catch { } }
        }
        catch { }
    }

    private void ToggleHelp()
    {
        _helpRequested = !_helpRequested;
        _helpItem.Text = _helpRequested ? "Yardım isteğini geri al" : "Yardım istiyorum (el kaldır)";
        _ = _conn.SendHelpAsync(cancel: !_helpRequested, _cts.Token);
        if (_helpRequested) Notify("Yardım istendi", "Öğretmeniniz bilgilendirildi.");
    }

    // Uzaktan kontrol sırasında ekranı ~5 kare/sn, tam çözünürlükte (en çok 1920 px) gönder.
    // Değişmeyen kare gönderilmez (ağı yormasın) ama 2 sn'de bir yine gönderilir: konsol
    // açıldığında ya da bir kare kaybolduğunda görüntü takılı kalmasın.
    private async Task RemoteScreenLoopAsync()
    {
        byte[]? last = null;
        var lastSent = DateTime.MinValue;
        while (_remote && !_cts.IsCancellationRequested)
        {
            try
            {
                if (_conn.IsConnected)
                {
                    var (jpeg, w, h) = ScreenCapture.CaptureJpeg(maxWidth: 1920, quality: 75, drawCursor: true);
                    if (last is null || !jpeg.AsSpan().SequenceEqual(last) || DateTime.UtcNow - lastSent > TimeSpan.FromSeconds(2))
                    {
                        last = jpeg;
                        lastSent = DateTime.UtcNow;
                        await _conn.SendScreenShotAsync(jpeg, w, h, _cts.Token);
                    }
                }
            }
            catch { }
            try { await Task.Delay(200, _cts.Token); } catch { break; }
        }
    }

    private void ReportStateNow()
    {
        LockState.Projecting = _projection.IsActive || _projectionWin.IsActive;
        LockState.WaitingLogin = _conn.IsConnected && !_granted;
        _conn.SendStateNow();
    }

    // Tam ekran pencerelerin önceliği: yansıtma > kilit/sarı kart > giriş ekranı. Hepsi "en üstte"
    // olduğundan ve odağı geri almaya çalıştığından, yalnız en öndeki görünür; diğerleri durumlarını
    // koruyarak gizlenir ve sıra onlara gelince geri gelir.
    private void ApplyOverlayOrder()
    {
        if (_login.IsDisposed) _login = CreateLogin();
        var needLogin = NeedLogin;

        if (_projection.IsActive)
        {
            if (_lock.Visible) _lock.Hide();
            if (_login.Visible) _login.Hide();
            _projection.EnsureShown();
        }
        else if (_lock.IsActive)
        {
            if (_login.Visible) _login.Hide();
            _lock.EnsureShown();
        }
        else if (needLogin) _login.EnsureShown();
        // Bölüm penceresi tam ekranlardan biri yokken görünür kalsın (odak çalmadan).
        else if (_projectionWin.IsActive) _projectionWin.EnsureShown();
    }

    // Hızlı koruma (0,4 sn): o an öndeki tam ekran pencereyi öğrencinin baktığı sanal masaüstüne
    // taşı ve bu sürede masaüstü / pencere değiştirme tuşlarını engelle.
    private readonly System.Windows.Forms.Timer _desktopTimer = new() { Interval = 400 };
    private readonly ScreenCovers _covers = new();

    private Form? TopOverlay()
    {
        if (_projection.IsActive) return _projection;
        if (_lock.IsActive) return _lock;
        if (NeedLogin && !_login.IsDisposed && _login.Visible) return _login;
        return null;
    }

    private void DesktopTick()
    {
        try
        {
            LockState.WaitingLogin = _conn.IsConnected && !_granted;
            LockState.Projecting = _projection.IsActive || _projectionWin.IsActive;
            // Öğretmen bilgisayarı bulunamıyorsa giriş ekranı "Giriş yap"a döner (adla açılır).
            var now = DateTime.UtcNow;
            if (_conn.IsConnected || now < _switchingUntil) _lastConnectedUtc = now;
            if (!_login.IsDisposed) _login.Offline = !_granted && now - _lastConnectedUtc > OfflineAfter;
            // Ses kapalıysa ~1 sn'de bir yeniden kapat (öğrenci açmaya çalışsa da).
            if (LockState.Muted && ++_muteTick % 3 == 0) AudioMute.Enforce(true);
            var top = TopOverlay();
            _covers.Update(top); // ikinci (ve sonraki) monitörleri de kapat
            if (top is null) { DesktopGuard.KeyBlocker.Disable(); DesktopGuard.SnapBlocker.Disable(); return; }
            if (!Watchdog.Disabled || Environment.GetEnvironmentVariable("KURSU_TUS_ENGELI") == "1")
            {
                DesktopGuard.KeyBlocker.Enable(); // --test modunda geliştiricinin klavyesine dokunma
                DesktopGuard.SnapBlocker.Enable(); // yarım ekrana tutturma kapalı (ekran kapanınca geri açılır)
            }
            DesktopGuard.FullScreenPin.Apply(top); // küçültüldüyse / yarım ekrana alındıysa geri tam ekran
            DesktopGuard.KeepOnCurrentDesktop(top);
        }
        catch { }
    }

    private static bool TryParseWindow(string? text, out int w, out int h)
    {
        w = h = 0;
        if (text is null || !text.StartsWith("window:")) return false;
        var p = text[7..].Split(',');
        return p.Length == 2 && int.TryParse(p[0], out w) && int.TryParse(p[1], out h) && w > 0 && h > 0;
    }

    private static Icon? TryAppIcon()
    {
        try { return Icon.ExtractAssociatedIcon(Environment.ProcessPath!); } catch { return null; }
    }

    private LoginForm CreateLogin()
    {
        // Güncellemeden sonra öğretmene bağlanmadan da kaldırma kodu hazır olsun. Var olanı ezme: başka bir
        // Windows hesabının eski kodu olabilir; güncel kod öğretmene bağlanınca gelir.
        if (!Watchdog.Disabled && !RemovalCode.Exists()) RemovalCode.Save(_settings.UnlockCode);
        var f = new LoginForm(_settings.UnlockCode);
        f.OnRequestAccess += (name, cls) =>
        {
            _loginWho = cls is null ? name : $"{name} · {cls}";
            ActivityLog.Write("giris", $"İzin istendi: {_loginWho} (öğretmen: {TeacherName(_conn.Current)})");
            _ = _conn.SendAccessRequestAsync(name, cls, _cts.Token);
        };
        f.OnChooseServer += s =>
        {
            if (_conn.Current?.ServerId == s.ServerId) return;
            _switchingUntil = DateTime.UtcNow.AddSeconds(30);
            _conn.SwitchTo(s);
            f.SetServers(_conn.Finder.Current(), null, connectingTo: s);
        };
        f.SetServers(_conn?.Finder.Current() ?? new(), _conn?.Current);
        f.OnOfflineLogin += (name, cls) =>
        {
            if (_conn?.IsConnected == true) return; // tam o an bağlandıysa izin istenecek
            _granted = true;
            _offlineWho = (name, cls);
            _loginWho = cls is null ? name : $"{name} · {cls}";
            ActivityLog.Write("giris", $"Öğretmen bilgisayarı bulunamadı, adla giriş: {_loginWho}");
            f.Hide();
            ApplyOverlayOrder();
        };
        f.OnUnlocked += () => { _granted = true; f.Hide(); ActivityLog.Write("giris", "Kilit açma koduyla giriş yapıldı"); };
        return f;
    }

    // Açılıştaki program dosyası bilgisi; güncelleme dosyayı değiştirince farkı görürüz.
    private readonly (long len, DateTime time)? _exeAtStart = ExeStamp();

    private static (long, DateTime)? ExeStamp()
    {
        try { var f = new FileInfo(Environment.ProcessPath!); return (f.Length, f.LastWriteTimeUtc); } catch { return null; }
    }

    private bool ExeReplaced()
    {
        if (Watchdog.Disabled || _exeAtStart is null) return false; // --test: yeniden açacak izleyici yok
        if (File.Exists(UpdateApplier.LockPath)) return false;       // kopyalama sürüyor, bitmesini bekle
        var now = ExeStamp();
        return now is not null && now != _exeAtStart;
    }

    // Öğretmenden gelen dosya parçası: paylaşılan klasöre ya da (güncelleme ise) güncelleme klasörüne.
    private void OnFileChunk(FileChunk chunk)
    {
        string? done = null;
        try
        {
            if (chunk.Purpose == FilePurpose.Update)
            {
                if (chunk.Index == 0) UpdateStatus.Write("Güncelleme dosyası alınıyor…");
                done = _files.Add(chunk with { FileName = Path.GetFileName(MachinePaths.UpdateExe) }, MachinePaths.UpdateDir, overwrite: true);
                if (done is not null) UpdateStatus.Write($"Güncelleme dosyası alındı ({new FileInfo(done).Length / 1024 / 1024} MB)");
            }
            else
                done = _files.Add(chunk, StudentFolders.Incoming, overwrite: false);
        }
        catch (Exception ex)
        {
            if (chunk.Purpose == FilePurpose.Update) UpdateStatus.Write("HATA: güncelleme dosyası yazılamadı: " + ex.Message);
        }
        if (done is not null && chunk.Purpose != FilePurpose.Update)
        {
            ActivityLog.Write("ogretmen", $"Öğretmen dosya gönderdi: {Path.GetFileName(done)}");
            _ui.BeginInvoke(() => Notify("Öğretmenden dosya geldi", Path.GetFileName(done)));
        }
    }

    // Bilgisayar açıldıktan sonraki İLK başlayışta Kürsü klasörünü boşalt (ayar açıksa). Aynı açılışta
    // uygulama yeniden başlarsa (güncelleme, çökme, izleyici) silmez. --test modunda geliştiricinin
    // masaüstüne dokunmaz.
    private void CleanFoldersOnBoot()
    {
        try
        {
            if (!_settings.CleanOnStart || Watchdog.Disabled) return;
            var logon = LogonTimeUtc();
            if ((logon - _settings.LastCleanLogonUtc).Duration() < TimeSpan.FromMinutes(1)) return; // bu oturumda yapıldı
            StudentFolders.Clear();
            _settings.LastCleanLogonUtc = logon;
            _settings.Save();
        }
        catch { }
    }

    // Bu Windows oturumunun açılış zamanı (UTC). "Hızlı başlatma" açıkken bilgisayarın açılış sayacı
    // kapatıp açmada sıfırlanmaz, ama kapatma her zaman oturumu kapatır; bu yüzden oturum zamanı.
    private static DateTime LogonTimeUtc()
    {
        try
        {
            if (WTSQuerySessionInformation(IntPtr.Zero, -1, 24 /* WTSSessionInfo */, out var buf, out _))
            {
                try
                {
                    var info = System.Runtime.InteropServices.Marshal.PtrToStructure<WTSINFO>(buf);
                    if (info.LogonTime > 0) return DateTime.FromFileTimeUtc(info.LogonTime);
                }
                finally { WTSFreeMemory(buf); }
            }
        }
        catch { }
        return DateTime.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64); // yedek: açılış zamanı
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private struct WTSINFO
    {
        public int State, SessionId, IncomingBytes, OutgoingBytes, IncomingFrames, OutgoingFrames, IncomingCompressedBytes, OutgoingCompressedBytes;
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 32)] public string WinStationName;
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 17)] public string Domain;
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 21)] public string UserName;
        public long ConnectTime, DisconnectTime, LastInputTime, LogonTime, CurrentTime;
    }

    [System.Runtime.InteropServices.DllImport("wtsapi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern bool WTSQuerySessionInformation(IntPtr server, int sessionId, int infoClass, out IntPtr buffer, out int bytes);
    [System.Runtime.InteropServices.DllImport("wtsapi32.dll")]
    private static extern void WTSFreeMemory(IntPtr memory);

    // "Öğretmene Gönder" klasöründeki dosyaları öğretmene gönder.
    private async Task SendOutgoingFilesAsync()
    {
        if (Interlocked.Exchange(ref _collecting, 1) == 1) return;
        try
        {
            StudentFolders.Ensure();
            var files = StudentFolders.FilesToSend();
            var sent = 0;
            foreach (var f in files)
            {
                try { if (await _conn.SendFileAsync(f, _cts.Token)) sent++; } catch { }
            }
            if (sent > 0) Notify("Dosyalar öğretmene gönderildi", $"{sent} dosya gönderildi.");
        }
        finally { Interlocked.Exchange(ref _collecting, 0); }
    }

    private void Notify(string title, string text)
    {
        try { _tray.ShowBalloonTip(5000, title, text, ToolTipIcon.Info); } catch { }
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

    private async Task SendScreenshotAsync()
    {
        try
        {
            var (jpeg, w, h) = ScreenCapture.CaptureJpeg();
            await _conn.SendScreenShotAsync(jpeg, w, h, _cts.Token);
        }
        catch { /* görüntü alınamazsa yut */ }
    }

    private static void TryOpenSite(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) url = "https://" + url;
        try { RunShell("cmd", $"/c start \"\" \"{url}\""); } catch { }
    }

    private static void RunShell(string file, string args)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = file,
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true
            });
        }
        catch { }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            DesktopGuard.SnapBlocker.Disable(); // kapanırken tutturmayı geri aç
            _cts.Cancel();
            _tray.Visible = false;
            _tray.Dispose();
        }
        base.Dispose(disposing);
    }
}
