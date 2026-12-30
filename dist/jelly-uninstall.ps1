$ErrorActionPreference = 'Stop'

Write-Host '正在卸载 Jelly 果冻助手...'

Get-Process Jelly -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500

$installedExe = Join-Path $env:LOCALAPPDATA 'Programs\Jelly\Jelly.exe'
$localExe = Join-Path $PSScriptRoot 'Jelly.exe'
$cleanupExe = if (Test-Path $installedExe) { $installedExe } elseif (Test-Path $localExe) { $localExe } else { $null }
if ($cleanupExe) {
    try {
        Start-Process $cleanupExe -ArgumentList '--cleanup-tags' -Wait -WindowStyle Hidden
        Write-Host '已清理资源管理器「标签」左侧栏、右键菜单并恢复文件夹图标'
    } catch { }
}

Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'Jelly' -ErrorAction SilentlyContinue
Write-Host '已关闭开机自启'

$desktop = [Environment]::GetFolderPath('Desktop')
$startMenu = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
foreach ($lnkPath in @((Join-Path $desktop 'Jelly.lnk'), (Join-Path $startMenu 'Jelly.lnk'))) {
    if (Test-Path $lnkPath) {
        Remove-Item $lnkPath -Force
        Write-Host "已删除快捷方式：$lnkPath"
    }
}

$destDir = Join-Path $env:LOCALAPPDATA 'Programs\Jelly'
if (Test-Path $destDir) {
    Remove-Item $destDir -Recurse -Force
    Write-Host "已删除程序目录：$destDir"
}

$configDir = Join-Path $env:APPDATA 'Jelly'
if (Test-Path $configDir) {
    Remove-Item $configDir -Recurse -Force
    Write-Host "已删除配置目录：$configDir"
}

Write-Host ''
Write-Host '卸载完成。' -ForegroundColor Green
Write-Host '保留的用户数据：收件箱（Documents\JellyInbox）和历史截图（Pictures\Jelly），不需要可手动删除。'