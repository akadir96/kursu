using System.Net.Sockets;
using System.Text.Json;
using ClassroomControl.Shared;

namespace ClassroomControl.Agent;

// Ajan: sunucuyu bulur, bağlanır, kendini tanıtır, durum gönderir ve komutları alır.
// Bağlantı koparsa durmaz; yeniden sunucu arayıp bağlanır.
public sealed class AgentConnection
{
    private readonly string _agentId;
    private readonly string _pcName;
    private volatile NetworkStream? _stream; // o anki bağlantı (komut yanıtı göndermek için)
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly SemaphoreSlim _heartbeatNow = new(0, 1);

    // Durum değişti: bir sonraki kalp atışını beklemeden hemen gönder.
    public void SendStateNow()
    {
        try { if (_heartbeatNow.CurrentCount == 0) _heartbeatNow.Release(); } catch (SemaphoreFullException) { }
    }

    public event Action<Command>? OnCommand;
    public event Action<UpdatePackage>? OnUpdate;
    public event Action<FileChunk>? OnFileChunk; // öğretmenden gelen dosya parçası (ağ iş parçacığında)
    public event Action<Frame>? OnFrame;         // "Ekranımı yansıt" karesi (ağ iş parçacığında)
    public event Action<ChatMessage>? OnChat;    // öğretmenden sohbet mesajı
    public event Action<InputEvent>? OnInput;    // uzaktan kontrol: fare/klavye olayı

    public Task SendChatAsync(string text, CancellationToken ct)
        => _stream is { } s ? SendEnvelopeAsync(s, MsgType.Chat, new ChatMessage(text, false, _agentId), ct) : Task.CompletedTask;

    public Task SendHelpAsync(bool cancel, CancellationToken ct)
        => _stream is { } s ? SendEnvelopeAsync(s, MsgType.HelpRequest, new HelpRequest(_agentId, cancel), ct) : Task.CompletedTask;
    public event Action? OnConnected;
    public event Action? OnDisconnected;
    public bool IsConnected => _stream is not null;

    // Sınıf kodundan türetilmiş açık anahtar (null = kod yok, her öğretmene bağlan).
    private readonly byte[]? _classKey;
    private readonly string? _classTag;
    // Doğrulamayı geçemeyen (sahte/yanlış sınıf) konsollar bir süre yok sayılır.
    private readonly Dictionary<string, DateTime> _blocked = new();

    public AgentConnection(string agentId, string pcName, byte[]? classKey = null)
    {
        _agentId = agentId;
        _pcName = pcName;
        _classKey = classKey;
        _classTag = classKey is null ? null : ClassPairing.Tag(classKey);
    }

    public bool HasClassCode => _classKey is not null;

    private sealed class AuthFailedException : Exception { }

    private static string Endpoint(ServerAnnouncement s) => $"{s.Ip}:{s.Port}";

    public async Task RunForeverAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            ServerAnnouncement? server = null;
            try
            {
                server = await ServerFinder.WaitForServerAsync(_classTag,
                    s => _blocked.TryGetValue(Endpoint(s), out var until) && until > DateTime.UtcNow, ct);
                await ConnectAndServeAsync(server, ct);
            }
            catch (AuthFailedException)
            {
                if (server is not null) _blocked[Endpoint(server)] = DateTime.UtcNow.AddMinutes(1);
                await Task.Delay(2000, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch
            {
                await Task.Delay(2000, ct); // kısa bekle, yeniden dene
            }
            finally
            {
                _stream = null;
            }
        }
    }

    private async Task ConnectAndServeAsync(ServerAnnouncement server, CancellationToken ct)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(server.Ip, server.Port, ct);
        var stream = client.GetStream();

        byte[]? nonce = _classKey is null ? null : System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        var hello = new Hello(_pcName, _agentId, AppVersion.Text, nonce is null ? null : Convert.ToBase64String(nonce), AgentIdentity.AllMacs());
        await SendEnvelopeAsync(stream, MsgType.Hello, hello, ct);

        // Sınıf kodu varsa: ilk mesaj öğretmenin imzası olmalı (10 sn içinde). Olmazsa bu konsola
        // hiçbir şey gönderilmez (ekran görüntüsü dahil) ve bağlantı kesilir.
        if (_classKey is not null)
        {
            using var t = CancellationTokenSource.CreateLinkedTokenSource(ct);
            t.CancelAfter(TimeSpan.FromSeconds(10));
            string? first;
            try { first = await Framing.ReadRawAsync(stream, t.Token); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new AuthFailedException(); }
            var env = first is null ? null : JsonSerializer.Deserialize<Envelope>(first);
            var proof = env?.Type == MsgType.Auth ? env.Data.Deserialize<AuthProof>() : null;
            byte[]? sig = null;
            try { if (proof is not null) sig = Convert.FromBase64String(proof.SignatureBase64); } catch { }
            if (!ClassPairing.Verify(_classKey, nonce!, sig)) throw new AuthFailedException();
        }

        _stream = stream; // yalnız doğrulanmış bağlantı "bağlı" sayılır
        OnConnected?.Invoke();

        var hbTask = SendHeartbeatsAsync(stream, ct);

