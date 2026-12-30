# Jelly 端到端测试：单击球 → 侧边栏 → UIA 截图按钮 → 框选 → Enter 完成 → 剪贴板 → 落盘 → 侧边栏
param([int]$IdleTimeoutSec = 120)
$ErrorActionPreference = 'Continue'

Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;

public class E2E {
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);

    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

    public static int[] VirtualScreenBounds() {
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

    public const ushort VK_MENU = 0x12, VK_A = 0x41, VK_J = 0x4A, VK_RETURN = 0x0D;
    public const uint KEYUP = 0x0002;
    public const uint MOUSE_MOVE = 0x0001, MOUSE_LEFTDOWN = 0x0002, MOUSE_LEFTUP = 0x0004,
                      MOUSE_ABSOLUTE = 0x8000, MOUSE_VIRTUALDESK = 0x4000;

    static INPUT Key(ushort vk, bool up) {
        var i = new INPUT { type = 1 };
        i.u.ki = new KEYBDINPUT { wVk = vk, dwFlags = up ? KEYUP : 0u };
        return i;
    }

    public static void SendAltCombo(ushort vk) {
        var inputs = new[] { Key(VK_MENU, false), Key(vk, false), Key(vk, true), Key(VK_MENU, true) };
        uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
        System.IO.File.AppendAllText(
            System.IO.Path.Combine(System.IO.Path.GetTempPath(), "jelly-e2e-inject.log"),
            DateTime.Now.ToString("HH:mm:ss.fff") + " SendAltCombo(" + vk + ") sent=" + sent + " err=" + Marshal.GetLastWin32Error() + "\n");
    }

    public static void SendKey(ushort vk) {
        var inputs = new[] { Key(vk, false), Key(vk, true) };
        SendInput(2, inputs, Marshal.SizeOf(typeof(INPUT)));
    }

    static INPUT Mouse(int nx, int ny, uint flags) {
        var i = new INPUT { type = 0 };
        i.u.mi = new MOUSEINPUT { dx = nx, dy = ny, dwFlags = flags };
        return i;
    }

    public static void MouseDrag(int x1, int y1, int x2, int y2, int vsL, int vsT, int vsW, int vsH) {
        const uint MV = MOUSE_MOVE | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        const uint DN = MOUSE_LEFTDOWN | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        const uint UP = MOUSE_LEFTUP | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        int cb = Marshal.SizeOf(typeof(INPUT));
        SendInput(1, new[] { Mouse(Norm(x1, vsL, vsW), Norm(y1, vsT, vsH), MV) }, cb);
        System.Threading.Thread.Sleep(40);
        SendInput(1, new[] { Mouse(Norm(x1, vsL, vsW), Norm(y1, vsT, vsH), DN) }, cb);
        System.Threading.Thread.Sleep(40);
        for (int s = 1; s <= 4; s++) {
            int cx = x1 + (x2 - x1) * s / 4, cy = y1 + (y2 - y1) * s / 4;
            SendInput(1, new[] { Mouse(Norm(cx, vsL, vsW), Norm(cy, vsT, vsH), MV) }, cb);
            System.Threading.Thread.Sleep(25);
        }
        SendInput(1, new[] { Mouse(Norm(x2, vsL, vsW), Norm(y2, vsT, vsH), UP) }, cb);
    }

    public static void MouseDoubleClick(int x, int y, int vsL, int vsT, int vsW, int vsH) {
        const uint MV = MOUSE_MOVE | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        const uint DN = MOUSE_LEFTDOWN | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        const uint UP = MOUSE_LEFTUP | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        int cb = Marshal.SizeOf(typeof(INPUT));
        int nx = Norm(x, vsL, vsW), ny = Norm(y, vsT, vsH);
        uint total = 0;
        total += SendInput(1, new[] { Mouse(nx, ny, MV) }, cb);
        System.Threading.Thread.Sleep(60);
        total += SendInput(1, new[] { Mouse(nx, ny, DN) }, cb);
        System.Threading.Thread.Sleep(30);
        total += SendInput(1, new[] { Mouse(nx, ny, UP) }, cb);
        System.Threading.Thread.Sleep(50);
        total += SendInput(1, new[] { Mouse(nx, ny, DN) }, cb);
        System.Threading.Thread.Sleep(30);
        total += SendInput(1, new[] { Mouse(nx, ny, UP) }, cb);
        System.IO.File.AppendAllText(
            System.IO.Path.Combine(System.IO.Path.GetTempPath(), "jelly-e2e-inject.log"),
            DateTime.Now.ToString("HH:mm:ss.fff") + " MouseDoubleClick(" + x + "," + y + ") norm=(" + nx + "," + ny + ") sent=" + total + "/5 err=" + Marshal.GetLastWin32Error() + "\n");
    }

    public static void MouseClick(int x, int y, int vsL, int vsT, int vsW, int vsH) {
        const uint MV = MOUSE_MOVE | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        const uint DN = MOUSE_LEFTDOWN | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        const uint UP = MOUSE_LEFTUP | MOUSE_ABSOLUTE | MOUSE_VIRTUALDESK;
        int cb = Marshal.SizeOf(typeof(INPUT));
        int nx = Norm(x, vsL, vsW), ny = Norm(y, vsT, vsH);
        SendInput(1, new[] { Mouse(nx, ny, MV) }, cb);
        System.Threading.Thread.Sleep(50);
        SendInput(1, new[] { Mouse(nx, ny, DN) }, cb);
        System.Threading.Thread.Sleep(40);
        SendInput(1, new[] { Mouse(nx, ny, UP) }, cb);
    }

    static int Norm(int v, int origin, int size) {
        return (int)((long)(v - origin) * 65535 / (size - 1));
    }
}
"@
[E2E]::SetProcessDpiAwarenessContext([IntPtr]::Zero - 4) | Out-Null
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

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

