# Draws the app icon (drive + sparkle) and saves a multi-size .ico next to this script.
Add-Type -AssemblyName System.Drawing
$sizes = 256, 48, 32, 16
$pngs = @()
foreach ($s in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)
    $r = [single]($s * 0.2)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $w = [single]($s - 1)
    $path.AddArc(0, 0, $r, $r, 180, 90); $path.AddArc($w - $r, 0, $r, $r, 270, 90)
    $path.AddArc($w - $r, $w - $r, $r, $r, 0, 90); $path.AddArc(0, $w - $r, $r, $r, 90, 90); $path.CloseFigure()
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(0, 120, 212))), $path)
    # drive body
    $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
    $g.FillRectangle($white, [single]($s * 0.16), [single]($s * 0.52), [single]($s * 0.68), [single]($s * 0.24))
    $g.FillEllipse((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(16, 180, 80))), [single]($s * 0.66), [single]($s * 0.59), [single]($s * 0.1), [single]($s * 0.1))
    # sparkle
    $c = [single]($s * 0.5); $t = [single]($s * 0.12); $h = [single]($s * 0.24)
    $pts = @(
        (New-Object System.Drawing.PointF $c, ($t)),
        (New-Object System.Drawing.PointF ($c + $s * 0.05), ($t + $h * 0.5 - $s * 0.05)),
        (New-Object System.Drawing.PointF ($c + $s * 0.17), ($t + $h * 0.5)),
        (New-Object System.Drawing.PointF ($c + $s * 0.05), ($t + $h * 0.5 + $s * 0.05)),
        (New-Object System.Drawing.PointF $c, ($t + $h)),
        (New-Object System.Drawing.PointF ($c - $s * 0.05), ($t + $h * 0.5 + $s * 0.05)),
        (New-Object System.Drawing.PointF ($c - $s * 0.17), ($t + $h * 0.5)),
        (New-Object System.Drawing.PointF ($c - $s * 0.05), ($t + $h * 0.5 - $s * 0.05)))
    $g.FillPolygon($white, $pts)
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngs += , $ms.ToArray()
    $bmp.Dispose()
}
$out = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter $out
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $d = $sizes[$i]; if ($d -ge 256) { $d = 0 }
    $bw.Write([byte]$d); $bw.Write([byte]$d); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$pngs[$i].Length); $bw.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($p in $pngs) { $bw.Write($p) }
[System.IO.File]::WriteAllBytes((Join-Path $PSScriptRoot 'app.ico'), $out.ToArray())
