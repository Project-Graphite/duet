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
    $s = $size / 64.0
    $paper = [System.Drawing.Color]::FromArgb(0x0C, 0x0C, 0x0E)
    $muted = [System.Drawing.Color]::FromArgb(0x8B, 0x8B, 0x95)
    $ink = [System.Drawing.Color]::FromArgb(0xE8, 0xE8, 0xEA)

    $g.FillPath((New-Object System.Drawing.SolidBrush $paper), (New-RoundedPath 0 0 $size $size (14 * $s)))
    $stroke = [Math]::Max(1.6, 5 * $s)
    foreach ($hexagon in @(@(25.75, $muted), @(38.25, $ink))) {
        $cx = $hexagon[0]
        $points = foreach ($angle in 0, 60, 120, 180, 240, 300) {
            $radians = $angle * [Math]::PI / 180
            New-Object System.Drawing.PointF ([float](($cx + 12.5 * [Math]::Cos($radians)) * $s)), ([float]((32 + 12.5 * [Math]::Sin($radians)) * $s))
        }
        $pen = New-Object System.Drawing.Pen $hexagon[1], $stroke
        $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
        $g.DrawPolygon($pen, [System.Drawing.PointF[]]$points)
    }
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
