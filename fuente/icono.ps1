# Dibuja icono.ico (un mando con la barra de luz). Solo hace falta si se quiere cambiar.
Add-Type -AssemblyName System.Drawing, PresentationCore, WindowsBase
$png = @()
foreach ($t in 16,32,48,256) {
  $b = New-Object Drawing.Bitmap $t,$t; $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.ScaleTransform($t/64,$t/64)
  $p = New-Object Drawing.Drawing2D.GraphicsPath
  $p.AddBezier(12,16,20,12,44,12,52,16); $p.AddBezier(52,16,60,24,62,40,61,48); $p.AddBezier(61,48,60,56,54,54,50,48); $p.AddLine(46,42,18,42); $p.AddBezier(14,48,10,54,4,56,3,48); $p.AddBezier(3,48,2,40,4,24,12,16); $p.CloseFigure()
  $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(232,236,244))),$p)
  $azul = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(0,80,255)); $osc = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(30,36,50))
  $g.FillRectangle($azul,20,15,24,14); $g.FillRectangle($osc,23,15,18,12); $g.FillEllipse($osc,18,31,10,10); $g.FillEllipse($osc,36,31,10,10)
  $m = New-Object IO.MemoryStream; $b.Save($m,'Png'); $png += ,@($t,$m.ToArray())
}
$f = New-Object IO.BinaryWriter ([IO.File]::Create("$PSScriptRoot\icono.ico"))
$f.Write([uint16]0); $f.Write([uint16]1); $f.Write([uint16]$png.Count); $o = 6 + 16*$png.Count
foreach ($i in $png) { $s=[byte]($i[0] % 256); $f.Write($s); $f.Write($s); $f.Write([uint16]0); $f.Write([uint16]1); $f.Write([uint16]32); $f.Write([uint32]$i[1].Length); $f.Write([uint32]$o); $o += $i[1].Length }
foreach ($i in $png) { $f.Write([byte[]]$i[1]) }
$f.Close()
