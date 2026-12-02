using Microsoft.Win32;

namespace ClassroomControl.Agent;

// Ajanı Windows açılışında otomatik başlatır.
// - Kurulum programı (KursuKurulum.exe) yönetici olarak TÜM kullanıcılar için HKLM\...\Run'a yazar;
//   böylece okulun öğrenci hesaplarının hepsinde açılır.
// - Kurulum yoksa (ör. elle kopyalandıysa) ajan kendini yalnız o kullanıcı için HKCU'ya yazar;
//   bunun için yönetici yetkisi gerekmez.
// İkisi birden yazılmaz (aksi hâlde açılışta iki kez başlatılırdı).
public static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ValueName = "KursuOgrenci";

    public static void Enable()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return;

            if (IsMachineWide())
            {
                // Kurulum zaten herkes için ayarladı; kullanıcıya özel kopya gereksiz.
                using var cu = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
                cu?.DeleteValue(ValueName, throwOnMissingValue: false);
                return;
            }

            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(RunKey);
            key.SetValue(ValueName, $"\"{exe}\"");
        }
        catch { /* yazılamazsa sessizce geç */ }
    }

    public static void Disable()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            key?.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        catch { }
        // Herkes için olan kaydı yalnız yönetici silebilir; öğrenci hesabında sessizce başarısız olur.
        // (Uzaktan kaldırmada program klasörü silindiği için kayıt boşa düşer, bir şey açılmaz.)
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(RunKey, writable: true);
            key?.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        catch { }
    }

    private static bool IsMachineWide()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is not null;
        }
        catch { return false; }
    }
}
