using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClassroomControl.Shared;

// Tüm mesajların ortak zarfı. "type" alanı hangi mesaj olduğunu söyler,
// "data" içinde o mesaja özel alanlar JSON olarak taşınır.
public record Envelope(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("data")] JsonElement Data
);

// Keşif: öğretmen bilgisayarı ağa düzenli olarak bu paketi yayınlar (UDP broadcast).
public record ServerAnnouncement(
    [property: JsonPropertyName("role")] string Role,      // her zaman "server"
    [property: JsonPropertyName("serverId")] string ServerId,
    [property: JsonPropertyName("ip")] string Ip,
    [property: JsonPropertyName("port")] int Port,
    [property: JsonPropertyName("version")] int Version,
    [property: JsonPropertyName("classTag")] string? ClassTag = null, // sınıf kodu etiketi (kod yoksa null)
    // Öğrencinin giriş ekranında görünen ad (ör. "Ayşe Öğretmen"). Eski konsolda yok (1.4.7+).
    [property: JsonPropertyName("name")] string? Name = null
);

// Öğretmenden ajana: sınıf ve öğrenci listesi. Giriş ekranında öğrenci sınıfını ve adını
// listeden seçer; listede yoksa kendisi yazar, öğretmen onaylayınca listeye eklenir (1.4.7+).
public record Roster(
    [property: JsonPropertyName("classes")] List<RosterClass> Classes
);

public record RosterClass(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("students")] List<string> Students
);

// Ajan bağlandığında kendini tanıtır.
public record Hello(
    [property: JsonPropertyName("pcName")] string PcName,
    [property: JsonPropertyName("agentId")] string AgentId,   // kalıcı benzersiz kimlik
    [property: JsonPropertyName("appVersion")] string AppVersion,
    [property: JsonPropertyName("nonce")] string? Nonce = null, // sınıf kodu varsa: öğretmen bunu imzalamalı
    [property: JsonPropertyName("macs")] string[]? Macs = null  // fiziksel ağ kartları (toplu açma / Wake-on-LAN)
);

// Sohbet satırı (iki yönlü). Öğrenciden gelirken AgentId dolu.
public record ChatMessage(
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("fromTeacher")] bool FromTeacher,
    [property: JsonPropertyName("agentId")] string? AgentId = null
);

// Öğrenci "Yardım istiyorum" dedi (cancel = true: vazgeçti).
public record HelpRequest(
    [property: JsonPropertyName("agentId")] string AgentId,
    [property: JsonPropertyName("cancel")] bool Cancel = false
);

// Ajan düzenli olarak durumunu gönderir (açık uygulama, kilit durumu vb.).
public record Heartbeat(
    [property: JsonPropertyName("agentId")] string AgentId,
    [property: JsonPropertyName("foregroundApp")] string ForegroundApp,
    [property: JsonPropertyName("locked")] bool Locked,
    // Giriş ekranı açık ve öğretmen izni bekleniyor. Öğretmen onayladığı hâlde true gelirse onay
    // kaybolmuş demektir; konsol onayı yeniden gönderir.
    [property: JsonPropertyName("waitingLogin")] bool WaitingLogin = false,
    // Öğretmen ekranı (tam ekran ya da pencere) gösteriliyor. Konsol "durdur" dediği hâlde true gelirse
    // durdurma komutunu yeniden gönderir (1.3.4+).
    [property: JsonPropertyName("projecting")] bool Projecting = false,
    [property: JsonPropertyName("muted")] bool Muted = false, // ses öğretmence kapatıldı (1.4+)
    // Uzaktan güncellemenin son durumu (son 30 dk; yoksa null). Öğretmen "Son olaylar"da görür (1.4.4+).
    [property: JsonPropertyName("updateStatus")] string? UpdateStatus = null
);

// Öğrencinin öğretmenden izin isteği.
public record AccessRequest(
    [property: JsonPropertyName("agentId")] string AgentId,
    [property: JsonPropertyName("studentName")] string StudentName,
    [property: JsonPropertyName("className")] string? ClassName = null, // öğrencinin sınıfı (1.4.7+)
    // true: bilgisayar öğretmene bağlanamadığı için adla kendiliğinden açıldı; bağlanınca adını bildiriyor,
    // izin istemiyor (1.4.9+). Eski konsol bu alanı bilmez, normal izin isteği gibi gösterir.
    [property: JsonPropertyName("offline")] bool Offline = false
);

