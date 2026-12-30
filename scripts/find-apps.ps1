param([string]$Filter = 'Notepad|Terminal|Calculator')
$apps = Get-StartApps
Write-Output ('total apps: ' + $apps.Count)
$apps | Where-Object { $_.Name -match $Filter } | ForEach-Object { Write-Output ($_.Name + '  =>  ' + $_.AppID) }
