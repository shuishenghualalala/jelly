$exe = Join-Path (Split-Path $PSScriptRoot -Parent) 'src\Jelly\bin\Release\net8.0-windows10.0.19041.0\win-x64\publish\Jelly.exe'
Get-Process Jelly -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
$p = Start-Process $exe -PassThru -RedirectStandardError "$env:TEMP\jelly-err.log" -RedirectStandardOutput "$env:TEMP\jelly-out.log"
Start-Sleep -Seconds 5
Write-Output ("alive=" + (-not $p.HasExited) + " pid=" + $p.Id)
if ($p.HasExited) { Write-Output ("exitcode=" + $p.ExitCode); exit 1 }
Get-Content "$env:TEMP\jelly-err.log" -ErrorAction SilentlyContinue
