# Zeichnet das Frame-Loadout-Symbol (Rahmen + Frametime-Kurve) mit Windows-Bordmitteln
# und schreibt:
#   - src\FrameLoadout\Assets\FrameLoadout.ico  (16, 20, 24, 32, 40, 48, 64, 128, 256 Pixel)
#   - logo\frame-loadout-symbol-512.png / -256.png  (für README und Dokumente)
# Kleine Größen bekommen dickere Linien und eine vereinfachte Kurve, damit sie scharf bleiben.

Add-Type -AssemblyName System.Drawing

$root   = Split-Path $PSScriptRoot
$icoOut = Join-Path $root "src\FrameLoadout\Assets\FrameLoadout.ico"
$logoDir = Join-Path $root "logo"
New-Item -ItemType Directory -Force (Split-Path $icoOut) | Out-Null

$bg     = [System.Drawing.Color]::FromArgb(255, 0x15, 0x17, 0x1B)
$orange = [System.Drawing.Color]::FromArgb(255, 0xD8, 0x8A, 0x35)
$blue   = [System.Drawing.Color]::FromArgb(255, 0x36, 0xC2, 0xFF)

function New-Pen($color, [float]$width) {
    $p = New-Object System.Drawing.Pen($color, $width)
    $p.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $p.EndCap   = [System.Drawing.Drawing2D.LineCap]::Round
    $p.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    return $p
}

function Get-Points([float[]]$xy) {
    $pts = @()
    for ($i = 0; $i -lt $xy.Length; $i += 2) { $pts += New-Object System.Drawing.PointF($xy[$i], $xy[$i + 1]) }
    return [System.Drawing.PointF[]]$pts
}

function New-SymbolBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.ScaleTransform($size / 100.0, $size / 100.0)

    # Stufen: groß (ab 48 px), mittel (24-40 px), klein (16-20 px)
    if ($size -ge 48)     { $a = 20; $b = 38; $frameW = 8;  $lineW = 6;  $line = 28,60, 40,60, 45,55, 50,62, 56,30, 62,62, 67,56, 72,56; $rad = 22 }
    elseif ($size -ge 24) { $a = 18; $b = 38; $frameW = 11; $lineW = 9;  $line = 29,60, 44,58, 54,29, 64,58, 71,58; $rad = 20 }
    else                  { $a = 17; $b = 40; $frameW = 13; $lineW = 12; $line = 31,62, 52,29, 69,62; $rad = 18 }
    $c = 100 - $a; $d = 100 - $b

    # dunkle, abgerundete Kachel
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $r2 = $rad * 2
    $path.AddArc(0, 0, $r2, $r2, 180, 90)
    $path.AddArc(100 - $r2, 0, $r2, $r2, 270, 90)
    $path.AddArc(100 - $r2, 100 - $r2, $r2, $r2, 0, 90)
    $path.AddArc(0, 100 - $r2, $r2, $r2, 90, 90)
    $path.CloseFigure()
    $brush = New-Object System.Drawing.SolidBrush($bg)
    $g.FillPath($brush, $path)

    # orange Rahmen-Ecken
    $pen = New-Pen $orange $frameW
    $g.DrawLines($pen, (Get-Points @($a,$b, $a,$a, $b,$a)))
    $g.DrawLines($pen, (Get-Points @($d,$a, $c,$a, $c,$b)))
    $g.DrawLines($pen, (Get-Points @($c,$d, $c,$c, $d,$c)))
    $g.DrawLines($pen, (Get-Points @($b,$c, $a,$c, $a,$d)))

    # blaue Frametime-Kurve
    $pen2 = New-Pen $blue $lineW
    $g.DrawLines($pen2, (Get-Points $line))

    $pen.Dispose(); $pen2.Dispose(); $brush.Dispose(); $path.Dispose(); $g.Dispose()
    return $bmp
}

function Get-PngBytes($bmp) {
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    return $ms.ToArray()
}

# 32-Bit-Bitmap im ICO-Format (von unten nach oben, doppelte Höhe, leere UND-Maske)
function Get-DibBytes($bmp) {
    $w = $bmp.Width; $h = $bmp.Height
    $rect = New-Object System.Drawing.Rectangle(0, 0, $w, $h)
    $data = $bmp.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $stride = $data.Stride
    $pixels = New-Object byte[] ($stride * $h)
    [System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $pixels, 0, $pixels.Length)
    $bmp.UnlockBits($data)

    $maskStride = [int]([Math]::Ceiling($w / 32.0) * 4)
    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter($ms)
    $bw.Write([int]40); $bw.Write([int]$w); $bw.Write([int]($h * 2))
    $bw.Write([int16]1); $bw.Write([int16]32); $bw.Write([int]0)
    $bw.Write([int]($w * $h * 4 + $maskStride * $h))
    $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0)
    for ($y = $h - 1; $y -ge 0; $y--) { $bw.Write($pixels, $y * $stride, $w * 4) }
    $bw.Write((New-Object byte[] ($maskStride * $h)))
    $bw.Flush()
    return $ms.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = @()
foreach ($s in $sizes) {
    $bmp = New-SymbolBitmap $s
    if ($s -eq 256) { $images += ,(Get-PngBytes $bmp) } else { $images += ,(Get-DibBytes $bmp) }
    $bmp.Dispose()
}

$fs = [System.IO.File]::Create($icoOut)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([int16]0); $bw.Write([int16]1); $bw.Write([int16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $dim = if ($s -ge 256) { 0 } else { $s }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([int16]1); $bw.Write([int16]32)
    $bw.Write([int]$images[$i].Length); $bw.Write([int]$offset)
    $offset += $images[$i].Length
}
foreach ($img in $images) { $bw.Write([byte[]]$img) }
$bw.Close()
Write-Output "Symbol geschrieben: $icoOut"

foreach ($s in 512, 256) {
    $bmp = New-SymbolBitmap $s
    $file = Join-Path $logoDir "frame-loadout-symbol-$s.png"
    $bmp.Save($file, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    Write-Output "Bild geschrieben: $file"
}

# Kontrollbild: alle Größen nebeneinander, 1:1 und 4-fach vergrößert
$sheet = New-Object System.Drawing.Bitmap(900, 420)
$g = [System.Drawing.Graphics]::FromImage($sheet)
$g.Clear([System.Drawing.Color]::FromArgb(255, 0x2B, 0x2D, 0x31))
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
$x = 10
foreach ($s in 16, 20, 24, 32, 48) {
    $bmp = New-SymbolBitmap $s
    $g.DrawImage($bmp, $x, 10, $s, $s)
    $g.DrawImage($bmp, $x, 80, $s * 4, $s * 4)
    $x += $s * 4 + 20
    $bmp.Dispose()
}
$big = New-SymbolBitmap 128
$g.DrawImage($big, 760, 10, 128, 128)
$big.Dispose()
$g.Dispose()
$sheetFile = Join-Path $logoDir "symbol-kontrolle.png"
$sheet.Save($sheetFile, [System.Drawing.Imaging.ImageFormat]::Png)
$sheet.Dispose()
Write-Output "Kontrollbild: $sheetFile"