$script:passCount = 0
$script:failCount = 0
function Report($step, $ok, $detail) {
    if ($ok) { $script:passCount++; Write-Output "PASS [$step] $detail" }
    else { $script:failCount++; Write-Output "FAIL [$step] $detail" }
}

function Capture($path) {
    $b = [E2E]::VirtualScreenBounds()
    $bmp = New-Object System.Drawing.Bitmap $b[2], $b[3]
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($b[0], $b[1], 0, 0, $bmp.Size)
    $bmp.Save($path)
    $g.Dispose(); $bmp.Dispose()
    return $b
}

function FindVisibleWindows($targetPid) {
    $script:found = New-Object System.Collections.ArrayList
    [E2E]::EnumWindows({ param($h, $l)
        [uint32]$wpid = 0
        [E2E]::GetWindowThreadProcessId($h, [ref]$wpid) | Out-Null
        if ($wpid -eq $targetPid -and [E2E]::IsWindowVisible($h)) {
            $r = New-Object E2E+RECT
            [E2E]::GetWindowRect($h, [ref]$r) | Out-Null
            [void]$script:found.Add($r)
        }
        return $true
    }, [IntPtr]::Zero) | Out-Null
    return $script:found
}

# 1. 启动（先等用户空闲，注入的输入会和真实输入打架）
$idleDeadline = (Get-Date).AddSeconds($IdleTimeoutSec)
while ([E2E]::IdleSeconds() -lt 10) {
    if ((Get-Date) -gt $idleDeadline) { Write-Output "ABORT: user active for ${IdleTimeoutSec}s, rerun when idle"; exit 2 }
    Write-Output "  waiting for user idle ($([E2E]::IdleSeconds())s)..."
    Start-Sleep -Seconds 3
}
$repoRoot = Split-Path $PSScriptRoot -Parent
$tmpDir = Join-Path $repoRoot 'tmp'
New-Item -ItemType Directory -Force $tmpDir | Out-Null
$exe = Join-Path $repoRoot 'src\Jelly\bin\Release\net8.0-windows10.0.19041.0\win-x64\publish\Jelly.exe'
Get-Process Jelly -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
$p = Start-Process $exe -PassThru
Start-Sleep -Seconds 4
Report '1-start' (-not $p.HasExited) "pid=$($p.Id) alive=$(-not $p.HasExited)"

$ballWins = FindVisibleWindows $p.Id
$ball = $ballWins | Where-Object { ($_.Right - $_.Left) -lt 200 } | Select-Object -First 1
Report '1-ball-window' ($null -ne $ball) "ball rect=($($ball.Left),$($ball.Top),$($ball.Right),$($ball.Bottom))"

# 2. 触发截图：单击球开侧边栏（单击立即展开是本次新行为）→ UIA Invoke “截图”按钮
#    （Alt+J 目前被本机某程序的键盘钩子吞掉：测试进程自己注册 Alt+J 都收不到 WM_HOTKEY，
#      属机器级干扰，故走真实点击路径；Alt+A 同样被占用）
$vsb = [E2E]::VirtualScreenBounds()
$ballCx = [int](($ball.Left + $ball.Right) / 2)
$ballCy = [int](($ball.Top + $ball.Bottom) / 2)
function SidebarVisible($targetPid) {
    $w = FindVisibleWindows $targetPid
    return ($w | Where-Object {
        $ww = $_.Right - $_.Left; $hh = $_.Bottom - $_.Top
        $ww -gt 400 -and $ww -lt 800 -and $hh -gt 600 -and $hh -lt 1100
    }).Count -gt 0
}
$overlay = $null
for ($attempt = 1; $attempt -le 3 -and $null -eq $overlay; $attempt++) {
    if (-not (SidebarVisible $p.Id)) {
        [E2E]::MouseClick($ballCx, $ballCy, $vsb[0], $vsb[1], $vsb[2], $vsb[3])
        Start-Sleep -Milliseconds 800
    }
    $invoked = Invoke-JellyButton $p.Id '截图'
    Write-Output "  attempt ${attempt}: sidebar button invoked=$invoked"
    Start-Sleep -Seconds 1
    $wins = FindVisibleWindows $p.Id
    $overlay = $wins | Where-Object { ($_.Right - $_.Left) -gt 1000 } | Select-Object -First 1
    Write-Output "  attempt ${attempt}: overlay=$($null -ne $overlay)"
}
$vs = Capture (Join-Path $tmpDir 'e2e-overlay.png')
Report '2-overlay-open' ($null -ne $overlay) "overlay rect=($($overlay.Left),$($overlay.Top),$($overlay.Right),$($overlay.Bottom))"

