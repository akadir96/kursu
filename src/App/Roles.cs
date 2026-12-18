namespace ClassroomControl.App;

// Kurulabilen iki rol ve kurulumda kullandıkları adlar.
public sealed record Role(
    string Id,              // komut satırında: ogrenci / ogretmen
    string DisplayName,     // "Uygulamalar" listesinde ve kısayolda görünen ad
    string ExeName,         // kurulan exe adı — exe açılınca bu adla rolünü anlar
    string DirName,         // Program Files\Kursu\<DirName>
    string FirewallRule,    // güvenlik duvarı kuralının adı
    string Protocol,        // gelen bağlantı: öğrenci UDP keşif, öğretmen TCP komut
    int Port,
    bool StartWithWindows,  // tüm kullanıcılar için açılışta başlat
    bool DesktopShortcut)
{
    public static readonly Role Student = new(
        "ogrenci", Shared.Brand.FullName + " – Öğrenci", "KursuOgrenci.exe", "Ogrenci",
        "Kursu Ogrenci (kesif UDP 47000)", "UDP", Shared.Net.DiscoveryPort,
        StartWithWindows: true, DesktopShortcut: false);

    public static readonly Role Teacher = new(
        "ogretmen", Shared.Brand.FullName + " – Öğretmen", "KursuOgretmen.exe", "Ogretmen",
        "Kursu Ogretmen (TCP 47001)", "TCP", Shared.Net.ControlPort,
        StartWithWindows: true, DesktopShortcut: true);

    public static readonly Role[] All = { Student, Teacher };

    public static Role? FromId(string? id) => All.FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase));

    public static Role? FromExeName(string? fileName) =>
        All.FirstOrDefault(r => string.Equals(r.ExeName, fileName, StringComparison.OrdinalIgnoreCase));

    public static string InstallRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Kursu");

    public string InstallDir => Path.Combine(InstallRoot, DirName);
    public string InstalledExe => Path.Combine(InstallDir, ExeName);
    public string UninstallKey => @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\" + Path.GetFileNameWithoutExtension(ExeName);
    public string ProcessName => Path.GetFileNameWithoutExtension(ExeName);
    // Açılışta başlama kaydının adı (HKLM\...\Run). Öğrencide Agent/AutoStart.cs ile aynı: "KursuOgrenci".
    public string RunValue => ProcessName;
    // Oturum açılınca HEMEN başlatan görev (Run kaydını Windows ~10 sn geciktirir). Run kaydı yedek olarak kalır.
    public string LogonTaskName => @"Kursu\Oturum Acilisi " + DirName;
    public bool IsInstalled => File.Exists(InstalledExe);

    // Diğer rol. Bir bilgisayarda yalnız biri kurulu olabilir: öğrenci bilgisayarına öğretmen
    // konsolu (ya da tersi) kurulup sınıf karışmasın.
    public Role Other => this == Student ? Teacher : Student;
    public string ShortName => this == Student ? "öğrenci" : "öğretmen";

    // Kurulum engelleniyorsa açıklaması, değilse null.
    public string? BlockedReason => Other.IsInstalled
        ? $"Bu bilgisayarda {Other.ShortName} uygulaması kurulu, {ShortName} uygulaması kurulamaz. " +
          $"Bir bilgisayar ya öğrenci ya öğretmen bilgisayarı olabilir."
        : null;
}
