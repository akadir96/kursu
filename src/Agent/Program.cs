using System.Windows.Forms;
using ClassroomControl.Agent;

// Öğrenci ajanı: tepsi uygulaması olarak çalışır (görünür simge, şeffaflık ilkesi).
// Sunucuyu bulur, bağlanır, komutları uygular. İnternet/sunucu yokken çalışmaya
// devam eder ve bağlantıyı yeniden dener.

// "--watchdog" ile başlatılırsa sadece izleyici görevini yapar (arayüz açmaz).
if (args.Contains("--watchdog"))
{
    Watchdog.RunWatchdogLoop();
    return;
}

// "--test": başlangıca ekleme ve watchdog YOK (geliştiricinin kendi PC'sinde güvenli deneme).
bool testMode = args.Contains("--test");
Watchdog.Disabled = testMode;

// Windows açılışında otomatik başlama + beklenmedik kapanınca yeniden açılma.
if (!testMode)
    AutoStart.Enable();

// Tek örnek: zaten bir ajan çalışıyorsa bu kopya çıksın.
if (!Watchdog.StartAsMain())
    return;

ApplicationConfiguration.Initialize();
Application.Run(new TrayApp());
