param(
    [string]$InputFile = (Join-Path $PSScriptRoot '../GenshinGachaAnalyzer.WinUI/Resources/AppIcon.png'),
    [string]$OutputFile = (Join-Path $PSScriptRoot '../GenshinGachaAnalyzer.WinUI/Resources/App.ico'),
    [switch]$Installer
)
$ErrorActionPreference = 'Stop'
if ($Installer -and !$PSBoundParameters.ContainsKey('OutputFile')) {
    $OutputFile = Join-Path $PSScriptRoot 'installer/Assets/Setup.ico'
}
Add-Type -AssemblyName PresentationCore,WindowsBase
$bitmap = [Windows.Media.Imaging.BitmapImage]::new()
$bitmap.BeginInit(); $bitmap.CacheOption = [Windows.Media.Imaging.BitmapCacheOption]::OnLoad
$bitmap.UriSource = [Uri]([IO.Path]::GetFullPath($InputFile)); $bitmap.EndInit(); $bitmap.Freeze()
# 在透明画布上按同一轮廓排版，保留原画。先高分辨率绘制圆角，再缩小到各个系统图标尺寸。
$art = [Windows.Media.DrawingVisual]::new()
$brush = [Windows.Media.ImageBrush]::new($bitmap)
$dc = $art.RenderOpen()
if ($Installer) {
    $dc.DrawRoundedRectangle($brush, $null, [Windows.Rect]::new(0,0,894,894), 224, 224)
    $ink = [Windows.Media.SolidColorBrush]::new([Windows.Media.ColorConverter]::ConvertFromString('#302835'))
    $gold = [Windows.Media.SolidColorBrush]::new([Windows.Media.ColorConverter]::ConvertFromString('#F5D7A2'))
    $dc.DrawEllipse($ink, [Windows.Media.Pen]::new($gold, 26), [Windows.Point]::new(754,754), 255, 255)
    $dc.DrawGeometry($gold, $null, [Windows.Media.Geometry]::Parse(
        'M722,582 H786 V735 L865,656 910,701 754,857 598,701 643,656 722,735 Z M608,875 H900 V931 H608 Z'))
} else {
    $dc.DrawRoundedRectangle($brush, $null, [Windows.Rect]::new(0,0,1024,1024), 256, 256)
}
$dc.Close()
$surface = [Windows.Media.Imaging.RenderTargetBitmap]::new(1024,1024,96,96,[Windows.Media.PixelFormats]::Pbgra32)
$surface.Render($art)
$surface.Freeze()
$frames = @()
foreach ($size in @(16,20,24,32,36,40,48,64,96,128,256)) {
    # 通过 WIC 缩小预乘透明度画布，避免小尺寸被离屏渲染器直接抽样。
    $scale = [Windows.Media.ScaleTransform]::new($size / $surface.PixelWidth, $size / $surface.PixelHeight)
    $target = [Windows.Media.Imaging.TransformedBitmap]::new($surface, $scale)
    $pixels = [byte[]]::new($size * $size * 4)
    $target.CopyPixels($pixels, 4 * $size, 0)
    $hasEdge = $false
    for ($i = 3; $i -lt 4 * $size; $i += 4) {
        if ($pixels[$i] -gt 0 -and $pixels[$i] -lt 255) { $hasEdge = $true; break }
    }
    if (!$hasEdge -or $pixels[3] -ne 0) { throw "图标圆角缺少透明过渡：${size}px" }
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($target))
    $memory = [IO.MemoryStream]::new(); $encoder.Save($memory)
    $frames += @{ Size=$size; Bytes=$memory.ToArray() }; $memory.Dispose()
}
$writer = [IO.BinaryWriter]::new([IO.File]::Create([IO.Path]::GetFullPath($OutputFile)))
try {
    $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$frames.Count)
    $offset = 6 + $frames.Count * 16
    foreach ($frame in $frames) {
        $dimension = if ($frame.Size -eq 256) { 0 } else { $frame.Size }
        $writer.Write([byte]$dimension); $writer.Write([byte]$dimension); $writer.Write([byte]0); $writer.Write([byte]0)
        $writer.Write([uint16]1); $writer.Write([uint16]32); $writer.Write([uint32]$frame.Bytes.Length); $writer.Write([uint32]$offset)
        $offset += $frame.Bytes.Length
    }
    foreach ($frame in $frames) { $writer.Write([byte[]]$frame.Bytes) }
} finally { $writer.Dispose() }
if (!$Installer) {
    [IO.File]::WriteAllBytes([IO.Path]::ChangeExtension([IO.Path]::GetFullPath($OutputFile), '.rounded.png'), $frames[-1].Bytes)
}
Write-Output 'Generated multi-size app icon (16-256px).'
