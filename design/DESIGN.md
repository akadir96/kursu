# Tasarım referansı

Bu klasördeki `.dc.html` dosyaları, sohbet oturumunda Claude Design tuvalinde
çizilen ekran tasarımlarının kaynağıdır. Özel bir biçim (`x-dc`) kullanırlar ama
içlerindeki satır içi stiller (renk, boşluk, ölçü) doğrudan okunabilir ve WinForms'a
çevrilebilir. Referans amaçlıdır; uygulamada derlenmez.

## Ekranlar
- `Main.dc.html` — Öğretmen konsolu (KOYU tema). Üst araç çubuğu, bilgisayar ızgarası
  (küçük ekran görüntüleri), sağ panel (izin istekleri), sağ tık menüsü, alt durum çubuğu.
- `Giris.dc.html` — Öğrenci giriş ekranı (GÜNDÜZ tema). Solda saat/tarih, sağda ad
  girişi (en çok 13 karakter) + "Öğretmenden izin iste" + kilit açma kodu + "!" KVKK.
- `SariKart.dc.html` — Süreli kilit ekranı, geri sayım + ilerleme çubuğu.
- `Ayarlar.dc.html` — Toplam PC sayısı, kilit açma kodu, tema, ekran görüntüsü sıklığı,
  hepsinden kaldır (onaylı).

## Renk paleti (koyu tema — öğretmen)
Bunlar `src/Server/Theme.cs` içine zaten aktarıldı:
- Arka plan (Bg): #0F141A
- Panel: #161D25
- Kenarlık (Border): #222B36
- Metin (Text): #E6EDF3
- Soluk metin (Muted): #9AA4AF
- Mavi (birincil): #2563EB
- Yeşil (bağlı/onay): #22C55E
- Sarı (sarı kart): #F5B301
- Kırmızı (kaldır/kapat): #DC2626

## Renk paleti (gündüz tema — öğrenci)
- Arka plan: #F4F6F9
- Kart: #FFFFFF
- Metin: #111827
- Soluk metin: #4B5563
- Mavi (birincil): #2563EB
- Bilgilendirme ünlemi kenarlığı: #F59E0B
- Sarı kart arka planı: #FFFBEB, vurgu #92400E

## Tipografi / ölçü
- Yazı tipi: Segoe UI (Windows varsayılanı; tasarımda Inter kullanıldı, eşdeğer).
- Köşe yuvarlaklığı: kartlar ~12px, düğmeler ~10px.
- Düğme yüksekliği: 44px (dokunma hedefi).
- Izgara kutusu: ~180px geniş, küçük görüntü ~100px yüksek.

## Durum notu (2026-11-25)
Dört ekran bu tasarıma göre yeniden yapıldı: `MainForm`, `SettingsForm`, `LoginForm`, `LockForm`.
- Ortak çizim parçaları: `src/UiKit/UiKit.cs` (yuvarlak kart `RoundPanel`, düğme
  `RoundButton` + çizgi ikonlar `Glyph`, durum hapı `Chip`, `RoundTextBox`, koyu menü).
  Bu dosya Server ve Agent'a `<Compile Include Link>` ile eklenir. Ölçüler `Ui.Px(cssPx)`
  ile CSS pikselinden ekran ölçeğine çevrilir.
- Renkler: koyu tema `src/Server/Theme.cs`, gündüz tema `src/Agent/DayTheme.cs`.
- Izgara kutusu `src/Server/PcTile.cs` kendi çizer, her yenilemede yeniden kurulmaz.
- 1.2.0 ile eklendi: Ekranımı yansıt (üst çubuk), Güncelle (Ayarlar › Güncelleme), Dosyalar.
  Tasarımda olup kodda henüz olmayanlar (düğme konmadı): Uzaktan kontrol, Sohbet, Yardım istekleri,
  Gruplar, Görünüm (tema) seçimi, tek öğrencinin ekranını sınıfa yansıtma.
  Bunlar eklendikçe tasarımdaki yerlerine konmalı.
- Okul logosu/adı ayarı yok; öğrenci ekranlarında logo yerine "Sınıf Kontrol" markası,
  altta PC adı gösteriliyor.

## Tuvali tarayıcıda görmek
`.dc.html` dosyaları özel biçim olduğu için tek başına tarayıcıda tam
görünmeyebilir. Birebir görüntü gerekirse, sohbetteki Claude Design tuvalinden
PDF/PNG olarak dışa aktarıp bu klasöre koyun; Claude Code görüntüyü okuyabilir.
