# 以同一套矢量路径输出多尺寸 PNG 帧，让 Windows 按 DPI 选择合适的图标。
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-ShikeIconFrame([int]$size) {
    $sample = $size * 4
    $source = [Drawing.Bitmap]::new($sample, $sample)
    $canvas = [Drawing.Graphics]::FromImage($source)
    $curve = [Drawing.Drawing2D.GraphicsPath]::new()
    $face = [Drawing.Drawing2D.LinearGradientBrush]::new(
        [Drawing.Point]::new(0, 0), [Drawing.Point]::new(42, 184),
        [Drawing.ColorTranslator]::FromHtml('#109980'), [Drawing.ColorTranslator]::FromHtml('#00614F'))
    $edge = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#00453C'))
    $rim = [Drawing.Pen]::new([Drawing.Color]::FromArgb(91, 255, 255, 255), 2)
    $stroke = if ($size -le 24) { 18 } else { 15 }
    $pen = [Drawing.Pen]::new([Drawing.Color]::White, $stroke)
    $bitmap = [Drawing.Bitmap]::new($size, $size)
    $scaled = [Drawing.Graphics]::FromImage($bitmap)
    $png = [IO.MemoryStream]::new()
    try {
        $canvas.SmoothingMode = 'AntiAlias'
        $canvas.ScaleTransform($sample / 192.0, $sample / 192.0)
        $curve.AddArc(5, 4, 96, 96, 180, 90)
        $curve.AddArc(91, 4, 96, 96, 270, 90)
        $curve.AddArc(91, 83, 96, 96, 0, 90)
        $curve.AddArc(5, 83, 96, 96, 90, 90)
        $curve.CloseFigure()
        $canvas.TranslateTransform(0, 9)
        $canvas.FillPath($edge, $curve)
        $canvas.TranslateTransform(0, -9)
        $canvas.FillPath($face, $curve)
        $canvas.DrawPath($rim, $curve)
        $pen.StartCap = $pen.EndCap = $pen.LineJoin = 'Round'
        $canvas.DrawLines($pen, [Drawing.Point[]]@(
            [Drawing.Point]::new(42, 97), [Drawing.Point]::new(81, 136), [Drawing.Point]::new(150, 49)))
        $canvas.DrawLine($pen, 42, 49, 58, 65)
        $scaled.InterpolationMode = 'HighQualityBicubic'
        $scaled.PixelOffsetMode = 'HighQuality'
        $scaled.DrawImage($source, 0, 0, $size, $size)
        $bitmap.Save($png, [Drawing.Imaging.ImageFormat]::Png)
        return ,$png.ToArray()
    } finally {
        foreach ($item in @($png, $scaled, $bitmap, $pen, $rim, $edge, $face, $curve, $canvas, $source)) {
            $item.Dispose()
        }
    }
}

$sizes = @(16, 20, 24, 28, 32, 40, 48, 64, 96, 128, 192, 256)
$frames = foreach ($size in $sizes) { New-ShikeIconFrame $size }
$writer = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $PSScriptRoot 'Shike.ico')))
try {
    $writer.Write([byte[]]@(0, 0, 1, 0))
    $writer.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $dimension = $sizes[$i] % 256  # ICO 目录中 0 表示 256 像素。
        $writer.Write([byte[]]@($dimension, $dimension, 0, 0, 1, 0, 32, 0))
        $writer.Write([int]$frames[$i].Length)
        $writer.Write([int]$offset)
        $offset += $frames[$i].Length
    }
    foreach ($frame in $frames) { $writer.Write([byte[]]$frame) }
} finally {
    $writer.Dispose()
}
