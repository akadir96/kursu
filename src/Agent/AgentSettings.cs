using System.Text.Json;

namespace ClassroomControl.Agent;

// Ajanın yerel ayarları (kilit açma kodu vb.). Kod öğretmen konsolundan
// merkezi olarak değiştirilir (SetUnlockCode) ve burada saklanır.
public sealed class AgentSettings
{
    public string UnlockCode { get; set; } = "0000"; // varsayılan
    // Bilgisayar açılınca masaüstündeki Kürsü klasörünü boşalt (öğretmen Ayarlar'dan değiştirir).
    public bool CleanOnStart { get; set; } = true;
    // En son hangi Windows oturumunda (oturum açılış zamanı, UTC) temizlendi: aynı oturumda uygulama
    // yeniden başlarsa (güncelleme, çökme) ders ortasında dosyalar silinmesin.
    public DateTime LastCleanLogonUtc { get; set; }

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Kursu", "settings.json");

    public static AgentSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AgentSettings>(File.ReadAllText(FilePath)) ?? new AgentSettings();
        }
        catch { }
        return new AgentSettings();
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
