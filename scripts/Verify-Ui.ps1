param([string]$OutputDirectory, [switch]$Published, [string]$ExecutablePath, [switch]$WithOfficialLoginPage, [switch]$LoginOnly, [switch]$CatalogOnlineOnly, [switch]$PlannerOnly)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $root ('artifacts/ui-' + (Get-Date -Format 'yyyyMMdd-HHmmss')) }
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw '请使用新的隔离目录，避免混入上一次的测试档案。' }
[IO.Directory]::CreateDirectory($output) | Out-Null
[xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')
$version = [string]$props.Project.PropertyGroup.Version
$exe = if ($ExecutablePath) { [IO.Path]::GetFullPath($ExecutablePath) } elseif ($Published) { Join-Path $root "artifacts/publish/v$version-winui-x64/GenshinGachaAnalyzer.WinUI.exe" } else { Join-Path $root 'GenshinGachaAnalyzer.WinUI/bin/Release/net10.0-windows10.0.19041.0/win-x64/GenshinGachaAnalyzer.WinUI.exe' }
if (!(Test-Path -LiteralPath $exe)) { throw '请先运行 WinUI 3 发布或 Release 编译。' }
Copy-Item -LiteralPath (Join-Path $root 'GenshinGachaAnalyzer.Tests/Fixtures/synthetic-ui-v4.1.json') -Destination (Join-Path $output 'input.json')
$oldVerify = $env:MARIONETTE_VERIFY
$oldDisplay = $env:MARIONETTE_DISPLAY
$env:MARIONETTE_VERIFY = $output
$env:MARIONETTE_DISPLAY = '-3857,2984'
try {
    $start = [Diagnostics.ProcessStartInfo]::new($exe)
    $start.WorkingDirectory = Split-Path -Parent $exe
    $start.UseShellExecute = $false
    if ($CatalogOnlineOnly) { $start.Environment['MARIONETTE_VERIFY_CATALOG'] = '1' }
    $process = [Diagnostics.Process]::Start($start)
    if (!$process.WaitForExit(180000)) { $process.Kill($true); throw "WinUI UI 验证超时：$output" }
    if ($process.ExitCode -ne 0 -or !(Test-Path (Join-Path $output 'ok.txt'))) {
        Get-ChildItem $output -Filter '*.txt' | ForEach-Object { Get-Content $_.FullName -Tail 12 }
        throw "WinUI UI 验证失败，退出码 $($process.ExitCode)：$output"
    }
    Get-Content (Join-Path $output 'ok.txt')
} finally {
    if ($null -eq $oldVerify) { Remove-Item Env:MARIONETTE_VERIFY -ErrorAction SilentlyContinue } else { $env:MARIONETTE_VERIFY = $oldVerify }
    if ($null -eq $oldDisplay) { Remove-Item Env:MARIONETTE_DISPLAY -ErrorAction SilentlyContinue } else { $env:MARIONETTE_DISPLAY = $oldDisplay }
}
