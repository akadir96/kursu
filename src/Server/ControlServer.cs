using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using ClassroomControl.Shared;

namespace ClassroomControl.Server;

// Öğretmen tarafı: ajanların TCP bağlantılarını kabul eder, mesajları işler,
// ve her ajana komut gönderebilmek için bağlantıyı tutar.
public sealed class ControlServer
{
    private readonly AgentRegistry _registry;
    private readonly TcpListener _listener = new(IPAddress.Any, Net.ControlPort);

    // agentId -> o ajana yazabileceğimiz akış + yazma kilidi. Aynı akışa iki görev aynı anda
    // yazarsa çerçeveler karışır ve bağlantı bozulur; her yazma bu kilitle sıraya girer.
    private sealed record Peer(NetworkStream Stream, SemaphoreSlim WriteLock);
    private readonly Dictionary<string, Peer> _peers = new();
    private readonly object _lock = new();

    public event Action<AccessRequest>? OnAccessRequest;
    public event Action<ScreenShot>? OnScreenShot;
    public event Action<string>? OnAgentHello; // agentId: ajan bağlandı/tanıttı
    public event Action<string, FileChunk>? OnFileChunk; // agentId, öğrenciden gelen dosya parçası
    public event Action<string, string>? OnUpdateStatus;  // PC adı, güncelleme durumu (değişince)
    public event Action<string>? OnRejected;             // sınıf kodu olmadığı için geri çevrilen PC adı
    public event Action<string, ChatMessage>? OnChat;     // agentId, öğrenciden sohbet
    public event Action<string, bool>? OnHelp;            // agentId, vazgeçti mi
    public event Action<string, string, string[]>? OnMacs; // agentId, PC adı, MAC'ler (toplu açma için)

    public Task<bool> SendChatAsync(string agentId, string text, CancellationToken ct)
        => WriteAsync(agentId, MsgType.Chat, new ChatMessage(text, true), ct);

    public Task<bool> SendInputAsync(string agentId, InputEvent e, CancellationToken ct)
        => WriteAsync(agentId, MsgType.Input, e, ct);

    public ControlServer(AgentRegistry registry) => _registry = registry;

    // Sınıf kodundan türetilen gizli anahtar (null = kod yok). Konsol ayarlardan değiştirebilir.
    public System.Security.Cryptography.ECDsa? ClassKey { get; set; }

