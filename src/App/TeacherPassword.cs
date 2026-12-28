using System.Security.Cryptography;
using System.Text;

namespace ClassroomControl.App;

// Öğretmen uygulamasını kurmak için şifre (öğrenciler öğretmen konsolu kurmasın).
//
// Kodda şifrenin kendisi değil, tuzlu PBKDF2 özeti durur ("tuz:özet", onaltılık).
// Şifreyi değiştirmek için yeni özet üretip Stored'u değiştirin.
// Not: bu bir caydırıcıdır; sınıfı asıl koruyan sınıf kodudur (ClassPairing).
public static class TeacherPassword
{
    private const int Iterations = 200_000;

    private const string Stored = "989DADCCCEF5B9BE40C907EB547A8805:AD0BB8B8CF64E6FA7FF14875B5B54CF3096C2582F04D315BCA6261965410B3C4";

    public static bool Required => !string.IsNullOrWhiteSpace(Stored);

    public static bool Check(string? password)
    {
        if (!Required) return true;
        if (string.IsNullOrEmpty(password)) return false;
        try
        {
            var parts = Stored.Split(':');
            var salt = Convert.FromHexString(parts[0]);
            var expected = Convert.FromHexString(parts[1]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, Iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch { return false; }
    }

    // Öğrenci uygulamasını elle kaldırma: konsoldaki kilit açma kodu (bkz. RemovalCode).
    // Bilgisayarda kayıtlı kod yoksa (uygulama hiç açılmadıysa) öğretmen kurulum şifresi geçer.
    public static bool CheckRemoval(string? code) => Shared.RemovalCode.Check(code) ?? Check(code);

    // Kurulum ekranından yönetici sürecine şifreyi komut satırında göstermeden aktarmak için.
    public static string WriteTempFile(string password)
    {
        var f = Path.Combine(Path.GetTempPath(), $"kursu-sifre-{Guid.NewGuid():N}.txt");
        File.WriteAllText(f, password);
        return f;
    }

    // Dosyayı okur ve hemen siler.
    public static string? ReadAndDelete(string? file)
    {
        if (string.IsNullOrEmpty(file)) return null;
        try { return File.ReadAllText(file); }
        catch { return null; }
        finally { try { File.Delete(file); } catch { } }
    }
}
