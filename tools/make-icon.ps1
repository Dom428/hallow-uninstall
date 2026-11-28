# Draws src\hallow.ico (the app icon): a mint bin with a sparkle-clean lid on the Hallow dark tile. Run once; the .ico is committed.
Add-Type -AssemblyName System.Drawing
$sizes = 16, 20, 24, 32, 40, 48, 64, 256
function RoundRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    $p.AddArc($x, $y, 2 * $r, 2 * $r, 180, 90); $p.AddArc($x + $w - 2 * $r, $y, 2 * $r, 2 * $r, 270, 90)
    $p.AddArc($x + $w - 2 * $r, $y + $h - 2 * $r, 2 * $r, 2 * $r, 0, 90); $p.AddArc($x, $y + $h - 2 * $r, 2 * $r, 2 * $r, 90, 90); $p.CloseFigure(); $p
}
$pngs = foreach ($s in $sizes) {
    $b = New-Object Drawing.Bitmap $s, $s
    $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.Clear([Drawing.Color]::Transparent)
    $w = [single]($s - 1)
    $dark = [Drawing.Color]::FromArgb(0x21, 0x1B, 0x2A)
    $g.FillPath((New-Object Drawing.SolidBrush $dark), (RoundRect 0 0 $w $w ([single]($s * 0.22))))
    $mint = [Drawing.Color]::FromArgb(0x8F, 0xD3, 0xC8); $deep = [Drawing.Color]::FromArgb(0x4F, 0xA8, 0x9B)
    # lid (handle + bar), then the bin body
    $g.FillPath((New-Object Drawing.SolidBrush $deep), (RoundRect ([single]($s * 0.40)) ([single]($s * 0.15)) ([single]($s * 0.20)) ([single]($s * 0.10)) ([single][Math]::Max(1, $s * 0.03))))
    $g.FillPath((New-Object Drawing.SolidBrush $deep), (RoundRect ([single]($s * 0.20)) ([single]($s * 0.22)) ([single]($s * 0.60)) ([single]($s * 0.09)) ([single][Math]::Max(1, $s * 0.03))))
    $g.FillPath((New-Object Drawing.SolidBrush $mint), (RoundRect ([single]($s * 0.25)) ([single]($s * 0.34)) ([single]($s * 0.50)) ([single]($s * 0.50)) ([single][Math]::Max(1, $s * 0.07))))
    if ($s -ge 24) {
        $pen = New-Object Drawing.Pen $dark, ([single][Math]::Max(1.2, $s * 0.045)); $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
        foreach ($x in 0.38, 0.50, 0.62) { $g.DrawLine($pen, [single]($s * $x), [single]($s * 0.45), [single]($s * $x), [single]($s * 0.73)) }
    }
    $g.Dispose(); $ms = New-Object IO.MemoryStream; $b.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $b.Dispose(); , $ms.ToArray()
}
$out = New-Object IO.MemoryStream; $bw = New-Object IO.BinaryWriter $out
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$off = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $bw.Write([byte]($s % 256)); $bw.Write([byte]($s % 256)); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$pngs[$i].Length); $bw.Write([uint32]$off); $off += $pngs[$i].Length
}
foreach ($p in $pngs) { $bw.Write($p) }
$dest = Join-Path $PSScriptRoot '..\src\hallow.ico'
[IO.File]::WriteAllBytes($dest, $out.ToArray())
"Wrote $dest"
