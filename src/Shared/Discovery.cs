namespace ClassroomControl.Shared;

// Ağ ayarları tek yerde. Öğretmen ve öğrenci tarafı aynı değerleri kullanır.
public static class Net
{
    // Öğretmenin kendini duyurduğu UDP portu.
    public const int DiscoveryPort = 47000;

    // Ajanların bağlandığı TCP portu (öğretmen bilgisayarında dinlenir).
    public const int ControlPort = 47001;

    // Öğretmen kaç saniyede bir duyuru yayınlasın.
    public const int AnnounceIntervalSeconds = 3;

    // Ajan kaç saniyede bir durum (heartbeat) göndersin.
    public const int HeartbeatSeconds = 10;

    // Kopma algılama: öğretmen bu aralıkla ping atar; öğrenciden bu kadar süre haber gelmezse
    // çevrimdışı sayılır; öğrenci öğretmenden bu kadar süre bir şey duymazsa yeniden bağlanır.
    public const int PingSeconds = 15;
    public const int AgentSilenceSeconds = 30;
    public const int ServerSilenceSeconds = 45;
    public const int WriteTimeoutSeconds = 15;

    // Protokol sürümü. Uyumsuz sürümleri ayırt etmek için.
    public const int ProtocolVersion = 1;
}
