# Jelly 启动器验证：UWP 应用可搜索（chat → ChatGPT）、普通 .lnk 不受影响（设置）
# 注入输入需要用户空闲（等 10 秒空闲，超时 90 秒放弃）
param([int]$IdleTimeoutSec = 90)
$ErrorActionPreference = 'Continue'

Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;

public class VL {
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

    public const uint KEYUP = 0x0002, UNICODE = 0x0004;
    public const uint MOUSE_MOVE = 0x0001, MOUSE_LEFTDOWN = 0x0002, MOUSE_LEFTUP = 0x0004,
                      MOUSE_ABSOLUTE = 0x8000, MOUSE_VIRTUALDESK = 0x4000;

    static INPUT Key(ushort vk, bool up) {
        var i = new INPUT { type = 1 };
        i.u.ki = new KEYBDINPUT { wVk = vk, dwFlags = up ? KEYUP : 0u };
        return i;
    }

    static INPUT Uni(char c, bool up) {
        var i = new INPUT { type = 1 };
        i.u.ki = new KEYBDINPUT { wScan = c, dwFlags = UNICODE | (up ? KEYUP : 0u) };
        return i;
    }

    public static void SendText(string s) {
        var ins = new System.Collections.Generic.List<INPUT>();
        foreach (var c in s) { ins.Add(Uni(c, false)); ins.Add(Uni(c, true)); }
        SendInput((uint)ins.Count, ins.ToArray(), Marshal.SizeOf(typeof(INPUT)));
    }

    public static void SendKey(ushort vk) {
        var ins = new[] { Key(vk, false), Key(vk, true) };
        SendInput(2, ins, Marshal.SizeOf(typeof(INPUT)));
    }

    public static void SendCtrlA() {
        var ins = new[] { Key(0x11, false), Key(0x41, false), Key(0x41, true), Key(0x11, true) };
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
}
"@
[VL]::SetProcessDpiAwarenessContext([IntPtr]::Zero - 4) | Out-Null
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
    [VL]::EnumWindows({ param($h, $l)
        [uint32]$wpid = 0
        [VL]::GetWindowThreadProcessId($h, [ref]$wpid) | Out-Null
        if ($wpid -eq $targetPid -and [VL]::IsWindowVisible($h)) {
            $r = New-Object VL+RECT
            [VL]::GetWindowRect($h, [ref]$r) | Out-Null
            [void]$script:found.Add($r)
        }
        return $true
    }, [IntPtr]::Zero) | Out-Null
    return $script:found
}

function SidebarRect($wins) {
    return $wins | Where-Object {
        $w = $_.Right - $_.Left; $h = $_.Bottom - $_.Top
        $w -gt 400 -and $w -lt 800 -and $h -gt 600 -and $h -lt 1100
    } | Select-Object -First 1
}

function ReadListItemNames($targetPid) {
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $pidCond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $targetPid)
    $wins = $root.FindAll([System.Windows.Automation.TreeScope]::Children, $pidCond)
    $names = New-Object System.Collections.Generic.List[string]
    $liCond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::ListItem)
    foreach ($w in $wins) {
        $items = $w.FindAll([System.Windows.Automation.TreeScope]::Descendants, $liCond)
        foreach ($it in $items) { $names.Add($it.Current.Name) }
    }
    return $names
}

# 0. 索引规模统计：.lnk 本地数；UWP 数量由 Jelly 启动后写 %TEMP%\jelly-debug.log（JELLY_DEBUG=1）
$lnkDirs = @(
    (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'),
    (Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs'),
    [Environment]::GetFolderPath('Desktop'),
    [Environment]::GetFolderPath('CommonDesktopDirectory'))
$lnkCount = 0
foreach ($d in $lnkDirs) {
    $lnkCount += (Get-ChildItem $d -Recurse -Filter '*.lnk' -ErrorAction SilentlyContinue).Count
}
Write-Output "lnk files in scan dirs: $lnkCount"
$dbgLog = Join-Path $env:TEMP 'jelly-debug.log'
Remove-Item $dbgLog -ErrorAction SilentlyContinue

# 1. 等用户空闲
$idleDeadline = (Get-Date).AddSeconds($IdleTimeoutSec)
while ([VL]::IdleSeconds() -lt 10) {
    if ((Get-Date) -gt $idleDeadline) { Write-Output "ABORT: user active for ${IdleTimeoutSec}s, rerun when idle"; exit 2 }
    Write-Output "  waiting for user idle ($([VL]::IdleSeconds())s)..."
    Start-Sleep -Seconds 3
}

# 2. 启动
$exe = Join-Path (Split-Path $PSScriptRoot -Parent) 'src\Jelly\bin\Release\net8.0-windows10.0.19041.0\win-x64\publish\Jelly.exe'
Get-Process Jelly -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
$env:JELLY_DEBUG = '1'
$p = Start-Process $exe -PassThru
Start-Sleep -Seconds 4
Report '1-start' (-not $p.HasExited) "pid=$($p.Id)"
if (Test-Path $dbgLog) { Write-Output ("index stats: " + ((Get-Content $dbgLog) -join ' ; ')) }

$vsb = [VL]::VirtualScreenBounds()
$wins = FindVisibleWindows $p.Id
$ball = $wins | Where-Object { ($_.Right - $_.Left) -lt 200 } | Select-Object -First 1
Report '2-ball' ($null -ne $ball) "ball rect=($($ball.Left),$($ball.Top),$($ball.Right),$($ball.Bottom))"
if ($null -eq $ball) { $p.Kill(); exit 1 }
$ballCx = [int](($ball.Left + $ball.Right) / 2)
$ballCy = [int](($ball.Top + $ball.Bottom) / 2)

# 3. 单击球开侧边栏
[VL]::MouseClick($ballCx, $ballCy, $vsb[0], $vsb[1], $vsb[2], $vsb[3])
Start-Sleep -Milliseconds 900
$sidebar = SidebarRect (FindVisibleWindows $p.Id)
Report '3-sidebar' ($null -ne $sidebar) "sidebar rect=($($sidebar.Left),$($sidebar.Top),$($sidebar.Right),$($sidebar.Bottom))"

# 4. 输入 chat，断言列表含 ChatGPT
[VL]::SendText('chat')
Start-Sleep -Milliseconds 700
$names = ReadListItemNames $p.Id
Write-Output ("  results for 'chat': " + ($names -join ' | '))
Report '4-uwp-chatgpt' (($names | Where-Object { $_ -like '*ChatGPT*' }).Count -gt 0) "found ChatGPT in $($names.Count) items"

# 5. 清空再输入“设置”，确认列表仍有结果（.lnk/系统应用不受影响）
[VL]::SendCtrlA()
Start-Sleep -Milliseconds 150
[VL]::SendKey(0x08)  # BackSpace
Start-Sleep -Milliseconds 300
[VL]::SendText('设置')
Start-Sleep -Milliseconds 700
$names2 = ReadListItemNames $p.Id
Write-Output ("  results for '设置': " + ($names2 -join ' | '))
Report '5-lnk-intact' ($names2.Count -gt 0) "$($names2.Count) items"

# 6. 收尾：Esc 关侧边栏，杀进程
[VL]::SendKey(0x1B)
Start-Sleep -Milliseconds 400
$p.Kill()
Write-Output "=== TOTAL: $($script:passCount) PASS, $($script:failCount) FAIL ==="
