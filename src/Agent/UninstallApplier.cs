using System.Diagnostics;

namespace ClassroomControl.Agent;

// "Hepsinden kaldır" komutu gelince ajan kendini temizler:
// otomatik başlamayı kaldırır, watchdog'u durdurur, kurulum klasörünü ve
// yerel verilerini siler, sonra çıkar. Yönetici yetkisi gerekmez; uygulama
// yalnızca kendi dosyalarına dokunur.
public static class UninstallApplier
{
    // Watchdog bu dosyayı görünce döngüsünden çıkar (yeniden başlatmayı bırakır).
    public static string UninstallLockPath =>
        Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, "uninstalling.lock");

    public static void Apply()
    {
        // 0) KursuKurulum ile Program Files'a kurulduysa öğrenci hesabı klasörü silemez.
        //    Kurulumun eklediği yönetici görevine "kaldır" isteği bırak; görev en geç
        //    1 dakika içinde uygulamayı tamamen kaldırır (süreçleri de o kapatır).
        if (!CanWriteInstallDir())
        {
            try { File.WriteAllText(Shared.MachinePaths.RemovalRequest, DateTime.UtcNow.ToString("o")); } catch { }
            return;
        }

        // 1) Otomatik başlamayı kaldır (kayıt defteri, in-process).
        AutoStart.Disable();

        // 2) Watchdog'u durdurmak için kilidi koy.
        try { File.WriteAllText(UninstallLockPath, DateTime.UtcNow.ToString("o")); } catch { }

        var exePath = Environment.ProcessPath!;
        var installDir = Path.GetDirectoryName(exePath)!;
        var dataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kursu");

        // 3) Temizlik betiğini %TEMP% altına yaz (klasörün içinden silme sorununu önler).
        var cmdPath = Path.Combine(Path.GetTempPath(), "sk-uninstall.cmd");
        var pid = Environment.ProcessId;
        var script = $"""
        @echo off
        rem Ana sürecin kapanmasını bekle
        :wait
        tasklist /FI "PID eq {pid}" | find "{pid}" >nul
        if not errorlevel 1 (
            timeout /t 1 /nobreak >nul
            goto wait
        )
        rem Watchdog'un da kapanması için biraz bekle
        timeout /t 3 /nobreak >nul
        rem Kurulum klasörünü ve yerel verileri sil
        rd /s /q "{installDir}" >nul 2>&1
        rd /s /q "{dataDir}" >nul 2>&1
        del "%~f0" >nul 2>&1
        """;
        try { File.WriteAllText(cmdPath, script); } catch { }

        // 4) Betiği başlat ve çık.
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"{cmdPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true
            });
        }
        catch { }

        System.Windows.Forms.Application.Exit();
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
