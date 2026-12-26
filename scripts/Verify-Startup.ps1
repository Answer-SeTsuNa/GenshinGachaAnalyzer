param([string]$OutputDirectory, [switch]$WithData, [switch]$ComplexAppearance, [switch]$ShellLaunch, [double]$WallpaperBlur = 2.112, [string]$ExecutablePath, [switch]$VerifyBackdrop, [switch]$Guide)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
[xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')
$version = [string]$props.Project.PropertyGroup.Version
if (!$OutputDirectory) { $OutputDirectory = Join-Path $root ('artifacts/startup-' + (Get-Date -Format 'yyyyMMdd-HHmmss')) }
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw '启动检查必须使用新的隔离目录。' }
[IO.Directory]::CreateDirectory($output) | Out-Null
$fixture = Join-Path $root 'GenshinGachaAnalyzer.Tests/Fixtures/synthetic-ui-v4.1.json'
Copy-Item -LiteralPath $fixture -Destination (Join-Path $output 'input.json')
$exe = if ($ExecutablePath) { [IO.Path]::GetFullPath($ExecutablePath) } else { Join-Path $root "artifacts/publish/v$version-winui-x64/GenshinGachaAnalyzer.WinUI.exe" }
if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw "找不到待检查的 WinUI 入口：$exe" }
$previousVerify = $env:MARIONETTE_VERIFY
$previousDisplay = $env:MARIONETTE_DISPLAY
$previousGuide = $env:MARIONETTE_VERIFY_GUIDE
$env:MARIONETTE_VERIFY = $output
$env:MARIONETTE_DISPLAY = '-3857,2984'
try {
    if ($Guide) { $env:MARIONETTE_VERIFY_GUIDE = '1' }
    $start = [Diagnostics.ProcessStartInfo]::new($exe)
    $start.WorkingDirectory = Split-Path -Parent $exe
    $start.UseShellExecute = [bool]$ShellLaunch
    $process = [Diagnostics.Process]::Start($start)
    if (!$process.WaitForExit(180000)) { $process.Kill($true); throw "WinUI 启动检查超时：$output" }
    if ($process.ExitCode -ne 0 -or !(Test-Path (Join-Path $output 'ok.txt'))) {
        Get-ChildItem $output -Filter '*.txt' | ForEach-Object { Get-Content $_.FullName -Tail 12 }
        throw "WinUI 启动检查失败，退出码 $($process.ExitCode)：$output"
    }
    Get-Content (Join-Path $output 'ok.txt')
} finally {
    if ($null -eq $previousGuide) { Remove-Item Env:MARIONETTE_VERIFY_GUIDE -ErrorAction SilentlyContinue } else { $env:MARIONETTE_VERIFY_GUIDE = $previousGuide }
    if ($null -eq $previousVerify) { Remove-Item Env:MARIONETTE_VERIFY -ErrorAction SilentlyContinue } else { $env:MARIONETTE_VERIFY = $previousVerify }
    if ($null -eq $previousDisplay) { Remove-Item Env:MARIONETTE_DISPLAY -ErrorAction SilentlyContinue } else { $env:MARIONETTE_DISPLAY = $previousDisplay }
}
