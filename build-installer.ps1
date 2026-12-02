# Kürsü Sınıf Yönetim Sistemi — tek dosyalık kurulum programını üretir.
# Çıktı: dist\KursuKurulum.exe  (.NET kurulu olmayan bilgisayarlarda da çalışır)
#
# Kullanım (proje klasöründe):  powershell -ExecutionPolicy Bypass -File .\build-installer.ps1
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

$out = Join-Path $PSScriptRoot "dist"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }

dotnet publish src\App\App.csproj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true `
    -p:EnableCompressionInSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=none `
    -o $out
if ($LASTEXITCODE -ne 0) { throw "Yayınlama başarısız." }

# Tek dosya dışında kalan yan dosyaları temizle (tek .exe dağıtılır)
Get-ChildItem $out -Exclude "KursuKurulum.exe" | Remove-Item -Recurse -Force   # .sig sonra üretilir

# Uzaktan güncelleme için imza: gizli anahtar yalnız geliştiricinin bilgisayarında (proje dışında).
$key = Join-Path $env:USERPROFILE ".kursu\private.pem"
if (Test-Path $key) {
    dotnet run --project tools\Signer -- sign (Join-Path $out "KursuKurulum.exe") $key
    if ($LASTEXITCODE -ne 0) { throw "İmzalama başarısız." }
} else {
    Write-Warning "İmza anahtarı yok ($key): uzaktan güncelleme için .sig üretilmedi."
}

$exe = Get-Item (Join-Path $out "KursuKurulum.exe")
"Hazır: {0}  ({1:n1} MB)" -f $exe.FullName, ($exe.Length / 1MB)
