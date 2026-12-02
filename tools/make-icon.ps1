# Kürsü uygulama simgesini (src/App/kursu.ico) üretir: mavi yuvarlak kare + beyaz ekran çizgisi.
# Tasarımdaki logo ile aynı (design/Main.dc.html). Yeniden üretmek için: powershell -File tools\make-icon.ps1
param([string]$Out = (Join-Path $PSScriptRoot "..\src\App\kursu.ico"))
Add-Type -AssemblyName System.Drawing

function New-Png([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)
    $r = $size * 0.22
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $w = $size - 1
    $p.AddArc(0, 0, $r * 2, $r * 2, 180, 90); $p.AddArc($w - $r * 2, 0, $r * 2, $r * 2, 270, 90)
    $p.AddArc($w - $r * 2, $w - $r * 2, $r * 2, $r * 2, 0, 90); $p.AddArc(0, $w - $r * 2, $r * 2, $r * 2, 90, 90); $p.CloseFigure()
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(37, 99, 235))), $p)
    # 24'lük ızgarada ekran ikonu, kutunun %60'ına ölçeklenir
    $s = $size * 0.6 / 24; $o = $size * 0.2
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), ([Math]::Max(1.2, 2 * $s))
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'; $pen.LineJoin = 'Round'
    $sr = New-Object System.Drawing.Drawing2D.GraphicsPath
    $x = $o + 3 * $s; $y = $o + 4 * $s; $ww = 18 * $s; $hh = 12 * $s; $rr = 2 * $s * 2
    $sr.AddArc($x, $y, $rr, $rr, 180, 90); $sr.AddArc($x + $ww - $rr, $y, $rr, $rr, 270, 90)
    $sr.AddArc($x + $ww - $rr, $y + $hh - $rr, $rr, $rr, 0, 90); $sr.AddArc($x, $y + $hh - $rr, $rr, $rr, 90, 90); $sr.CloseFigure()
    $g.DrawPath($pen, $sr)
    $g.DrawLine($pen, $o + 8 * $s, $o + 20 * $s, $o + 16 * $s, $o + 20 * $s)
    $g.DrawLine($pen, $o + 12 * $s, $o + 16 * $s, $o + 12 * $s, $o + 20 * $s)
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    return , $ms.ToArray()
}

$sizes = 16, 24, 32, 48, 64, 128, 256
$pngs = foreach ($s in $sizes) { , (New-Png $s) }
$fs = [System.IO.File]::Create($Out); $bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $d = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $bw.Write([byte]$d); $bw.Write([byte]$d); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32); $bw.Write([UInt32]$pngs[$i].Length); $bw.Write([UInt32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($png in $pngs) { $bw.Write($png) }
$bw.Close()
"Simge yazildi: $Out"
