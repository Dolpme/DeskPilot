param(
    [string]$OutputPath = (Join-Path $PSScriptRoot '../src/DeskPilot.Assets/DeskPilot.ico')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$designPath = Join-Path $PSScriptRoot '../src/DeskPilot.Assets/DeskPilot.svg'
[xml]$design = Get-Content -LiteralPath $designPath -Raw
$rect = $design.GetElementsByTagName('rect')[0]
$arrow = $design.GetElementsByTagName('polygon')[0]
$points = @($arrow.points.Trim() -split '\s+' | ForEach-Object {
    $xy = $_ -split ','
    [System.Drawing.PointF]::new([single]::Parse($xy[0], [Globalization.CultureInfo]::InvariantCulture), [single]::Parse($xy[1], [Globalization.CultureInfo]::InvariantCulture))
})
$frames = @()
foreach ($size in @(16, 24, 32, 48, 64, 128, 256)) {
    $large = [System.Drawing.Bitmap]::new($size * 4, $size * 4, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($large)
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $background = [System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml([string]$rect.fill))
    $foreground = [System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml([string]$arrow.fill))
    try {
        $graphics.Clear([System.Drawing.Color]::Transparent)
        $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $graphics.ScaleTransform([single]($size * 4 / 256), [single]($size * 4 / 256))
        $x = [single]$rect.x; $y = [single]$rect.y
        $width = [single]$rect.width; $height = [single]$rect.height; $diameter = [single]$rect.rx * 2
        $path.AddArc($x, $y, $diameter, $diameter, 180, 90)
        $path.AddArc($x + $width - $diameter, $y, $diameter, $diameter, 270, 90)
        $path.AddArc($x + $width - $diameter, $y + $height - $diameter, $diameter, $diameter, 0, 90)
        $path.AddArc($x, $y + $height - $diameter, $diameter, $diameter, 90, 90)
        $path.CloseFigure()
        $graphics.FillPath($background, $path)
        $graphics.FillPolygon($foreground, [System.Drawing.PointF[]]$points)
        $small = [System.Drawing.Bitmap]::new($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $small.SetResolution(96, 96)
        $downsample = [System.Drawing.Graphics]::FromImage($small)
        $png = [IO.MemoryStream]::new()
        try {
            $downsample.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
            $downsample.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $downsample.DrawImage($large, [System.Drawing.Rectangle]::new(0, 0, $size, $size))
            $small.Save($png, [System.Drawing.Imaging.ImageFormat]::Png)
            $frames += [pscustomobject]@{ Size = $size; Bytes = $png.ToArray() }
        } finally { $png.Dispose(); $downsample.Dispose(); $small.Dispose() }
    } finally { $foreground.Dispose(); $background.Dispose(); $path.Dispose(); $graphics.Dispose(); $large.Dispose() }
}
$absoluteOutput = [IO.Path]::GetFullPath($OutputPath)
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($absoluteOutput)) | Out-Null
$stream = [IO.File]::Create($absoluteOutput)
$writer = [IO.BinaryWriter]::new($stream)
try {
    $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$frames.Count)
    $offset = [uint32](6 + 16 * $frames.Count)
    foreach ($frame in $frames) {
        $dimension = if ($frame.Size -eq 256) { [byte]0 } else { [byte]$frame.Size }
        $writer.Write($dimension); $writer.Write($dimension)
        $writer.Write([byte]0); $writer.Write([byte]0)
        $writer.Write([uint16]1); $writer.Write([uint16]32)
        $writer.Write([uint32]$frame.Bytes.Length); $writer.Write($offset)
        $offset += [uint32]$frame.Bytes.Length
    }
    foreach ($frame in $frames) { $writer.Write([byte[]]$frame.Bytes) }
} finally { $writer.Dispose() }
Write-Output $absoluteOutput
