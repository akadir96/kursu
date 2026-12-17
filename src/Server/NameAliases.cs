using System.Collections.Concurrent;

namespace ClassroomControl.Server;

// Öğretmenin konsolda verdiği takma adlar. YALNIZ bu bilgisayarda görünür ve saklanır
// (server-settings.json); öğrenci bilgisayarına hiçbir şey gönderilmez.
//  - Bilgisayar adı: ajan kimliğine (AgentId) göre. Ör. "DESKTOP-4F2K9" → "Sıra 3".
//  - Öğrenci adı: öğrencinin giriş ekranına yazdığı ada göre (büyük/küçük harf fark etmez).
//    Ör. "ali" → "Ali Yılmaz". Aynı ad başka bilgisayarda yazılsa da takma ad görünür.
public static class NameAliases
{
    private static readonly ConcurrentDictionary<string, string> Pcs = new();
    private static readonly ConcurrentDictionary<string, string> Students = new(StringComparer.CurrentCultureIgnoreCase);

    public static event Action? Changed;

    public static void Load(IDictionary<string, string>? pcs, IDictionary<string, string>? students)
    {
        Pcs.Clear(); Students.Clear();
        if (pcs is not null) foreach (var (k, v) in pcs) if (!string.IsNullOrWhiteSpace(v)) Pcs[k] = v.Trim();
        if (students is not null) foreach (var (k, v) in students) if (!string.IsNullOrWhiteSpace(v)) Students[Key(k)] = v.Trim();
    }

    public static Dictionary<string, string> PcSnapshot() => new(Pcs);
    public static Dictionary<string, string> StudentSnapshot() => new(Students);

    public static string? Pc(string agentId) => Pcs.TryGetValue(agentId, out var v) ? v : null;

    // Takma ad varsa o, yoksa yazılan ad.
    public static string StudentDisplay(string typed)
    {
        if (string.IsNullOrWhiteSpace(typed)) return typed ?? "";
        return Students.TryGetValue(Key(typed), out var v) ? v : typed;
    }

    public static bool HasStudentAlias(string typed) => !string.IsNullOrWhiteSpace(typed) && Students.ContainsKey(Key(typed));

    // Boş ya da asıl adla aynıysa takma ad kaldırılır.
    public static void SetPc(string agentId, string? alias, string realName)
    {
        alias = alias?.Trim();
        if (string.IsNullOrEmpty(alias) || alias == realName) Pcs.TryRemove(agentId, out _);
        else Pcs[agentId] = alias;
        Changed?.Invoke();
    }

    public static void SetStudent(string typed, string? alias)
    {
        if (string.IsNullOrWhiteSpace(typed)) return;
        alias = alias?.Trim();
        if (string.IsNullOrEmpty(alias) || alias == typed.Trim()) Students.TryRemove(Key(typed), out _);
        else Students[Key(typed)] = alias;
        Changed?.Invoke();
    }

    private static string Key(string typed) => typed.Trim();
}
