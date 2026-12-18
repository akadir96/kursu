using System.Diagnostics;
using System.Threading;

namespace ClassroomControl.Agent;

// Ajanı "beklenmedik kapanınca tekrar açılsın" mantığıyla ayakta tutar.
// Yönetici yetkisi gerekmez. İki parça birbirini izler:
//  - Ana ajan çalışırken MainMutex'i tutar.
//  - Watchdog (aynı exe'nin "--watchdog" hali) ana ajanı izler; ölürse yeniden başlatır.
//  - Ana ajan da watchdog'u izler; ölürse yeniden başlatır.
// Böylece biri kapatılsa bile diğeri onu geri getirir.
public static class Watchdog
{
    private const string MainMutexName = @"Global\KursuOgrenciMain";
    private const string WatchdogMutexName = @"Global\KursuOgrenciWatchdog";

    // Ana ajan modunda tutulan mutex (bırakılırsa ana ajan ölmüş demektir).
    private static Mutex? _mainHeld;

    // "--test" modunda true: watchdog hiç başlatılmaz (ana PC'de güvenli deneme).
    public static bool Disabled { get; set; }

    // Ana ajan başlarken çağrılır: kimliğini ilan eder ve watchdog'u ayağa kaldırır.
    // Dönüş: bu ilk (tek) örnek mi? false ise başka bir ajan zaten çalışıyor.
    public static bool StartAsMain()
    {
        bool createdNew = false;
        try { _mainHeld = new Mutex(initiallyOwned: true, MainMutexName, out createdNew); } catch { }
        // Watchdog hemen değil, birkaç saniye sonra başlar (TrayApp döngüsü çağırır): açılışta aynı exe'nin
        // ikinci kopyası aynı anda açılıp bilgisayarı yavaşlatmasın, giriş ekranı önce gelsin.
        return createdNew;
    }

    private static readonly DateTime StartedUtc = DateTime.UtcNow;
    private static readonly TimeSpan WatchdogDelay = TimeSpan.FromSeconds(20);

    // Watchdog çalışmıyorsa başlat (açılıştan 20 sn sonra; sonra her çağrıda denetlenir).
    public static void EnsureWatchdogRunning()
    {
        if (Disabled || DateTime.UtcNow - StartedUtc < WatchdogDelay || IsRunning(WatchdogMutexName)) return;
        LaunchSelf("--watchdog");
    }

    // Watchdog modunun ana döngüsü: ana ajan ölürse yeniden başlatır.
    public static void RunWatchdogLoop()
    {
        using var own = new Mutex(initiallyOwned: true, WatchdogMutexName, out var createdNew);
        if (!createdNew) return; // zaten bir watchdog var

        while (true)
        {
            // Kaldırma sürüyorsa watchdog da kapansın.
            if (File.Exists(UninstallApplier.UninstallLockPath)) return;

            // Güncelleme sürüyorsa yeniden başlatma (betik işini bitirsin).
            var updating = File.Exists(UpdateApplier.LockPath);
            if (!updating && !IsRunning(MainMutexName))
            {
                LaunchSelf(null); // ana ajanı yeniden başlat
                Thread.Sleep(3000); // açılması için bekle
            }
            Thread.Sleep(2000);
        }
    }

    private static bool IsRunning(string mutexName)
    {
        try
        {
            using var m = Mutex.OpenExisting(mutexName);
            return true; // açılabildiyse o parça çalışıyor
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            return false; // yok -> çalışmıyor
        }
        catch
        {
            return true; // emin değilsek yeniden başlatma riskine girme
        }
    }

    private static void LaunchSelf(string? args)
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return;
            Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = args ?? "",
                UseShellExecute = false,
                CreateNoWindow = true
            });
        }
        catch { }
    }
}
