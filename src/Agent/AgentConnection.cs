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
        Finder = new ServerFinder(_classTag);
        _preferred = LoadPreferred();
    }

    // En son bağlanılan öğretmen (bilgisayar yeniden açılınca yine ona bağlanılsın). Birden çok öğretmen
    // bilgisayarı olan okullarda öğrenci giriş ekranında seçer; seçim burada saklanır.
    private static string PreferredFile => Path.Combine(MachinePaths.DataDir, "ogretmen.txt");

    private static ServerAnnouncement? LoadPreferred()
    {
        try
        {
            var p = File.ReadAllText(PreferredFile).Split('\t');
            if (p.Length < 2 || p[0].Length == 0) return null;
            return new ServerAnnouncement("server", "", p[0], Net.ControlPort, Net.ProtocolVersion, null, p[1].Length == 0 ? null : p[1]);
        }
        catch { return null; }
    }

    private static void SavePreferred(ServerAnnouncement s)
    {
        try
        {
            Directory.CreateDirectory(MachinePaths.DataDir);
            var text = $"{s.Ip}\t{s.Name}";
            if (!File.Exists(PreferredFile) || File.ReadAllText(PreferredFile) != text) File.WriteAllText(PreferredFile, text);
        }
        catch { }
    }

    public bool HasClassCode => _classKey is not null;

    // Ağdaki öğretmen bilgisayarları (giriş ekranında seçim için).
    public ServerFinder Finder { get; }
    // Şu an bağlı olunan öğretmen (bağlı değilken null).
    public ServerAnnouncement? Current { get; private set; }
    public event Action<Roster>? OnRoster; // öğretmenden sınıf / öğrenci listesi

    private volatile ServerAnnouncement? _preferred;     // öğrencinin seçtiği öğretmen
    private CancellationTokenSource? _connCts;           // o anki bağlantı (öğretmen değiştirince kesilir)
    private readonly SemaphoreSlim _switchNow = new(0, 1);
    // Başka bir öğretmen bilgisayarına geç. Bağlantı kesilir ve hemen seçilene bağlanılır.
    public void SwitchTo(ServerAnnouncement server)
    {
        _preferred = server;
        if (Current?.ServerId == server.ServerId) return;
        try { _connCts?.Cancel(); } catch (ObjectDisposedException) { }
        try { if (_switchNow.CurrentCount == 0) _switchNow.Release(); } catch (SemaphoreFullException) { }
    }

    private sealed class AuthFailedException : Exception { }

    private static string Endpoint(ServerAnnouncement s) => $"{s.Ip}:{s.Port}";

    public async Task RunForeverAsync(CancellationToken ct)
    {
        _ = Finder.RunAsync(ct);
        while (!ct.IsCancellationRequested)
        {
            ServerAnnouncement? server = null;
            using var conn = CancellationTokenSource.CreateLinkedTokenSource(ct);
            try
            {
                server = await Finder.WaitForServerAsync(() => _preferred,
                    s => _blocked.TryGetValue(Endpoint(s), out var until) && until > DateTime.UtcNow, ct);
                _connCts = conn;
                await ConnectAndServeAsync(server, conn.Token);
            }
            catch (AuthFailedException)
            {
                if (server is not null) _blocked[Endpoint(server)] = DateTime.UtcNow.AddMinutes(1);
                if (_preferred?.ServerId == server?.ServerId) _preferred = null; // başka öğretmene geçebilsin
                await Task.Delay(2000, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch
            {
                // Seçilen öğretmene üst üste bağlanılamıyorsa (kapandı / ağ sorunu) tercihi bırak:
                // ağdaki başka bir öğretmene bağlanılsın, giriş ekranı açık kalsın.
                // Bağlanılamayan öğretmen 10 sn atlanır (tek öğretmen varsa 10 sn sonra yeniden denenir).
                if (server is not null && Current is null && !ct.IsCancellationRequested && !conn.IsCancellationRequested)
                    _blocked[Endpoint(server)] = DateTime.UtcNow.AddSeconds(10);
                // Kısa bekle, yeniden dene. Öğrenci başka öğretmen seçtiyse beklemeden geç.
                try { await _switchNow.WaitAsync(2000, ct); } catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
            }
            finally
            {
                _connCts = null;
                _stream = null;
                Current = null;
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
        Current = server;
        _preferred = server; // yeniden bağlanınca (konsol yeniden açılsa da) aynı öğretmene dönülsün
        SavePreferred(server);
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
                else if (env?.Type == MsgType.Roster)
                {
                    var roster = env.Data.Deserialize<Roster>();
                    if (roster is not null) OnRoster?.Invoke(roster);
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
    // offline=true: bilgisayar öğretmen yokken adla açılmıştı; öğretmen yalnız adı öğrenir (izin istenmez).
    public async Task SendAccessRequestAsync(string studentName, string? className, CancellationToken ct, bool offline = false)
    {
        var stream = _stream;
        if (stream is null) return;
        var req = new AccessRequest(_agentId, studentName, string.IsNullOrWhiteSpace(className) ? null : className, offline);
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
    public async Task<bool> SendFileAsync(string path, CancellationToken ct, string? purpose = null)
    {
        var stream = _stream;
        if (stream is null) return false;
        foreach (var chunk in FileTransfer.Split(path, _agentId, purpose))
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
