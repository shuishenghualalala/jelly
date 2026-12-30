# Jelly 干净截图验证：截图时 Jelly 自有窗口（侧边栏/球/贴图/气泡/菜单）不得进入画面
# 流程：开侧边栏记位置 → 基线抓图 → 钉一张贴图 → 重开侧边栏 → 双击球截图（框选覆盖侧边栏原位）
#       → PNG 像素检查（侧边栏区域不应有大片深色、球位置不应有大片黄色）→ 恢复可见性检查 → Esc 取消路径检查
# 注入输入需要机器空闲（等 10 秒，超时 90 秒放弃）
param([int]$IdleTimeoutSec = 90)
$ErrorActionPreference = 'Continue'

Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;

public class CS {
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

    public const ushort VK_RETURN = 0x0D, VK_ESCAPE = 0x1B;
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

    static int[] Vs() {
        var c = new MonCollector();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, c.OnMon, IntPtr.Zero);
        GC.KeepAlive(c);
        return new[] { c.L, c.T, c.R - c.L, c.B - c.T };
    }

    sealed class MonCollector {
        public int L = int.MaxValue, T = int.MaxValue, R = int.MinValue, B = int.MinValue;
        public bool OnMon(IntPtr h, IntPtr dc, ref RECT rc, IntPtr data) {
            if (rc.Left < L) L = rc.Left;
            if (rc.Top < T) T = rc.Top;
            if (rc.Right > R) R = rc.Right;
            if (rc.Bottom > B) B = rc.Bottom;
            return true;
        }
    }

    public delegate bool MonitorEnumProc(IntPtr hMon, IntPtr hdc, ref RECT rc, IntPtr data);
    [DllImport("user32.dll")] public static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc cb, IntPtr data);

    public static void MouseClick(int x, int y) {
        var vs = Vs();
        const uint MV = MOUSE_MOVE | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        const uint DN = MOUSE_LEFTDOWN | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        const uint UP = MOUSE_LEFTUP | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        int cb = Marshal.SizeOf(typeof(INPUT));
        int nx = Norm(x, vs[0], vs[2]), ny = Norm(y, vs[1], vs[3]);
        SendInput(1, new[] { Mouse(nx, ny, MV) }, cb);
        System.Threading.Thread.Sleep(50);
        SendInput(1, new[] { Mouse(nx, ny, DN) }, cb);
        System.Threading.Thread.Sleep(40);
        SendInput(1, new[] { Mouse(nx, ny, UP) }, cb);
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
[CS]::SetProcessDpiAwarenessContext([IntPtr]::Zero - 4) | Out-Null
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
    [CS]::EnumWindows({ param($h, $l)
        [uint32]$wpid = 0
        [CS]::GetWindowThreadProcessId($h, [ref]$wpid) | Out-Null
        if ($wpid -eq $targetPid -and [CS]::IsWindowVisible($h)) {
            $r = New-Object CS+RECT
            [CS]::GetWindowRect($h, [ref]$r) | Out-Null
            [void]$script:found.Add($r)
        }
        return $true
    }, [IntPtr]::Zero) | Out-Null
    return $script:found
}

function SidebarRectOf($wins) {
    return $wins | Where-Object {
        $w = $_.Right - $_.Left; $h = $_.Bottom - $_.Top
        $w -gt 400 -and $w -lt 800 -and $h -gt 600 -and $h -lt 1100
    } | Select-Object -First 1
}

function BallRectOf($wins) {
    return $wins | Where-Object { ($_.Right - $_.Left) -lt 200 -and ($_.Bottom - $_.Top) -lt 200 } |
        Select-Object -First 1
}

function PinRectOf($wins) {
    # 贴图尺寸随选区走，宽>300 且高<600 以避开侧边栏(560x840)和气泡(268x71, w<300)
    return $wins | Where-Object {
        $w = $_.Right - $_.Left; $h = $_.Bottom - $_.Top
        $w -gt 300 -and $w -lt 900 -and $h -gt 50 -and $h -lt 600
    } | Select-Object -First 1
}

