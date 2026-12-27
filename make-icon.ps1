# Draws app.ico (selection corners with a record dot).
Add-Type -AssemblyName System.Drawing
$pngs = foreach ($n in 16, 24, 32, 48, 256) {
  $b = New-Object System.Drawing.Bitmap $n, $n; $g = [System.Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'
  $r = $n * 0.22; $p = New-Object System.Drawing.Drawing2D.GraphicsPath; $m = $n - 1
  $p.AddArc(0, 0, $r * 2, $r * 2, 180, 90); $p.AddArc($m - $r * 2, 0, $r * 2, $r * 2, 270, 90); $p.AddArc($m - $r * 2, $m - $r * 2, $r * 2, $r * 2, 0, 90); $p.AddArc(0, $m - $r * 2, $r * 2, $r * 2, 90, 90); $p.CloseFigure()
  $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(31, 111, 191))), $p)
  $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), ([Math]::Max(1.6, $n * 0.085)); $a = $n * 0.22; $z = $n * 0.78; $l = $n * 0.17
  foreach ($c in @(@($a, $a, 1, 1), @($z, $a, -1, 1), @($z, $z, -1, -1), @($a, $z, 1, -1))) {
    $g.DrawLines($pen, [System.Drawing.PointF[]]@([System.Drawing.PointF]::new($c[0] + $c[2] * $l, $c[1]), [System.Drawing.PointF]::new($c[0], $c[1]), [System.Drawing.PointF]::new($c[0], $c[1] + $c[3] * $l)))
  }
  $d = $n * 0.26; $g.FillEllipse((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 90, 80))), ($n - $d) / 2, ($n - $d) / 2, $d, $d)
  $s = New-Object IO.MemoryStream; $b.Save($s, [System.Drawing.Imaging.ImageFormat]::Png); , @($n, $s.ToArray())
}
$w = New-Object IO.BinaryWriter ([IO.File]::Create("$PSScriptRoot\app.ico"))
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$pngs.Count); $off = 6 + 16 * $pngs.Count
foreach ($i in $pngs) { $s = [byte]($i[0] % 256); $w.Write($s); $w.Write($s); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$i[1].Length); $w.Write([uint32]$off); $off += $i[1].Length }
foreach ($i in $pngs) { $w.Write([byte[]]$i[1]) }
$w.Close(); 'icon OK'
