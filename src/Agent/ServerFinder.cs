using System.Net.Sockets;
using System.Text.Json;
using ClassroomControl.Shared;

namespace ClassroomControl.Agent;

// Öğrenci tarafı: öğretmenin UDP duyurularını dinler ve sunucuyu bulur.
// Sabit IP gerekmez; IP değişse bile bir sonraki duyuruda yeni adres öğrenilir.
// Sınıf kodu varsa yalnız etiketi aynı olan öğretmen kabul edilir; doğrulamayı geçemeyen
// (sahte) konsollar bir süre yok sayılır.
public static class ServerFinder
{
    public static async Task<ServerAnnouncement> WaitForServerAsync(string? classTag, Func<ServerAnnouncement, bool> isBlocked, CancellationToken ct)
    {
        using var udp = new UdpClient(Net.DiscoveryPort) { EnableBroadcast = true };
        while (!ct.IsCancellationRequested)
        {
            var result = await udp.ReceiveAsync(ct);
            try
            {
                var msg = JsonSerializer.Deserialize<ServerAnnouncement>(result.Buffer);
                if (msg is not { Role: "server" } || msg.Version != Net.ProtocolVersion) continue;
                // Kodlu öğrenci yalnız aynı koddaki öğretmene, KODSUZ öğrenci yalnız kodsuz öğretmene bağlanır
                // (kodlu bir sınıfın konsoluna yandaki kodsuz sınıfın bilgisayarları karışmasın).
                if (msg.ClassTag != classTag) continue;
                if (isBlocked(msg)) continue;
                return msg;
            }
            catch
            {
                // Bozuk paket; dinlemeye devam et.
            }
        }
        throw new OperationCanceledException();
    }
}
