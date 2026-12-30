# Jelly 覆盖窗验证：截图时每块显示器的覆盖窗必须精确罩住该显示器（物理像素）
# 断言：进程内宽度>1000 的覆盖窗矩形集合 == EnumDisplayMonitors 枚举到的显示器矩形集合（±2px）
# 注入输入需要机器空闲（等 10 秒，超时 90 秒放弃）
param([int]$IdleTimeoutSec = 90)
$ErrorActionPreference = 'Continue'

Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public class OC {
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);

    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)] public struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
    [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUTINFO lii);
    public static uint IdleSeconds() {
        var lii = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO)) };
        GetLastInputInfo(ref lii);
        return ((uint)Environment.TickCount - lii.dwTime) / 1000;
    }

    [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT {
        public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo;
    }
    [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT {
        public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo;
    }
    [StructLayout(LayoutKind.Explicit)] public struct INPUTUNION {
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public MOUSEINPUT mi;
    }
    [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public INPUTUNION u; }

    [DllImport("user32.dll")] public static extern uint SendInput(uint n, INPUT[] pInputs, int cbSize);

    public const ushort VK_ESCAPE = 0x1B;
    public const uint KEYUP = 0x0002;
    public const uint MOUSE_MOVE = 0x0001, MOUSE_LEFTDOWN = 0x0002, MOUSE_LEFTUP = 0x0004,
                      MOUSE_ABSOLUTE = 0x8000, MOUSE_VIRTUALDESK = 0x4000;

    static INPUT Key(ushort vk, bool up) {
        var i = new INPUT { type = 1 };
        i.u.ki = new KEYBDINPUT { wVk = vk, dwFlags = up ? KEYUP : 0u };
        return i;
    }

    public static void SendKey(ushort vk) {
        var ins = new[] { Key(vk, false), Key(vk, true) };
        SendInput(2, ins, Marshal.SizeOf(typeof(INPUT)));
    }

    static INPUT Mouse(int nx, int ny, uint flags) {
        var i = new INPUT { type = 0 };
        i.u.mi = new MOUSEINPUT { dx = nx, dy = ny, dwFlags = flags };
        return i;
    }

    static int Norm(int v, int origin, int size) {
        return (int)((long)(v - origin) * 65535 / (size - 1));
    }

    public static List<int[]> Monitors() {
        var list = new List<int[]>();
        var cb = new MonitorEnumProc((IntPtr h, IntPtr dc, ref RECT rc, IntPtr data) => {
            list.Add(new[] { rc.Left, rc.Top, rc.Right, rc.Bottom });
            return true;
        });
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, cb, IntPtr.Zero);
        GC.KeepAlive(cb);
        return list;
    }

    public delegate bool MonitorEnumProc(IntPtr hMon, IntPtr hdc, ref RECT rc, IntPtr data);
    [DllImport("user32.dll")] public static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc cb, IntPtr data);

    public static void MouseDoubleClick(int x, int y, int vsL, int vsT, int vsW, int vsH) {
        const uint MV = MOUSE_MOVE | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        const uint DN = MOUSE_LEFTDOWN | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        const uint UP = MOUSE_LEFTUP | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        int cb = Marshal.SizeOf(typeof(INPUT));
        int nx = Norm(x, vsL, vsW), ny = Norm(y, vsT, vsH);
        SendInput(1, new[] { Mouse(nx, ny, MV) }, cb);
        System.Threading.Thread.Sleep(60);
        SendInput(1, new[] { Mouse(nx, ny, DN) }, cb);
        System.Threading.Thread.Sleep(30);
        SendInput(1, new[] { Mouse(nx, ny, UP) }, cb);
        System.Threading.Thread.Sleep(50);
        SendInput(1, new[] { Mouse(nx, ny, DN) }, cb);
        System.Threading.Thread.Sleep(30);
        SendInput(1, new[] { Mouse(nx, ny, UP) }, cb);
    }

    public static int[] VirtualScreenBounds() {
        int l = int.MaxValue, t = int.MaxValue, r = int.MinValue, b = int.MinValue;
        foreach (var m in Monitors()) {
            if (m[0] < l) l = m[0];
            if (m[1] < t) t = m[1];
            if (m[2] > r) r = m[2];
            if (m[3] > b) b = m[3];
        }
        return new[] { l, t, r - l, b - t };
    }
}
"@
[OC]::SetProcessDpiAwarenessContext([IntPtr]::Zero - 4) | Out-Null

$script:passCount = 0
$script:failCount = 0
function Report($step, $ok, $detail) {
    if ($ok) { $script:passCount++; Write-Output "PASS [$step] $detail" }
    else { $script:failCount++; Write-Output "FAIL [$step] $detail" }
}

function FindVisibleWindows($targetPid) {
    $script:found = New-Object System.Collections.ArrayList
    [OC]::EnumWindows({ param($h, $l)
        [uint32]$wpid = 0
        [OC]::GetWindowThreadProcessId($h, [ref]$wpid) | Out-Null
        if ($wpid -eq $targetPid -and [OC]::IsWindowVisible($h)) {
            $r = New-Object OC+RECT
            [OC]::GetWindowRect($h, [ref]$r) | Out-Null
            [void]$script:found.Add($r)
        }
        return $true
    }, [IntPtr]::Zero) | Out-Null
    return $script:found
}

