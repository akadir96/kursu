using System.Net.Sockets;
using System.Text.Json;
using ClassroomControl.Shared;

namespace ClassroomControl.Agent;

// Öğrenci tarafı: öğretmenlerin UDP duyurularını SÜREKLİ dinler ve o an ağda olan öğretmen
// bilgisayarlarının listesini tutar. Sabit IP gerekmez; IP değişse bile bir sonraki duyuruda yeni
// adres öğrenilir. Sınıf kodu varsa yalnız etiketi aynı olan öğretmenler listeye girer.
// Giriş ekranı bu listeyi gösterir; öğrenci hangi öğretmene bağlanacağını seçebilir (1.4.7+).
public sealed class ServerFinder
{
    // Son duyurudan bu kadar süre geçen öğretmen listeden düşer (duyuru 3 sn'de bir).
    private static readonly TimeSpan Stale = TimeSpan.FromSeconds(12);

    private readonly string? _classTag;
    private readonly object _lock = new();
    private readonly Dictionary<string, (ServerAnnouncement ann, DateTime seenUtc)> _servers = new();
    private readonly SemaphoreSlim _arrived = new(0, int.MaxValue);
    private readonly Dictionary<string, DateTime> _otherCode = new();
    private string _sig = "";

    public ServerFinder(string? classTag) => _classTag = classTag;

    // Ağda duyulan ama sınıf kodu bu bilgisayarınkiyle tutmayan öğretmen bilgisayarı sayısı.
    // Öğrenci "bağlantı yok" yerine sebebi görsün (ör. kurulumda kod girilmemiş).
    public int OtherCodeCount
    {
        get
        {
            var now = DateTime.UtcNow;
            lock (_lock) return _otherCode.Values.Count(t => now - t < Stale);
        }
    }

    public bool HasClassCode => _classTag is not null;

    // Liste değişti (öğretmen geldi / gitti / adı değişti). Ağ iş parçacığından çağrılır.
    public event Action? Changed;

    public List<ServerAnnouncement> Current()
    {
        var now = DateTime.UtcNow;
        lock (_lock)
            return _servers.Values.Where(v => now - v.seenUtc < Stale).Select(v => v.ann)
                .OrderBy(a => a.Name ?? a.Ip, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var udp = new UdpClient(Net.DiscoveryPort) { EnableBroadcast = true };
                using var timer = new System.Threading.Timer(_ => CheckChanged(), null, 3000, 3000); // düşenleri bildir
                while (!ct.IsCancellationRequested)
                {
                    var result = await udp.ReceiveAsync(ct);
                    ServerAnnouncement? msg = null;
                    try { msg = JsonSerializer.Deserialize<ServerAnnouncement>(result.Buffer); } catch { /* bozuk paket */ }
                    if (msg is not { Role: "server" } || msg.Version != Net.ProtocolVersion) continue;
                    // Kodlu öğrenci yalnız aynı koddaki öğretmene, KODSUZ öğrenci yalnız kodsuz öğretmene bağlanır
                    // (kodlu bir sınıfın konsoluna yandaki kodsuz sınıfın bilgisayarları karışmasın).
                    // Kodlu öğrenci yalnız aynı koddaki öğretmeni görür. KODSUZ öğrenci (1.4.7+) ağdaki tüm
                    // öğretmenleri görür; giriş ekranında öğrenci seçer (kullanıcı kararı: her bilgisayara tek
                    // tek kod yazılmasın).
                    if (_classTag is not null && msg.ClassTag != _classTag)
                    {
                        // Bağlanılmaz ama "öğretmen var, kodu farklı" uyarısı için hatırlanır.
                        lock (_lock) _otherCode[msg.ServerId] = DateTime.UtcNow;
                        continue;
                    }
                    lock (_lock) _servers[msg.ServerId] = (msg, DateTime.UtcNow);
                    _arrived.Release();
                    CheckChanged();
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch { await Task.Delay(2000, ct); } // kapı geçici kullanılamıyorsa yeniden dene
        }
    }

    private void CheckChanged()
    {
        var sig = string.Join("|", Current().Select(a => $"{a.ServerId}:{a.Name}:{a.Ip}"));
        bool changed;
        lock (_lock) { changed = sig != _sig; _sig = sig; }
        if (changed) Changed?.Invoke();
    }

    // Bağlanılacak öğretmeni seçer. Tercih edilen (öğrencinin seçtiği / en son bağlanılan) öğretmen
    // ağdaysa o; yoksa kısa bir süre bekleyip ilk bulunan. Engellenenler (doğrulaması başarısız) atlanır.
    // Konsol yeniden açılınca kimliği değişir; aynı IP'deki konsol da aynı öğretmen sayılır.
    public async Task<ServerAnnouncement> WaitForServerAsync(Func<ServerAnnouncement?> preferred, Func<ServerAnnouncement, bool> isBlocked, CancellationToken ct)
    {
        var start = DateTime.UtcNow;
        while (!ct.IsCancellationRequested)
        {
            var list = Current().Where(s => !isBlocked(s)).ToList();
            var want = preferred();
            var pick = want is null ? null
                : list.FirstOrDefault(s => s.ServerId == want.ServerId) ?? list.FirstOrDefault(s => s.Ip == want.Ip)
                  ?? (string.IsNullOrEmpty(want.Name) ? null : list.FirstOrDefault(s => s.Name == want.Name)); // IP değiştiyse adından
            // Tercih edilen henüz duyulmadıysa birkaç saniye onu bekle (duyuru 3 sn'de bir).
            if (pick is null && list.Count > 0 && (want is null || DateTime.UtcNow - start > TimeSpan.FromSeconds(8)))
                pick = list[0];
            if (pick is not null) return pick;
            await _arrived.WaitAsync(TimeSpan.FromSeconds(1), ct);
        }
        throw new OperationCanceledException();
    }
}
