# Jelly 贴图缩放验证：钉一张图 → 悬停滚轮放大/缩小 → 右键菜单 放大/重置 100%
# 判定：每步操作后 GetWindowRect 物理面积变化方向与幅度是否符合预期（1.15x 步进）
# 注入输入需要机器空闲（等 10 秒，超时 90 秒放弃）
param([int]$IdleTimeoutSec = 90)
$ErrorActionPreference = 'Continue'

Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public class PZ {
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
                      MOUSE_RIGHTDOWN = 0x0008, MOUSE_RIGHTUP = 0x0010, MOUSE_WHEEL = 0x0800,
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

    static INPUT Mouse(int nx, int ny, uint data, uint flags) {
        var i = new INPUT { type = 0 };
        i.u.mi = new MOUSEINPUT { dx = nx, dy = ny, mouseData = data, dwFlags = flags };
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

    static int[] Vs() {
        int l = int.MaxValue, t = int.MaxValue, r = int.MinValue, b = int.MinValue;
        foreach (var m in Monitors()) {
            if (m[0] < l) l = m[0];
            if (m[1] < t) t = m[1];
            if (m[2] > r) r = m[2];
            if (m[3] > b) b = m[3];
        }
        return new[] { l, t, r - l, b - t };
    }

    static int[] NormPt(int x, int y) {
        var vs = Vs();
        return new[] { Norm(x, vs[0], vs[2]), Norm(y, vs[1], vs[3]) };
    }

    public static void MouseMove(int x, int y) {
        var npt = NormPt(x, y); int nx = npt[0], ny = npt[1];
        SendInput(1, new[] { Mouse(nx, ny, 0, MOUSE_MOVE | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK) },
            Marshal.SizeOf(typeof(INPUT)));
    }

    public static void MouseWheelAt(int x, int y, int delta) {
        MouseMove(x, y);
        System.Threading.Thread.Sleep(60);
        SendInput(1, new[] { Mouse(0, 0, (uint)delta, MOUSE_WHEEL) }, Marshal.SizeOf(typeof(INPUT)));
    }

    public static void MouseRightClick(int x, int y) {
        var npt = NormPt(x, y); int nx = npt[0], ny = npt[1];
        int cb = Marshal.SizeOf(typeof(INPUT));
        const uint MV = MOUSE_MOVE | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        const uint DN = MOUSE_RIGHTDOWN | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        const uint UP = MOUSE_RIGHTUP | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        SendInput(1, new[] { Mouse(nx, ny, 0, MV) }, cb);
        System.Threading.Thread.Sleep(50);
        SendInput(1, new[] { Mouse(nx, ny, 0, DN) }, cb);
        System.Threading.Thread.Sleep(40);
        SendInput(1, new[] { Mouse(nx, ny, 0, UP) }, cb);
    }

    public static void MouseDoubleClick(int x, int y) {
        var npt = NormPt(x, y); int nx = npt[0], ny = npt[1];
        int cb = Marshal.SizeOf(typeof(INPUT));
        const uint MV = MOUSE_MOVE | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        const uint DN = MOUSE_LEFTDOWN | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        const uint UP = MOUSE_LEFTUP | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        SendInput(1, new[] { Mouse(nx, ny, 0, MV) }, cb);
        System.Threading.Thread.Sleep(60);
        SendInput(1, new[] { Mouse(nx, ny, 0, DN) }, cb);
        System.Threading.Thread.Sleep(30);
        SendInput(1, new[] { Mouse(nx, ny, 0, UP) }, cb);
        System.Threading.Thread.Sleep(50);
        SendInput(1, new[] { Mouse(nx, ny, 0, DN) }, cb);
        System.Threading.Thread.Sleep(30);
        SendInput(1, new[] { Mouse(nx, ny, 0, UP) }, cb);
    }

    public static void MouseDrag(int x1, int y1, int x2, int y2) {
        var np1 = NormPt(x1, y1); int nx1 = np1[0], ny1 = np1[1];
        var np2 = NormPt(x2, y2); int nx2 = np2[0], ny2 = np2[1];
        int cb = Marshal.SizeOf(typeof(INPUT));
        const uint MV = MOUSE_MOVE | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        const uint DN = MOUSE_LEFTDOWN | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        const uint UP = MOUSE_LEFTUP | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        SendInput(1, new[] { Mouse(nx1, ny1, 0, MV) }, cb);
        System.Threading.Thread.Sleep(40);
        SendInput(1, new[] { Mouse(nx1, ny1, 0, DN) }, cb);
        System.Threading.Thread.Sleep(40);
        for (int s = 1; s <= 4; s++) {
            int cx = x1 + (x2 - x1) * s / 4, cy = y1 + (y2 - y1) * s / 4;
            var npt2 = NormPt(cx, cy); int nx = npt2[0], ny = npt2[1];
            SendInput(1, new[] { Mouse(nx, ny, 0, MV) }, cb);
            System.Threading.Thread.Sleep(25);
        }
        SendInput(1, new[] { Mouse(nx2, ny2, 0, UP) }, cb);
    }
}
"@
[PZ]::SetProcessDpiAwarenessContext([IntPtr]::Zero - 4) | Out-Null
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

$script:passCount = 0
$script:failCount = 0
function Report($step, $ok, $detail) {
    if ($ok) { $script:passCount++; Write-Output "PASS [$step] $detail" }
    else { $script:failCount++; Write-Output "FAIL [$step] $detail" }
}

function FindVisibleWindows($targetPid) {
    $script:found = New-Object System.Collections.ArrayList
    [PZ]::EnumWindows({ param($h, $l)
        [uint32]$wpid = 0
        [PZ]::GetWindowThreadProcessId($h, [ref]$wpid) | Out-Null
        if ($wpid -eq $targetPid -and [PZ]::IsWindowVisible($h)) {
            $r = New-Object PZ+RECT
            [PZ]::GetWindowRect($h, [ref]$r) | Out-Null
            [void]$script:found.Add($r)
        }
        return $true
    }, [IntPtr]::Zero) | Out-Null
    return $script:found
}

function PinRectOf($wins) {
    return $wins | Where-Object {
        $w = $_.Right - $_.Left; $h = $_.Bottom - $_.Top
        $w -gt 300 -and $w -lt 1400 -and $h -gt 200 -and $h -lt 1000
    } | Select-Object -First 1
}

function RectStr($r) { return "($($r.Left),$($r.Top),$($r.Right),$($r.Bottom))" }
function RectArea($r) { return [double]($r.Right - $r.Left) * ($r.Bottom - $r.Top) }

function Invoke-JellyElement($targetPid, $name, $controlType) {
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $pidCond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $targetPid)
    $wins = $root.FindAll([System.Windows.Automation.TreeScope]::Children, $pidCond)
    $nameCond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, $name)
    foreach ($w in $wins) {
        $el = $w.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $nameCond)
        if ($null -ne $el) {
            $ip = $el.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
            if ($null -ne $ip) { $ip.Invoke(); return $true }
        }
    }
    return $false
}

