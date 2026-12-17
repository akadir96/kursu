using System.Collections.Concurrent;

namespace ClassroomControl.Server;

// Bağlı ajanların listesi. Konsol arayüzü bu listeyi gösterir.
public sealed class AgentRegistry
{
    private readonly ConcurrentDictionary<string, AgentInfo> _agents = new();

    public void Upsert(AgentInfo info) => _agents[info.AgentId] = info;

    public void MarkOffline(string agentId)
    {
        if (_agents.TryGetValue(agentId, out var a))
            a.Online = false;
    }

    public void SetScreenshot(string agentId, byte[] jpeg)
    {
        if (_agents.TryGetValue(agentId, out var a))
        {
            a.LastJpeg = jpeg;
            a.LastShotUtc = DateTime.UtcNow;
        }
    }

    public IReadOnlyCollection<AgentInfo> All => _agents.Values.ToList();

    public int OnlineCount => _agents.Values.Count(a => a.Online);
}

public sealed class AgentInfo
{
    public required string AgentId { get; init; }

    // Görünen adlar: öğretmenin verdiği takma ad varsa o (NameAliases, yalnız bu konsolda), yoksa asıl ad.
    private string _pc = "";
    public required string PcName { get => NameAliases.Pc(AgentId) ?? _pc; set => _pc = value ?? ""; }
    public string RealPcName => _pc;
    private string _student = "";
    public string StudentName { get => NameAliases.StudentDisplay(_student); set => _student = value ?? ""; }
    public string RealStudentName => _student;
    public string ClassName { get; set; } = ""; // öğrencinin giriş ekranında seçtiği sınıf (1.4.7+)
    public string ForegroundApp { get; set; } = "";
    public string AppVersion { get; set; } = "";
    public bool WaitingLogin { get; set; } // giriş ekranı açık (öğretmen izni bekliyor)
    public bool Projecting { get; set; }   // öğretmen ekranı gösteriliyor (1.3.4+ ajanlar bildirir)
    public string? UpdateStatus { get; set; } // son bildirilen güncelleme durumu (1.4.4+)
    public bool Muted { get; set; }        // ses kapalı (1.4+ ajanlar bildirir)
    public DateTime LastStateUtc { get; set; } // son durum bildirimi (kalp atışı) zamanı
    public bool Locked { get; set; }
    public bool Online { get; set; } = true;
    public DateTime LastSeenUtc { get; set; } = DateTime.UtcNow;
    public byte[]? LastJpeg { get; set; }
    public DateTime LastShotUtc { get; set; }
}
