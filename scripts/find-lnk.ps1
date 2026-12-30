param([string]$Filter = 'Notepad|Terminal|Calculator')
$dirs = @(
    "$env:APPDATA\Microsoft\Windows\Start Menu\Programs",
    'C:\ProgramData\Microsoft\Windows\Start Menu\Programs',
    [Environment]::GetFolderPath('Desktop'),
    [Environment]::GetFolderPath('CommonDesktopDirectory')
)
foreach ($d in $dirs) {
    Get-ChildItem $d -Recurse -Filter '*.lnk' -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match $Filter } |
        ForEach-Object { Write-Output $_.FullName }
}
Write-Output '--- done ---'
