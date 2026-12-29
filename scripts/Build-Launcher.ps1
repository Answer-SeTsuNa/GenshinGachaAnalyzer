param([Parameter(Mandatory)][string]$PublishDirectory)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$outDir = Join-Path $root 'artifacts/bootstrap'
[IO.Directory]::CreateDirectory($outDir) | Out-Null
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw '缺少 Windows .NET Framework 4.x 编译器。' }
$icon = Join-Path $root 'GenshinGachaAnalyzer.WinUI/Resources/App.ico'
$manifest = Join-Path $root 'GenshinGachaAnalyzer.WinUI/app.manifest'
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /debug- /reference:System.Web.Extensions.dll /reference:System.Windows.Forms.dll "/win32icon:$icon" "/win32manifest:$manifest" "/out:$outDir\Launcher.exe" (Join-Path $PSScriptRoot 'installer/Launcher.cs')
if ($LASTEXITCODE) { throw '启动器编译失败。' }
$files = foreach ($file in Get-ChildItem -LiteralPath $PublishDirectory -File -Recurse | Sort-Object FullName) {
    if ($file.Extension -eq '.pdb') { continue }
    $relative = [IO.Path]::GetRelativePath($PublishDirectory, $file.FullName).Replace('\', '/')
    (Get-FileHash -LiteralPath $file.FullName).Hash.ToLowerInvariant() + '  ' + $relative
}
[IO.File]::WriteAllLines((Join-Path $outDir 'files.sha256'), $files, [Text.UTF8Encoding]::new($false))
