param([string]$OutputDirectory, [string]$PreviousInstallerPath, [switch]$LowIntegrityDirectory, [switch]$IsolatedRegistration)
$ErrorActionPreference = 'Stop'
$verificationRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$artifactRoot = Join-Path $verificationRoot 'artifacts'
[xml]$props = Get-Content (Join-Path $verificationRoot 'Directory.Build.props')
$version = [string]$props.Project.PropertyGroup.Version
if (!$OutputDirectory) { $OutputDirectory = Join-Path $artifactRoot ('installer-check-' + [guid]::NewGuid().ToString('N')) }
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (!$output.StartsWith($artifactRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $output)) {
    throw '安装验证必须使用 artifacts 内的新建隔离目录。'
}
$verificationId = if ($IsolatedRegistration) { 'GachaVerify.' + [guid]::NewGuid().ToString('N') } else { 'GenshinGachaAnalyzer' }
if ($IsolatedRegistration -and $PreviousInstallerPath) { throw '隔离登记不支持使用正式旧安装包。' }
$installDirectory = Join-Path $output '中文 安装目录'
$linkPath = if ($IsolatedRegistration) {
    Join-Path $installDirectory "$verificationId.lnk"
} else {
    Join-Path $env:USERPROFILE 'DeskBox\自制工具\木偶祈愿分析.lnk'
}
if (Test-Path -LiteralPath $linkPath) { throw "已有启动入口，请使用 -IsolatedRegistration 隔离验证。" }
$registryPath = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\' + $verificationId + '_is1'
$registry = [Microsoft.Win32.RegistryKey]::OpenBaseKey([Microsoft.Win32.RegistryHive]::CurrentUser, [Microsoft.Win32.RegistryView]::Registry64)
$existing = $registry.OpenSubKey($registryPath)
if ($existing) { $existing.Dispose(); $registry.Dispose(); throw '检测到已有正式安装，拒绝覆盖。请在干净测试用户或 CI 中运行安装验证。' }
$setup = Join-Path $artifactRoot "GenshinGachaAnalyzer-Setup-v$version-winui-x64.exe"
if (!$IsolatedRegistration -and !(Test-Path -LiteralPath $setup)) { throw '请先运行 Package.ps1。' }
[IO.Directory]::CreateDirectory($output) | Out-Null
if ($IsolatedRegistration) {
    # 单独 AppId 与安装包，绝不覆盖作者已有安装/快捷方式/卸载登记。
    $compiler = & (Join-Path $PSScriptRoot 'Get-InnoSetup.ps1')
    $publish = Join-Path $artifactRoot "publish/v$version-winui-x64"
    & (Join-Path $PSScriptRoot 'Build-Launcher.ps1') -PublishDirectory $publish
    & $compiler '/Qp' "/DAppVersion=$version" "/DProjectRoot=$verificationRoot" "/DPublishDir=$publish" "/DInstallerAppId=$verificationId" "/O$output" '/Fverification-setup' (Join-Path $PSScriptRoot 'installer/GenshinGachaAnalyzer.iss')
    if ($LASTEXITCODE -ne 0) { throw '隔离安装包构建失败。' }
    $setup = Join-Path $output 'verification-setup.exe'
    & icacls.exe $setup /setintegritylevel Medium | Out-Null
    if ($LASTEXITCODE -ne 0) { throw '隔离安装器运行标记设置失败。' }
}
# 可使用 Low 继承标签复现作者的自定义安装目录。
# 只设置本次隔离目录，不在安装后修正 EXE，从而真实验证安装器输出。
$testIntegrity = if ($LowIntegrityDirectory) { '(OI)(CI)L' } else { '(OI)(CI)M' }
& icacls.exe $output /setintegritylevel $testIntegrity | Out-Null
if ($LASTEXITCODE -ne 0) { throw '无法准备正常完整性的隔离安装目录。' }
$launcher = Join-Path $installDirectory 'Launcher.exe'
$statePath = Join-Path $installDirectory 'current.json'
$versions = Join-Path $installDirectory 'versions'
$appName = 'GenshinGachaAnalyzer.WinUI.exe'
# 禁用程序组选择页后，Inno 会忽略 /GROUP 参数，测试包在编译时指定独立组名。
$groupName = if ($IsolatedRegistration) { $verificationId } else { '木偶祈愿分析' }
$groupDirectory = Join-Path ([Environment]::GetFolderPath('Programs')) $groupName
if (Test-Path -LiteralPath $groupDirectory) { throw '已有同名程序组，请使用 -IsolatedRegistration 隔离验证。' }
$uninstaller = Join-Path $installDirectory 'unins000.exe'
$steps = [Collections.Generic.List[string]]::new()
function Invoke-InstallerProcess([string]$Executable, [string[]]$Arguments) {
    $info = [Diagnostics.ProcessStartInfo]::new($Executable)
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    foreach ($argument in $Arguments) { $info.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::Start($info)
    try {
        if (!$process.WaitForExit(180000)) { $process.Kill($true); throw '安装器操作超时。' }
        if ($process.ExitCode -ne 0) { throw "安装器退出码：$($process.ExitCode)" }
    } finally { $process.Dispose() }
}
function Read-Registration {
    $key = $registry.OpenSubKey($registryPath)
    if (!$key) { throw '缺少 Windows 卸载登记。' }
    try { return @{ Version=$key.GetValue('DisplayVersion'); Location=$key.GetValue('InstallLocation') } }
    finally { $key.Dispose() }
}
function Read-InstallState {
    $state = Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json
    if ($state.current -isnot [string] -or $state.current -cnotmatch '^\d+\.\d+\.\d+-[0-9a-f]{32}$' -or
        $state.pending -isnot [bool]) { throw '版本指针格式无效。' }
    # 回退测试会临时移动程序。只允许本次安装生成的真实子目录。
    foreach ($dir in @($installDirectory, $versions, (Join-Path $versions $state.current))) {
        $folder = Get-Item -LiteralPath $dir
        if (!$folder.PSIsContainer -or ($folder.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw '版本目录不是普通文件夹，停止验证。'
        }
    }
    return $state
}
# WScript.Shell 的快捷方式属性经过系统 ANSI 代码页；英文 CI 无法可靠读取中文路径。
# 直接使用 IShellLinkW，验证安装器实际写入的 Unicode 目标与工作目录。
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
public static class InstallerShortcutReader {
    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink { }
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int capacity, IntPtr findData, uint flags);
        void GetIDList(out IntPtr itemList);
        void SetIDList(IntPtr itemList);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder description, int capacity);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string description);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder directory, int capacity);
    }
    public static string[] Read(string path) {
        object shortcut = new ShellLink();
        try {
            ((IPersistFile)shortcut).Load(path, 0);
            var link = (IShellLinkW)shortcut;
            var target = new StringBuilder(32768);
            var directory = new StringBuilder(32768);
            link.GetPath(target, target.Capacity, IntPtr.Zero, 4);
            link.GetWorkingDirectory(directory, directory.Capacity);
            return new[] { target.ToString(), directory.ToString() };
        } finally { Marshal.FinalReleaseComObject(shortcut); }
    }
}
'@
$runningApp = $null
try {
    $firstSetup = if ($PreviousInstallerPath) { [IO.Path]::GetFullPath($PreviousInstallerPath) } else { $setup }
    Invoke-InstallerProcess $firstSetup @('/SP-', '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/RESTARTEXITCODE=10', '/TASKS=', "/DIR=$installDirectory", "/GROUP=$groupName", "/LOG=$(Join-Path $output 'install.log')")
    $registration = Read-Registration
    if ([IO.Path]::GetFullPath($registration.Location).TrimEnd('\') -ne $installDirectory) { throw '安装目录登记不正确。' }
    $steps.Add('中文与空格路径安装通过；Windows 卸载入口已登记。')
    if ($PreviousInstallerPath -and !(Test-Path -LiteralPath $statePath)) {
        $oldSlot = 'legacy'
        $oldDir = $installDirectory
    } else {
        $first = Read-InstallState
        if (!$first.pending) { throw '首次安装没有等待启动确认。' }
        $oldSlot = $first.current
        $oldDir = Join-Path $versions $oldSlot
        & (Join-Path $PSScriptRoot 'Verify-Startup.ps1') -ExecutablePath $launcher -OutputDirectory (Join-Path $output 'startup-first') -ShellLaunch -Guide
        $healthy = Read-InstallState
        if ($healthy.pending -or $healthy.current -ne $oldSlot) { throw '首次启动未确认新版本。' }
    }
    $sentinel = Join-Path $installDirectory 'synthetic-user-data'
    [IO.Directory]::CreateDirectory($sentinel) | Out-Null
    [IO.File]::WriteAllText((Join-Path $sentinel 'gacha.db'), 'synthetic archive; not a real database')
    [IO.File]::WriteAllText((Join-Path $sentinel 'settings.json'), '{"synthetic":true}')
    $sentinelHashes = @(Get-ChildItem -LiteralPath $sentinel -File | Get-FileHash)
    if (!$PreviousInstallerPath) {
        $switchTest = Join-Path $output 'handoff'
        [IO.Directory]::CreateDirectory($switchTest) | Out-Null
        $start = [Diagnostics.ProcessStartInfo]::new((Join-Path $oldDir $appName))
        $start.WorkingDirectory = $oldDir
        $start.UseShellExecute = $false
        $start.Environment['MARIONETTE_DISPLAY'] = '-3857,2984'
        $start.Environment['MARIONETTE_VERIFY'] = $switchTest
        $start.Environment['MARIONETTE_VERIFY_SWITCH'] = '1'
        $runningApp = [Diagnostics.Process]::Start($start)
        for ($i = 0; $i -lt 300 -and !$runningApp.HasExited -and !(Test-Path (Join-Path $switchTest 'busy.txt')); $i++) {
            Start-Sleep -Milliseconds 100
        }
        if ($runningApp.HasExited -or !(Test-Path (Join-Path $switchTest 'busy.txt'))) { throw '旧版未进入模拟写入状态。' }
    }
    # 独占旧版 DLL 的写入和删除权限，复现更新时旧文件无法替换的情况。
    $lockedFile = Join-Path $oldDir 'GenshinGachaAnalyzer.WinUI.dll'
    if (!(Test-Path -LiteralPath $lockedFile)) { $lockedFile = Join-Path $oldDir $appName }
    $oldHash = (Get-FileHash -LiteralPath $lockedFile).Hash
    $lock = [IO.File]::Open($lockedFile, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try {
        # 不传 DIR/GROUP，验证安装位置和开始菜单组沿用原设置。
        Invoke-InstallerProcess $setup @('/SP-', '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/RESTARTEXITCODE=10', '/TASKS=', "/LOG=$(Join-Path $output 'upgrade.log')")
    } finally { $lock.Dispose() }
    $registration = Read-Registration
    if ($registration.Version -ne $version -or [IO.Path]::GetFullPath($registration.Location).TrimEnd('\') -ne $installDirectory) { throw '升级后版本或位置不正确。' }
    $next = Read-InstallState
    if (!$next.current.StartsWith("$version-") -or $next.current -eq $oldSlot -or $next.previous -ne $oldSlot -or !$next.pending) {
        throw '升级未切换到全新的目录，或未保留原版本用于回退。'
    }
    if ((Get-FileHash -LiteralPath $lockedFile).Hash -ne $oldHash) { throw '升级改动了旧版文件。' }
    $newDir = Join-Path $versions $next.current
    $newExe = Join-Path $newDir $appName
    foreach ($hash in $sentinelHashes) { if ((Get-FileHash -LiteralPath $hash.Path).Hash -ne $hash.Hash) { throw '升级修改了用户文件。' } }
    $steps.Add('旧文件占用时安装到独立版本目录，保留旧版本和合成用户文件。')
    $publish = Join-Path $artifactRoot "publish/v$version-winui-x64"
    $fileCount = 0
    foreach ($file in Get-ChildItem -LiteralPath $publish -Recurse -File) {
        if ($file.Extension -eq '.pdb') { continue }
        $relative = [IO.Path]::GetRelativePath($publish, $file.FullName)
        $installed = Join-Path $newDir $relative
        if (!(Test-Path -LiteralPath $installed) -or (Get-FileHash -LiteralPath $installed).Hash -ne (Get-FileHash -LiteralPath $file.FullName).Hash) { throw "安装文件缺失或摘要不一致：$relative" }
        $fileCount++
    }
    $steps.Add("$fileCount 个运行文件、资源与许可证逐项 SHA256 校验通过。")
    if (Test-Path -LiteralPath (Join-Path $groupDirectory "木偶祈愿分析.lnk")) { throw "开始菜单不应出现重复的启动入口。" }
    if (!(Test-Path -LiteralPath $linkPath)) { throw "缺少启动快捷方式：$linkPath" }
    $link = [InstallerShortcutReader]::Read($linkPath)
    if ($link[0] -ne $launcher -or $link[1] -ne $installDirectory) { throw "启动快捷方式指向错误。目标：$($link[0])；工作目录：$($link[1])；预期：$launcher" }
    if (!(Test-Path -LiteralPath (Join-Path $groupDirectory '卸载 木偶祈愿分析.lnk'))) { throw '缺少卸载快捷方式。' }
    $steps.Add('启动快捷方式和开始菜单卸载入口正确。')
    if ($runningApp -and $runningApp.HasExited) { throw '安装时意外退出正在写入的旧版。' }
    & (Join-Path $PSScriptRoot 'Verify-Startup.ps1') -ExecutablePath $launcher -OutputDirectory (Join-Path $output 'startup') -ShellLaunch -Guide
    if ($runningApp) {
        if (!$runningApp.HasExited -or $runningApp.ExitCode -ne 0 -or !(Test-Path (Join-Path $switchTest 'finished.txt'))) {
            throw '旧版未在完成模拟写入后正常交接。'
        }
        $steps.Add('旧版在安装时保持运行，收到切换请求后等待模拟写入完成，再正常退出。')
    }
    $healthy = Read-InstallState
    if ($healthy.pending -or $healthy.current -ne $next.current -or $healthy.previous -ne $oldSlot) { throw '升级后启动确认或回退指针不正确。' }
    & (Join-Path $PSScriptRoot 'Verify-Ui.ps1') -ExecutablePath $launcher -OutputDirectory (Join-Path $output 'ui')
    $steps.Add('已安装应用启动与合成档案 UI 验证通过，未读取真实 AppData 数据库。')
    if ($oldSlot -ne 'legacy') {
        $held = "$newExe.held"
        [IO.File]::Move($newExe, $held)
        try {
            & (Join-Path $PSScriptRoot 'Verify-Startup.ps1') -ExecutablePath $launcher -OutputDirectory (Join-Path $output 'rollback') -ShellLaunch -Guide
            $reverted = Read-InstallState
            if ($reverted.current -ne $oldSlot -or $reverted.pending) { throw '主程序缺失时未回退到上个已验证版本。' }
        } finally { [IO.File]::Move($held, $newExe) }
        $steps.Add('新版主程序不可用时自动回退，上一版首次引导验证通过。')
    }
    Invoke-InstallerProcess $uninstaller @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=$(Join-Path $output 'uninstall.log')")
    foreach ($path in @($launcher, $statePath, $newExe, $lockedFile)) {
        if (Test-Path -LiteralPath $path) { throw "卸载后残留安装文件：$path" }
    }
    $remainingKey = $registry.OpenSubKey($registryPath)
    if ($remainingKey) { $remainingKey.Dispose(); throw '卸载登记未移除。' }
    if (Test-Path -LiteralPath $linkPath) { throw "卸载后仍存在启动快捷方式。" }
    if (Test-Path -LiteralPath $groupDirectory) { throw '开始菜单快捷方式未清理。' }
    foreach ($hash in $sentinelHashes) { if ((Get-FileHash -LiteralPath $hash.Path).Hash -ne $hash.Hash) { throw '卸载修改了用户文件。' } }
    $steps.Add('卸载清理程序、快捷方式和登记；合成用户文件保留。')
    $steps | Set-Content -LiteralPath (Join-Path $output 'installer-verification.txt') -Encoding utf8
    $steps | Write-Output
} finally {
    if ($runningApp) {
        if (!$runningApp.HasExited) {
            [void]$runningApp.CloseMainWindow()
            if (!$runningApp.WaitForExit(5000)) { $runningApp.Kill($true); $runningApp.WaitForExit() }
        }
        $runningApp.Dispose()
    }
    # 失败时也仅卸载此次隔离安装，不枚举或删除作者的数据目录。
    # Inno 的卸载器自删除有短暂延迟；以登记判断是否仍需卸载，不能只看 EXE。
    $cleanupKey = $registry.OpenSubKey($registryPath)
    $cleanupLocation = $null
    if ($cleanupKey) {
        try { $cleanupLocation = [string]$cleanupKey.GetValue('InstallLocation') }
        finally { $cleanupKey.Dispose() }
    }
    if ($cleanupLocation -and $cleanupLocation.TrimEnd('\') -eq $installDirectory -and (Test-Path -LiteralPath $uninstaller)) {
        Invoke-InstallerProcess $uninstaller @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=$(Join-Path $output 'cleanup.log')")
    }
    $registry.Dispose()
}
