param([string]$Exe = '')
if (-not $Exe) {
    $root = Split-Path $PSScriptRoot -Parent
    $Exe = Join-Path $root 'src\Jelly\bin\Release\net8.0-windows10.0.19041.0\win-x64\publish\Jelly.exe'
}

Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public class DpiFix {
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
}
"@
# DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = -4
[DpiFix]::SetProcessDpiAwarenessContext([IntPtr]::Zero - 4) | Out-Null

$p = Start-Process $Exe -PassThru
Start-Sleep -Seconds 3

$targetPid = $p.Id
$script:ball = $null
[DpiFix]::EnumWindows({ param($h, $l)
    [uint32]$wpid = 0
    [DpiFix]::GetWindowThreadProcessId($h, [ref]$wpid) | Out-Null
    if ($wpid -eq $targetPid -and [DpiFix]::IsWindowVisible($h)) {
        $r = New-Object DpiFix+RECT
        [DpiFix]::GetWindowRect($h, [ref]$r) | Out-Null
        if (($r.Right - $r.Left) -gt 10) { $script:ball = $r }
    }
    return $true
}, [IntPtr]::Zero) | Out-Null

if ($null -eq $script:ball) { Write-Output 'BALL WINDOW NOT FOUND'; $p.Kill(); exit 1 }
Write-Output ("ball physical rect=($($script:ball.Left),$($script:ball.Top),$($script:ball.Right),$($script:ball.Bottom))")

Start-Sleep -Seconds 2
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
$vs = [System.Windows.Forms.SystemInformation]::VirtualScreen
Write-Output ("physical virtual screen: " + $vs.Left + "," + $vs.Top + " " + $vs.Width + "x" + $vs.Height)
$bmp = New-Object System.Drawing.Bitmap $vs.Width, $vs.Height
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($vs.Left, $vs.Top, 0, 0, $bmp.Size)
$tmpDir = Join-Path (Split-Path $PSScriptRoot -Parent) 'tmp'
New-Item -ItemType Directory -Force $tmpDir | Out-Null
$bmp.Save((Join-Path $tmpDir 'smoke-desktop.png'))

$m = 60
$x = [Math]::Max(0, $script:ball.Left - $vs.Left - $m)
$y = [Math]::Max(0, $script:ball.Top - $vs.Top - $m)
$w = [Math]::Min($bmp.Width - $x, ($script:ball.Right - $script:ball.Left) + 2 * $m)
$h = [Math]::Min($bmp.Height - $y, ($script:ball.Bottom - $script:ball.Top) + 2 * $m)
$rect = New-Object System.Drawing.Rectangle $x, $y, $w, $h
$crop = $bmp.Clone($rect, $bmp.PixelFormat)
$crop.Save((Join-Path $tmpDir 'smoke-ball-crop.png'))
Write-Output "crop saved ($w x $h)"
$crop.Dispose(); $g.Dispose(); $bmp.Dispose()
Write-Output ("alive: " + (-not $p.HasExited))
$p.Kill()