// Öğretmenden ajana giden komut. "action" ne yapılacağını söyler.
public record Command(
    [property: JsonPropertyName("action")] string Action,
    [property: JsonPropertyName("text")] string? Text = null,        // mesaj metni, site adresi, red sebebi
    [property: JsonPropertyName("untilUtc")] string? UntilUtc = null  // sarı kart bitiş zamanı (eski; bkz. YellowCard)
);

// Dosya aktarımı: dosya parça parça (en çok FileTransfer.ChunkBytes) gönderilir. İki yönlü:
// öğretmen -> öğrenci ("Öğretmenden Gelenler"), öğrenci -> öğretmen ("Dosyaları topla").
public record FileChunk(
    [property: JsonPropertyName("transferId")] string TransferId, // aynı dosyanın parçalarını eşler
    [property: JsonPropertyName("fileName")] string FileName,     // yalnız ad; klasör yolu kabul edilmez
    [property: JsonPropertyName("index")] int Index,              // 0'dan başlar
    [property: JsonPropertyName("count")] int Count,              // toplam parça sayısı (boş dosyada 1)
    [property: JsonPropertyName("dataBase64")] string DataBase64,
    [property: JsonPropertyName("agentId")] string? AgentId = null, // öğrenciden gelirken gönderen
    [property: JsonPropertyName("purpose")] string? Purpose = null  // null: paylaşılan klasör; "update": güncelleme dosyası
);

public static class FilePurpose
{
    public const string Update = "update";
    public const string Activity = "activity"; // öğrenciden: istenen günün etkinlik kaydı (1.4.7+)
}

// Ajandan sunucuya giden ekran görüntüsü (JPEG, base64).
public record ScreenShot(
    [property: JsonPropertyName("agentId")] string AgentId,
    [property: JsonPropertyName("jpegBase64")] string JpegBase64,
    [property: JsonPropertyName("width")] int Width,
    [property: JsonPropertyName("height")] int Height
);

// Öğretmenden ajana giden güncelleme paketi. Yeni ajan exe'si ve imzası.
// Ajan, imzayı gömülü açık anahtarla doğruladıktan sonra kurar.
public record UpdatePackage(
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("exeBase64")] string ExeBase64,
    [property: JsonPropertyName("signatureBase64")] string SignatureBase64
);

// Öğretmenden ajana: "Ekranımı yansıt" sırasında öğretmen ekranının bir karesi (JPEG, base64).
public record Frame(
    [property: JsonPropertyName("jpegBase64")] string JpegBase64,
    [property: JsonPropertyName("width")] int Width,
    [property: JsonPropertyName("height")] int Height
);

// Öğretmenden ajana: uzaktan kontrol sırasında fare/klavye olayı.
// X, Y: ekranın 0..1 arası oransal konumu (çözünürlükten bağımsız).
public record InputEvent(
    [property: JsonPropertyName("kind")] string Kind,   // InputKind sabitleri
    [property: JsonPropertyName("x")] double X = 0,
    [property: JsonPropertyName("y")] double Y = 0,
    [property: JsonPropertyName("button")] int Button = 0, // 0 sol, 1 sağ, 2 orta
    [property: JsonPropertyName("delta")] int Delta = 0,   // tekerlek
    [property: JsonPropertyName("key")] int Key = 0        // Windows sanal tuş kodu (VK)
);

public static class InputKind
{
    public const string Move = "move";
    public const string Down = "down";
    public const string Up = "up";
    public const string Wheel = "wheel";
    public const string KeyDown = "keydown";
    public const string KeyUp = "keyup";
}

// Mesaj tiplerinin sabit adları (yazım hatasını önlemek için tek yerde).
public static class MsgType
{
    public const string Frame = "frame";
    public const string Input = "input";
    public const string Hello = "hello";
    public const string Heartbeat = "heartbeat";
    public const string AccessRequest = "access_request";
    public const string Command = "command";
    public const string ScreenShot = "screenshot";
    public const string Update = "update";
    public const string FileChunk = "file_chunk";
    public const string Auth = "auth"; // öğretmenin sınıf kodu kanıtı (AuthProof)
    public const string Chat = "chat";
    public const string HelpRequest = "help_request";
    public const string Roster = "roster"; // eski ajan tanımadığı tipi yok sayar
}

// Sınıf / öğrenci adı yazımını tek tipe getirir (konsol ve ajan aynı kuralı kullanır).
public static class RosterText
{
    private static readonly System.Globalization.CultureInfo Tr = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");

