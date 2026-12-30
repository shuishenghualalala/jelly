# Jelly 截图标注验证：框选 → 箭头工具 → 画箭头 → 完成 → PNG 应有红色像素簇；
# 再来一次：画箭头 → Ctrl+Z 撤销 → 完成 → PNG 应无红色像素
# 注入输入需要机器空闲（等 10 秒，超时 90 秒放弃）
param([int]$IdleTimeoutSec = 90)
$ErrorActionPreference = 'Continue'

Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public class AN {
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

    public const uint KEYUP = 0x0002;
    public const uint MOUSE_MOVE = 0x0001, MOUSE_LEFTDOWN = 0x0002, MOUSE_LEFTUP = 0x0004,
                      MOUSE_ABSOLUTE = 0x8000, MOUSE_VIRTUALDESK = 0x4000;

    static INPUT Key(ushort vk, bool up) {
        var i = new INPUT { type = 1 };
        i.u.ki = new KEYBDINPUT { wVk = vk, dwFlags = up ? KEYUP : 0u };
        return i;
    }

    public static void SendCtrlZ() {
        var ins = new[] { Key(0x11, false), Key(0x5A, false), Key(0x5A, true), Key(0x11, true) };
        SendInput(4, ins, Marshal.SizeOf(typeof(INPUT)));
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

    public static void MouseDoubleClick(int x, int y) {
        var vs = Vs();
        const uint MV = MOUSE_MOVE | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        const uint DN = MOUSE_LEFTDOWN | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        const uint UP = MOUSE_LEFTUP | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        int cb = Marshal.SizeOf(typeof(INPUT));
        int nx = Norm(x, vs[0], vs[2]), ny = Norm(y, vs[1], vs[3]);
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

    public static void MouseDrag(int x1, int y1, int x2, int y2) {
        var vs = Vs();
        const uint MV = MOUSE_MOVE | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        const uint DN = MOUSE_LEFTDOWN | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        const uint UP = MOUSE_LEFTUP | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        int cb = Marshal.SizeOf(typeof(INPUT));
        SendInput(1, new[] { Mouse(Norm(x1, vs[0], vs[2]), Norm(y1, vs[1], vs[3]), MV) }, cb);
        System.Threading.Thread.Sleep(40);
        SendInput(1, new[] { Mouse(Norm(x1, vs[0], vs[2]), Norm(y1, vs[1], vs[3]), DN) }, cb);
        System.Threading.Thread.Sleep(40);
        for (int s = 1; s <= 4; s++) {
            int cx = x1 + (x2 - x1) * s / 4, cy = y1 + (y2 - y1) * s / 4;
            SendInput(1, new[] { Mouse(Norm(cx, vs[0], vs[2]), Norm(cy, vs[1], vs[3]), MV) }, cb);
            System.Threading.Thread.Sleep(25);
        }
        SendInput(1, new[] { Mouse(Norm(x2, vs[0], vs[2]), Norm(y2, vs[1], vs[3]), UP) }, cb);
    }
}
"@
[AN]::SetProcessDpiAwarenessContext([IntPtr]::Zero - 4) | Out-Null
Add-Type -AssemblyName System.Drawing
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
    [AN]::EnumWindows({ param($h, $l)
        [uint32]$wpid = 0
        [AN]::GetWindowThreadProcessId($h, [ref]$wpid) | Out-Null
        if ($wpid -eq $targetPid -and [AN]::IsWindowVisible($h)) {
            $r = New-Object AN+RECT
            [AN]::GetWindowRect($h, [ref]$r) | Out-Null
            [void]$script:found.Add($r)
        }
        return $true
    }, [IntPtr]::Zero) | Out-Null
    return $script:found
}

function Invoke-JellyButton($targetPid, $name) {
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $pidCond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $targetPid)
    $wins = $root.FindAll([System.Windows.Automation.TreeScope]::Children, $pidCond)
    $nameCond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, $name)
    foreach ($w in $wins) {
        $btn = $w.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $nameCond)
        if ($null -ne $btn) {
            $ip = $btn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
            if ($null -ne $ip) { $ip.Invoke(); return $true }
        }
    }
    return $false
}

