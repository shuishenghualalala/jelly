$exe = Join-Path (Split-Path $PSScriptRoot -Parent) 'src\Jelly\bin\Release\net8.0-windows10.0.19041.0\win-x64\publish\Jelly.exe'
$p = Start-Process $exe -PassThru
Start-Sleep -Seconds 5
if ($p.HasExited) { Write-Output 'CRASHED'; exit 1 }

Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public class WinEnum {
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
}
"@
$targetPid = $p.Id
$script:found = New-Object System.Collections.ArrayList
[WinEnum]::EnumWindows({ param($h, $l)
    [uint32]$wpid = 0
    [WinEnum]::GetWindowThreadProcessId($h, [ref]$wpid) | Out-Null
    if ($wpid -eq $targetPid) {
        $r = New-Object WinEnum+RECT
        [WinEnum]::GetWindowRect($h, [ref]$r) | Out-Null
        $sb = New-Object System.Text.StringBuilder 256
        [WinEnum]::GetWindowText($h, $sb, 256) | Out-Null
        $vis = [WinEnum]::IsWindowVisible($h)
        [void]$script:found.Add("hwnd=$h vis=$vis rect=($($r.Left),$($r.Top),$($r.Right),$($r.Bottom)) title='$($sb.ToString())'")
    }
    return $true
}, [IntPtr]::Zero) | Out-Null
if ($script:found.Count -eq 0) { Write-Output 'NO TOP-LEVEL WINDOWS' } else { $script:found | Write-Output }
$p.Kill()