function RectStr($r) { return "($($r[0]),$($r[1]),$($r[2]),$($r[3]))" }

function RectNear($a, $b, $tol) {
    return [Math]::Abs($a[0] - $b[0]) -le $tol -and [Math]::Abs($a[1] - $b[1]) -le $tol -and
           [Math]::Abs($a[2] - $b[2]) -le $tol -and [Math]::Abs($a[3] - $b[3]) -le $tol
}

# 0. 等用户空闲
$idleDeadline = (Get-Date).AddSeconds($IdleTimeoutSec)
while ([OC]::IdleSeconds() -lt 10) {
    if ((Get-Date) -gt $idleDeadline) { Write-Output "ABORT: user active for ${IdleTimeoutSec}s, rerun when idle"; exit 2 }
    Write-Output "  waiting for user idle ($([OC]::IdleSeconds())s)..."
    Start-Sleep -Seconds 3
}

# 1. 启动
$exe = Join-Path (Split-Path $PSScriptRoot -Parent) 'src\Jelly\bin\Release\net8.0-windows10.0.19041.0\win-x64\publish\Jelly.exe'
Get-Process Jelly -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
$p = Start-Process $exe -PassThru
Start-Sleep -Seconds 4
Report '1-start' (-not $p.HasExited) "pid=$($p.Id)"

$wins = FindVisibleWindows $p.Id
$ball = $wins | Where-Object { ($_.Right - $_.Left) -lt 200 -and ($_.Bottom - $_.Top) -lt 200 } | Select-Object -First 1
if ($null -eq $ball) { Report '2-ball' $false 'ball not found'; $p.Kill(); exit 1 }
$ballCx = [int](($ball.Left + $ball.Right) / 2)
$ballCy = [int](($ball.Top + $ball.Bottom) / 2)
Report '2-ball' $true "ball=($($ball.Left),$($ball.Top),$($ball.Right),$($ball.Bottom))"

# 2. 记录当前显示器布局
$mons = [OC]::Monitors()
Write-Output "  monitors ($($mons.Count)):"
foreach ($m in $mons) { Write-Output "    $(RectStr $m)" }

# 3. 双击球触发截图（双击可能退化成两次单击，重试至多 3 次）
$vs = [OC]::VirtualScreenBounds()
$overlays = @()
for ($attempt = 1; $attempt -le 3 -and $overlays.Count -eq 0; $attempt++) {
    [OC]::MouseDoubleClick($ballCx, $ballCy, $vs[0], $vs[1], $vs[2], $vs[3])
    Start-Sleep -Seconds 1
    $wins = FindVisibleWindows $p.Id
    $overlays = @($wins | Where-Object { ($_.Right - $_.Left) -gt 1000 } | ForEach-Object {
        ,([int[]]@($_.Left, $_.Top, $_.Right, $_.Bottom))
    })
    Write-Output "  attempt ${attempt}: overlays=$($overlays.Count)"
}
Write-Output "  overlays ($($overlays.Count)):"
foreach ($o in $overlays) { Write-Output "    $(RectStr $o)" }

# 4. 断言：覆盖窗集合 == 显示器集合（±2px）
$ok = $overlays.Count -eq $mons.Count
$detail = ""
if ($ok) {
    $unmatched = New-Object System.Collections.Generic.List[int]
    foreach ($m in $mons) {
        $found = $false
        for ($i = 0; $i -lt $overlays.Count; $i++) {
            if (-not $unmatched.Contains($i) -and (RectNear $overlays[$i] $m 2)) {
                $found = $true
                $unmatched.Add($i)
                break
            }
        }
        if (-not $found) { $ok = $false; $detail = "monitor $(RectStr $m) has no matching overlay; " }
    }
}
Report '3-overlay-cover' $ok "$($overlays.Count) overlays vs $($mons.Count) monitors $detail"

# 5. Esc 退出截图，覆盖窗应关闭
if ($overlays.Count -gt 0) {
    [OC]::SendKey([OC]::VK_ESCAPE)
    Start-Sleep -Milliseconds 800
    $wins = FindVisibleWindows $p.Id
    $left = @($wins | Where-Object { ($_.Right - $_.Left) -gt 1000 }).Count
    $ballBack = $null -ne ($wins | Where-Object { ($_.Right - $_.Left) -lt 200 -and ($_.Bottom - $_.Top) -lt 200 } | Select-Object -First 1)
    Report '4-esc-close' ($left -eq 0 -and $ballBack) "remaining overlays=$left ballRestored=$ballBack"
} else {
    Report '4-esc-close' $false 'no overlay to esc'
}

$p.Kill()
Write-Output "=== TOTAL: $($script:passCount) PASS, $($script:failCount) FAIL ==="
