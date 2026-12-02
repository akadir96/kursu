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

    // İstek ve öneriler için iletişim adresi — YER TUTUCU (example.com hiçbir kişiye ait olamaz).
    // Gerçek adres belli olunca yalnız bu satırı değiştirin; Ayarlar > Hakkında buradan okur.
    public const string ContactEmail = "oneri@example.com";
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
