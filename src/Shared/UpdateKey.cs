namespace ClassroomControl.Shared;

// Güncelleme imzasını doğrulamak için GÖMÜLÜ açık anahtar (öğretmen konsolu ve öğrenci tarafı kullanır).
// Eşi olan GİZLİ anahtar yalnızca geliştiricinin bilgisayarında durur: %USERPROFILE%\.kursu\private.pem
// (tools/Signer genkey ile 2026-11-27'de üretildi). build-installer.ps1 kurulum dosyasını onunla imzalar.
// Gizli anahtar kaybolursa uzaktan güncelleme yapılamaz; yeni anahtarla tüm PC'lere elle kurulum gerekir.
public static class EmbeddedKey
{
    public const string PublicPem = """
-----BEGIN PUBLIC KEY-----
MIIBojANBgkqhkiG9w0BAQEFAAOCAY8AMIIBigKCAYEA4earYU3Q6c6K77A2W9og
ap0+e7otJrqWzS+omtzsvvWpxXoYhlEzzgeanmqPTZOKobVXEv8HJNxXjbUsyzgd
n22ad4buWcTI+uBQXZuhHlEy5bRyj8PuSzLN1LKoqewDhs2haJ3y8sQCp9mGFOp1
mdlv4v29a9uNDI37t/fofci8vSa2gRRzygWM3MTc6LRvN8t6/kPNWSegYenFyB5N
+Bjg9mHamL5PNkG1T2u613DaUoJmbobsMAmb+PaCErF5SBa1KrTFC22z2oWd+RQC
ue+n4ROOKOcqkPxQcjxIJIXLj3vTQ/GNoemznlA8pGL5JXUvA55yTlDJVp5ZJCo9
WtBUpTtr6+W1x+twmmLdu2BOZOgSJB9yRTkF+lkbQDMP5CZdPAuuU6cbuSDh9Blu
WuKrJOkIqHTYlMtXV6JYyiLuPcl5o2LMsdGcfMxbxqkTqRZ7IB2xtWFxUTdS0G/p
FYyhF0mS3PGBYlRFbsu604CuYl/RMQQdSoq687fIjaP9AgMBAAE=
-----END PUBLIC KEY-----
""";
}