using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Jelly.Views;
using Drawing = System.Drawing;

namespace Jelly.Services;

public sealed class ScreenshotSession
{
    public required Drawing.Bitmap Bitmap { get; init; }
    public required BitmapSource Image { get; init; }
    public required Drawing.Rectangle VirtualBounds { get; init; }
    public List<ScreenshotOverlayWindow> Windows { get; } = new();
    public bool Finishing { get; private set; }

    public event Action? Closed;

    public void CloseAll()
    {
        if (Finishing)
            return;
        Finishing = true;
        foreach (var w in Windows.ToArray())
            w.Close();
        Bitmap.Dispose();
        Closed?.Invoke();
    }
}

public static class ScreenshotService
{
    public static event Action? SessionClosed;

    public static bool CaptureInteractive()
    {
        var virtualBounds = GetVirtualScreenBounds();
        var monitors = GetMonitorRects();
        if (virtualBounds.Width <= 0 || monitors.Count == 0)
            return false;

        var bitmap = new Drawing.Bitmap(virtualBounds.Width, virtualBounds.Height,
            Drawing.Imaging.PixelFormat.Format32bppRgb);
        try
        {
            using (var g = Drawing.Graphics.FromImage(bitmap))
                g.CopyFromScreen(virtualBounds.Left, virtualBounds.Top, 0, 0, bitmap.Size);

            // 直接 LockBits 转 BitmapSource 并 Freeze，避免 GetHbitmap 的额外全屏复制与 GDI 句柄开销
            var rect = new Drawing.Rectangle(0, 0, bitmap.Width, bitmap.Height);
            var data = bitmap.LockBits(rect, Drawing.Imaging.ImageLockMode.ReadOnly,
                Drawing.Imaging.PixelFormat.Format32bppRgb);
            BitmapSource image;
            try
            {
                image = BitmapSource.Create(
                    bitmap.Width, bitmap.Height,
                    96, 96,
                    System.Windows.Media.PixelFormats.Bgr32,
                    null,
                    data.Scan0,
                    data.Stride * bitmap.Height,
                    data.Stride);
                image.Freeze();
            }
            finally
            {
                bitmap.UnlockBits(data);
            }

            var session = new ScreenshotSession
            {
                Bitmap = bitmap,
                Image = image,
                VirtualBounds = virtualBounds
            };
            session.Closed += () => SessionClosed?.Invoke();
            foreach (var monitor in monitors)
                session.Windows.Add(new ScreenshotOverlayWindow(session, monitor));
            foreach (var window in session.Windows)
                window.Show();
            return true;
        }
        catch
        {
            bitmap.Dispose();
            return false;
        }
    }

    static Drawing.Rectangle GetVirtualScreenBounds()
    {
        int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
        foreach (var m in GetMonitorRects())
        {
            left = Math.Min(left, m.Left);
            top = Math.Min(top, m.Top);
            right = Math.Max(right, m.Right);
            bottom = Math.Max(bottom, m.Bottom);
        }
        if (left == int.MaxValue)
            return Drawing.Rectangle.Empty;
        return new Drawing.Rectangle(left, top, right - left, bottom - top);
    }

    static List<Drawing.Rectangle> GetMonitorRects()
    {
        var result = new List<Drawing.Rectangle>();
        var callback = new MonitorEnumProc((IntPtr hMon, IntPtr hdc, ref RECT rect, IntPtr data) =>
        {
            result.Add(new Drawing.Rectangle(rect.Left, rect.Top,
                rect.Right - rect.Left, rect.Bottom - rect.Top));
            return true;
        });
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero);
        GC.KeepAlive(callback);
        return result;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }

    delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT lprcMonitor, IntPtr dwData);

    [DllImport("user32.dll")]
    static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(IntPtr hObject);
}
