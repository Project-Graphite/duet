$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

function New-RoundedPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $path
}

function New-Frame([int]$size) {
    $bitmap = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $s = $size / 32.0
    $paper = [System.Drawing.Color]::FromArgb(0x0C, 0x0C, 0x0E)
    $ink = [System.Drawing.Color]::FromArgb(0xE8, 0xE8, 0xEA)

    $g.FillPath((New-Object System.Drawing.SolidBrush $paper), (New-RoundedPath 0 0 $size $size (7 * $s)))
    $stroke = [Math]::Max(1.5, 2.2 * $s)
    $pen = New-Object System.Drawing.Pen $ink, $stroke
    $g.DrawPath($pen, (New-RoundedPath (4.5 * $s) (7 * $s) (18 * $s) (13 * $s) (2.2 * $s)))
    $g.DrawLine($pen, (9.5 * $s), (24.5 * $s), (14 * $s), (24.5 * $s))

    $g.FillPath((New-Object System.Drawing.SolidBrush $paper), (New-RoundedPath (16 * $s) (10.5 * $s) (12.5 * $s) (18.5 * $s) (2.8 * $s)))
    $g.FillPath((New-Object System.Drawing.SolidBrush $ink), (New-RoundedPath (17.8 * $s) (12.3 * $s) (8.9 * $s) (14.9 * $s) (1.8 * $s)))
    $g.FillEllipse((New-Object System.Drawing.SolidBrush $paper), (21.1 * $s), (23.6 * $s), (2.3 * $s), (2.3 * $s))
    $g.Dispose()
    $stream = New-Object System.IO.MemoryStream
    $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
    , $stream.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$frames = $sizes | ForEach-Object { , (New-Frame $_) }
$out = New-Object System.IO.MemoryStream
$writer = New-Object System.IO.BinaryWriter $out
$writer.Write([UInt16]0); $writer.Write([UInt16]1); $writer.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dimension = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $writer.Write([byte]$dimension); $writer.Write([byte]$dimension); $writer.Write([byte]0); $writer.Write([byte]0)
    $writer.Write([UInt16]1); $writer.Write([UInt16]32)
    $writer.Write([UInt32]$frames[$i].Length); $writer.Write([UInt32]$offset)
    $offset += $frames[$i].Length
}
foreach ($frame in $frames) { $writer.Write($frame) }
$writer.Flush()
$target = Join-Path $PSScriptRoot "..\assets\app.ico"
New-Item -ItemType Directory -Force (Split-Path $target) | Out-Null
[System.IO.File]::WriteAllBytes($target, $out.ToArray())
Write-Output "Wrote $((Resolve-Path $target).Path)"
