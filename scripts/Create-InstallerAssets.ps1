# 安装向导侧栏。按木偶主题的色板绘制背景，原尺寸比例放置已有立绘。
using namespace System.Windows
using namespace System.Windows.Media
using namespace System.Windows.Media.Imaging
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore,WindowsBase
$resources = Join-Path $PSScriptRoot '../GenshinGachaAnalyzer.WinUI/Resources'
$portrait = [BitmapImage]::new([uri][IO.Path]::GetFullPath((Join-Path $resources 'Themes/Sandrone.png')))
$art = [DrawingVisual]::new()
$dc = $art.RenderOpen()
$bg = [LinearGradientBrush]::new([ColorConverter]::ConvertFromString('#211D27'), [ColorConverter]::ConvertFromString('#644449'), 65)
$dc.DrawRectangle($bg, $null, [Rect]::new(0,0,480,918))
$gold = [SolidColorBrush]::new([ColorConverter]::ConvertFromString('#F7DAA7'))
$line = [Pen]::new($gold, 1.6)
$dc.PushOpacity(0.65)
foreach ($r in 210,219,280) {
    $dc.DrawEllipse($null, $line, [Point]::new(258,286), $r, $r)
}
$dc.DrawLine($line,[Point]::new(79,0),[Point]::new(79,166))
$dc.DrawLine($line,[Point]::new(130,0),[Point]::new(130,99))
$dc.DrawLine($line,[Point]::new(433,0),[Point]::new(433,162))
$dc.Pop()
$star = [Geometry]::Parse('M0,-1 Q0.08,-0.08 0.8,0 Q0.08,0.08 0,1 Q-0.08,0.08 -0.8,0 Q-0.08,-0.08 0,-1 Z')
foreach ($s in @(@(79,166,32),@(130,99,13),@(433,162,17),@(47,253,11),@(155,201,10),@(105,72,6),@(394,63,9))) {
    $dc.PushTransform([TranslateTransform]::new($s[0],$s[1]))
    $dc.PushTransform([ScaleTransform]::new($s[2],$s[2]))
    $dc.DrawGeometry($gold,$null,$star)
    $dc.Pop()
    $dc.Pop()
}
$dc.DrawImage($portrait,[Rect]::new(-411,115,($portrait.PixelWidth * 0.61),($portrait.PixelHeight * 0.61)))
$dc.Close()
$surface = [RenderTargetBitmap]::new(480,918,96,96,[PixelFormats]::Pbgra32)
$surface.Render($art)
$encoder = [BmpBitmapEncoder]::new()
$encoder.Frames.Add([BitmapFrame]::Create([FormatConvertedBitmap]::new($surface,[PixelFormats]::Bgr24,$null,0)))
$file = [IO.File]::Create((Join-Path $PSScriptRoot 'installer/Assets/WizardPortrait.bmp'))
try { $encoder.Save($file) } finally { $file.Dispose() }
& (Join-Path $PSScriptRoot 'Create-AppIcon.ps1') -Installer