# 0. 等用户空闲
$idleDeadline = (Get-Date).AddSeconds($IdleTimeoutSec)
while ([PZ]::IdleSeconds() -lt 10) {
    if ((Get-Date) -gt $idleDeadline) { Write-Output "ABORT: user active for ${IdleTimeoutSec}s, rerun when idle"; exit 2 }
    Write-Output "  waiting for user idle ($([PZ]::IdleSeconds())s)..."
    Start-Sleep -Seconds 3
}

# 1. 启动并钉图
$exe = Join-Path (Split-Path $PSScriptRoot -Parent) 'src\Jelly\bin\Release\net8.0-windows10.0.19041.0\win-x64\publish\Jelly.exe'
Get-Process Jelly -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
$p = Start-Process $exe -PassThru
Start-Sleep -Seconds 4
Report '1-start' (-not $p.HasExited) "pid=$($p.Id)"

$wins = FindVisibleWindows $p.Id
$ball = $wins | Where-Object { ($_.Right - $_.Left) -lt 200 -and ($_.Bottom - $_.Top) -lt 200 } | Select-Object -First 1
if ($null -eq $ball) { Report '2-pin' $false 'ball not found'; $p.Kill(); exit 1 }
$ballCx = [int](($ball.Left + $ball.Right) / 2)
$ballCy = [int](($ball.Top + $ball.Bottom) / 2)

$overlay = $null
for ($attempt = 1; $attempt -le 3 -and $null -eq $overlay; $attempt++) {
    [PZ]::MouseDoubleClick($ballCx, $ballCy)
    Start-Sleep -Seconds 1
    $overlay = (FindVisibleWindows $p.Id) | Where-Object { ($_.Right - $_.Left) -gt 1000 } | Select-Object -First 1
    Write-Output "  attempt ${attempt}: overlay=$($null -ne $overlay)"
}
if ($null -eq $overlay) { Report '2-pin' $false 'overlay never opened'; $p.Kill(); exit 1 }

