param([Parameter(Mandatory = $true)][string]$OutDir, [Parameter(Mandatory = $true)][string]$Url)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$repository = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
if (Test-Path $OutDir) { Remove-Item $OutDir -Recurse -Force }
New-Item -ItemType Directory -Force $OutDir | Out-Null

$paper = [System.Drawing.Color]::FromArgb(0x0C, 0x0C, 0x0E)
$lineSoft = [System.Drawing.Color]::FromArgb(0x1C, 0x1C, 0x21)
$ink = [System.Drawing.Color]::FromArgb(0xE8, 0xE8, 0xEA)

function Get-Mark {
    $icon = [System.IO.File]::ReadAllBytes((Join-Path $PSScriptRoot "..\assets\app.ico"))
    for ($entry = 0; $entry -lt [BitConverter]::ToUInt16($icon, 4); $entry++) {
        $at = 6 + 16 * $entry
        if ($icon[$at] -eq 0) {
            return New-Object System.Drawing.Bitmap (New-Object System.IO.MemoryStream -ArgumentList $icon, ([BitConverter]::ToInt32($icon, $at + 12)), ([BitConverter]::ToInt32($icon, $at + 8)))
        }
    }
    throw "app.ico has no 256-pixel frame."
}

function New-Canvas([int]$width, [int]$height) {
    $bitmap = New-Object System.Drawing.Bitmap $width, $height
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear($paper)
    $bitmap, $g
}

$mark = Get-Mark

