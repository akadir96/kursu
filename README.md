# Kürsü Sınıf Yönetim Sistemi

Okul bilgisayar laboratuvarları için açık kaynak sınıf yönetim uygulaması (C# / .NET 8, WinForms).

**⬇ [Kürsü'yü indir (son sürüm)](https://github.com/akadir96/kursu/releases/latest)** — `KursuKurulum.exe` dosyasını
indirip çalıştırın, **Öğrenci** ya da **Öğretmen** seçin.

Kürsü, Bilgisayar Öğretmeni **Abdulkadir Yavuz** tarafından, kendi sınıfının ihtiyaçlarından yola
çıkılarak C# dilinde hazırlanmıştır.

Amacı, her okulun **ücretsiz ve reklamsız** kullanabileceği, **öğrenci gizliliğine saygılı** bir sınıf
yönetim sistemi sunmaktır. Hiçbir veri internete gönderilmez; her şey okulun kendi ağında kalır.
Kodunu inceleyebilir, geliştirebilir, başka okullarla paylaşabilirsiniz.

*Öğretmenden öğretmenlere — iyi dersler!*

İki parçadan oluşur ve **aynı yerel ağda (LAN)** çalışır:

- **Öğretmen konsolu** — öğretmen bilgisayarında; sınıftaki bilgisayarları tek ekrandan yönetir.
- **Öğrenci ajanı** — öğrenci bilgisayarlarında görünür bir tepsi uygulaması olarak çalışır.

## Özellikler

- Kilitleme / kilidi açma ve **sarı kart** (geri sayımlı süreli kilit)
- **Ekran yansıtma**: tüm ekran, ekranın bir bölümü (tam ekran) ya da bir bölümü pencere olarak
- Öğrenci ekran görüntüleri ızgarası (ayarlanabilir sıklıkta)
- Öğretmen–öğrenci **sohbet** ve öğrenciden **yardım isteği**
- Öğrenci bilgisayarlarında **ses kapatma**
- **Uzaktan kontrol** (fare/klavye)
- **Dosya paylaşımı**: öğrenci masaüstündeki `Kürsü` klasörü (öğretmenden gelenler / öğretmene gönder)
- **Uzaktan güncelleme** (yeni kurulum dosyasını konsoldan tüm öğrencilere gönderme)
- **Wake-on-LAN** ile toplu açma
- **Sınıf kodu** ile eşleştirme (aynı ağda birden çok sınıf/konsol varsa öğrenciler yalnız kendi
  öğretmeninin konsoluna bağlanır)

Sabit IP gerekmez: öğretmen konsolu UDP 47000 ile kendini duyurur, ajanlar bulup TCP 47001 ile bağlanır.

## Gizlilik ve şeffaflık

- Öğrenci bilgisayarında bir **giriş ekranı** açılır; burada KVKK **aydınlatma metni** bulunur.
  Ajan gizli çalışmaz, tepside görünür. Veri sorumlusu okuldur.
- Uygulama **yalnız yerel alt ağda** çalışır; kurulumun eklediği güvenlik duvarı kuralları
  `remoteip=localsubnet` ile sınırlıdır.
- Bulut hizmeti yoktur; **hiçbir veri yerel ağın dışına çıkmaz**.

> Not: Bazı okul Wi-Fi ağlarında "client isolation" açıktır; cihazlar birbirini göremez ve keşif
> çalışmaz. Bu durumda ağ yöneticisinden ayarı sınıf ağı için kapatmasını isteyin.

## Gereksinimler

- Windows 10 / 11
- Derlemek için: .NET 8 SDK (kurulum dosyası .NET'i içinde taşır; hedef bilgisayarda bir şey gerekmez)

## Derleme ve kurulum

Proje klasöründe:

```
powershell -ExecutionPolicy Bypass -File .\build-installer.ps1
```

Çıktı tek bir dosyadır: `dist\KursuKurulum.exe`. Bu dosyayı her bilgisayarda çalıştırıp
**Öğrenci** ya da **Öğretmen** rolünü seçin (kurulum yönetici izni ister).

Geliştirme sırasında öğrenci rolünü kurmadan denemek için:

```
KursuKurulum.exe --role ogrenci --test
```

(`--test` modunda Windows açılışına ekleme ve izleyici süreç yoktur.)

## Güncelleme imzalama (isteğe bağlı)

Uzaktan güncelleme imzasız da çalışır (konsol ve ajan dosyanın Kürsü kurulum dosyası olduğunu
ve sürümünü denetler). İsterseniz güncellemeleri RSA ile imzalayabilirsiniz; imza gelirse ajan
doğrular, geçersizse reddeder.

İlk kurulum (bir kez):

```
dotnet run --project tools/Signer -- genkey
```

Bu `private.pem` ve `public.pem` üretir. `private.pem` dosyasını
`%USERPROFILE%\.kursu\private.pem` konumuna taşıyın; `public.pem` içeriğini
`src/Shared/UpdateKey.cs` içine koyun. Kendi sürümünüzü dağıtıyorsanız kendi anahtarınızı
üretmeniz gerekir.

> **Gizli anahtar (`private.pem`) ASLA depoya eklenmemelidir.** Proje klasörünün dışında durur;
> `.gitignore` da `*.pem` dosyalarını dışlar.

Anahtar yerindeyse `build-installer.ps1` kurulum dosyasının yanına `KursuKurulum.exe.sig` üretir.

## Öneri ve istek

Öneri, istek ve hata bildirimleri için: **kursu.sinif@gmail.com**

GitHub hesabınız varsa [Issues](https://github.com/akadir96/kursu/issues) bölümüne de yazabilirsiniz.
Kürsü işinize yaradıysa sayfanın üstündeki ⭐ **Star** düğmesiyle destek olabilirsiniz.

## Lisans

Telif hakkı © 2026 Abdulkadir Yavuz.

Kürsü, **GNU Genel Kamu Lisansı sürüm 3 (GPL-3.0-or-later)** ile dağıtılır; tam metin [LICENSE](LICENSE) dosyasındadır.

Kısaca: Kürsü'yü özgürce kullanabilir, inceleyebilir, değiştirebilir ve dağıtabilirsiniz. Değiştirilmiş
bir sürümü dağıtırsanız, onun kaynak kodunu da aynı lisansla açmanız gerekir. Yazılım "olduğu gibi",
hiçbir garanti olmadan sunulur. (Bu özet bilgilendirme amaçlıdır; bağlayıcı olan LICENSE metnidir.)
