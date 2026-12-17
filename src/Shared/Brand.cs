namespace ClassroomControl.Shared;

// Uygulamanın adı — tek yerde. Ekranlar, kurulum, kısayollar ve "Uygulamalar" listesi buradan okur.
public static class Brand
{
    public const string Name = "Kürsü";                                  // kısa ad (logo yanı, tepsi)
    public const string Tagline = "Sınıf Yönetim Sistemi";
    public const string FullName = Name + " " + Tagline;                 // "Kürsü Sınıf Yönetim Sistemi"

    // Geliştiren (Ayarlar > Hakkında ve README buradan / buna göre yazar).
    public const string Author = "Abdulkadir Yavuz";
    public const string AuthorTitle = "Bilgisayar Öğretmeni";
    public const string AboutText =
        Name + ", " + AuthorTitle + " " + Author + " tarafından, kendi sınıfının ihtiyaçlarından yola çıkılarak " +
        "C# dilinde hazırlanmıştır.\n\n" +
        "Amacı, her okulun ücretsiz ve reklamsız kullanabileceği, öğrenci gizliliğine saygılı bir sınıf yönetim " +
        "sistemi sunmaktır. Hiçbir veri internete gönderilmez; her şey okulun kendi ağında kalır.\n\n" +
        "Kürsü açık kaynaklıdır: kodunu inceleyebilir, geliştirebilir, başka okullarla paylaşabilirsiniz. " +
        "Öğretmenden öğretmenlere — iyi dersler!";
    public const string Copyright = "© 2026 " + Author + " · GPL-3.0 lisansı";

    // İstek ve öneriler için Kürsü'nün iletişim adresi (tek yerde; Ayarlar > Hakkında buradan okur).
    public const string ContactEmail = "kursu.sinif@gmail.com";
}

// Kurulum ile uygulamanın paylaştığı makine çapı yollar.
public static class MachinePaths
{
    // C:\ProgramData\Kursu — kurulum oluşturur; öğrenci hesapları buraya dosya bırakabilir.
    public static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Kursu");

    // Öğretmen "Hepsinden kaldır" deyince öğrenci uygulaması bu dosyayı bırakır; kurulumun eklediği
    // yönetici görevi (her dakika) dosyayı görünce programı kaldırır. Öğrenci hesabı Program Files'ı
    // kendisi silemediği için bu yol gerekiyor.
    public static string RemovalRequest => Path.Combine(DataDir, "kaldir.istek");

    // Uzaktan güncelleme: öğretmenden gelen yeni KursuKurulum.exe + imzası buraya yazılır,
    // istek dosyası bırakılır; aynı yönetici görevi imzayı doğrulayıp kurar.
    public static string UpdateDir => Path.Combine(DataDir, "guncelleme");
    public static string UpdateExe => Path.Combine(UpdateDir, "KursuKurulum.exe");
    public static string UpdateSig => UpdateExe + ".sig";
    public static string UpdateRequest => Path.Combine(DataDir, "guncelle.istek");

    // Kapat / yeniden başlat yedeği: okul imajlarında öğrenci hesabının kapatma yetkisi kaldırılmış
    // olabilir (shutdown.exe "erişim engellendi" verir). O zaman öğrenci uygulaması bu dosyalardan
    // birini bırakır; aynı yönetici görevi (en geç 1 dk içinde) zorla kapatır / yeniden başlatır.
    // Dosyanın İÇERİĞİ okunmaz (komut enjeksiyonu yok); yalnız var olup olmadığına bakılır.
    public static string PowerOffRequest => Path.Combine(DataDir, "kapat.istek");
    public static string RestartRequest => Path.Combine(DataDir, "yeniden-baslat.istek");

    // Güncellemenin hangi adımda olduğu (öğrenci uygulaması ve yönetici görevi yazar; öğretmene
    // bildirilir) ve adım adım kaydı. Öğrenci bilgisayarında kolay bulunsun diye burada.
    public static string UpdateStatusFile => Path.Combine(DataDir, "guncelleme-durum.txt");
    public static string UpdateLog => Path.Combine(DataDir, "guncelleme.log");
}

// Uzaktan güncellemenin durumu. Hata olsa da güncellemeyi durdurmaz (yalnız bilgi).
public static class UpdateStatus
{
    public static void Write(string status)
    {
        try
        {
            Directory.CreateDirectory(MachinePaths.DataDir);
            File.WriteAllText(MachinePaths.UpdateStatusFile, status);
            var log = MachinePaths.UpdateLog;
            if (File.Exists(log) && new FileInfo(log).Length > 256 * 1024) File.Delete(log); // büyümesin
            File.AppendAllText(log, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {status}{Environment.NewLine}");
        }
        catch { }
    }

    // Son 30 dakikadaki durum (daha eskisi bildirilmez).
    public static string? Current()
    {
        try
        {
            var f = new FileInfo(MachinePaths.UpdateStatusFile);
            if (!f.Exists || DateTime.UtcNow - f.LastWriteTimeUtc > TimeSpan.FromMinutes(30)) return null;
            var s = File.ReadAllText(f.FullName).Trim();
            return s.Length == 0 ? null : s.Length > 300 ? s[..300] : s;
        }
        catch { return null; }
    }
}

// Çalışan uygulamanın sürümü (tek exe'de KursuKurulum'un sürümü; geliştirirken Agent/Server'ınki).
public static class AppVersion
{
    public static Version Current =>
        System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(1, 0, 0);

    public static string Text => Current.ToString(3);

    public static bool IsNewer(string? candidate, string? than)
        => Version.TryParse(candidate, out var a) && (!Version.TryParse(than, out var b) || a > b);
}
