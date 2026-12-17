using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using ClassroomControl.Shared;

namespace ClassroomControl.Server;

// Öğretmen bilgisayarı: ağa düzenli olarak "ben buradayım" yayını yapar.
// Böylece öğrenci ajanları sabit IP olmadan sunucuyu bulabilir.
public sealed class ServerAnnouncer : IDisposable
{
    private readonly UdpClient _udp = new() { EnableBroadcast = true };
    private readonly System.Threading.Timer _timer;
    private readonly string _serverId = Guid.NewGuid().ToString("N");

    // Sınıf kodu etiketi; null = kod yok (her öğrenci bağlanabilir).
    public string? ClassTag { get; set; }
    // Öğrencinin giriş ekranında bu bilgisayarı tanıdığı ad (ör. "Ayşe Öğretmen").
    public string? Name { get; set; }

    public ServerAnnouncer()
    {
        // İlk duyuru 1 sn sonra: konsol önce sınıf kodunu ve adı ayarlasın (yoksa ilk duyuru kodsuz gidip
        // kodlu öğrencilere bir an "kodu farklı öğretmen" gibi görünürdü).
        _timer = new System.Threading.Timer(_ => TrySend(), null, 1000, Net.AnnounceIntervalSeconds * 1000);
    }

    private void TrySend()
    {
        try
        {
            var msg = new ServerAnnouncement("server", _serverId, LocalIp(), Net.ControlPort, Net.ProtocolVersion, ClassTag, Name);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(msg);
            _udp.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Broadcast, Net.DiscoveryPort));
        }
        catch
        {
            // Ağ geçici kapalıysa yut; bir sonraki turda yeniden dener.
        }
    }

    // Birden çok ağ kartı olabilir; dışarı çıkan arayüzün IP'sini seçeriz.
    private static string LocalIp()
    {
        try
        {
            using var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            s.Connect("8.8.8.8", 65530);
            return ((IPEndPoint)s.LocalEndPoint!).Address.ToString();
        }
        catch
        {
            return "127.0.0.1";
        }
    }

    public void Dispose()
    {
        _timer.Dispose();
        _udp.Dispose();
    }
}
