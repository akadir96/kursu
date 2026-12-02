using ClassroomControl.Shared;

// Güncelleme imzalama aracı. Yalnızca geliştiricinin kendi bilgisayarında çalışır.
//
// Kullanım:
//   dotnet run --project tools/Signer -- genkey
//       -> private.pem ve public.pem üretir. private.pem'i GİZLİ tutun;
//          public.pem içeriğini src/Agent/PublicKey.cs içine yapıştırın.
//
//   dotnet run --project tools/Signer -- sign <exeYolu> private.pem
//       -> <exeYolu>.sig imza dosyasını üretir.
//
// Sunucu konsolunda:  update <exeYolu> <exeYolu>.sig <sürüm>

if (args.Length == 0)
{
    Console.WriteLine("Komutlar: genkey | sign <exe> <private.pem>");
    return;
}

switch (args[0])
{
    case "genkey":
    {
        var (priv, pub) = UpdateCrypto.NewKeyPair();
        File.WriteAllText("private.pem", priv);
        File.WriteAllText("public.pem", pub);
        Console.WriteLine("private.pem ve public.pem üretildi.");
        Console.WriteLine("private.pem'i GİZLİ tutun. public.pem'i PublicKey.cs içine koyun.");
        break;
    }
    case "sign":
    {
        if (args.Length < 3) { Console.WriteLine("Kullanım: sign <exe> <private.pem>"); return; }
        var exe = args[1];
        var priv = File.ReadAllText(args[2]);
        var sig = UpdateCrypto.Sign(File.ReadAllBytes(exe), priv);
        var sigPath = exe + ".sig";
        File.WriteAllBytes(sigPath, sig);
        Console.WriteLine($"İmza yazıldı: {sigPath}");
        break;
    }
    default:
        Console.WriteLine("Bilinmeyen komut. genkey | sign");
        break;
}
