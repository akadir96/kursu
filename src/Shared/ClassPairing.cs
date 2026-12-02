using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ClassroomControl.Shared;

// İsteğe bağlı SINIF KODU: (1) aynı ağdaki sınıflar karışmasın, (2) sahte öğretmen konsolu
// (ör. öğrencinin kendi dizüstüne "Öğretmen" kurması) öğrencilere komut veremesin, ekranlarını göremesin.
//
// Nasıl?
//  - Koddan (PBKDF2, 200 bin tur) deterministik bir P-256 anahtar çifti türetilir.
//  - ÖĞRENCİ bilgisayarı yalnız AÇIK anahtarı saklar (Program Files\Kursu\Ogrenci\sinif.json, salt okunur).
//    Kodun kendisi öğrenci bilgisayarında hiç bulunmaz; dosyayı okuyan öğrenci konsol taklit edemez.
//  - ÖĞRETMEN kodu bilir, gizli anahtarı bellekte türetir. Duyuruda yalnız kısa "etiket" (açık anahtarın
//    özeti) yayınlanır: öğrenci yalnız etiketi kendisininkiyle aynı konsola bağlanır.
//  - Bağlanınca öğrenci rastgele bir sayı (nonce) yollar; öğretmen onu imzalamalıdır. İmza geçmezse
//    öğrenci bağlantıyı keser ve o konsolu bir süre yok sayar.
//  - Kod boşsa: eski davranış (aynı ağdaki her öğretmen konsoluna bağlanır).
public static class ClassPairing
{
    private static readonly byte[] Salt = Encoding.UTF8.GetBytes("Kursu-sinif-kodu-v1");
    private static readonly byte[] Context = Encoding.UTF8.GetBytes("Kursu-ogretmen-dogrulama-v1|");
    public const string FileName = "sinif.json";

    public static string Normalize(string? code) => (code ?? "").Trim().ToUpperInvariant();

    // Koddan gizli anahtar (yalnız öğretmen ve kurulum kullanır).
    public static ECDsa DeriveKey(string code)
    {
        var d = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(Normalize(code)), Salt, 200_000, HashAlgorithmName.SHA256, 32);
        for (var i = 0; ; i++)
        {
            try { return ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, D = d }); }
            catch (CryptographicException) when (i < 8) { d = SHA256.HashData(d); } // eğri sınırı dışı (çok nadir)
        }
    }

    public static byte[] PublicKeyFromCode(string code)
    {
        using var k = DeriveKey(code);
        return k.ExportSubjectPublicKeyInfo();
    }

    // Duyurulan kısa etiket (açık anahtarın özeti; kodu ele vermez).
    public static string Tag(byte[] publicKey) => Convert.ToHexString(SHA256.HashData(publicKey), 0, 8).ToLowerInvariant();

    public static byte[] Sign(ECDsa key, byte[] nonce) => key.SignData(Context.Concat(nonce).ToArray(), HashAlgorithmName.SHA256);

    public static bool Verify(byte[] publicKey, byte[] nonce, byte[]? signature)
    {
        if (signature is null) return false;
        try
        {
            using var k = ECDsa.Create();
            k.ImportSubjectPublicKeyInfo(publicKey, out _);
            return k.VerifyData(Context.Concat(nonce).ToArray(), signature, HashAlgorithmName.SHA256);
        }
        catch { return false; }
    }

    // ---- Dosya: program klasöründe sinif.json ----
    // Öğrenci: {"publicKey": "<base64>"}   Öğretmen: {"code": "LAB1"}
    private sealed record Stored(string? PublicKey, string? Code);

    public static byte[]? LoadStudentKey(string dir)
    {
        try
        {
            var s = JsonSerializer.Deserialize<Stored>(File.ReadAllText(Path.Combine(dir, FileName)));
            return string.IsNullOrEmpty(s?.PublicKey) ? null : Convert.FromBase64String(s.PublicKey);
        }
        catch { return null; }
    }

    public static string? LoadTeacherCode(string dir)
    {
        try
        {
            var s = JsonSerializer.Deserialize<Stored>(File.ReadAllText(Path.Combine(dir, FileName)));
            return string.IsNullOrWhiteSpace(s?.Code) ? null : Normalize(s.Code);
        }
        catch { return null; }
    }

    public static void SaveStudent(string dir, string code)
        => File.WriteAllText(Path.Combine(dir, FileName), JsonSerializer.Serialize(new Stored(Convert.ToBase64String(PublicKeyFromCode(code)), null)));

    public static void SaveTeacher(string dir, string code)
        => File.WriteAllText(Path.Combine(dir, FileName), JsonSerializer.Serialize(new Stored(null, Normalize(code))));
}

// Öğretmenden ajana: bağlantının ilk mesajı, ajanın nonce'unun imzası.
public record AuthProof([property: System.Text.Json.Serialization.JsonPropertyName("signature")] string SignatureBase64);
