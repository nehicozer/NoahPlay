param([string]$OutputPath = (Join-Path $PSScriptRoot 'noah.ico'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$frames = [System.Collections.Generic.List[byte[]]]::new()
$sizes = @(16,32,48,64,128,256)
foreach ($size in $sizes) {
    $bmp = [Drawing.Bitmap]::new($size,$size,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [Drawing.Graphics]::FromImage($bmp)
    try {
        $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.ScaleTransform($size/256.0, $size/256.0)
        $shape = [Drawing.Drawing2D.GraphicsPath]::new()
        $shape.AddArc(8,8,54,54,180,90); $shape.AddArc(194,8,54,54,270,90)
        $shape.AddArc(194,194,54,54,0,90); $shape.AddArc(8,194,54,54,90,90); $shape.CloseFigure()
        $bg = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Rectangle]::new(8,8,240,240),
            [Drawing.Color]::FromArgb(32,44,72),[Drawing.Color]::FromArgb(9,13,27),65)
        $g.FillPath($bg,$shape); $bg.Dispose()
        $points = @(
            [Drawing.PointF]::new(44,60),[Drawing.PointF]::new(84,60),[Drawing.PointF]::new(165,147),
            [Drawing.PointF]::new(165,60),[Drawing.PointF]::new(209,60),[Drawing.PointF]::new(209,196),
            [Drawing.PointF]::new(169,196),[Drawing.PointF]::new(88,109),[Drawing.PointF]::new(88,196),
            [Drawing.PointF]::new(44,196)
        )
        $n = [Drawing.Drawing2D.GraphicsPath]::new()
        $n.AddPolygon([Drawing.PointF[]]$points)
        $fill = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Rectangle]::new(44,60,165,136),
            [Drawing.Color]::FromArgb(112,236,255),[Drawing.Color]::FromArgb(182,143,255),55)
        $g.FillPath($fill,$n)
        $fill.Dispose(); $n.Dispose(); $shape.Dispose()
        $stream = [IO.MemoryStream]::new()
        $bmp.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
        $frames.Add($stream.ToArray()); $stream.Dispose()
    } finally { $g.Dispose(); $bmp.Dispose() }
}
$file = [IO.File]::Create($OutputPath)
$writer = [IO.BinaryWriter]::new($file)
try {
    $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i=0; $i -lt $sizes.Count; $i++) {
        $dim = if ($sizes[$i] -eq 256) { 0 } else { $sizes[$i] }
        $writer.Write([byte]$dim); $writer.Write([byte]$dim)
        $writer.Write([byte]0); $writer.Write([byte]0)
        $writer.Write([uint16]1); $writer.Write([uint16]32)
        $writer.Write([uint32]$frames[$i].Length); $writer.Write([uint32]$offset)
        $offset += $frames[$i].Length
    }
    foreach ($frame in $frames) { $writer.Write([byte[]]$frame) }
} finally { $writer.Dispose(); $file.Dispose() }
