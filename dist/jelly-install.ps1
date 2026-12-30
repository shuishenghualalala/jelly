$ErrorActionPreference = 'Stop'

$src = Join-Path $PSScriptRoot 'Jelly.exe'
if (-not (Test-Path $src)) {
    Write-Host "错误：找不到 $src，请把本脚本和 Jelly.exe 放在同一目录。" -ForegroundColor Red
    exit 1
}

$destDir = Join-Path $env:LOCALAPPDATA 'Programs\Jelly'
$dest = Join-Path $destDir 'Jelly.exe'

Write-Host '正在安装 Jelly 果冻助手...'

function Test-DotNetDesktopRuntime {
    $desktopFxDir = Join-Path $env:ProgramFiles 'dotnet\shared\Microsoft.WindowsDesktop.App'
    if (Test-Path $desktopFxDir) {
        $dirs = Get-ChildItem $desktopFxDir -Directory -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -match '^([89]|1\d)\.' }
        if ($dirs) { return $true }
    }

    $candidates = @()
    if (Test-Path "$env:ProgramFiles\dotnet\dotnet.exe") { $candidates += "$env:ProgramFiles\dotnet\dotnet.exe" }
    $cmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($cmd -and $cmd.Source -and ($candidates -notcontains $cmd.Source)) { $candidates += $cmd.Source }
    if (Test-Path "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe") { $candidates += "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" }

    foreach ($exe in $candidates) {
        $ok = & $exe --list-runtimes 2>$null | Select-String 'Microsoft\.WindowsDesktop\.App ([89]|1\d)\.' -Quiet
        if ($ok) { return $true }
    }
    return $false
}

# 框架依赖版 (< 45 MB) 需要系统装有 .NET 8+ Desktop Runtime；自包含版直接跳过检查
$isFrameworkDependent = (Get-Item $src).Length -lt 45MB
if ($isFrameworkDependent) {
    $hasRuntime = Test-DotNetDesktopRuntime
    if (-not $hasRuntime) {
        Write-Host '当前电脑未检测到 .NET 8+ 桌面运行时（Windows Desktop Runtime x64）。' -ForegroundColor Yellow
        $winget = Get-Command winget -ErrorAction SilentlyContinue
        if ($winget) {
            $ans = Read-Host '是否使用 winget 自动安装 .NET 8 Desktop Runtime？[Y/n]'
            if ([string]::IsNullOrWhiteSpace($ans) -or $ans -match '^[yY]') {
                & $winget.Source install Microsoft.DotNet.DesktopRuntime.8 --accept-package-agreements --accept-source-agreements
                $hasRuntime = Test-DotNetDesktopRuntime
            }
        }
    }
    if (-not $hasRuntime) {
        Write-Host '缺少 .NET 桌面运行时（8 或更高版本）。' -ForegroundColor Red
        Write-Host '方案 1：安装官方运行时 https://dotnet.microsoft.com/download/dotnet/8.0 （选 Desktop Runtime x64）'
        Write-Host '方案 2：直接下载 GitHub Releases 里的免运行时便携版（standalone）'
        exit 1
    }
    Write-Host '.NET 桌面运行时检查通过'
} else {
    Write-Host '自包含版本，无需额外安装 .NET 运行时'
}

Get-Process Jelly -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500

New-Item -ItemType Directory -Force $destDir | Out-Null
Copy-Item $src $dest -Force
Write-Host "已复制到 $dest"

$ws = New-Object -ComObject WScript.Shell
$desktop = [Environment]::GetFolderPath('Desktop')
$startMenu = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
foreach ($lnkPath in @((Join-Path $desktop 'Jelly.lnk'), (Join-Path $startMenu 'Jelly.lnk'))) {
    $s = $ws.CreateShortcut($lnkPath)
    $s.TargetPath = $dest
    $s.WorkingDirectory = $destDir
    $s.IconLocation = "$dest,0"
    $s.Description = 'Jelly 果冻助手'
    $s.Save()
    Write-Host "快捷方式：$lnkPath"
}

Set-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'Jelly' -Value "`"$dest`""
Write-Host '已开启开机自启'

Start-Process $dest
Write-Host ''
Write-Host '安装完成，Jelly 已启动。桌面右侧边缘附近可找到黄色果冻悬浮球。' -ForegroundColor Green
Write-Host '卸载：运行同目录下的 卸载.cmd'