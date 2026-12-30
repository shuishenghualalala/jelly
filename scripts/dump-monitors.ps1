Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public class MonInfo {
    public delegate bool MonitorEnumProc(IntPtr hMon, IntPtr hdc, ref RECT rc, IntPtr data);
    [DllImport("user32.dll")] public static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc cb, IntPtr data);
    [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr hmon, int type, out uint x, out uint y);
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    public static List<string> Rows = new List<string>();
    public static bool OnMon(IntPtr h, IntPtr dc, ref RECT rc, IntPtr data) {
        uint dx = 0, dy = 0;
        GetDpiForMonitor(h, 0, out dx, out dy);
        Rows.Add(string.Format("rect=({0},{1},{2},{3}) size={4}x{5} dpi={6} scale={7:0.00}",
            rc.L, rc.T, rc.R, rc.B, rc.R - rc.L, rc.B - rc.T, dx, dx / 96.0));
        return true;
    }
}
"@
[MonInfo]::SetProcessDpiAwarenessContext([IntPtr]::Zero - 4) | Out-Null
[MonInfo]::Rows.Clear()
[MonInfo]::EnumDisplayMonitors([IntPtr]::Zero, [IntPtr]::Zero, [MonInfo+MonitorEnumProc]{ [MonInfo]::OnMon($args[0], $args[1], [ref]$args[2], $args[3]) }, [IntPtr]::Zero) | Out-Null
[MonInfo]::Rows | ForEach-Object { Write-Output $_ }
