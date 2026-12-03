using System.Text.Json;

namespace ClassroomControl.Server;

// Öğretmen konsolunun kalıcı ayarları. Kilit açma kodu ve ekran görüntüsü sıklığı
// her bağlanan ajana gönderilir (çevrimdışı olanlar bağlanınca güncellenir).
public sealed class ServerSettings
{
    public const string DefaultUnlockCode = "0000";
    public const int DefaultCaptureMs = 10_000;

    public string UnlockCode { get; set; } = DefaultUnlockCode;
    public int CaptureMs { get; set; } = DefaultCaptureMs;
    public int TotalPcs { get; set; }          // 0 = girilmedi
    public string ClassName { get; set; } = ""; // ör. "Bilişim Lab 1"
    public bool HideOffline { get; set; }        // ızgarada çevrimdışı bilgisayarları gizle
    public bool CleanOnStart { get; set; } = true; // öğrenci bilgisayarı açılınca Kürsü klasörünü boşalt
    public int ProjectQuality { get; set; } = 1; // ekran yansıtma: 0 standart, 1 yüksek, 2 çok yüksek
    // Görülen bilgisayarların ağ kartı adresleri (toplu açma için; konsol kapalıyken de hatırlanır).
    public Dictionary<string, KnownPc> KnownPcs { get; set; } = new();

    public sealed class KnownPc
    {
        public string Name { get; set; } = "";
        public string[] Macs { get; set; } = Array.Empty<string>();
        public DateTime LastSeenUtc { get; set; }
    }

    // (en büyük genişlik, JPEG kalitesi) — ProjectQuality'ye göre.
    public (int maxWidth, long quality) ProjectPreset => ProjectQuality switch
    {
        0 => (1280, 60),
        2 => (3840, 90), // ekranın kendi çözünürlüğü (4K'ya kadar)
        _ => (1920, 78),
    };
    // Sınıf kodu. null: kurulumda girilen (program klasöründeki sinif.json) kullanılır; "": kod yok.
    public string? ClassCode { get; set; }

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Kursu", "server-settings.json");

    public static ServerSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<ServerSettings>(File.ReadAllText(FilePath)) ?? new ServerSettings();
        }
        catch { }
        return new ServerSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch { }
    }
}