    private static string Collapse(string? s) => string.Join(' ', (s ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    // "9 a", "9a", "9-a" -> "9-A"; "9/a" -> "9/A"; diğerleri büyük harf.
    public static string Class(string? s)
    {
        var t = Collapse(s).ToUpper(Tr);
        var m = System.Text.RegularExpressions.Regex.Match(t, @"^(\d{1,2})\s*[-./]?\s*(\p{L})$");
        if (m.Success) return $"{m.Groups[1].Value}-{m.Groups[2].Value}";
        return t;
    }

    // "ali YILMAZ" -> "Ali Yılmaz" (yalnız hepsi küçük ya da hepsi büyük yazıldıysa; "McDonald" gibi bilerek
    // yazılmış karışık harfler korunur).
    public static string Student(string? s)
    {
        var t = Collapse(s);
        if (t == t.ToLower(Tr) || t == t.ToUpper(Tr)) t = Tr.TextInfo.ToTitleCase(t.ToLower(Tr));
        return t;
    }

    public static bool Same(string? a, string? b) => string.Compare(a, b, Tr, System.Globalization.CompareOptions.IgnoreCase) == 0;
}

// Komut adları (öğretmenden ajana).
public static class CmdAction
{
    public const string Lock = "lock";            // süresiz kilit
    public const string Unlock = "unlock";        // kilidi aç
    // Süreli kilit. text: SÜRE (saniye) — ajan kendi saatine ekler, böylece iki bilgisayarın
    // saati farklı olsa da süre doğru olur. (Eski sürümler untilUtc bitiş saatini kullanırdı.)
    public const string YellowCard = "yellowcard";
    public const string Message = "message";      // ekranda mesaj göster (text)
    public const string OpenSite = "opensite";    // tarayıcıda site aç (text)
    public const string Screenshot = "screenshot"; // anlık ekran görüntüsü iste
    public const string Shutdown = "shutdown";    // bilgisayarı kapat
    public const string Restart = "restart";      // yeniden başlat
    public const string Uninstall = "uninstall";  // uygulamayı kaldır
    public const string AccessGranted = "access_granted"; // izin verildi -> giriş ekranını kapat
    public const string AccessDenied = "access_denied";   // izin reddedildi (text: sebep)
    public const string SetCaptureMs = "set_capture_ms";  // otomatik ekran görüntüsü aralığı (text: ms)
    public const string SetUnlockCode = "set_unlock_code"; // kilit açma kodunu değiştir (text: kod)
    public const string CollectFiles = "collect_files";   // "Öğretmene Gönder" klasöründekileri gönder
    // Masaüstündeki Kürsü klasörünün İÇİNDEKİLERİN HEPSİNİ sil (klasörler boş olarak kalır) (1.4.4+).
    public const string CleanFolders = "clean_folders";
    // Bilgisayar açılınca Kürsü klasörü boşaltılsın mı (text: "1" / "0") (1.4.4+).
    public const string SetCleanOnStart = "set_clean_on_start";
    // Öğretmen 15 sn'de bir gönderir: öğrenci, sessiz kalan (kopmuş) bağlantıyı anlayıp yeniden bağlanır.
    public const string Ping = "ping";
    // Ses: öğrenci hoparlörünü kapat (açamaz, 1 sn'de bir yeniden kapatılır) / serbest bırak.
    public const string MuteOn = "mute_on";
    public const string MuteOff = "mute_off";
    public const string HelpDone = "help_done"; // öğretmen yardım isteğini kapattı
    // Az önce (FilePurpose.Update ile) gönderilen KursuKurulum.exe'yi kur. text: imza (base64).
    public const string ApplyUpdate = "apply_update";
    // Etkinlik kaydını gönder (text: gün "yyyy-MM-dd"). Öğrenci dosyayı FilePurpose.Activity ile yollar (1.4.7+).
    public const string GetActivity = "get_activity";

    // Ekranımı yansıt: ajan tam ekran yansıtma penceresini açar, gelen Frame'leri gösterir.
    public const string ProjectStart = "project_start";
    public const string ProjectStop = "project_stop";
    // Canlı izleme: ajan ekran görüntüsünü sık ve büyük gönderir (text: aralık ms).
    public const string LiveStart = "live_start";
    public const string LiveStop = "live_stop";
    // Uzaktan kontrol: ajan gelen InputEvent'leri uygular ve ekranda uyarı gösterir.
    public const string RemoteStart = "remote_start";
    public const string RemoteStop = "remote_stop";
}

// Kilit açma kodu kuralı: yalnızca rakam, 4–8 hane. Sunucu ve ajan aynı kuralı kullanır.
public static class UnlockCodeRule
{
    public const int MinLength = 4;
    public const int MaxLength = 8;

    public static bool IsValid(string? code) =>
        code is not null && code.Length >= MinLength && code.Length <= MaxLength && code.All(char.IsAsciiDigit);
}
