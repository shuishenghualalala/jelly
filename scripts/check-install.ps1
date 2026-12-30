Write-Output ('process: ' + [bool](Get-Process Jelly -ErrorAction SilentlyContinue))
$run = Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name Jelly -ErrorAction SilentlyContinue
Write-Output ('autostart: ' + $run.Jelly)
Write-Output ('desktop lnk: ' + (Test-Path ([Environment]::GetFolderPath('Desktop') + '\Jelly.lnk')))
Write-Output ('startmenu lnk: ' + (Test-Path "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Jelly.lnk"))
Write-Output ('exe: ' + (Test-Path "$env:LOCALAPPDATA\Programs\Jelly\Jelly.exe"))