function RedFraction($path) {
    $bmp = New-Object System.Drawing.Bitmap $path
    $red = 0; $n = 0
    for ($y = 0; $y -lt $bmp.Height; $y += 2) {
        for ($x = 0; $x -lt $bmp.Width; $x += 2) {
            $c = $bmp.GetPixel($x, $y)
            $n++
            if ($c.R -gt 200 -and $c.G -lt 80 -and $c.B -lt 80) { $red++ }
        }
    }
    $bmp.Dispose()
    return $red / $n
}

function NewestPng {
    $shotDir = Join-Path ([Environment]::GetFolderPath('MyPictures')) 'Jelly'
    return Get-ChildItem $shotDir -Filter '*.png' -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
}

# 0. 等用户空闲
$idleDeadline = (Get-Date).AddSeconds($IdleTimeoutSec)
while ([AN]::IdleSeconds() -lt 10) {
    if ((Get-Date) -gt $idleDeadline) { Write-Output "ABORT: user active for ${IdleTimeoutSec}s, rerun when idle"; exit 2 }
    Write-Output "  waiting for user idle ($([AN]::IdleSeconds())s)..."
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

# 带标注截一张图（或撤销后完成）。返回最新 PNG 路径
function ShootWithArrow($targetPid, $undo) {
    $overlay = $null
    for ($attempt = 1; $attempt -le 3 -and $null -eq $overlay; $attempt++) {
        [AN]::MouseDoubleClick($ballCx, $ballCy)
        Start-Sleep -Seconds 1
        $overlay = (FindVisibleWindows $targetPid) | Where-Object { ($_.Right - $_.Left) -gt 1000 } | Select-Object -First 1
    }
    if ($null -eq $overlay) { return 'NO_OVERLAY' }

    [AN]::MouseDrag(600, 500, 1200, 900)     # 框选
    Start-Sleep -Milliseconds 700
    $tool = Invoke-JellyButton $targetPid '箭头'
    Start-Sleep -Milliseconds 300
    [AN]::MouseDrag(700, 600, 1100, 800)     # 画箭头
    Start-Sleep -Milliseconds 500
    if ($undo) {
        [AN]::SendCtrlZ()
        Start-Sleep -Milliseconds 400
    }
    $done = Invoke-JellyButton $targetPid '完成'
    Start-Sleep -Seconds 1
    if (-not $tool) { return 'TOOL_NOT_FOUND' }
    if (-not $done) { return 'DONE_NOT_FOUND' }
    $png = NewestPng
    if ($null -eq $png -or $png.LastWriteTime -lt (Get-Date).AddMinutes(-1)) { return 'NO_PNG' }
    return $png.FullName
}

# 2. 画箭头 → 完成 → PNG 应有红色
$png1 = ShootWithArrow $p.Id $false
if ($png1.StartsWith('NO_') -or $png1.StartsWith('TOOL') -or $png1.StartsWith('DONE')) {
    Report '2-arrow-drawn' $false $png1
    Report '3-undo' $false 'skipped'
} else {
    $red1 = RedFraction $png1
    Write-Output ("  with arrow: {0} redFrac={1:N4}" -f (Split-Path $png1 -Leaf), $red1)
    Report '2-arrow-drawn' ($red1 -gt 0.002) "redFrac=$([Math]::Round($red1,4)) (expect > 0.002)"

    # 3. 画箭头 → Ctrl+Z → 完成 → PNG 应无红色
    $png2 = ShootWithArrow $p.Id $true
    if ($png2.StartsWith('NO_') -or $png2.StartsWith('TOOL') -or $png2.StartsWith('DONE')) {
        Report '3-undo' $false $png2
    } else {
        $red2 = RedFraction $png2
        Write-Output ("  after undo: {0} redFrac={1:N4}" -f (Split-Path $png2 -Leaf), $red2)
        Report '3-undo' ($red2 -lt 0.0005) "redFrac=$([Math]::Round($red2,4)) (expect < 0.0005)"
    }
}

$p.Kill()
Write-Output "=== TOTAL: $($script:passCount) PASS, $($script:failCount) FAIL ==="