[PZ]::MouseDrag(600, 500, 1200, 900)
Start-Sleep -Milliseconds 700
$pinned = Invoke-JellyElement $p.Id '钉在桌面' 'Button'
Start-Sleep -Milliseconds 1200
$pin = PinRectOf (FindVisibleWindows $p.Id)
if ($null -eq $pin) { Report '2-pin' $false "invoked=$pinned but pin window not found"; $p.Kill(); exit 1 }
Report '2-pin' $true "pin=$(RectStr $pin) (600x400 expected)"
$origArea = RectArea $pin
$pinCx = [int](($pin.Left + $pin.Right) / 2)
$pinCy = [int](($pin.Top + $pin.Bottom) / 2)

# 3. 悬停滚轮放大（delta=+120）
[PZ]::MouseWheelAt($pinCx, $pinCy, 120)
Start-Sleep -Milliseconds 600
$pin2 = PinRectOf (FindVisibleWindows $p.Id)
if ($null -eq $pin2) {
    Report '3-wheel-zoom-in' $false 'pin lost after wheel'
} else {
    $ratio = (RectArea $pin2) / $origArea
    Write-Output "  after wheel up: $(RectStr $pin2) area ratio=$([Math]::Round($ratio,3)) (expect ~1.32)"
    Report '3-wheel-zoom-in' ($ratio -gt 1.15 -and $ratio -lt 1.6) "ratio=$([Math]::Round($ratio,3))"
    $pin = $pin2
}

# 4. 悬停滚轮缩小回原尺寸（delta=-120）
$pinCx = [int](($pin.Left + $pin.Right) / 2)
$pinCy = [int](($pin.Top + $pin.Bottom) / 2)
[PZ]::MouseWheelAt($pinCx, $pinCy, -120)
Start-Sleep -Milliseconds 600
$pin3 = PinRectOf (FindVisibleWindows $p.Id)
if ($null -eq $pin3) {
    Report '4-wheel-zoom-out' $false 'pin lost after wheel'
} else {
    $ratio = (RectArea $pin3) / $origArea
    Write-Output "  after wheel down: $(RectStr $pin3) area ratio=$([Math]::Round($ratio,3)) (expect ~1.0)"
    Report '4-wheel-zoom-out' ($ratio -gt 0.9 -and $ratio -lt 1.1) "ratio=$([Math]::Round($ratio,3))"
    $pin = $pin3
}

# 5. 右键菜单「放大」
$pinCx = [int](($pin.Left + $pin.Right) / 2)
$pinCy = [int](($pin.Top + $pin.Bottom) / 2)
[PZ]::MouseRightClick($pinCx, $pinCy)
Start-Sleep -Milliseconds 700
$invoked = Invoke-JellyElement $p.Id '放大' 'MenuItem'
Start-Sleep -Milliseconds 600
$pin4 = PinRectOf (FindVisibleWindows $p.Id)
if ($null -eq $pin4) {
    Report '5-menu-zoom-in' $false "menu invoked=$invoked, pin lost"
} else {
    $ratio = (RectArea $pin4) / $origArea
    Write-Output "  after menu 放大: $(RectStr $pin4) area ratio=$([Math]::Round($ratio,3)) (expect ~1.32)"
    Report '5-menu-zoom-in' ($invoked -and $ratio -gt 1.15 -and $ratio -lt 1.6) "invoked=$invoked ratio=$([Math]::Round($ratio,3))"
    $pin = $pin4
}

# 6. 右键菜单「重置 100%」
$pinCx = [int](($pin.Left + $pin.Right) / 2)
$pinCy = [int](($pin.Top + $pin.Bottom) / 2)
[PZ]::MouseRightClick($pinCx, $pinCy)
Start-Sleep -Milliseconds 700
$invoked = Invoke-JellyElement $p.Id '重置 100%' 'MenuItem'
Start-Sleep -Milliseconds 600
$pin5 = PinRectOf (FindVisibleWindows $p.Id)
if ($null -eq $pin5) {
    Report '6-menu-reset' $false "menu invoked=$invoked, pin lost"
} else {
    $ratio = (RectArea $pin5) / $origArea
    Write-Output "  after menu 重置100%: $(RectStr $pin5) area ratio=$([Math]::Round($ratio,3)) (expect ~1.0)"
    Report '6-menu-reset' ($invoked -and $ratio -gt 0.9 -and $ratio -lt 1.1) "invoked=$invoked ratio=$([Math]::Round($ratio,3))"
}

# 7. Esc 关闭贴图（验证焦点/快捷键路径），kill
[PZ]::SendKey([PZ]::VK_ESCAPE)
Start-Sleep -Milliseconds 500
$p.Kill()
Write-Output "=== TOTAL: $($script:passCount) PASS, $($script:failCount) FAIL ==="
