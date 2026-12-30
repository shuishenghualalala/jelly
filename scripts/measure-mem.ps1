param([int]$WaitSec = 15)
$exe = Join-Path (Split-Path $PSScriptRoot -Parent) 'src\Jelly\bin\Release\net8.0-windows10.0.19041.0\win-x64\publish\Jelly.exe'
Get-Process Jelly -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 800
$p = Start-Process $exe -PassThru
Start-Sleep -Seconds $WaitSec
if ($p.HasExited) { Write-Output 'CRASHED'; exit 1 }
$p.Refresh()
Write-Output ("working set after ${WaitSec}s: " + [math]::Round($p.WorkingSet64/1MB) + 'MB, private: ' + [math]::Round($p.PrivateMemorySize64/1MB) + 'MB')
$p.Kill()
