# Scrimshot uygulama ikonunu (çok boyutlu, PNG sıkıştırmalı .ico) üretir.
# Ayrıca Linux paketi için PNG ikonlar (hicolor boyutları) yazar.
# Kullanım:  pwsh -File tools/generate-icon.ps1
param(
    [string]$OutFile = (Join-Path $PSScriptRoot '..\src\Scrimshot.Windows\Assets\Scrimshot.ico'),
    [string]$PngDir = (Join-Path $PSScriptRoot '..\src\Scrimshot.Linux\Assets\icons')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-RoundedRectPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function New-IconPng([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    # Zemin: sıcak grafit, hafif yuvarlatılmış kare, 1 px açık iç kenar
    $pad = [Math]::Max(0.5, $size * 0.03)
    $s = $size - 2 * $pad
    $bg = New-RoundedRectPath $pad $pad $s $s ([Math]::Max(1.5, $s * 0.16))
    $brush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 30, 28, 26))
    $g.FillPath($brush, $bg)
    if ($size -ge 32) {
        $edge = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 64, 59, 54), [Math]::Max(1.0, $size / 64))
        $g.DrawPath($edge, $bg)
        $edge.Dispose()
    }

    # Seçim köşeleri: köz turuncusu, kare uçlu "L" braketler
    $ember = [System.Drawing.Color]::FromArgb(255, 242, 112, 29)
    $thick = [Math]::Max(1.4, $size * 0.072)
    $pen = New-Object System.Drawing.Pen($ember, $thick)
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Square
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Square
    $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Miter
    $m = $size * 0.22        # braket dış kenarı
    $len = $size * 0.19      # braket kolu uzunluğu
    $a = $m; $b = $size - $m
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((New-Object System.Drawing.PointF($a, ($a + $len))), (New-Object System.Drawing.PointF($a, $a)), (New-Object System.Drawing.PointF(($a + $len), $a))))
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((New-Object System.Drawing.PointF(($b - $len), $a)), (New-Object System.Drawing.PointF($b, $a)), (New-Object System.Drawing.PointF($b, ($a + $len)))))
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((New-Object System.Drawing.PointF($b, ($b - $len))), (New-Object System.Drawing.PointF($b, $b)), (New-Object System.Drawing.PointF(($b - $len), $b))))
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((New-Object System.Drawing.PointF(($a + $len), $b)), (New-Object System.Drawing.PointF($a, $b)), (New-Object System.Drawing.PointF($a, ($b - $len)))))

    # Merkez: dört köşeli kıvılcım (örsten sıçrayan kıvılcım)
    $cx = $size / 2; $cy = $size / 2
    $r = [Math]::Max(2.2, $size * 0.13)     # uzun kol
    $w = [Math]::Max(0.8, $size * 0.035)    # bel genişliği
    $spark = [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF($cx, ($cy - $r))),
        (New-Object System.Drawing.PointF(($cx + $w), ($cy - $w))),
        (New-Object System.Drawing.PointF(($cx + $r), $cy)),
        (New-Object System.Drawing.PointF(($cx + $w), ($cy + $w))),
        (New-Object System.Drawing.PointF($cx, ($cy + $r))),
        (New-Object System.Drawing.PointF(($cx - $w), ($cy + $w))),
        (New-Object System.Drawing.PointF(($cx - $r), $cy)),
        (New-Object System.Drawing.PointF(($cx - $w), ($cy - $w))))
    $sparkBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 255, 214, 160))
    $g.FillPolygon($sparkBrush, $spark)

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $sparkBrush.Dispose(); $pen.Dispose(); $brush.Dispose(); $bg.Dispose(); $g.Dispose(); $bmp.Dispose()
    return , $ms.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = foreach ($sz in $sizes) { , (New-IconPng $sz) }

$dir = Split-Path -Parent $OutFile
if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Force $dir | Out-Null }

$fs = [System.IO.File]::Create($OutFile)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]; $data = $images[$i]
    $dim = if ($sz -ge 256) { 0 } else { $sz }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$data.Length); $bw.Write([UInt32]$offset)
    $offset += $data.Length
}
foreach ($data in $images) { $bw.Write($data) }
$bw.Dispose()
Write-Host "Ikon yazildi: $OutFile"

# Linux: hicolor tema boyutlarında ayrı PNG dosyaları
New-Item -ItemType Directory -Force $PngDir | Out-Null
foreach ($sz in 16, 24, 32, 48, 64, 128, 256, 512) {
    [System.IO.File]::WriteAllBytes((Join-Path $PngDir "scrimshot-$sz.png"), (New-IconPng $sz))
}
Write-Host "PNG ikonlar yazildi: $PngDir"
