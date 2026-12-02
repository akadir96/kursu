using System.Text.Json;

namespace ClassroomControl.Agent;

// Ajanın yerel ayarları (kilit açma kodu vb.). Kod öğretmen konsolundan
// merkezi olarak değiştirilir (SetUnlockCode) ve burada saklanır.
public sealed class AgentSettings
{
    public string UnlockCode { get; set; } = "0000"; // varsayılan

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
