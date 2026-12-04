param([string]$Out = (Join-Path $PSScriptRoot 'app.ico'))
Add-Type -AssemblyName System.Drawing

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$pngs = @()
foreach ($s in $sizes) {
    $big = $s * 4
    $src = New-Object System.Drawing.Bitmap $big, $big
    $g = [System.Drawing.Graphics]::FromImage($src)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)

    $r = $big * 0.22; $d = $r * 2; $e = $big - 1
    $tile = New-Object System.Drawing.Drawing2D.GraphicsPath
    $tile.AddArc(0, 0, $d, $d, 180, 90)
    $tile.AddArc($e - $d, 0, $d, $d, 270, 90)
    $tile.AddArc($e - $d, $e - $d, $d, $d, 0, 90)
    $tile.AddArc(0, $e - $d, $d, $d, 90, 90)
    $tile.CloseFigure()
    $tileBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(44, 44, 46))
    $g.FillPath($tileBrush, $tile)

    $accent = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 122, 26))
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 122, 26)), ([single]($big * 2 / 24))
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'; $pen.LineJoin = 'Round'
    $u = $big / 24
    $g.DrawEllipse($pen, 3 * $u, 3 * $u, 18 * $u, 18 * $u)
    $g.DrawEllipse($pen, 8 * $u, 3 * $u, 8 * $u, 18 * $u)
    $g.DrawLine($pen, 3 * $u, 12 * $u, 21 * $u, 12 * $u)
    $g.Dispose()

    $dst = New-Object System.Drawing.Bitmap $s, $s
    $g2 = [System.Drawing.Graphics]::FromImage($dst)
    $g2.InterpolationMode = 'HighQualityBicubic'
    $g2.PixelOffsetMode = 'HighQuality'
    $g2.DrawImage($src, 0, 0, $s, $s)
    $g2.Dispose()
    $src.Dispose()

    $ms = New-Object System.IO.MemoryStream
    $dst.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $dst.Dispose()
    $pngs += , ($ms.ToArray())
}

$fs = [System.IO.File]::Create($Out)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $d = $pngs[$i]
    $dim = if ($s -ge 256) { 0 } else { $s }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$d.Length); $bw.Write([uint32]$offset)
    $offset += $d.Length
}
foreach ($d in $pngs) { $bw.Write($d) }
$bw.Close()
Write-Host "app.ico: $Out"
