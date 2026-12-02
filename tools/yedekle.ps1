# Kürsü projesinin tarihli yedeğini alır (git kurulu olmadığı için basit yedek).
# Çıktı: Belgeler\KursuYedek\Kursu-YYYY-AA-GG_SS-DD.zip  (bin/obj/dist hariç; kaynak kod, tasarım, belgeler)
#
# Kullanım (proje klasöründe):  powershell -ExecutionPolicy Bypass -File .\tools\yedekle.ps1
#
# ÖNEMLİ: İmza anahtarı (%USERPROFILE%\.kursu\private.pem) bu yedeğe BİLEREK KONMAZ (gizli).
# Onu ayrıca bir USB belleğe kopyalayın ve kimseyle paylaşmayın.
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$dest = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "KursuYedek"
New-Item -ItemType Directory -Force $dest | Out-Null

$stamp = Get-Date -Format "yyyy-MM-dd_HH-mm"
$zip = Join-Path $dest "Kursu-$stamp.zip"
$tmp = Join-Path ([IO.Path]::GetTempPath()) "kursu-yedek-$stamp"
if (Test-Path $tmp) { Remove-Item $tmp -Recurse -Force }

# bin, obj, dist, .vs klasörlerini atlayarak kopyala
robocopy $root $tmp /E /XD bin obj dist .vs /NFL /NDL /NJH /NJS /NP | Out-Null
Compress-Archive -Path (Join-Path $tmp "*") -DestinationPath $zip -Force
Remove-Item $tmp -Recurse -Force

$size = (Get-Item $zip).Length / 1MB
"Yedek alındı: $zip  ({0:n1} MB)" -f $size
"Son 5 yedek:"
Get-ChildItem $dest -Filter "Kursu-*.zip" | Sort-Object LastWriteTime -Descending | Select-Object -First 5 | ForEach-Object { "  " + $_.Name }