if ($null -eq $overlay) {
    Report '3-overlay-closed' $false 'overlay never opened'
    Report '4-clipboard' $false 'skipped'
    Report '5-png-saved' $false 'skipped'
    $p.Kill()
    Write-Output "=== TOTAL: $($script:passCount) PASS, $($script:failCount) FAIL ==="
    exit 1
}

# 3. 框选 (600,500) -> (1200,900)，快速拖拽缩短被用户输入抢占的窗口；先清空剪贴板防误判
try { [System.Windows.Forms.Clipboard]::Clear() } catch { }
[E2E]::MouseDrag(600, 500, 1200, 900, $vs[0], $vs[1], $vs[2], $vs[3])
Start-Sleep -Seconds 1

# 3.5 框选松开后覆盖层保持（工具栏：完成/钉在桌面/取消），Enter = 完成
$wins = FindVisibleWindows $p.Id
$stillOpen = ($wins | Where-Object { ($_.Right - $_.Left) -gt 1000 }).Count
Write-Output "  after drag: overlay still open windows=$stillOpen (expected >=1, toolbar pending)"
[E2E]::SendKey([E2E]::VK_RETURN)
Start-Sleep -Seconds 1

# 4. 覆盖层应已关闭
$wins = FindVisibleWindows $p.Id
$overlayGone = ($wins | Where-Object { ($_.Right - $_.Left) -gt 1000 }).Count -eq 0
Report '3-overlay-closed' $overlayGone "remaining wide windows: $(($wins | Where-Object { ($_.Right - $_.Left) -gt 1000 }).Count)"

# 5. 剪贴板图像
$img = $null
for ($try = 0; $try -lt 5 -and $null -eq $img; $try++) {
    try { $img = [System.Windows.Forms.Clipboard]::GetImage() } catch { }
    if ($null -eq $img) { Start-Sleep -Milliseconds 300 }
}
if ($null -ne $img) {
    # 目标 600x400，但注入期间用户真实鼠标可能移动选区，宽容判定
    $okSize = $img.Width -ge 200 -and $img.Height -ge 150
    Report '4-clipboard' $okSize "image $($img.Width)x$($img.Height) (target 600x400)"
    $img.Dispose()
} else {
    Report '4-clipboard' $false "no image on clipboard"
}
Capture (Join-Path $tmpDir 'e2e-after-shot.png') | Out-Null

# 6. PNG 落盘
$shotDir = Join-Path ([Environment]::GetFolderPath('MyPictures')) 'Jelly'
$newest = Get-ChildItem $shotDir -Filter '*.png' -ErrorAction SilentlyContinue |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
$fresh = $null -ne $newest -and $newest.LastWriteTime -gt (Get-Date).AddMinutes(-1)
Report '5-png-saved' $fresh "latest: $($newest.FullName) $($newest.LastWriteTime)"

# 7. 单击球重新展开侧边栏
if (-not (SidebarVisible $p.Id)) {
    [E2E]::MouseClick($ballCx, $ballCy, $vsb[0], $vsb[1], $vsb[2], $vsb[3])
    Start-Sleep -Milliseconds 900
}
Capture (Join-Path $tmpDir 'e2e-sidebar.png') | Out-Null
$wins = FindVisibleWindows $p.Id
$sidebar = $wins | Where-Object {
    $w = $_.Right - $_.Left; $h = $_.Bottom - $_.Top
    $w -gt 400 -and $w -lt 800 -and $h -gt 600 -and $h -lt 1100
} | Select-Object -First 1
Report '6-sidebar-open' ($null -ne $sidebar) "sidebar rect=($($sidebar.Left),$($sidebar.Top),$($sidebar.Right),$($sidebar.Bottom))"

# 8. 单击球收起侧边栏并退出
if (SidebarVisible $p.Id) {
    [E2E]::MouseClick($ballCx, $ballCy, $vsb[0], $vsb[1], $vsb[2], $vsb[3])
    Start-Sleep -Milliseconds 500
}
$p.Kill()
Write-Output "=== TOTAL: $($script:passCount) PASS, $($script:failCount) FAIL ==="
