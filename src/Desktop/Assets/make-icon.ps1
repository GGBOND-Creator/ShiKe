Add-Type -AssemblyName System.Drawing
$icon=[Drawing.Bitmap]::new(192,192)
$canvas=[Drawing.Graphics]::FromImage($icon)
$canvas.SmoothingMode="AntiAlias"
$curve=[Drawing.Drawing2D.GraphicsPath]::new()
$curve.AddArc(6,6,94,94,180,90)
$curve.AddArc(92,6,94,94,270,90)
$curve.AddArc(92,92,94,94,0,90)
$curve.AddArc(6,92,94,94,90,90)
$curve.CloseFigure()
$fill=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#047864'))
$canvas.FillPath($fill,$curve)
$pen=[Drawing.Pen]::new([Drawing.Color]::White,15)
$pen.StartCap='Round';$pen.EndCap='Round';$pen.LineJoin='Round'
$canvas.DrawLines($pen,[Drawing.Point[]]@([Drawing.Point]::new(42,101),[Drawing.Point]::new(81,140),[Drawing.Point]::new(150,53)))
$canvas.DrawLine($pen,42,53,58,69)
$png=[IO.MemoryStream]::new()
$icon.Save($png,[Drawing.Imaging.ImageFormat]::Png)
$bw=[IO.BinaryWriter]::new([IO.File]::Create("$PSScriptRoot\Shike.ico"))
try {
 $bw.Write([byte[]]@(0,0,1,0,1,0,192,192,0,0,1,0,32,0))
 $bw.Write([int]$png.Length)
 $bw.Write([int]22)
 $bw.Write($png.ToArray())
} finally{
 $bw.Dispose();$png.Dispose();$pen.Dispose();$fill.Dispose();$curve.Dispose();$canvas.Dispose();$icon.Dispose()
}
