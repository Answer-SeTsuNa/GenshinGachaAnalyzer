param([switch]$SkipTests)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    & (Join-Path $PSScriptRoot 'Sync-OfficialThemeAssets.ps1')
    dotnet restore GenshinGachaAnalyzer.sln
    if ($LASTEXITCODE -ne 0) { throw 'restore failed' }
    dotnet build GenshinGachaAnalyzer.sln -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'build failed' }
    if (!$SkipTests) {
        [xml]$props = Get-Content Directory.Build.props
        $version = [string]$props.Project.PropertyGroup.Version
        $report = Join-Path $root "artifacts/TestResults/core-tests-v$version-inprocess.json"
        $previousTemp = $env:TEMP; $previousTmp = $env:TMP
        try {
            $env:TEMP = Join-Path $root 'artifacts/test-temp'
            $env:TMP = $env:TEMP
            [IO.Directory]::CreateDirectory($env:TEMP) | Out-Null
            dotnet run --project (Join-Path $PSScriptRoot 'TestRunner/TestRunner.csproj') -c Release -- $report
            if ($LASTEXITCODE -ne 0) { throw 'Core tests failed' }
        } finally { $env:TEMP = $previousTemp; $env:TMP = $previousTmp }
    }
    [xml]$props = Get-Content Directory.Build.props
    $version = [string]$props.Project.PropertyGroup.Version
    $outDir = Join-Path $root "artifacts/publish/v$version-winui-x64"
    if (Test-Path -LiteralPath $outDir) { Remove-Item -LiteralPath $outDir -Recurse -Force }
    dotnet publish GenshinGachaAnalyzer.WinUI/GenshinGachaAnalyzer.WinUI.csproj -c Release --no-restore -o $outDir
    if ($LASTEXITCODE -ne 0) { throw 'WinUI 3 publish failed' }
    foreach ($item in @('App.xbf','GenshinGachaAnalyzer.WinUI.pri','GenshinGachaAnalyzer.WinUI.exe','Assets/App.ico','Assets/App.rounded.png','Assets/WishReference.png','LICENSE','THIRD_PARTY_NOTICES.md')) {
        if (!(Test-Path -LiteralPath (Join-Path $outDir $item) -PathType Leaf)) { throw "missing publish file $item" }
    }
    $catalog = Get-Content -LiteralPath 'GenshinGachaAnalyzer.Core/Resources/items.json' -Raw | ConvertFrom-Json
    foreach ($item in $catalog) {
        if (!(Test-Path -LiteralPath (Join-Path $outDir "Assets/$($item.Id).png") -PathType Leaf)) {
            throw "Missing item image in published app: $($item.Id)"
        }
    }
    $entry = Join-Path $outDir 'GenshinGachaAnalyzer.WinUI.exe'
    if ((Get-Item -LiteralPath $entry).VersionInfo.ProductVersion.Split('+')[0] -ne $version) { throw 'publish version does not match Directory.Build.props' }
    Write-Output $entry
} finally { Pop-Location }
