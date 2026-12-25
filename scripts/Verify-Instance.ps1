param([Parameter(Mandatory)][string]$PriorExecutable, [Parameter(Mandatory)][string]$NewExecutable)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$output = Join-Path $root ('artifacts/instance-' + [guid]::NewGuid().ToString('N'))
$fixture = Join-Path $root 'GenshinGachaAnalyzer.Tests/Fixtures/synthetic-ui-v4.1.json'
$prior = Get-Item -LiteralPath $PriorExecutable
$current = Get-Item -LiteralPath $NewExecutable
if ([version]$prior.VersionInfo.FileVersion -ge [version]$current.VersionInfo.FileVersion) { throw '需要两个支持窗口交接的不同版本。' }
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class InstanceWindowTest {
    [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr h, int state);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr h);
    [DllImport("user32.dll")] public static extern bool EnableWindow(IntPtr h, bool value);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint message, IntPtr w, IntPtr l);
}
'@
$children = [Collections.Generic.List[Diagnostics.Process]]::new()
function Start-IsolatedInstance($binary, $name) {
    $folder = Join-Path $output $name
    $info = [Diagnostics.ProcessStartInfo]::new($binary.FullName)
    $info.UseShellExecute = $false
    foreach ($part in @('--verify-startup',$folder,$fixture,'--interactive','--verify-instance-pair')) { $info.ArgumentList.Add($part) }
    $process = [Diagnostics.Process]::Start($info)
    $children.Add($process)
    return $process
}
function Wait-InstanceReady($process, $name) {
    $until = [datetime]::UtcNow.AddSeconds(25)
    do {
        Start-Sleep -Milliseconds 100
        $process.Refresh()
        if ($process.HasExited) { throw "$name 意外退出，退出码 $($process.ExitCode)" }
        if (Test-Path -LiteralPath "$output/$name/preview-ready.txt") {
            return [IntPtr][long](Get-Content -LiteralPath "$output/$name/instance-window.txt" -Raw)
        }
    } while ([datetime]::UtcNow -lt $until)
    throw "$name 未就绪，见 $output"
}
try {
    $first = Start-IsolatedInstance $prior 'old'
    $hwnd = Wait-InstanceReady $first 'old'
    [InstanceWindowTest]::ShowWindowAsync($hwnd, 7) | Out-Null
    for ($i = 0; $i -lt 50 -and ![InstanceWindowTest]::IsIconic($hwnd); $i++) { Start-Sleep -Milliseconds 100 }
    if (![InstanceWindowTest]::IsIconic($hwnd)) { throw '未能最小化隔离窗口。' }
    $second = Start-IsolatedInstance $prior 'duplicate'
    if (!$second.WaitForExit(6000)) { throw '重复启动进程超时。' }
    if ($second.ExitCode -ne 0 -or $first.HasExited -or (Test-Path "$output/duplicate/gacha.db")) { throw '同版本进程未正确退出。' }
    for ($i = 0; $i -lt 50 -and [InstanceWindowTest]::IsIconic($hwnd); $i++) { Start-Sleep -Milliseconds 100 }
    if ([InstanceWindowTest]::IsIconic($hwnd)) { throw '重复启动未恢复原窗口。' }
    # 模拟被模态对话框禁用的主窗口，仅操作本次测试实例。
    [InstanceWindowTest]::EnableWindow($hwnd, $false) | Out-Null
    $upgrade = Start-IsolatedInstance $current 'upgrade'
    Start-Sleep -Milliseconds 1600
    if ($first.HasExited -or $upgrade.HasExited -or (Test-Path "$output/upgrade/gacha.db")) { throw '弹窗期间不应交接。' }
    [InstanceWindowTest]::EnableWindow($hwnd, $true) | Out-Null
    $newWindow = Wait-InstanceReady $upgrade 'upgrade'
    if (!$first.WaitForExit(5000) -or $first.ExitCode -ne 0) { throw '旧进程未正常退出。' }
    $older = Start-IsolatedInstance $prior 'downgrade'
    if (!$older.WaitForExit(6000) -or $older.ExitCode -ne 0 -or $upgrade.HasExited) { throw '旧版不应替换新版。' }
    "通过重复打开、最小化恢复、弹窗等待、新版接替、旧版防回退。$output"
} finally {
    foreach ($child in $children) {
        if (!$child.HasExited) {
            $child.Refresh()
            $handle = if ($child -eq $first) { $hwnd } elseif ($child -eq $upgrade) { $newWindow }
            if ($handle) {
                [InstanceWindowTest]::EnableWindow($handle, $true) | Out-Null
                [InstanceWindowTest]::PostMessage($handle, 16, 0, 0) | Out-Null
            }
            if (!$child.WaitForExit(5000)) { $child.Kill() } # 仅限本次创建的合成测试进程
        }
        $child.Dispose()
    }
}
