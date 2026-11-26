# Draws the Taskbar Styler icon and writes app\app.ico (16-256 px) plus assets\icon-preview.png.
# Run with Windows PowerShell 5.1:  powershell -ExecutionPolicy Bypass -File assets\make-icon.ps1
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

function New-RoundedRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

# Four-point sparkle with concave sides.
function New-Sparkle([single]$cx, [single]$cy, [single]$r) {
    $k = $r * 0.16
    $top = New-Object System.Drawing.PointF($cx, ($cy - $r))
    $right = New-Object System.Drawing.PointF(($cx + $r), $cy)
    $bottom = New-Object System.Drawing.PointF($cx, ($cy + $r))
    $left = New-Object System.Drawing.PointF(($cx - $r), $cy)
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $c = New-Object System.Drawing.PointF(($cx + $k), ($cy - $k)); $p.AddBezier($top, $c, $c, $right)
    $c = New-Object System.Drawing.PointF(($cx + $k), ($cy + $k)); $p.AddBezier($right, $c, $c, $bottom)
    $c = New-Object System.Drawing.PointF(($cx - $k), ($cy + $k)); $p.AddBezier($bottom, $c, $c, $left)
    $c = New-Object System.Drawing.PointF(($cx - $k), ($cy - $k)); $p.AddBezier($left, $c, $c, $top)
    $p.CloseFigure()
    return $p
}

function Draw-Icon([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.ScaleTransform($size / 256.0, $size / 256.0)
    $tiny = $size -le 24

    # Background: pastel pink -> lavender rounded square.
    $bg = New-RoundedRect 8 8 240 240 60
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.PointF(8, 8)), (New-Object System.Drawing.PointF(248, 248)),
        [System.Drawing.Color]::FromArgb(255, 255, 143, 177), [System.Drawing.Color]::FromArgb(255, 178, 141, 255))
    $g.FillPath($grad, $bg)
    # Soft highlight on the top half.
    # Spans the full height so the gradient never repeats (which leaves a hard line);
    # the blend fades it out by just past the middle.
    $shine = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.PointF(0, 7)), (New-Object System.Drawing.PointF(0, 249)),
        [System.Drawing.Color]::FromArgb(70, 255, 255, 255), [System.Drawing.Color]::FromArgb(0, 255, 255, 255))
    $blend = New-Object System.Drawing.Drawing2D.Blend(3)
    $blend.Positions = [single[]](0, 0.6, 1)
    $blend.Factors = [single[]](0, 1, 1)
    $shine.Blend = $blend
    $g.FillPath($shine, $bg)

    # The little taskbar along the bottom.
    $bar = if ($tiny) { New-RoundedRect 32 168 192 56 22 } else { New-RoundedRect 40 174 176 44 22 }
    $g.FillPath((New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(235, 255, 255, 255))), $bar)
    $dots = @(
        @{ X = 92; C = [System.Drawing.Color]::FromArgb(255, 255, 120, 165) },
        @{ X = 128; C = [System.Drawing.Color]::FromArgb(255, 160, 120, 255) },
        @{ X = 164; C = [System.Drawing.Color]::FromArgb(255, 90, 205, 175) })
    if (-not $tiny) {
        foreach ($d in $dots) {
            $g.FillEllipse((New-Object System.Drawing.SolidBrush($d.C)), ($d.X - 11), 185, 22, 22)
        }
    }

    # Sparkles.
    $white = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
    if ($tiny) {
        $g.FillPath($white, (New-Sparkle 128 92 66))
    } else {
        $g.FillPath($white, (New-Sparkle 120 96 60))
        $g.FillPath($white, (New-Sparkle 186 54 22))
        $g.FillEllipse($white, 62, 44, 14, 14)
    }

    $g.Dispose()
    return $bmp
}

function Get-PngBytes($bmp) {
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    return , $ms.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = foreach ($s in $sizes) { , (Get-PngBytes (Draw-Icon $s)) }

# ICO container with PNG-compressed entries.
$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter($out)
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $len = $images[$i].Length
    $w.Write([byte]($s % 256)); $w.Write([byte]($s % 256))   # 256 is stored as 0
    $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$len); $w.Write([uint32]$offset)
    $offset += $len
}
foreach ($img in $images) { $w.Write($img) }
$w.Flush()
[System.IO.File]::WriteAllBytes((Join-Path $root 'app\app.ico'), $out.ToArray())

# PNG logo for the app's title bar and home page.
New-Item -ItemType Directory -Force (Join-Path $root 'app\Assets') | Out-Null
(Draw-Icon 128).Save((Join-Path $root 'app\Assets\logo.png'), [System.Drawing.Imaging.ImageFormat]::Png)

# Preview: the icon large, plus the small sizes at 1:1 on a light and a dark strip.
$preview = New-Object System.Drawing.Bitmap(560, 300)
$pg = [System.Drawing.Graphics]::FromImage($preview)
$pg.Clear([System.Drawing.Color]::FromArgb(245, 245, 245))
$pg.FillRectangle((New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(32, 32, 32))), 280, 0, 280, 300)
$pg.DrawImage((Draw-Icon 256), 12, 22, 256, 256)
$x = 300
foreach ($s in 16, 24, 32, 48, 64) {
    $pg.DrawImage((Draw-Icon $s), $x, (150 - $s / 2), $s, $s)
    $x += $s + 18
}
$pg.Dispose()
$preview.Save((Join-Path $root 'assets\icon-preview.png'), [System.Drawing.Imaging.ImageFormat]::Png)
"Wrote app\app.ico ($($sizes -join ', ') px) and assets\icon-preview.png"
