$root = Split-Path $PSScriptRoot -Parent
$exe = Join-Path $root 'src\Jelly\bin\Release\net8.0-windows10.0.19041.0\win-x64\publish\Jelly.exe'
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class DpiAware {
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
}
"@
# PerMonitorV2，保证截图为物理像素，与 PerMonitorV2 应用的窗口坐标一致
[DpiAware]::SetProcessDpiAwarenessContext([IntPtr]::Zero - 4) | Out-Null
$p = Start-Process $exe -PassThru
Start-Sleep -Seconds 5
if ($p.HasExited) { Write-Output 'CRASHED'; exit 1 }
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
$b = [System.Windows.Forms.SystemInformation]::VirtualScreen
$bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($b.Left, $b.Top, 0, 0, $bmp.Size)
$tmpDir = Join-Path $root 'tmp'
New-Item -ItemType Directory -Force $tmpDir | Out-Null
$bmp.Save((Join-Path $tmpDir 'smoke-desktop.png'))
$g.Dispose(); $bmp.Dispose()
Write-Output ('alive, working set: ' + [math]::Round($p.WorkingSet64/1MB) + 'MB')
$p.Kill()
Write-Output 'killed'
