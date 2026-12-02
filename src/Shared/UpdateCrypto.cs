using System.Security.Cryptography;

namespace ClassroomControl.Shared;

// Güncelleme dosyasının gerçekten geliştirici tarafından imzalandığını doğrular.
// Özel anahtar yalnızca geliştiricide durur; açık anahtar ajana gömülür.
// Ajan, imzayı açık anahtarla doğrulamadan güncellemeyi KURMAZ.
public static class UpdateCrypto
{
    // Veriyi özel anahtarla imzalar (imzalama aracı kullanır).
    public static byte[] Sign(byte[] data, string privateKeyPem)
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(privateKeyPem);
        return rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    }

    // İmzayı açık anahtarla doğrular (ajan kurulumdan önce çağırır).
    public static bool Verify(byte[] data, byte[] signature, string publicKeyPem)
    {
        try
        {
            using var rsa = RSA.Create();
            rsa.ImportFromPem(publicKeyPem);
            return rsa.VerifyData(data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }
        catch
        {
            return false;
        }
    }

    // Yeni bir anahtar çifti üretir (bir kez, imzalama aracıyla).
    public static (string privatePem, string publicPem) NewKeyPair()
    {
        using var rsa = RSA.Create(3072);
        return (rsa.ExportPkcs8PrivateKeyPem(), rsa.ExportSubjectPublicKeyInfoPem());
    }
}
