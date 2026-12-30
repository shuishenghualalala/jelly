param(
    [string]$Version = '0.2.0',
    [string]$DotnetExe = ''
)
$ErrorActionPreference = 'Stop'

$root = Split-Path $PSScriptRoot -Parent
$csproj = Join-Path $root 'src\Jelly\Jelly.csproj'
$distDir = Join-Path $root 'dist'
$releaseDir = Join-Path $root 'release'

if (-not $DotnetExe) {
    $cmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($cmd) { $DotnetExe = $cmd.Source }
    elseif (Test-Path "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe") { $DotnetExe = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" }
    elseif (Test-Path "$env:ProgramFiles\dotnet\dotnet.exe") { $DotnetExe = "$env:ProgramFiles\dotnet\dotnet.exe" }
    else { throw 'dotnet SDK not found' }
}

New-Item -ItemType Directory -Force $releaseDir | Out-Null
$stageLite = Join-Path $releaseDir 'stage-lite'
$stageStandalone = Join-Path $releaseDir 'stage-standalone'
Remove-Item $stageLite, $stageStandalone -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $stageLite, $stageStandalone | Out-Null

$supportFiles = @('jelly-install.ps1', 'jelly-uninstall.ps1', '安装.cmd', '卸载.cmd')

Write-Host '1/2 构建轻量版 (Framework-Dependent)...'
& $DotnetExe publish $csproj -c Release -r win-x64 --self-contained false `
    -p:PublishSingleFile=true -p:RollForward=Major -p:EnableCompressionInSingleFile=false `
    -p:DebugType=none -p:DebugSymbols=false `
    -o $stageLite
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Copy-Item (Join-Path $stageLite 'Jelly.exe') (Join-Path $distDir 'Jelly.exe') -Force
foreach ($f in $supportFiles) { Copy-Item (Join-Path $distDir $f) $stageLite -Force }
$liteZip = Join-Path $releaseDir "Jelly-v$Version-win-x64-lite.zip"
if (Test-Path $liteZip) { Remove-Item $liteZip -Force }
Compress-Archive -Path (Join-Path $stageLite '*') -DestinationPath $liteZip -Force

Write-Host '2/2 构建零依赖便携版 (Self-Contained)...'
& $DotnetExe publish $csproj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none -p:DebugSymbols=false `
    -o $stageStandalone
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

foreach ($f in $supportFiles) { Copy-Item (Join-Path $distDir $f) $stageStandalone -Force }
$standaloneZip = Join-Path $releaseDir "Jelly-v$Version-win-x64-standalone.zip"
if (Test-Path $standaloneZip) { Remove-Item $standaloneZip -Force }
Compress-Archive -Path (Join-Path $stageStandalone '*') -DestinationPath $standaloneZip -Force

Remove-Item $stageLite, $stageStandalone -Recurse -Force

Write-Host ''
Write-Host '发布包已生成：' -ForegroundColor Green
Get-Item $liteZip, $standaloneZip | ForEach-Object {
    Write-Host ("  {0} ({1:N2} MB)" -f $_.FullName, ($_.Length / 1MB))
}