param([string]$Version)
$ErrorActionPreference = 'Stop'
$packageRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$artifactFolder = Join-Path $packageRoot 'artifacts'
[xml]$versionProps = Get-Content (Join-Path $packageRoot 'Directory.Build.props')
$projectVersion = [string]$versionProps.Project.PropertyGroup.Version
if (!$Version) { $Version = $projectVersion }
if ($Version -ne $projectVersion) { throw 'Package version must match Directory.Build.props.' }
$publishFolder = Join-Path $artifactFolder "publish/v$Version-winui-x64"
if (!(Test-Path -LiteralPath (Join-Path $publishFolder 'GenshinGachaAnalyzer.WinUI.exe'))) { throw '请先完成 WinUI 3 自包含发布。' }
Add-Type -AssemblyName System.IO.Compression

function Write-Package([string]$Path, [string]$Base, [string[]]$Files) {
    $archiveStream = [IO.File]::Open($Path, [IO.FileMode]::Create)
    $archive = [IO.Compression.ZipArchive]::new($archiveStream, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($relative in $Files) {
            $full = [IO.Path]::GetFullPath((Join-Path $Base $relative))
            if (!$full.StartsWith($Base.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) { throw '打包路径超出项目范围。' }
            $entry = $archive.CreateEntry($relative.Replace('\', '/'), [IO.Compression.CompressionLevel]::Optimal)
            $inputStream = [IO.File]::OpenRead($full)
            $outputStream = $entry.Open()
            try { $inputStream.CopyTo($outputStream) } finally { $outputStream.Dispose(); $inputStream.Dispose() }
        }
    } finally { $archive.Dispose(); $archiveStream.Dispose() }
}

Push-Location $packageRoot
try {
    # 参考源码、缓存、构建输出和隔离测试数据库不进入源码交付包。
    $sourceFiles = @(foreach ($sourceRoot in @('GenshinGachaAnalyzer.Core', 'GenshinGachaAnalyzer.WinUI', 'GenshinGachaAnalyzer.Tests', 'docs', 'scripts', '.github')) {
        Get-ChildItem -LiteralPath (Join-Path $packageRoot $sourceRoot) -File -Recurse -Force | ForEach-Object {
            $relative = [IO.Path]::GetRelativePath($packageRoot, $_.FullName).Replace('\', '/')
            if ($relative -notmatch '/(bin|obj|\.vs|TestResults|logs|backups)/|^scripts/dev/|/Resources/Themes/|\.(db|db-wal|db-shm|log|partial|pfx|p12|pem|key|pdb|exe|dll|nupkg|snupkg|user|suo|msix|msixupload|msixbundle|appx|appxupload|appxbundle)$|(^|/)(settings\.json|\.env(\..*)?)$') { $relative }
        }
    })
    $sourceFiles += @('.editorconfig', '.gitignore', 'Directory.Build.props', 'GenshinGachaAnalyzer.sln', 'global.json', 'LICENSE', 'NuGet.Config', 'README.md', 'THIRD_PARTY_NOTICES.md', 'AGENTS.md', 'CONTRIBUTING.md', 'SECURITY.md', 'CHANGELOG.md')
    # 未跟踪的本地文件（如测试截图和临时导出）不能随目录扫描进入源码包。
    if (Test-Path -LiteralPath (Join-Path $packageRoot '.git')) {
        $tracked = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        git -c core.quotepath=false ls-files --cached | ForEach-Object { [void]$tracked.Add($_) }
        if ($LASTEXITCODE -ne 0 -or !$tracked.Contains('Directory.Build.props')) { throw '无法核对源码清单。' }
        $sourceFiles = @($sourceFiles | Where-Object { $tracked.Contains($_) })
    }
    $sourceArchive = Join-Path $artifactFolder "GenshinGachaAnalyzer-v$Version-source.zip"
    Write-Package $sourceArchive $packageRoot $sourceFiles
    $binaryFiles = @(Get-ChildItem -LiteralPath $publishFolder -File -Recurse | ForEach-Object { [IO.Path]::GetRelativePath($publishFolder, $_.FullName) })
    foreach ($relative in $binaryFiles) {
        if ($relative.Replace('\', '/') -match '(^|/)(logs|backups|WebView2|[^/]*\.WebView2)/|(^|/)(settings\.json|\.env(\..*)?)$|\.(db|db-wal|db-shm|sqlite|sqlite3|log|bak|pdb|pfx|p12|pem|key|user)$') {
            throw '发布目录含有本地数据、调试符号或密钥文件，已停止打包。'
        }
    }
    $binaryArchive = Join-Path $artifactFolder "GenshinGachaAnalyzer-v$Version-winui-x64.zip"
    Write-Package $binaryArchive $publishFolder $binaryFiles
    & (Join-Path $PSScriptRoot 'Build-Installer.ps1')
    $installer = Join-Path $artifactFolder "GenshinGachaAnalyzer-Setup-v$Version-winui-x64.exe"
    # 发布校验文件仅含包名和摘要，不暴露构建机绝对路径。
    $checksums = @($installer, $binaryArchive, $sourceArchive) | ForEach-Object { (Get-FileHash -LiteralPath $_ -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + [IO.Path]::GetFileName($_) }
    [IO.File]::WriteAllLines((Join-Path $artifactFolder "v$Version-SHA256SUMS.txt"), $checksums, [Text.UTF8Encoding]::new($false))
    Get-Item -LiteralPath $installer, $sourceArchive, $binaryArchive | Select-Object Name, Length
} finally { Pop-Location }