    public async Task RunAsync(CancellationToken ct)
    {
        _listener.Start();
        Console.WriteLine($"Sunucu dinliyor: TCP {Net.ControlPort}");
        _ = KeepAliveLoopAsync(ct);
        while (!ct.IsCancellationRequested)
        {
            var client = await _listener.AcceptTcpClientAsync(ct);
            _ = HandleClientAsync(client, ct); // her ajanı ayrı yürüt
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        using var _ = client;
        var stream = client.GetStream();
        string? agentId = null;
        Peer? me = null;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var raw = await Framing.ReadRawAsync(stream, ct);
                if (raw is null) break; // bağlantı kapandı
                var env = JsonSerializer.Deserialize<Envelope>(raw);
                if (env is null) continue;

                switch (env.Type)
                {
                    case MsgType.Hello:
                        var hello = env.Data.Deserialize<Hello>()!;
                        me = new Peer(stream, new SemaphoreSlim(1, 1));
                        // Sınıf kodu kanıtı İLK mesaj olarak gitsin (ajan ondan önce komut kabul etmez).
                        var key = ClassKey;
                        // Bu konsolun sınıf kodu var ama bilgisayarın yok: başka (kodsuz) bir sınıftan
                        // gelmiştir; kabul etme. (Eski sürüm öğrenciler kodlu konsollara da bağlanabiliyordu.)
                        if (key is not null && string.IsNullOrEmpty(hello.Nonce))
                        {
                            Console.WriteLine($"Sınıf kodu olmayan bilgisayar geri çevrildi: {hello.PcName}");
                            OnRejected?.Invoke(hello.PcName);
                            return; // bağlantıyı kapat (finally: kayıt yok, çevrimdışı işareti de yok)
                        }
                        if (key is not null && !string.IsNullOrEmpty(hello.Nonce))
                        {
                            var proof = new AuthProof(Convert.ToBase64String(ClassPairing.Sign(key, Convert.FromBase64String(hello.Nonce))));
                            await Framing.WriteAsync(stream, new Envelope(MsgType.Auth, JsonSerializer.SerializeToElement(proof)), ct);
                        }
                        agentId = hello.AgentId; // yalnız kabul edilen bağlantı kayıt/çevrimdışı işlemine girer
                        lock (_lock) _peers[agentId] = me;
                        _registry.Upsert(new AgentInfo { AgentId = hello.AgentId, PcName = hello.PcName, AppVersion = hello.AppVersion, LastSeenUtc = DateTime.UtcNow });
                        Console.WriteLine($"Bağlandı: {hello.PcName} ({hello.AgentId})");
                        if (hello.Macs is { Length: > 0 }) OnMacs?.Invoke(hello.AgentId, hello.PcName, hello.Macs);
                        OnAgentHello?.Invoke(hello.AgentId);
                        break;

                    case MsgType.Heartbeat:
                        var hb = env.Data.Deserialize<Heartbeat>()!;
                        var info = _registry.All.FirstOrDefault(a => a.AgentId == hb.AgentId);
                        if (info is not null)
                        {
                            info.ForegroundApp = hb.ForegroundApp;
                            info.Locked = hb.Locked;
                            info.WaitingLogin = hb.WaitingLogin;
                            info.Projecting = hb.Projecting;
                            info.Muted = hb.Muted;
                            if (hb.UpdateStatus is not null && hb.UpdateStatus != info.UpdateStatus)
                            {
                                info.UpdateStatus = hb.UpdateStatus;
                                OnUpdateStatus?.Invoke(info.PcName, hb.UpdateStatus);
                            }
                            info.LastStateUtc = DateTime.UtcNow;
                            info.Online = true;
                            info.LastSeenUtc = DateTime.UtcNow;
                        }
                        break;

                    case MsgType.AccessRequest:
                        var req = env.Data.Deserialize<AccessRequest>()!;
                        OnAccessRequest?.Invoke(req);
                        break;

                    case MsgType.ScreenShot:
                        var shot = env.Data.Deserialize<ScreenShot>()!;
                        OnScreenShot?.Invoke(shot);
                        break;

                    case MsgType.Chat:
                        var chat = env.Data.Deserialize<ChatMessage>()!;
                        if (agentId is not null) OnChat?.Invoke(agentId, chat);
                        break;

                    case MsgType.HelpRequest:
                        var help = env.Data.Deserialize<HelpRequest>()!;
                        if (agentId is not null) OnHelp?.Invoke(agentId, help.Cancel);
                        break;

                    case MsgType.FileChunk:
                        var chunk = env.Data.Deserialize<FileChunk>()!;
                        if (agentId is not null) OnFileChunk?.Invoke(agentId, chunk);
                        break;
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Console.WriteLine($"Ajan hatası: {ex.Message}"); }
        finally
        {
            if (agentId is not null)
            {
                lock (_lock)
                {
                    // Aynı ajan yeniden bağlandıysa yeni bağlantıyı silme.
                    if (_peers.TryGetValue(agentId, out var p) && p == me) _peers.Remove(agentId);
                }
                _registry.MarkOffline(agentId);
                Console.WriteLine($"Ayrıldı: {agentId}");
            }
        }
    }

    private async Task<bool> WriteAsync(string agentId, string type, object payload, CancellationToken ct)
    {
        Peer? peer;
        lock (_lock) _peers.TryGetValue(agentId, out peer);
        if (peer is null) return false; // çevrimdışı
        var env = new Envelope(type, JsonSerializer.SerializeToElement(payload));
        await peer.WriteLock.WaitAsync(ct);
        // Kopmuş (Wi-Fi düşmüş, uykuya geçmiş) bilgisayara yazma sonsuza kadar takılmasın.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Net.WriteTimeoutSeconds));
        try { await Framing.WriteAsync(peer.Stream, env, timeout.Token); return true; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { Drop(peer); return false; }
        catch { return false; }
        finally { peer.WriteLock.Release(); }
    }

    // Bağlantıyı kapat: okuma döngüsü biter, ajan çevrimdışı görünür (ajan yeniden bağlanır).
    private static void Drop(Peer peer)
    {
        try { peer.Stream.Close(); } catch { }
    }

    // Kopma algılama: düzenli ping at; uzun süre haber vermeyen ajanın bağlantısını kapat.
    private async Task KeepAliveLoopAsync(CancellationToken ct)
    {
        var ping = new Command(CmdAction.Ping);
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(Net.PingSeconds), ct); } catch { return; }
            List<(string id, Peer peer)> peers;
            lock (_lock) peers = _peers.Select(kv => (kv.Key, kv.Value)).ToList();
            var now = DateTime.UtcNow;
            foreach (var (id, peer) in peers)
            {
                var info = _registry.All.FirstOrDefault(a => a.AgentId == id);
                if (info is not null && (now - info.LastSeenUtc).TotalSeconds > Net.AgentSilenceSeconds)
                {
                    Console.WriteLine($"Sessiz kaldı, bağlantı kapatılıyor: {id}");
                    Drop(peer);
                    continue;
                }
                _ = WriteAsync(id, MsgType.Command, ping, ct);
            }
        }
    }

    private List<string> OnlineIds()
    {
        lock (_lock) return _peers.Keys.ToList();
    }

    // Tek bir ajana komut gönder.
    public Task<bool> SendAsync(string agentId, Command cmd, CancellationToken ct) => WriteAsync(agentId, MsgType.Command, cmd, ct);

    // Tüm bağlı ajanlara aynı komutu gönder — AYNI ANDA. (Önceden sırayla gidiyordu: yansıtma sırasında
    // yavaş bir bilgisayara büyük kare yazılırken "Kilidi aç"/"Durdur" sıradaki herkese geç ulaşıyordu.)
    public Task BroadcastAsync(Command cmd, CancellationToken ct)
        => Task.WhenAll(OnlineIds().Select(id => SendAsync(id, cmd, ct)));

    // "Ekranımı yansıt" karesi.
    public Task<bool> SendFrameAsync(string agentId, Frame frame, CancellationToken ct) => WriteAsync(agentId, MsgType.Frame, frame, ct);

    // Bir ajana dosya gönder (parça parça). Başarılıysa true.
    public async Task<bool> SendFileAsync(string agentId, string path, CancellationToken ct, string? purpose = null)
    {
        foreach (var chunk in FileTransfer.Split(path, purpose: purpose))
            if (!await WriteAsync(agentId, MsgType.FileChunk, chunk, ct)) return false;
        return true;
    }

    // İmzalı güncelleme paketini tüm bağlı ajanlara gönder.
    // Sınıf / öğrenci listesi (giriş ekranı için). Eski ajan bu tipi tanımaz, yok sayar.
    public Task<bool> SendRosterAsync(string agentId, Roster roster, CancellationToken ct) => WriteAsync(agentId, MsgType.Roster, roster, ct);

    public Task BroadcastRosterAsync(Roster roster, CancellationToken ct)
        => Task.WhenAll(OnlineIds().Select(id => SendRosterAsync(id, roster, ct)));

    public Task BroadcastUpdateAsync(UpdatePackage pkg, CancellationToken ct)
        => Task.WhenAll(OnlineIds().Select(id => WriteAsync(id, MsgType.Update, pkg, ct)));
}
