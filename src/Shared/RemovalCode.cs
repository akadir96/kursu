using System.Security.Cryptography;
using System.Text;

namespace ClassroomControl.Shared;

// Öğrenci uygulamasını elle kaldırırken sorulan kod = öğretmenin konsolda belirlediği kilit açma kodu.
// Öğrenci uygulaması kodun tuzlu özetini ProgramData\Kursu'ya yazar; kaldırma ekranı oradan denetler
// (yönetici hesabı öğrencinin kendi ayar dosyasını göremeyebilir).
// Not: caydırıcıdır; yönetici yetkisi olan bir öğrenci dosyayı değiştirebilir.
public static class RemovalCode
{
    private const int Iterations = 100_000;

    private static string DefaultPath => Path.Combine(MachinePaths.DataDir, "kaldirma-kodu.txt");

    // Kod zaten kayıtlıysa yazmaz.
    public static void Save(string code, string? path = null)
    {
        path ??= DefaultPath;
        if (Check(code, path) == true) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var salt = RandomNumberGenerator.GetBytes(16);
            File.WriteAllText(path, Convert.ToHexString(salt) + ":" + Convert.ToHexString(Hash(code, salt)));
        }
        catch { }
    }

    public static bool Exists(string? path = null) => File.Exists(path ?? DefaultPath);

    // null: kayıtlı kod yok ya da okunamıyor.
    public static bool? Check(string? code, string? path = null)
    {
        try
        {
            var parts = File.ReadAllText(path ?? DefaultPath).Trim().Split(':');
            var expected = Convert.FromHexString(parts[1]);
            if (expected.Length != 32) return null;
            return CryptographicOperations.FixedTimeEquals(Hash(code ?? "", Convert.FromHexString(parts[0])), expected);
        }
        catch { return null; }
    }

    private static byte[] Hash(string code, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(code), salt, Iterations, HashAlgorithmName.SHA256, 32);
}