        // Öğretmen ping gönderiyorsa (1.2+), uzun sessizlik = kopmuş bağlantı: yeniden bağlan.
        // Eski öğretmen konsolu ping göndermez; ilk ping gelene kadar zaman aşımı uygulanmaz.
        var serverPings = false;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                string? raw;
                if (serverPings)
                {
                    using var silence = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    silence.CancelAfter(TimeSpan.FromSeconds(Net.ServerSilenceSeconds));
                    try { raw = await Framing.ReadRawAsync(stream, silence.Token); }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested) { break; }
                }
                else raw = await Framing.ReadRawAsync(stream, ct);
                if (raw is null) break;
                var env = JsonSerializer.Deserialize<Envelope>(raw);
                if (env?.Type == MsgType.Command)
                {
                    var cmd = env.Data.Deserialize<Command>();
                    if (cmd?.Action == CmdAction.Ping) { serverPings = true; continue; }
                    if (cmd is not null) OnCommand?.Invoke(cmd);
                }
                else if (env?.Type == MsgType.Update)
                {
                    var pkg = env.Data.Deserialize<UpdatePackage>();
                    if (pkg is not null) OnUpdate?.Invoke(pkg);
                }
                else if (env?.Type == MsgType.Chat)
                {
                    var chat = env.Data.Deserialize<ChatMessage>();
                    if (chat is not null) OnChat?.Invoke(chat);
                }
                else if (env?.Type == MsgType.Input)
                {
                    var input = env.Data.Deserialize<InputEvent>();
                    if (input is not null) OnInput?.Invoke(input);
                }
                else if (env?.Type == MsgType.Frame)
                {
                    var frame = env.Data.Deserialize<Frame>();
                    if (frame is not null) OnFrame?.Invoke(frame);
                }
                else if (env?.Type == MsgType.FileChunk)
                {
                    var chunk = env.Data.Deserialize<FileChunk>();
                    if (chunk is not null) OnFileChunk?.Invoke(chunk);
                }
            }
        }
        finally
        {
            _stream = null;
            OnDisconnected?.Invoke();
            // Bağlantıyı kapat ki kalp atışı görevi (yazma) takılı kalmasın; sonra yeniden bağlanılır.
            try { client.Close(); } catch { }
        }

        try { await hbTask; } catch { }
    }

    // Öğrencinin izin isteğini sunucuya gönderir.
    public async Task SendAccessRequestAsync(string studentName, CancellationToken ct)
    {
        var stream = _stream;
        if (stream is null) return;
        var req = new AccessRequest(_agentId, studentName);
        await SendEnvelopeAsync(stream, MsgType.AccessRequest, req, ct);
    }

    private async Task SendHeartbeatsAsync(NetworkStream stream, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var hb = new Heartbeat(_agentId, ForegroundApp.Current(), LockState.IsLocked, LockState.WaitingLogin, LockState.Projecting, LockState.Muted, UpdateStatus.Current());
                await SendEnvelopeAsync(stream, MsgType.Heartbeat, hb, ct);
                // 10 sn bekle; durum değişirse (kilit, yansıtma…) hemen bildir ki öğretmen doğrulayabilsin.
                await _heartbeatNow.WaitAsync(TimeSpan.FromSeconds(Net.HeartbeatSeconds), ct);
            }
        }
        catch { /* bağlantı koptuğunda sessizce biter */ }
    }

    // Dosyayı öğretmene gönder (parça parça; her parça arasında kalp atışı/görüntü araya girebilir).
    public async Task<bool> SendFileAsync(string path, CancellationToken ct)
    {
        var stream = _stream;
        if (stream is null) return false;
        foreach (var chunk in FileTransfer.Split(path, _agentId))
        {
            if (!ReferenceEquals(stream, _stream)) return false; // bağlantı değişti
            await SendEnvelopeAsync(stream, MsgType.FileChunk, chunk, ct);
        }
        return true;
    }

    // Anlık ekran görüntüsü gönder (öğretmen isteyince TrayApp çağırır).
    public async Task SendScreenShotAsync(byte[] jpeg, int w, int h, CancellationToken ct)
    {
        var stream = _stream;
        if (stream is null) return;
        var shot = new ScreenShot(_agentId, Convert.ToBase64String(jpeg), w, h);
        await SendEnvelopeAsync(stream, MsgType.ScreenShot, shot, ct);
    }

    private async Task SendEnvelopeAsync<T>(NetworkStream stream, string type, T payload, CancellationToken ct)
    {
        var env = new Envelope(type, JsonSerializer.SerializeToElement(payload));
        await _writeLock.WaitAsync(ct);
        try { await Framing.WriteAsync(stream, env, ct); }
        finally { _writeLock.Release(); }
    }
}

// Öne çıkan uygulamanın adını verir (Windows API üzerinden).
public static class ForegroundApp
{
    public static string Current() => Native.ForegroundAppName();
}

// Kilit durumunu tutan basit bayrak. Kilit ekranı bu değeri okur/yazar.
public static class LockState
{
    public static volatile bool IsLocked;
    public static volatile bool WaitingLogin; // giriş ekranı açık, öğretmen izni bekleniyor
    public static volatile bool Projecting;   // öğretmen ekranı gösteriliyor
    public static volatile bool Muted;        // öğretmen sesi kapattı
}
