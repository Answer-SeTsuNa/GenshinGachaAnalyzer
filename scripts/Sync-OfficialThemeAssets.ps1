$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$assets = Get-Content (Join-Path $root 'docs/THEME_ASSETS.json') -Raw | ConvertFrom-Json
$folder = Join-Path $root 'GenshinGachaAnalyzer.WinUI/Resources/Themes'
[IO.Directory]::CreateDirectory($folder) | Out-Null
foreach ($asset in $assets) {
    if ($asset.Name -notmatch '^[A-Za-z]+$' -or $asset.Sha256 -notmatch '^[A-F0-9]{64}$' -or
        $asset.Url -notmatch '^https://(fastcdn|act-webstatic|webstatic)\.hoyoverse\.com/[a-zA-Z0-9_./-]+\.png$') {
        throw '请检查官方立绘来源清单。'
    }
    $target = Join-Path $folder ($asset.Name + '.png')
    if (Test-Path -LiteralPath $target) {
        if ((Get-FileHash $target).Hash -ne $asset.Sha256) { throw "立绘校验失败，保留本地文件 $target" }
        continue
    }
    $tmp = Join-Path $folder ([Guid]::NewGuid().ToString('N') + '.partial')
    try {
        Invoke-WebRequest -Uri $asset.Url -OutFile $tmp -MaximumRedirection 0 -TimeoutSec 45 -MaximumRetryCount 2
        if ((Get-FileHash $tmp).Hash -ne $asset.Sha256) { throw "下载的立绘校验失败 $($asset.Name)" }
        [IO.File]::Move($tmp, $target)
    } finally {
        if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp }
    }
}
