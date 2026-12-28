using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Win32;
using ClassroomControl.Shared;

namespace ClassroomControl.App;

// Kurulum / kaldırma işleri. YÖNETİCİ olarak, ekransız çalışır (SetupForm "runas" ile başlatır).
// Her adım %TEMP%\KursuKurulum.log dosyasına yazılır.
//
// Kurulum ne yapar?
//  1. Çalışan eski sürümü kapatır (öğrenci: önce izleyiciyi durdurur).
//  2. Bu exe'yi C:\Program Files\Kursu\<Ogrenci|Ogretmen>\Kursu<Rol>.exe olarak kopyalar.
//     Klasör salt okunurdur: öğrenciler exe'yi değiştiremez.
//  3. Güvenlik duvarı: gelen bağlantıya yalnız YEREL AĞDAN izin verir
//     (öğrenci: UDP 47000 keşif; öğretmen: TCP 47001).
//  4. Tüm kullanıcılar için Windows açılışında başlatır (HKLM Run) — öğrenci ve öğretmen.
//  5. Başlat menüsü kısayolu (öğretmen için masaüstüne de).
//  6. "Uygulamalar ve özellikler" listesine kaldırma kaydı.
public static class Setup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string RemovalTaskName = @"Kursu\Kaldirma Denetimi";

    public static string LogPath => Path.Combine(Path.GetTempPath(), "KursuKurulum.log");

    // ------------------------------------------------------------------
    // Kurulum
    // ------------------------------------------------------------------
    // update=true: uzaktan güncellemenin son adımı (yeni exe zaten yerinde). Çalışan uygulamalar
    // kapatılmaz; dosyanın değiştiğini görüp kendileri yeni sürümle yeniden başlarlar.
    public static int Install(Role role, bool update = false, string? codeFile = null, string? passwordFile = null)
    {
        try
        {
            Log($"=== {(update ? "Güncelleme ayarları" : "Kurulum")} başladı: {role.DisplayName} {AppVersion.Text} ({DateTime.Now})");
            var source = Environment.ProcessPath ?? throw new InvalidOperationException("exe yolu yok");

            // Bir bilgisayar ya öğrenci ya öğretmen: diğer rol kuruluysa kurma (komut satırından da).
            if (!update && role.BlockedReason is { } why)
            {
                Log("Kurulum engellendi: " + why);
                return 3;
            }

            // Öğretmen uygulaması şifreyle kurulur (komut satırından doğrudan kurulumda da).
            // Uzaktan güncelleme (--update) zaten kurulu olanı yeniler, şifre istemez.
            var password = TeacherPassword.ReadAndDelete(passwordFile);
            if (!update && role == Role.Teacher && !TeacherPassword.Check(password))
            {
                Log("Kurulum engellendi: öğretmen şifresi yanlış ya da verilmedi");
                return 4;
            }

            Directory.CreateDirectory(role.InstallDir);
            if (!update) StopRunning(role, keepPid: 0);
            DeleteOldCopies(role);

            CopyWithRetry(source, role.InstalledExe);
            Log($"Kopyalandı: {role.InstalledExe}");

            // Kurulum dosyası Drive/e-posta/indirme ile geldiyse Windows ona "internetten geldi"
            // işareti koyar ve kopya da bu işareti taşır. Açılışta Windows böyle bir dosyayı
            // sessizce engelleyebiliyor; işareti kaldır.
            if (Native.DeleteFile(role.InstalledExe + ":Zone.Identifier")) Log("İnternet işareti (Zone.Identifier) kaldırıldı");

            AddFirewallRule(role);

            // Sınıf kodu (isteğe bağlı, "Gelişmiş ayarlar"). Boşsa mevcut kod korunur.
            // Öğrenci: yalnız açık anahtar yazılır; öğretmen: kod. Dosya program klasöründe (salt okunur).
            if (codeFile is not null)
            {
                string code = "";
                try { code = ClassPairing.Normalize(File.ReadAllText(codeFile)); } catch { }
                TryDelete(codeFile);
                if (code.Length > 0)
                {
                    if (role == Role.Student) ClassPairing.SaveStudent(role.InstallDir, code);
                    else ClassPairing.SaveTeacher(role.InstallDir, code);
                    Log("Sınıf kodu ayarlandı");
                }
            }

            if (role.StartWithWindows)
            {
                using (var run = Registry.LocalMachine.CreateSubKey(RunKey, writable: true))
                    run.SetValue(role.RunValue, $"\"{role.InstalledExe}\"");
                // Daha önce Görev Yöneticisi › Başlangıç'ta "Devre dışı" bırakıldıysa yeniden etkinleştir.
                using (var approved = Registry.LocalMachine.OpenSubKey(StartupApprovedKey, writable: true))
                    approved?.DeleteValue(role.RunValue, throwOnMissingValue: false);
                Log($"Açılışta başlama: tüm kullanıcılar (HKLM Run, {role.RunValue})");
                InstallLogonTask(role);
            }

            if (role == Role.Student) InstallRemovalTask(role, update);

            CreateShortcuts(role);
            WriteUninstallEntry(role);
            Log("=== Kurulum tamamlandı");
            return 0;
        }
        catch (Exception ex)
        {
            Log("HATA: " + ex);
            return 1;
        }
    }

    // ------------------------------------------------------------------
    // Uzaktan güncelleme (SYSTEM görevi çalıştırır; öğretmen "Güncelleme"den gönderdi)
    // ------------------------------------------------------------------
    public static int ApplyUpdate(Role role)
    {
        var secure = Path.Combine(Path.GetTempPath(), "kursu-guncelleme.exe"); // SYSTEM'in kendi Temp'i
        var lockFile = Path.Combine(role.InstallDir, "updating.lock");
        string? backup = null;
        try
        {
            Log($"=== Uzaktan güncelleme başladı: {role.DisplayName} ({DateTime.Now})");
            if (!File.Exists(MachinePaths.UpdateExe))
            {
                // Eski (1.4.6 ve önceki) bakım betiği güncellemeden hemen sonra bu adımı bir kez daha
                // çalıştırabiliyor (bkz. InstallRemovalTask). Az önce kurulduysa "HATA" yazma.
                var last = UpdateStatus.Current();
                if (last is not null && last.StartsWith("Kuruldu")) { Log("Güncelleme zaten kuruldu; tekrar çağrı yok sayıldı"); return 0; }
                Fail("güncelleme dosyası yok"); return 1;
            }
            UpdateStatus.Write("Yönetici görevi güncellemeyi aldı, denetleniyor…");

            // 1) Öğrencilerin yazabildiği klasörden güvenli yere kopyala, denetimi KOPYADA yap
            //    (denetimden sonra dosya değiştirilemesin).
            File.Copy(MachinePaths.UpdateExe, secure, overwrite: true);
            var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(secure);
            if (File.Exists(MachinePaths.UpdateSig))
            {
                // İmza geldiyse doğrula (eski konsollarla uyum). Geçersizse reddet.
                if (!UpdateCrypto.Verify(File.ReadAllBytes(secure), File.ReadAllBytes(MachinePaths.UpdateSig), EmbeddedKey.PublicPem))
                { Fail("imza geçersiz, güncelleme reddedildi"); return 1; }
                Log("İmza doğru");
            }
            // 1.3.3+: imza zorunlu değil (kullanıcı kararı); dosya bir Kürsü kurulum dosyası olmalı.
            if (info.ProductName != Brand.FullName || !Version.TryParse(info.FileVersion, out _))
            { Fail($"Kürsü kurulum dosyası değil (ürün: '{info.ProductName}')"); return 1; }
            Log($"Güncelleme sürümü {info.FileVersion}");
            UpdateStatus.Write($"Kuruluyor: {info.FileVersion}…");

            // 2) İzleyici bu sırada uygulamayı yeniden açmasın.
            File.WriteAllText(lockFile, DateTime.UtcNow.ToString("o"));

            // 3) Çalışan exe'nin adı değiştirilebilir (silinemez); yenisini yerine koy.
            backup = role.InstalledExe + $".old-{DateTime.UtcNow.Ticks}";
            File.Move(role.InstalledExe, backup);
            File.Copy(secure, role.InstalledExe, overwrite: true);
            Native.DeleteFile(role.InstalledExe + ":Zone.Identifier");
            Log("Yeni sürüm yerine kondu");

            // 4) Kurulum ayarlarını YENİ sürümün koduyla tazele (yeni sürüm yeni adım getirebilir).
            var code = RunTool(role.InstalledExe, $"--do-install {role.Id} --update");
            if (code != 0) throw new InvalidOperationException($"Yeni sürümün kurulum adımı başarısız ({code})");

            Log("=== Uzaktan güncelleme tamamlandı");
            UpdateStatus.Write($"Kuruldu: {info.FileVersion}, uygulama yeniden başlıyor…");
            return 0;
        }
        catch (Exception ex)
        {
            Log("HATA: " + ex);
            UpdateStatus.Write("HATA (kurulum): " + ex.Message);
            // Geri al: eski sürüm yerine dönsün.
            if (backup is not null && File.Exists(backup))
                try { File.Copy(backup, role.InstalledExe, overwrite: true); Log("Eski sürüm geri kondu"); } catch { }
            return 1;
        }
        finally
        {
            TryDelete(lockFile); // çalışan uygulamalar dosya değiştiği için yeni sürümle yeniden başlar
            TryDelete(secure);
            TryDelete(MachinePaths.UpdateExe);
            TryDelete(MachinePaths.UpdateSig);
        }

        static void Fail(string why) { Log("HATA: " + why); UpdateStatus.Write("HATA: " + why); }
    }

    // Güncellemeden kalan eski exe'ler (çalışırken silinemedilerse sonraki seferde).
    private static void DeleteOldCopies(Role role)
    {
        try { foreach (var f in Directory.GetFiles(role.InstallDir, Path.GetFileName(role.InstalledExe) + ".old-*")) TryDelete(f); } catch { }
    }

    // ------------------------------------------------------------------
    // Kaldırma
    // ------------------------------------------------------------------
    public static int Uninstall(Role role, int keepPid, string? passwordFile = null)
    {
        try
        {
            Log($"=== Kaldırma başladı: {role.DisplayName} ({DateTime.Now})");
            // Öğrenci uygulaması elle yalnız kilit açma koduyla kaldırılır (komut satırından da).
            // Öğretmen konsolundan istenen kaldırmayı bakım görevi SYSTEM hesabıyla yapar; o şifre istemez.
            var password = TeacherPassword.ReadAndDelete(passwordFile);
            if (role == Role.Student && !IsSystem() && !TeacherPassword.CheckRemoval(password))
            {
                Log("Kaldırma engellendi: kilit açma kodu yanlış ya da verilmedi");
                return 4;
            }
            StopRunning(role, keepPid);

            if (role.StartWithWindows)
            {
                using (var run = Registry.LocalMachine.OpenSubKey(RunKey, writable: true))
                    run?.DeleteValue(role.RunValue, throwOnMissingValue: false);
                using (var cu = Registry.CurrentUser.OpenSubKey(RunKey, writable: true))
                    cu?.DeleteValue(role.RunValue, throwOnMissingValue: false);
                RunTool("schtasks.exe", $"/delete /tn \"{role.LogonTaskName}\" /f");
                Log("Açılışta başlama kaldırıldı");
            }

            Netsh($"advfirewall firewall delete rule name=\"{role.FirewallRule}\"");
            foreach (var lnk in ShortcutPaths(role)) TryDelete(lnk);
            Registry.LocalMachine.DeleteSubKeyTree(role.UninstallKey, throwOnMissingSubKey: false);
            Log("Kısayollar ve kaldırma kaydı silindi");

            if (role == Role.Student)
            {
                try { Directory.Delete(MachinePaths.DataDir, recursive: true); } catch { }
                // En sonda: kaldırma bu görevin içinden çalışıyor olabilir.
                RunTool("schtasks.exe", $"/delete /tn \"{RemovalTaskName}\" /f");
            }

            RemoveFiles(role);
            Log("=== Kaldırma tamamlandı");
            return 0;
        }
        catch (Exception ex)
        {
            Log("HATA: " + ex);
            return 1;
        }
    }

    // ------------------------------------------------------------------
    // Yardımcılar
    // ------------------------------------------------------------------

    private static bool IsSystem()
    {
        using var id = System.Security.Principal.WindowsIdentity.GetCurrent();
        return id.IsSystem;
    }

    // Çalışan kopyaları kapat. Öğrencide izleyici (watchdog) ana uygulamayı yeniden açar;
    // bu yüzden önce kaldırma kilidini koyup izleyicinin kendiliğinden çıkmasını sağlarız.
    private static void StopRunning(Role role, int keepPid)
    {
        var lockFile = Path.Combine(role.InstallDir, "uninstalling.lock");
        if (role == Role.Student && Directory.Exists(role.InstallDir))
            try { File.WriteAllText(lockFile, DateTime.UtcNow.ToString("o")); } catch { }

        for (var pass = 0; pass < 4; pass++)
        {
            // Kendimizi (kaldırma kurulu exe'den başlatıldıysa aynı adı taşırız) ve ekranı gösteren süreci koru.
            var procs = Process.GetProcessesByName(role.ProcessName)
                .Where(p => p.Id != keepPid && p.Id != Environment.ProcessId).ToList();
            if (procs.Count == 0) break;
            foreach (var p in procs)
            {
                try { p.Kill(); p.WaitForExit(3000); Log($"Kapatıldı: {role.ProcessName} (PID {p.Id})"); } catch { }
            }
            Thread.Sleep(800);
        }
        TryDelete(lockFile);
    }

    private static void CopyWithRetry(string from, string to)
    {
        if (string.Equals(Path.GetFullPath(from), Path.GetFullPath(to), StringComparison.OrdinalIgnoreCase)) return;
        for (var i = 0; ; i++)
        {
            try { File.Copy(from, to, overwrite: true); return; }
            catch (IOException) when (i < 10) { Thread.Sleep(500); }
        }
    }

    private static void AddFirewallRule(Role role)
    {
        Netsh($"advfirewall firewall delete rule name=\"{role.FirewallRule}\"");
        var code = Netsh($"advfirewall firewall add rule name=\"{role.FirewallRule}\" dir=in action=allow " +
                         $"program=\"{role.InstalledExe}\" protocol={role.Protocol} localport={role.Port} " +
                         "remoteip=localsubnet profile=any enable=yes");
        if (code != 0) throw new InvalidOperationException($"Güvenlik duvarı kuralı eklenemedi (netsh çıkış kodu {code}).");
        Log($"Güvenlik duvarı: {role.Protocol} {role.Port} yalnız yerel ağdan");
    }

    private static int Netsh(string args) => RunTool("netsh.exe", args);

    private static bool TaskExists() => RunTool("schtasks.exe", $"/query /tn \"{RemovalTaskName}\"") == 0;

    private static int RunTool(string exe, string args)
    {
        var psi = new ProcessStartInfo(exe, args)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        using var p = Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit();
        Log($"{Path.GetFileNameWithoutExtension(exe)} {args} -> {p.ExitCode} {output.Trim()}");
        return p.ExitCode;
    }

    // Uzaktan kaldırma ("Hepsinden kaldır") için: öğrenci hesabı Program Files'ı silemez.
    //  - C:\ProgramData\Kursu: öğrenci hesapları buraya "kaldir.istek" bırakabilir.
    //  - Yönetici (SYSTEM) görevi her dakika ve açılışta bakar; istek varsa kaldırmayı yapar.
    //  - Denetim betiği program klasöründedir (salt okunur), öğrenciler değiştiremez.
    // update=true: bu kod zaten o görevin içinden çalışıyor; görevi yeniden kaydetme (çalışan örneği
    // kesebilir), betiği de yalnızca içeriği değiştiyse yaz.
    // Kapatma isteği: dosyayı sil; yalnız son 3 dakikada bırakıldıysa uygula. Böylece istek bırakılıp
    // bilgisayar başka yoldan kapandıysa, açılışta (görevin açılış tetikleyicisi) yeniden kapatmaz.
    private static string PowerScript(string requestFile, string mode) =>
        "powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" +
        $"$f='{requestFile}'; $t=(Get-Item -LiteralPath $f).LastWriteTime; " +
        "Remove-Item -LiteralPath $f -Force; " +
        $"if ($t -gt (Get-Date).AddMinutes(-3)) {{ shutdown.exe {mode} /f /t 0 }}\"";

    private static void InstallRemovalTask(Role role, bool update = false)
    {
        Directory.CreateDirectory(MachinePaths.DataDir);
        TryDelete(MachinePaths.RemovalRequest); // yeniden kurulumda eski istek kalmasın
        TryDelete(MachinePaths.UpdateRequest);
        TryDelete(MachinePaths.PowerOffRequest); // eski kapatma isteği kurulumdan sonra bilgisayarı kapatmasın
        TryDelete(MachinePaths.RestartRequest);
        // Users (S-1-5-32-545): bu klasörde dosya oluşturabilsin (yalnız veri klasörü; exe yok).
        RunTool("icacls.exe", $"\"{MachinePaths.DataDir}\" /grant *S-1-5-32-545:(OI)(CI)M");

        var script = Path.Combine(role.InstallDir, "kaldirma-denetimi.cmd");
        // DİKKAT: Uzaktan güncellemede bu betik, ÇALIŞIRKEN (--do-update içinden) yeni sürümle yeniden
        // yazılır. cmd.exe betiği satır satır okur ve kaldığı BAYT KONUMUNDAN devam eder; yeni dosyada o
        // konum başka bir satırın ortasına düşüyordu: güncelleme bölümü ikinci kez çalışıyor, "HATA:
        // güncelleme dosyası yok" yazıp başarılı güncellemeyi başarısız gösteriyordu. Bu yüzden:
        //  - ikinci satır 4 KB boşluk: eski betiğin kaldığı konum (eski betikler 4 KB'tan kısa) bu boşluğa
        //    düşer, cmd yalnız boşluk okur ve yeni betiği baştan sona güvenle sürdürür (blokların hepsi
        //    "if exist" ile korunur, istek dosyası zaten silinmiştir);
        //  - her blok "exit /b 0" ile biter: güncellemeden sonra betiğin devamı hiç okunmaz.
        var pad = new string(' ', 4096);
        var scriptText = $"""
            @echo off
            {pad}
            rem Kursu bakim gorevi: ogretmen konsolundan gelen kaldirma / guncelleme istegini uygular.
            if exist "{MachinePaths.RemovalRequest}" (
                del /f /q "{MachinePaths.RemovalRequest}" >nul 2>&1
                "{role.InstalledExe}" --do-uninstall {role.Id}
                exit /b 0
            )
            if exist "{MachinePaths.PowerOffRequest}" (
                {PowerScript(MachinePaths.PowerOffRequest, "/s")}
                exit /b 0
            )
            if exist "{MachinePaths.RestartRequest}" (
                {PowerScript(MachinePaths.RestartRequest, "/r")}
                exit /b 0
            )
            if exist "{MachinePaths.UpdateRequest}" (
                del /f /q "{MachinePaths.UpdateRequest}" >nul 2>&1
                "{role.InstalledExe}" --do-update {role.Id}
                exit /b 0
            )
            """;
        if (!File.Exists(script) || File.ReadAllText(script) != scriptText) File.WriteAllText(script, scriptText);
        if (update && TaskExists()) { Log("Bakım görevi zaten var (güncelleme)"); return; }

        // Görev XML'i: pilde de çalışsın, gizli olsun, aynı anda bir kez çalışsın.
        var xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>{Brand.FullName}: öğretmen konsolundan istenen kaldırmayı yapar.</Description></RegistrationInfo>
              <Triggers>
                <BootTrigger><Enabled>true</Enabled></BootTrigger>
                <TimeTrigger>
                  <StartBoundary>2020-01-01T00:00:00</StartBoundary>
                  <Enabled>true</Enabled>
                  <Repetition><Interval>PT1M</Interval><StopAtDurationEnd>false</StopAtDurationEnd></Repetition>
                </TimeTrigger>
              </Triggers>
              <Principals><Principal id="Author"><UserId>S-1-5-18</UserId><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <StartWhenAvailable>true</StartWhenAvailable>
                <Hidden>true</Hidden>
                <ExecutionTimeLimit>PT10M</ExecutionTimeLimit>
                <Enabled>true</Enabled>
              </Settings>
              <Actions Context="Author">
                <Exec><Command>%SystemRoot%\System32\cmd.exe</Command><Arguments>/c "{script}"</Arguments></Exec>
              </Actions>
            </Task>
            """;
        var xmlPath = Path.Combine(Path.GetTempPath(), "kursu-gorev.xml");
        File.WriteAllText(xmlPath, xml, System.Text.Encoding.Unicode);
        var code = RunTool("schtasks.exe", $"/create /tn \"{RemovalTaskName}\" /xml \"{xmlPath}\" /f");
        TryDelete(xmlPath);
        if (code != 0) throw new InvalidOperationException($"Kaldırma görevi oluşturulamadı (schtasks çıkış kodu {code}).");
        Log("Uzaktan kaldırma görevi eklendi (her dakika denetler)");
    }

    // Oturum açılınca uygulamayı HEMEN başlatan görev (tüm kullanıcılar, kendi oturumlarında, normal öncelik).
    // Windows "Run" kaydındaki programları masaüstü geldikten sonra bekletip düşük öncelikle açar; görev
    // oturum açılır açılmaz çalışır. Uygulama tek örnek çalıştığından Run kaydı (yedek) ikinci kopya açmaz.
    // Başarısız olursa kurulum durmaz (Run kaydı yine çalışır).
    internal static string LogonTaskXml(Role role, string principal) => $"""
        <?xml version="1.0" encoding="UTF-16"?>
        <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <RegistrationInfo><Description>{Brand.FullName}: oturum açılınca uygulamayı başlatır.</Description></RegistrationInfo>
          <Triggers><LogonTrigger><Enabled>true</Enabled></LogonTrigger></Triggers>
          <Principals><Principal id="Author">{principal}<RunLevel>LeastPrivilege</RunLevel></Principal></Principals>
          <Settings>
            <MultipleInstancesPolicy>Parallel</MultipleInstancesPolicy>
            <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
            <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
            <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
            <Priority>4</Priority>
            <Hidden>true</Hidden>
            <Enabled>true</Enabled>
          </Settings>
          <Actions Context="Author">
            <Exec><Command>"{role.InstalledExe}"</Command><WorkingDirectory>{role.InstallDir}</WorkingDirectory></Exec>
          </Actions>
        </Task>
        """;

    private static void InstallLogonTask(Role role)
    {
        try
        {
            var xmlPath = Path.Combine(Path.GetTempPath(), "kursu-oturum-gorevi.xml");
            // S-1-5-32-545 = Users: her kullanıcı kendi oturumunda, yönetici yetkisi olmadan.
            File.WriteAllText(xmlPath, LogonTaskXml(role, "<GroupId>S-1-5-32-545</GroupId>"), System.Text.Encoding.Unicode);
            var code = RunTool("schtasks.exe", $"/create /tn \"{role.LogonTaskName}\" /xml \"{xmlPath}\" /f");
            TryDelete(xmlPath);
            Log(code == 0 ? "Oturum açılışı görevi eklendi (hızlı başlama)" : $"Oturum açılışı görevi eklenemedi ({code}); Run kaydı kullanılacak");
        }
        catch (Exception ex) { Log("Oturum açılışı görevi eklenemedi: " + ex.Message); }
    }

    private static IEnumerable<string> ShortcutPaths(Role role)
    {
        var name = role.DisplayName + ".lnk";
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), name);
        if (role.DesktopShortcut)
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), name);
    }

    private static void CreateShortcuts(Role role)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null) { Log("Kısayol oluşturulamadı: WScript.Shell yok"); return; }
        dynamic shell = Activator.CreateInstance(shellType)!;
        foreach (var path in ShortcutPaths(role))
        {
            try
            {
                dynamic lnk = shell.CreateShortcut(path);
                lnk.TargetPath = role.InstalledExe;
                lnk.WorkingDirectory = role.InstallDir;
                lnk.IconLocation = role.InstalledExe + ",0";
                lnk.Description = role.DisplayName;
                lnk.Save();
                Log($"Kısayol: {path}");
            }
            catch (Exception ex) { Log($"Kısayol oluşturulamadı ({path}): {ex.Message}"); }
        }
    }

    private static void WriteUninstallEntry(Role role)
    {
        using var key = Registry.LocalMachine.CreateSubKey(role.UninstallKey, writable: true);
        key.SetValue("DisplayName", role.DisplayName);
        key.SetValue("DisplayVersion", typeof(Setup).Assembly.GetName().Version?.ToString(3) ?? "1.0.0");
        key.SetValue("Publisher", Brand.FullName);
        key.SetValue("DisplayIcon", role.InstalledExe + ",0");
        key.SetValue("InstallLocation", role.InstallDir);
        key.SetValue("UninstallString", $"\"{role.InstalledExe}\" --uninstall");
        // Öğrencide "Uygulamalar" / "Program ekle kaldır" listesindeki Kaldır düğmesi kapalı.
        // Öğretmen KursuKurulum.exe'den (kilit açma koduyla) ya da konsoldan kaldırır.
        if (role == Role.Student) key.SetValue("NoRemove", 1, RegistryValueKind.DWord);
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        key.SetValue("EstimatedSize", (int)(new FileInfo(role.InstalledExe).Length / 1024), RegistryValueKind.DWord);
        Log("Kaldırma kaydı yazıldı (Uygulamalar ve özellikler)");
    }

    // Program klasörünü sil. Kaldırma, kurulu exe'nin kendisinden başlatıldıysa dosya o an
    // kullanımdadır; bu durumda küçük bir betik, dosya serbest kalınca siler.
    private static void RemoveFiles(Role role)
    {
        try
        {
            Directory.Delete(role.InstallDir, recursive: true);
            TryDeleteEmptyDir(Role.InstallRoot);
            Log("Program klasörü silindi");
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (!Directory.Exists(role.InstallDir)) return;
        }

        var script = Path.Combine(Path.GetTempPath(), $"kursu-sil-{role.Id}.cmd");
        File.WriteAllText(script, $"""
            @echo off
            set /a n=0
            :tekrar
            rd /s /q "{role.InstallDir}" >nul 2>&1
            if not exist "{role.InstallDir}" goto bitti
            set /a n+=1
            if %n% geq 120 goto bitti
            ping -n 2 127.0.0.1 >nul
            goto tekrar
            :bitti
            rd "{Role.InstallRoot}" >nul 2>&1
            del "%~f0" >nul 2>&1
            """);
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"{script}\"") { UseShellExecute = false, CreateNoWindow = true });
        Log("Program klasörü, kullanımdaki dosya kapanınca silinecek");
    }

    private static void TryDeleteEmptyDir(string dir)
    {
        try { if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); } catch { }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private static void Log(string line)
    {
        try { File.AppendAllText(LogPath, line + Environment.NewLine); } catch { }
    }

    // ------------------------------------------------------------------
    // Ekrandan çağrılır: aynı exe'yi yönetici olarak (UAC) başlatıp bekler.
    // ------------------------------------------------------------------
    public enum Outcome { Ok, Failed, Cancelled }

    private static class Native
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        public static extern bool DeleteFile(string path);
    }

    public static Task<Outcome> RunElevatedAsync(string args) => Task.Run(() =>
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, args)
            {
                UseShellExecute = true,
                Verb = "runas",
            })!;
            p.WaitForExit();
            return p.ExitCode == 0 ? Outcome.Ok : Outcome.Failed;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) // kullanıcı UAC'de "Hayır" dedi
        {
            return Outcome.Cancelled;
        }
        catch
        {
            return Outcome.Failed;
        }
    });
}
