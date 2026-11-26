# Draws the Windowbox icon and writes app\app.ico (16-256 px) plus assets\icon-preview.png.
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

    # Design "B": a four-pane window with a sparkle in the top-right pane.
    # Tiny sizes (tray, 16-24 px) get bolder lines, a bigger sparkle and no dot so they stay crisp.
    $white = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
    $frameWidth = if ($tiny) { 22 } else { 15 }
    $barWidth = if ($tiny) { 19 } else { 13 }
    $inset = if ($tiny) { 46 } else { 51 }
    $span = 256 - 2 * $inset

    $framePen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, $frameWidth)
    $framePen.LineJoin = 'Round'
    $g.DrawPath($framePen, (New-RoundedRect $inset $inset $span $span 26))

    $barPen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, $barWidth)
    $g.DrawLine($barPen, 128, $inset, 128, 256 - $inset)
    $g.DrawLine($barPen, $inset, 128, 256 - $inset, 128)

    # Sparkle centered in the top-right pane.
    $paneCenter = (128 + (256 - $inset)) / 2
    $sparkleRadius = if ($tiny) { 30 } else { 27 }
    $g.FillPath($white, (New-Sparkle $paneCenter ($inset + (128 - $inset) / 2 + 2) $sparkleRadius))

    # A little "handle" dot in the bottom-left pane.
    if (-not $tiny) {
        $g.FillEllipse($white, 79, 156, 14, 14)
    }

    $g.Dispose()
    return $bmp
}

function Get-PngBytes($bmp) {
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    return , $ms.ToArray()
}

# Classic 32-bit bitmap (DIB) entry: header, BGRA rows bottom-up, then an empty AND mask.
function Get-DibBytes($bmp) {
    $w = $bmp.Width; $h = $bmp.Height
    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter($ms)
    $bw.Write([int]40); $bw.Write([int]$w); $bw.Write([int]($h * 2))   # height covers color + mask
    $bw.Write([int16]1); $bw.Write([int16]32)
    $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0)
    for ($y = $h - 1; $y -ge 0; $y--) {
        for ($x = 0; $x -lt $w; $x++) {
            $c = $bmp.GetPixel($x, $y)
            $bw.Write([byte]$c.B); $bw.Write([byte]$c.G); $bw.Write([byte]$c.R); $bw.Write([byte]$c.A)
        }
    }
    $maskRow = [int][Math]::Ceiling($w / 32.0) * 4
    $bw.Write((New-Object byte[] ($maskRow * $h)))
    $bw.Flush()
    return , $ms.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
# Bitmaps for the small sizes (readable by every tool), PNG for 256 px as Windows recommends.
$images = foreach ($s in $sizes) {
    $bmp = Draw-Icon $s
    if ($s -ge 256) { , (Get-PngBytes $bmp) } else { , (Get-DibBytes $bmp) }
}

# ICO container.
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