function OverlayRectOf($wins) {
    return $wins | Where-Object { ($_.Right - $_.Left) -gt 1000 } | Select-Object -First 1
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

# 区域平均亮度 + 深色像素占比 + 黄色像素占比（step 采样）
function AnalyzeRegion($bmp, $x, $y, $w, $h, $step) {
    $n = 0; $sum = 0.0; $dark = 0; $yellow = 0
    for ($py = $y; $py -lt $y + $h; $py += $step) {
        for ($px = $x; $px -lt $x + $w; $px += $step) {
            if ($px -lt 0 -or $py -lt 0 -or $px -ge $bmp.Width -or $py -ge $bmp.Height) { continue }
            $c = $bmp.GetPixel($px, $py)
            $n++
            $sum += ($c.R + $c.G + $c.B) / 3.0
            if ($c.R -lt 60 -and $c.G -lt 60 -and $c.B -lt 60) { $dark++ }
            if ($c.R -gt 180 -and $c.G -gt 140 -and $c.B -lt 130) { $yellow++ }
        }
    }
    if ($n -eq 0) { return @{ Avg = -1; DarkFrac = 0; YellowFrac = 0 } }
    return @{ Avg = $sum / $n; DarkFrac = $dark / $n; YellowFrac = $yellow / $n }
}

# 0. 等用户空闲
$idleDeadline = (Get-Date).AddSeconds($IdleTimeoutSec)
while ([CS]::IdleSeconds() -lt 10) {
    if ((Get-Date) -gt $idleDeadline) { Write-Output "ABORT: user active for ${IdleTimeoutSec}s, rerun when idle"; exit 2 }
    Write-Output "  waiting for user idle ($([CS]::IdleSeconds())s)..."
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
$ball = BallRectOf $wins
if ($null -eq $ball) { Report '2-ball' $false 'ball not found'; $p.Kill(); exit 1 }
$ballCx = [int](($ball.Left + $ball.Right) / 2)
$ballCy = [int](($ball.Top + $ball.Bottom) / 2)
Report '2-ball' $true "ball=($($ball.Left),$($ball.Top),$($ball.Right),$($ball.Bottom))"

# 2. 单击球开侧边栏，记录位置，再单击关闭
[CS]::MouseClick($ballCx, $ballCy)
Start-Sleep -Milliseconds 900
$sidebar = SidebarRectOf (FindVisibleWindows $p.Id)
if ($null -eq $sidebar) { Report '3-sidebar-open' $false 'sidebar not found'; $p.Kill(); exit 1 }
Report '3-sidebar-open' $true "sidebar=($($sidebar.Left),$($sidebar.Top),$($sidebar.Right),$($sidebar.Bottom))"
[CS]::MouseClick($ballCx, $ballCy)
Start-Sleep -Milliseconds 800

# 3. 基线：侧边栏区域（不含右侧 60px 避开球）无侧边栏时的像素统计
$sL = $sidebar.Left; $sT = $sidebar.Top
$sW = $sidebar.Right - $sidebar.Left - 60
$sH = $sidebar.Bottom - $sidebar.Top
$baseBmp = New-Object System.Drawing.Bitmap $sW, $sH
$g = [System.Drawing.Graphics]::FromImage($baseBmp)
$g.CopyFromScreen($sL, $sT, 0, 0, $baseBmp.Size)
$g.Dispose()
$base = AnalyzeRegion $baseBmp 0 0 $sW $sH 4
$baseBmp.Dispose()
Write-Output ("  baseline sidebar-region: avg={0:N1} darkFrac={1:N2}" -f $base.Avg, $base.DarkFrac)

# 4. 先钉一张贴图（框选 (600,500)-(1200,900)，UIA 点“钉在桌面”），用于验证贴图隐藏/恢复
[CS]::MouseDoubleClick($ballCx, $ballCy)
Start-Sleep -Seconds 1
$overlay = OverlayRectOf (FindVisibleWindows $p.Id)
if ($null -eq $overlay) {
    Report '4-pin-created' $false 'overlay never opened for pin'
} else {
    [CS]::MouseDrag(600, 500, 1200, 900)
    Start-Sleep -Milliseconds 700
    $pinned = Invoke-JellyButton $p.Id '钉在桌面'
    Start-Sleep -Milliseconds 1500
    $winsAfterPin = FindVisibleWindows $p.Id
    $pin = PinRectOf $winsAfterPin
    if ($null -eq $pin) {
        Write-Output "  pin not matched; all visible windows of pid:"
        foreach ($w in $winsAfterPin) {
            Write-Output "    ($($w.Left),$($w.Top),$($w.Right),$($w.Bottom)) w=$($w.Right - $w.Left) h=$($w.Bottom - $w.Top)"
        }
    }
    Report '4-pin-created' ($pinned -and $null -ne $pin) "invoked=$pinned pin rect=($($pin.Left),$($pin.Top),$($pin.Right),$($pin.Bottom))"
}

# 5. 重开侧边栏，双击球截图，框选覆盖侧边栏原位 + 球位置，Enter 完成
[CS]::MouseClick($ballCx, $ballCy)
Start-Sleep -Milliseconds 800
$sidebar2 = SidebarRectOf (FindVisibleWindows $p.Id)
Write-Output "  sidebar reopened: $($null -ne $sidebar2)"

[CS]::MouseDoubleClick($ballCx, $ballCy)
Start-Sleep -Seconds 1
$overlay = OverlayRectOf (FindVisibleWindows $p.Id)
if ($null -eq $overlay) {
    Report '5-clean-shot' $false 'overlay never opened'
    Report '6-restore' $false 'skipped'
    Report '7-esc-cancel' $false 'skipped'
    $p.Kill()
    Write-Output "=== TOTAL: $($script:passCount) PASS, $($script:failCount) FAIL ==="
    exit 1
}

# 选区：侧边栏矩形外扩 40px（含球的位置）
$selX = $sidebar.Left - 40
$selY = $sidebar.Top - 40
$selR = $sidebar.Right + 40
$selB = $sidebar.Bottom + 40
[CS]::MouseDrag($selX, $selY, $selR, $selB)
Start-Sleep -Milliseconds 700
[CS]::SendKey([CS]::VK_RETURN)
Start-Sleep -Seconds 1

# 6. 读最新 PNG，检查侧边栏区域深色块 / 球位置黄色块
$shotDir = Join-Path ([Environment]::GetFolderPath('MyPictures')) 'Jelly'
$newest = Get-ChildItem $shotDir -Filter '*.png' -ErrorAction SilentlyContinue |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
$fresh = $null -ne $newest -and $newest.LastWriteTime -gt (Get-Date).AddMinutes(-1)
if (-not $fresh) {
    Report '5-clean-shot' $false "no fresh png (latest: $($newest.FullName))"
} else {
    $png = New-Object System.Drawing.Bitmap $newest.FullName
    Write-Output "  png: $($newest.Name) $($png.Width)x$($png.Height) sel=$($selR - $selX)x$($selB - $selY)"

    # 侧边栏区域在 PNG 中的位置（外扩 40，检查区不含右侧 60px）
    $rX = 40; $rY = 40
    $shot = AnalyzeRegion $png $rX $rY $sW $sH 4
    Write-Output ("  sidebar-region in shot: avg={0:N1} darkFrac={1:N2} (baseline avg={2:N1} darkFrac={3:N2})" -f $shot.Avg, $shot.DarkFrac, $base.Avg, $base.DarkFrac)
    # 侧边栏背景 #F21E1E1E ≈ 95% 不透明的 (30,30,30)：若拍进去，深色像素占比应接近 0.95
    $darkJump = $shot.DarkFrac - $base.DarkFrac
    $noSidebar = $darkJump -lt 0.3 -and $shot.DarkFrac -lt 0.6

    # 球区域黄色检查（球心在选区内的位置）
    $bX = $ball.Left - $selX - 10
    $bY = $ball.Top - $selY - 10
    $bW = ($ball.Right - $ball.Left) + 20
    $bH = ($ball.Bottom - $ball.Top) + 20
    $ballStat = AnalyzeRegion $png $bX $bY $bW $bH 2
    Write-Output ("  ball-region in shot: yellowFrac={0:N2}" -f $ballStat.YellowFrac)
    $noBall = $ballStat.YellowFrac -lt 0.15

    $png.Dispose()
    Report '5-clean-shot' ($noSidebar -and $noBall) "sidebar darkJump=$([Math]::Round($darkJump,2)) ballYellow=$([Math]::Round($ballStat.YellowFrac,2))"
}

# 7. 覆盖层关闭后球和贴图应恢复可见
$wins = FindVisibleWindows $p.Id
$ballBack = $null -ne (BallRectOf $wins)
$pinBack = $null -ne (PinRectOf $wins)
$overlayGone = $null -eq (OverlayRectOf $wins)
Report '6-restore' ($ballBack -and $pinBack -and $overlayGone) "ball=$ballBack pin=$pinBack overlayGone=$overlayGone"

# 8. Esc 取消路径：再触发一次截图，Esc，球和贴图同样要恢复
[CS]::MouseDoubleClick($ballCx, $ballCy)
Start-Sleep -Seconds 1
$overlay2 = OverlayRectOf (FindVisibleWindows $p.Id)
if ($null -eq $overlay2) {
    Report '7-esc-cancel' $false 'overlay never reopened'
} else {
    [CS]::SendKey([CS]::VK_ESCAPE)
    Start-Sleep -Milliseconds 800
    $wins = FindVisibleWindows $p.Id
    $ballBack = $null -ne (BallRectOf $wins)
    $pinBack = $null -ne (PinRectOf $wins)
    $overlayGone = $null -eq (OverlayRectOf $wins)
    Report '7-esc-cancel' ($ballBack -and $pinBack -and $overlayGone) "ball=$ballBack pin=$pinBack overlayGone=$overlayGone"
}

$p.Kill()
Write-Output "=== TOTAL: $($script:passCount) PASS, $($script:failCount) FAIL ==="
