using System.Diagnostics;
using ClassroomControl.Shared;

namespace ClassroomControl.Agent;

// Uzaktan güncelleme (öğrenci tarafı).
//
// Öğretmen yeni KursuKurulum.exe'yi parça parça gönderir (C:\ProgramData\Kursu\guncelleme\),
// ardından ApplyUpdate komutuyla imzasını yollar. İki durum var:
//  1) KURULU (Program Files, salt okunur): öğrenci hesabı programı değiştiremez. İmzayı yanına yazıp
//     "guncelle.istek" bırakırız; kurulumun eklediği yönetici görevi (en geç 1 dk) imzayı KENDİSİ
//     doğrular, dosyayı değiştirir. Biz dosyanın değiştiğini görünce yeniden başlarız (TrayApp).
//  2) Kurulumsuz (geliştirme / elle kopyalanmış, klasör yazılabilir): imzayı burada doğrulayıp
//     dosyayı kendimiz değiştiririz.
// İmza geçmezse hiçbir şey yapılmaz.
public static class UpdateApplier
{
    // Bu dosya varken izleyici ana uygulamayı yeniden başlatmaz ve TrayApp yeniden başlamayı bekler.
    public static string LockPath =>
        Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, "updating.lock");

    // 1.3.3'ten itibaren imza İSTEĞE BAĞLIDIR (kullanıcı kararı). İmza gelirse doğrulanır; gelmezse
    // yalnız dosyanın Kürsü kurulum dosyası olduğu denetlenir.
    public static void ApplyReceived(string? signatureBase64)
    {
        try
        {
            if (!File.Exists(MachinePaths.UpdateExe)) { UpdateStatus.Write("HATA: güncelleme dosyası tam gelmedi (bağlantı koptu mu?)"); return; }
            var sig = string.IsNullOrWhiteSpace(signatureBase64) ? null : Convert.FromBase64String(signatureBase64);

            if (!CanWriteInstallDir())
            {
                if (sig is not null) File.WriteAllBytes(MachinePaths.UpdateSig, sig);
                else try { File.Delete(MachinePaths.UpdateSig); } catch { } // eski imza kalmasın
                File.WriteAllText(MachinePaths.UpdateRequest, DateTime.UtcNow.ToString("o"));
                _requestedUtc = DateTime.UtcNow;
                _stuckReported = false;

                // Bakım görevinin betiği güncellemeyi biliyor mu? (Çok eski kurulumlarda yalnız kaldırma vardı.)
                var script = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, "kaldirma-denetimi.cmd");
                if (!File.Exists(script) || !File.ReadAllText(script).Contains("--do-update"))
                    UpdateStatus.Write("HATA: bu bilgisayardaki kurulum uzaktan güncellemeyi desteklemiyor; Kürsü'yü bir kez elle yeniden kurun");
                else
                    UpdateStatus.Write("Kurulum için yönetici görevi bekleniyor (en çok 1-2 dk)…");
                return;
            }

            var bytes = File.ReadAllBytes(MachinePaths.UpdateExe);
            if (sig is not null ? !UpdateCrypto.Verify(bytes, sig, EmbeddedKey.PublicPem) : !IsKursuInstaller(MachinePaths.UpdateExe))
            { UpdateStatus.Write("HATA: gelen dosya doğrulanamadı"); return; }
            UpdateStatus.Write("Kuruluyor (kurulumsuz çalışma)…");
            ReplaceSelf(bytes);
        }
        catch (Exception ex) { UpdateStatus.Write("HATA: " + ex.Message); /* uygulama eski sürümle sürer */ }
    }

    private static DateTime? _requestedUtc;
    private static bool _stuckReported;

    // İstek bırakıldı ama yönetici görevi 3 dakikadır almadıysa görev çalışmıyor demektir: öğretmene bildir.
    public static void CheckStuck()
    {
        if (_requestedUtc is null || _stuckReported) return;
        if (!File.Exists(MachinePaths.UpdateRequest)) { _requestedUtc = null; return; } // görev aldı
        if (DateTime.UtcNow - _requestedUtc.Value < TimeSpan.FromMinutes(3)) return;
        _stuckReported = true;
        UpdateStatus.Write("HATA: yönetici görevi çalışmıyor (Görev Zamanlayıcı › Kursu › Kaldirma Denetimi); Kürsü'yü bir kez elle yeniden kurun");
    }

    // Eski protokol (tek mesajda exe; yalnız küçük dosyalar için). Yeni öğretmen konsolu kullanmaz.
    public static void Apply(UpdatePackage pkg)
    {
        try
        {
            var bytes = Convert.FromBase64String(pkg.ExeBase64);
            var sig = Convert.FromBase64String(pkg.SignatureBase64);
            if (!UpdateCrypto.Verify(bytes, sig, EmbeddedKey.PublicPem)) return;
            if (CanWriteInstallDir()) ReplaceSelf(bytes);
        }
        catch { }
    }

    // Kurulumsuz durumda: yeni exe'yi yana yaz, küçük betik ana süreç kapanınca değiştirip başlatır.
    private static void ReplaceSelf(byte[] exeBytes)
    {
        var exePath = Environment.ProcessPath!;
        var dir = Path.GetDirectoryName(exePath)!;
        var newExe = Path.Combine(dir, "agent.new.exe");
        var cmdPath = Path.Combine(dir, "apply-update.cmd");

        try
        {
            File.WriteAllBytes(newExe, exeBytes);
            File.WriteAllText(LockPath, DateTime.UtcNow.ToString("o"));
            var pid = Environment.ProcessId;
            File.WriteAllText(cmdPath, $"""
                @echo off
                :wait
                tasklist /FI "PID eq {pid}" | find "{pid}" >nul
                if not errorlevel 1 (
                    timeout /t 1 /nobreak >nul
                    goto wait
                )
                move /y "{newExe}" "{exePath}" >nul
                del "{LockPath}" >nul 2>&1
                start "" "{exePath}"
                del "%~f0" >nul 2>&1
                """);
            Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"{cmdPath}\"") { UseShellExecute = false, CreateNoWindow = true });
        }
        catch
        {
            try { File.Delete(newExe); File.Delete(LockPath); } catch { }
            return;
        }
        System.Windows.Forms.Application.Exit();
    }

    public static bool IsKursuInstaller(string path)
    {
        try
        {
            var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(path);
            return info.ProductName == Brand.FullName && Version.TryParse(info.FileVersion, out _);
        }
        catch { return false; }
    }

    private static bool CanWriteInstallDir()
    {
        try
        {
            var probe = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, $".yazma-testi-{Guid.NewGuid():N}");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return true;
        }
        catch { return false; }
    }
}