foreach ($size in @(@(202, 386), @(269, 515), @(336, 643), @(403, 772), @(430, 824), @(498, 953), @(534, 1022))) {
    $bitmap, $g = New-Canvas $size[0] $size[1]
    $cx = $size[0] / 2
    $cy = $size[1] * 0.42
    $pen = New-Object System.Drawing.Pen $lineSoft, ([Math]::Max(1, $size[0] / 160))
    $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    foreach ($ring in 1..6) {
        $radius = $size[0] * 0.2 * $ring
        $points = foreach ($angle in 0, 60, 120, 180, 240, 300) {
            $radians = $angle * [Math]::PI / 180
            New-Object System.Drawing.PointF ([float]($cx + $radius * [Math]::Cos($radians))), ([float]($cy + $radius * [Math]::Sin($radians)))
        }
        $g.DrawPolygon($pen, [System.Drawing.PointF[]]$points)
    }
    $side = $size[0] * 0.68
    $g.DrawImage($mark, [float]($cx - $side / 2), [float]($cy - $side / 2), [float]$side, [float]$side)
    $g.Dispose()
    $bitmap.Save((Join-Path $OutDir "wizard-$($size[0])x$($size[1]).png"), [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
}

foreach ($size in 58, 77, 97, 116, 124, 143, 159) {
    $bitmap, $g = New-Canvas $size $size
    $g.DrawImage($mark, 0, 0, $size, $size)
    $g.Dispose()
    $bitmap.Save((Join-Path $OutDir "small-$size.png"), [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
}
$mark.Dispose()

function Get-GaloisProduct([int]$x, [int]$y) {
    $z = 0
    for ($i = 7; $i -ge 0; $i--) {
        $z = ($z -shl 1) -bxor (($z -shr 7) * 0x11D)
        $z = $z -bxor ((($y -shr $i) -band 1) * $x)
    }
    $z
}

function Get-ErrorCorrection([int[]]$block, [int]$length) {
    $divisor = New-Object int[] $length
    $divisor[$length - 1] = 1
    $root = 1
    for ($i = 0; $i -lt $length; $i++) {
        for ($j = 0; $j -lt $length; $j++) {
            $divisor[$j] = Get-GaloisProduct $divisor[$j] $root
            if ($j + 1 -lt $length) { $divisor[$j] = $divisor[$j] -bxor $divisor[$j + 1] }
        }
        $root = Get-GaloisProduct $root 2
    }
    $remainder = New-Object int[] $length
    foreach ($byte in $block) {
        $factor = $byte -bxor $remainder[0]
        for ($i = 0; $i -lt $length - 1; $i++) { $remainder[$i] = $remainder[$i + 1] }
        $remainder[$length - 1] = 0
        for ($i = 0; $i -lt $length; $i++) { $remainder[$i] = $remainder[$i] -bxor (Get-GaloisProduct $divisor[$i] $factor) }
    }
    , $remainder
}

function Get-FormatBits([int]$mask) {
    $remainder = $mask
    for ($i = 0; $i -lt 10; $i++) { $remainder = ($remainder -shl 1) -bxor (($remainder -shr 9) * 0x537) }
    (($mask -shl 10) -bor $remainder) -bxor 0x5412
}

function Test-Mask([int]$mask, [int]$x, [int]$y) {
    switch ($mask) {
        0 { ($x + $y) % 2 -eq 0 }
        1 { $y % 2 -eq 0 }
        2 { $x % 3 -eq 0 }
        3 { ($x + $y) % 3 -eq 0 }
        4 { ([Math]::Floor($x / 3) + [Math]::Floor($y / 2)) % 2 -eq 0 }
        5 { ($x * $y) % 2 + ($x * $y) % 3 -eq 0 }
        6 { (($x * $y) % 2 + ($x * $y) % 3) % 2 -eq 0 }
        7 { ((($x + $y) % 2) + ($x * $y) % 3) % 2 -eq 0 }
    }
}

function Get-QrModules([string]$text) {
    $data = [System.Text.Encoding]::UTF8.GetBytes($text)
    $layouts = @{ 1 = 10, 1, 16; 2 = 16, 1, 28; 3 = 26, 1, 44; 4 = 18, 2, 32; 5 = 24, 2, 43; 6 = 16, 4, 27 }
    $alignments = @{ 1 = @(); 2 = 6, 18; 3 = 6, 22; 4 = 6, 26; 5 = 6, 30; 6 = 6, 34 }
    $version = 1..6 | Where-Object { $layouts[$_][1] * $layouts[$_][2] * 8 -ge 12 + 8 * $data.Length } | Select-Object -First 1
    if (-not $version) { throw "$text is too long for the installer's QR code, which holds at most 106 bytes." }
    $ecLength, $blockCount, $blockLength = $layouts[$version]
    $capacity = $blockCount * $blockLength * 8

    $bits = New-Object System.Collections.Generic.List[int]
    $append = { param($value, $count) for ($i = $count - 1; $i -ge 0; $i--) { $bits.Add(($value -shr $i) -band 1) } }
    & $append 4 4
    & $append $data.Length 8
    foreach ($byte in $data) { & $append $byte 8 }
    & $append 0 ([Math]::Min(4, $capacity - $bits.Count))
    while ($bits.Count % 8) { $bits.Add(0) }
    for ($pad = 0xEC; $bits.Count -lt $capacity; $pad = $pad -bxor 0xFD) { & $append $pad 8 }
    $codewords = for ($i = 0; $i -lt $bits.Count; $i += 8) { $value = 0; for ($j = 0; $j -lt 8; $j++) { $value = ($value -shl 1) -bor $bits[$i + $j] }; $value }

    $blocks = @(for ($b = 0; $b -lt $blockCount; $b++) { , [int[]]$codewords[($b * $blockLength)..(($b + 1) * $blockLength - 1)] })
    $corrections = @(foreach ($block in $blocks) { , (Get-ErrorCorrection $block $ecLength) })
    $stream = New-Object System.Collections.Generic.List[int]
    for ($i = 0; $i -lt $blockLength; $i++) { foreach ($block in $blocks) { $stream.Add($block[$i]) } }
    for ($i = 0; $i -lt $ecLength; $i++) { foreach ($correction in $corrections) { $stream.Add($correction[$i]) } }

    $size = 17 + 4 * $version
    $dark = New-Object 'bool[,]' $size, $size
    $reserved = New-Object 'bool[,]' $size, $size
    $set = { param($x, $y, $on) $dark[$y, $x] = $on; $reserved[$y, $x] = $true }
    for ($i = 0; $i -lt $size; $i++) { & $set 6 $i ($i % 2 -eq 0); & $set $i 6 ($i % 2 -eq 0) }
    foreach ($corner in @(@(3, 3), @(($size - 4), 3), @(3, ($size - 4)))) {
        for ($dy = -4; $dy -le 4; $dy++) {
            for ($dx = -4; $dx -le 4; $dx++) {
                $x = $corner[0] + $dx; $y = $corner[1] + $dy
                $distance = [Math]::Max([Math]::Abs($dx), [Math]::Abs($dy))
                if ($x -ge 0 -and $x -lt $size -and $y -ge 0 -and $y -lt $size) { & $set $x $y ($distance -ne 2 -and $distance -ne 4) }
            }
        }
    }
    $centres = $alignments[$version]
    foreach ($cy in $centres) {
        foreach ($cx in $centres) {
            if ($reserved[$cy, $cx]) { continue }
            for ($dy = -2; $dy -le 2; $dy++) { for ($dx = -2; $dx -le 2; $dx++) { & $set ($cx + $dx) ($cy + $dy) ([Math]::Max([Math]::Abs($dx), [Math]::Abs($dy)) -ne 1) } }
        }
    }
    $drawFormat = {
        param($mask)
        $format = Get-FormatBits $mask
        $bit = { param($i) (($format -shr $i) -band 1) -eq 1 }
        for ($i = 0; $i -le 5; $i++) { & $set 8 $i (& $bit $i) }
        & $set 8 7 (& $bit 6); & $set 8 8 (& $bit 7); & $set 7 8 (& $bit 8)
        for ($i = 9; $i -lt 15; $i++) { & $set (14 - $i) 8 (& $bit $i) }
        for ($i = 0; $i -lt 8; $i++) { & $set ($size - 1 - $i) 8 (& $bit $i) }
        for ($i = 8; $i -lt 15; $i++) { & $set 8 ($size - 15 + $i) (& $bit $i) }
        & $set 8 ($size - 8) $true
    }
    & $drawFormat 0

    $index = 0
    for ($right = $size - 1; $right -ge 1; $right -= 2) {
        if ($right -eq 6) { $right = 5 }
        for ($vertical = 0; $vertical -lt $size; $vertical++) {
            for ($j = 0; $j -lt 2; $j++) {
                $x = $right - $j
                $y = if ((($right + 1) -band 2) -eq 0) { $size - 1 - $vertical } else { $vertical }
                if (-not $reserved[$y, $x] -and $index -lt $stream.Count * 8) {
                    $dark[$y, $x] = (($stream[$index -shr 3] -shr (7 - ($index -band 7))) -band 1) -eq 1
                    $index++
                }
            }
        }
    }

    $applyMask = { param($mask) for ($y = 0; $y -lt $size; $y++) { for ($x = 0; $x -lt $size; $x++) { if (-not $reserved[$y, $x] -and (Test-Mask $mask $x $y)) { $dark[$y, $x] = -not $dark[$y, $x] } } } }
    $best = $null
    foreach ($mask in 0..7) {
        & $applyMask $mask
        & $drawFormat $mask
        $penalty = 0
        $darkCount = 0
        $lines = foreach ($horizontal in $true, $false) {
            for ($a = 0; $a -lt $size; $a++) {
                -join (0..($size - 1) | ForEach-Object { if ($(if ($horizontal) { $dark[$a, $_] } else { $dark[$_, $a] })) { "1" } else { "0" } })
            }
        }
        foreach ($line in $lines) {
            foreach ($run in [regex]::Matches($line, "0{5,}|1{5,}")) { $penalty += 3 + $run.Length - 5 }
            $penalty += 40 * [regex]::Matches("0000$line" + "0000", "(?=00001011101|10111010000)").Count
        }
        for ($y = 0; $y -lt $size; $y++) {
            for ($x = 0; $x -lt $size; $x++) {
                if ($dark[$y, $x]) { $darkCount++ }
                if ($x -lt $size - 1 -and $y -lt $size - 1 -and $dark[$y, $x] -eq $dark[$y, ($x + 1)] -and $dark[$y, $x] -eq $dark[($y + 1), $x] -and $dark[$y, $x] -eq $dark[($y + 1), ($x + 1)]) { $penalty += 3 }
            }
        }
        $total = $size * $size
        $penalty += 10 * ([Math]::Ceiling([Math]::Abs($darkCount * 20 - $total * 10) / $total) - 1)
        if ($null -eq $best -or $penalty -lt $best[1]) { $best = $mask, $penalty }
        & $applyMask $mask
    }
    & $applyMask $best[0]
    & $drawFormat $best[0]
    , $dark
}

$modules = Get-QrModules $Url
$count = $modules.GetLength(0)
$scale = 8
$quiet = 4
$code = New-Object System.Drawing.Bitmap (($count + 2 * $quiet) * $scale), (($count + 2 * $quiet) * $scale), ([System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
$g = [System.Drawing.Graphics]::FromImage($code)
$g.Clear($ink)
$brush = New-Object System.Drawing.SolidBrush $paper
for ($y = 0; $y -lt $count; $y++) {
    for ($x = 0; $x -lt $count; $x++) {
        if ($modules[$y, $x]) { $g.FillRectangle($brush, ($x + $quiet) * $scale, ($y + $quiet) * $scale, $scale, $scale) }
    }
}
$g.Dispose()
$code.Save((Join-Path $OutDir "phone-qr.bmp"), [System.Drawing.Imaging.ImageFormat]::Bmp)
$code.Dispose()

function ConvertTo-RtfText([string]$text) {
    $escaped = -join ($text.ToCharArray() | ForEach-Object {
        if ('\{}'.Contains($_)) { "\$_" }
        elseif ([int]$_ -gt 127) { "\u$([int16][BitConverter]::ToInt16([BitConverter]::GetBytes([uint16][int]$_), 0))?" }
        else { $_ }
    })
    $escaped = [regex]::Replace($escaped, '\*\*(.+?)\*\*', '{\b $1}')
    $escaped = [regex]::Replace($escaped, '`([^`]+)`', '$1')
    $escaped = [regex]::Replace($escaped, '\[([^\]]+)\]\(([^)]+)\)', '$1 ($2)')
    [regex]::Replace($escaped, '<(https?://[^>]+)>', '$1')
}

$body = foreach ($document in "PRIVACY.md", "TERMS.md") {
    foreach ($block in ((Get-Content (Join-Path $repository $document) -Raw -Encoding UTF8).Trim() -split '\r?\n\s*\r?\n')) {
        $lines = $block -split '\r?\n'
        if ($lines[0] -match '^(#{1,3})\s+(.*)$') {
            "{\pard\sb$(@(360, 240, 160)[$Matches[1].Length - 1])\sa120\b\fs$(@(30, 24, 20)[$Matches[1].Length - 1]) $(ConvertTo-RtfText $Matches[2])\par}"
        }
        elseif ($lines[0] -match '^[-*]\s') {
            $items = (($lines | ForEach-Object { if ($_ -match '^[-*]\s+(.*)$') { "`n" + $Matches[1] } else { " " + $_.Trim() } }) -join '').Trim() -split "`n"
            foreach ($item in $items) { "{\pard\li360\fi-240\tx360\sa80 \bullet\tab $(ConvertTo-RtfText $item.Trim())\par}" }
        }
        else {
            "{\pard\sa160 $(ConvertTo-RtfText (($lines | ForEach-Object { $_.Trim() }) -join ' '))\par}"
        }
    }
}
Set-Content (Join-Path $OutDir "privacy-and-terms.rtf") -Encoding ascii -Value ("{\rtf1\ansi\deff0\uc1{\fonttbl{\f0\fswiss Segoe UI;}}\f0\fs18`r`n" + ($body -join "`r`n") + "`r`n}")
Write-Output "Wrote installer assets to $OutDir"
