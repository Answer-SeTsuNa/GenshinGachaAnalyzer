param([switch]$OpenAfterPublish)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
[xml]$props = Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props')
$version = [string]$props.Project.PropertyGroup.Version
$publish = Join-Path $root 'artifacts\publish'
$entry = Get-Item -LiteralPath (Join-Path $publish "v$version-winui-x64\GenshinGachaAnalyzer.WinUI.exe")
if ($entry.VersionInfo.ProductVersion.Split('+')[0] -ne $version) { throw '发布文件版本不符。' }
$shortcut = Join-Path $env:USERPROFILE 'DeskBox\自制工具\木偶祈愿分析.lnk'
$shell = New-Object -ComObject WScript.Shell
$link = $shell.CreateShortcut($shortcut)
$previous = $link.TargetPath
$registration = Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\GenshinGachaAnalyzer_is1' -ErrorAction SilentlyContinue
if ($registration.InstallLocation -and $previous -and
    $previous -in @((Join-Path $registration.InstallLocation 'Launcher.exe'), (Join-Path $registration.InstallLocation 'GenshinGachaAnalyzer.WinUI.exe'))) {
    Write-Output '已保留安装版的启动入口。运行本轮安装包以更新本机安装。'
    return
}
if ($previous -and [IO.Path]::GetRelativePath($publish, $previous) -notmatch '^(latest|v\d+\.\d+\.\d+)-winui-x64\\GenshinGachaAnalyzer\.WinUI\.exe$') {
    throw '现有快捷方式指向其他项目，未改动。'
}
if ($link.Arguments) { throw '现有入口包含自定义参数，未改动。' }
if ($previous -and (Test-Path -LiteralPath $previous) -and
    [version](Get-Item -LiteralPath $previous).VersionInfo.FileVersion -gt [version]$entry.VersionInfo.FileVersion) {
    throw '快捷方式已指向更高版本，未回退。'
}

# 先在独立目录运行发布程序，验证失败时保留原快捷方式和正在运行的版本。
& (Join-Path $PSScriptRoot 'Verify-Startup.ps1') -ExecutablePath $entry.FullName -ShellLaunch -WithData
[IO.Directory]::CreateDirectory((Split-Path -Parent $shortcut)) | Out-Null
$link.TargetPath = $entry.FullName
$link.WorkingDirectory = $entry.DirectoryName
$link.IconLocation = $entry.FullName + ',0'
$link.Save()
if ($shell.CreateShortcut($shortcut).TargetPath -ne $entry.FullName) { throw '本地入口更新失败。' }
Write-Output "本地入口已更新至 $version"

# 仅检测本项目、当前用户会话的正式窗口。隔离测试与其他安装目录无需重启。
$session = [Diagnostics.Process]::GetCurrentProcess().SessionId
$active = @(Get-CimInstance Win32_Process -Filter "Name='GenshinGachaAnalyzer.WinUI.exe' AND SessionId=$session" |
    Where-Object { $_.ExecutablePath -and $_.CommandLine -notmatch '--verify-' -and
        [IO.Path]::GetRelativePath($publish, $_.ExecutablePath) -match '^(latest|v\d+\.\d+\.\d+)-winui-x64\\GenshinGachaAnalyzer\.WinUI\.exe$' })
if ($active.ExecutablePath -contains $entry.FullName) { return }
if (!$OpenAfterPublish -and !$active.Count) { return }
foreach ($instance in $active) {
    $old = Get-Process -Id $instance.ProcessId -ErrorAction SilentlyContinue
    if (!$old -or $old.Path -ne $instance.ExecutablePath) { continue }
    $oldVersion = [version]$old.MainModule.FileVersionInfo.FileVersion
    if ($oldVersion -ge [version]$entry.VersionInfo.FileVersion) { return }
    # WinUI 版不处理旧版的窗口交接参数。只请求快捷方式指向的旧窗口正常退出。
    if ($old.Path -ne $previous -or $old.MainWindowTitle -ne '木偶祈愿分析' -or
        !$old.CloseMainWindow() -or !$old.WaitForExit(10000)) {
        throw '旧版尚未正常关闭，已保留原进程。'
    }
}
$start = [Diagnostics.ProcessStartInfo]::new($entry.FullName)
$start.WorkingDirectory = $entry.DirectoryName
$start.UseShellExecute = $false
$newProcess = [Diagnostics.Process]::Start($start)
try {
    $until = [datetime]::UtcNow.AddSeconds(80)
    do {
        Start-Sleep -Milliseconds 250
        $newProcess.Refresh()
        if ($newProcess.HasExited) { throw '新版未接替窗口，原有任务可能仍在运行。' }
        if ($newProcess.MainWindowHandle -and $newProcess.MainWindowTitle -eq '木偶祈愿分析') {
            Write-Output "木偶祈愿分析 $version 已打开。"
            return
        }
    } while ([datetime]::UtcNow -lt $until)
    Write-Warning '新版窗口尚未就绪。若仍在同步或登录，程序将继续等候交接。'
} finally { $newProcess.Dispose() }
