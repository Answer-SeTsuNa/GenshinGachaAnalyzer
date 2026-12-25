param([string]$OutputDirectory, [switch]$Published, [string]$ExecutablePath, [switch]$WithOfficialLoginPage, [switch]$LoginOnly, [switch]$CatalogOnlineOnly, [switch]$PlannerOnly)
$ErrorActionPreference = 'Stop'
$verifyRoot = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $verifyRoot ('artifacts/ui-' + (Get-Date -Format 'yyyyMMdd-HHmmss')) }
$verifyOutput = [System.IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath (Join-Path $verifyOutput 'gacha.db')) { throw '请使用新的隔离目录，避免混入上一次的测试档案。' }
$verifyExecutable = Join-Path $verifyRoot 'GenshinGachaAnalyzer.WPF/bin/Release/net10.0-windows10.0.19041.0/GenshinGachaAnalyzer.exe'
if ($Published) {
    [xml]$props = Get-Content (Join-Path $verifyRoot 'Directory.Build.props')
    $verifyVersion = $props.Project.PropertyGroup.Version
    $verifyExecutable = Join-Path $verifyRoot "artifacts/publish/v$verifyVersion-win-x64/GenshinGachaAnalyzer.exe"
}
$verifyFixture = Join-Path $verifyRoot 'GenshinGachaAnalyzer.Tests/Fixtures/synthetic-ui-v4.1.json'
if ($ExecutablePath) { $verifyExecutable = [IO.Path]::GetFullPath($ExecutablePath) }
if (-not (Test-Path -LiteralPath $verifyExecutable)) { throw '请先运行 Build.ps1。' }
$verifyArguments = '--verify-ui "' + $verifyOutput + '" "' + $verifyFixture + '"'
$verifyStart = [Diagnostics.ProcessStartInfo]::new($verifyExecutable)
$verifyStart.UseShellExecute = $false
$verifyStart.ArgumentList.Add('--verify-ui'); $verifyStart.ArgumentList.Add($verifyOutput); $verifyStart.ArgumentList.Add($verifyFixture)
if ($WithOfficialLoginPage) { $verifyStart.ArgumentList.Add('--verify-official-login-page') }
if ($LoginOnly) { $verifyStart.ArgumentList.Add('--verify-login-only') }
if ($PlannerOnly) { $verifyStart.ArgumentList.Add('--verify-planner-only') }
if ($CatalogOnlineOnly) { $verifyStart.ArgumentList.Add('--verify-catalog-online') }
$verifyProcess = [Diagnostics.Process]::Start($verifyStart)
if (!$verifyProcess.WaitForExit(180000)) { $verifyProcess.Kill(); throw "UI 验证超时：$verifyOutput" }
if ($verifyProcess.ExitCode -ne 0) {
    if ($env:GITHUB_ACTIONS -eq 'true') {
        # 只输出合成用例的渲染进度、异常类型、代码内固定的断言和方法名。
        $progress = Join-Path $verifyOutput 'ui-render-progress.log'
        if (Test-Path -LiteralPath $progress) {
            Get-Content -LiteralPath $progress -Tail 4 | Where-Object { $_ -match '^[\w.-]+\.png (navigation|layout ready|capture|captured)$' } | Write-Host
        }
        foreach ($file in Get-ChildItem -LiteralPath $verifyOutput -Filter 'ui-*-error.txt') {
            $lines = @(Get-Content -LiteralPath $file.FullName)
            if (!$lines.Count) { continue }
            if ($lines[0] -match '^([\w.]+Exception): (.+)$') {
                $kind = $Matches[1]
                $message = $Matches[2]
                Write-Host $kind
                $assertions = Get-ChildItem -LiteralPath (Join-Path $verifyRoot 'GenshinGachaAnalyzer.WPF/Infrastructure') -Filter 'UiVerifier*.cs'
                if ($message -match '^[\w .，。：、（）/]+$' -and ($assertions | Select-String -SimpleMatch ('"' + $message + '"') -Quiet)) {
                    Write-Host $message
                }
            }
            foreach ($line in $lines) {
                if ($line -match '^\s+at (GenshinGachaAnalyzer[.\w+<>]+)\(') { Write-Host $Matches[1] }
            }
        }
    }
    throw "UI 验证失败，请检查 $verifyOutput 中的错误文件。"
}
$bindingLog = Join-Path $verifyOutput 'bindings.log'
if ((Get-Item -LiteralPath $bindingLog).Length -gt 0) { throw "存在 WPF Binding 错误：$bindingLog" }
Write-Output "验证完成，PNG 与报告：$verifyOutput"

