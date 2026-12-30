using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Jelly.Views;

public partial class PinWindow : Window
{
    const double MinScale = 0.2;
    const double MaxScale = 4.0;

    const uint SWP_SHOWWINDOW = 0x0040;
    const uint SWP_NOACTIVATE = 0x0010;
    const uint SWP_NOZORDER = 0x0004;
    static readonly IntPtr HWND_TOPMOST = new(-1);

    readonly BitmapSource _image;
    readonly int _physBaseW;
    readonly int _physBaseH;
    double _physCenterX;
    double _physCenterY;
    double _scale = 1.0;
    IntPtr _hwnd;

    // 使用物理像素 + 单次原子 SetWindowPos 完成位置与尺寸同步变更，
    // 彻底消除 WPF 依次修改 Width/Height/Left/Top 引发的四次重绘抖动与 DPI 舍入漂移。
    public PinWindow(BitmapSource image, int physLeft, int physTop, int physWidth, int physHeight)
    {
        InitializeComponent();
        _image = image;
        _physBaseW = Math.Max(1, physWidth);
        _physBaseH = Math.Max(1, physHeight);
        _physCenterX = physLeft + _physBaseW / 2.0;
        _physCenterY = physTop + _physBaseH / 2.0;

        Img.Source = image;
        RenderOptions.SetBitmapScalingMode(Img, BitmapScalingMode.HighQuality);

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            SetWindowPos(_hwnd, HWND_TOPMOST, physLeft, physTop, _physBaseW, _physBaseH,
                SWP_SHOWWINDOW);
        };

        var menu = new ContextMenu();
        var zoomIn = new MenuItem { Header = "放大" };
        zoomIn.Click += (_, _) => ZoomBy(1.15);
        var zoomOut = new MenuItem { Header = "缩小" };
        zoomOut.Click += (_, _) => ZoomBy(1 / 1.15);
        var zoomReset = new MenuItem { Header = "重置 100%" };
        zoomReset.Click += (_, _) => ZoomReset();
        var copy = new MenuItem { Header = "复制图像" };
        copy.Click += (_, _) =>
        {
            try { Clipboard.SetImage(_image); }
            catch { }
        };
        var close = new MenuItem { Header = "关闭" };
        close.Click += (_, _) => Close();
        menu.Items.Add(zoomIn);
        menu.Items.Add(zoomOut);
        menu.Items.Add(zoomReset);
        menu.Items.Add(new Separator());
        menu.Items.Add(copy);
        menu.Items.Add(close);
        ContextMenu = menu;
    }

    void SyncCenterFromWindow()
    {
        if (_hwnd != IntPtr.Zero && GetWindowRect(_hwnd, out RECT r))
        {
            _physCenterX = (r.Left + r.Right) / 2.0;
            _physCenterY = (r.Top + r.Bottom) / 2.0;
        }
    }

    void ApplyPhysicalBounds()
    {
        if (_hwnd == IntPtr.Zero)
            return;

        int newW = Math.Max(24, (int)Math.Round(_physBaseW * _scale));
        int newH = Math.Max(24, (int)Math.Round(_physBaseH * _scale));
        int newX = (int)Math.Round(_physCenterX - newW / 2.0);
        int newY = (int)Math.Round(_physCenterY - newH / 2.0);

        // 单次原子更新位置与尺寸：无中间态、无抖动、中心严格锚定
        SetWindowPos(_hwnd, HWND_TOPMOST, newX, newY, newW, newH,
            SWP_NOZORDER | SWP_NOACTIVATE);
    }

    void ZoomBy(double factor)
    {
        double next = Math.Clamp(_scale * factor, MinScale, MaxScale);
        if (Math.Abs(next - _scale) < 0.0001)
            return;
        SyncCenterFromWindow();
        _scale = next;
        ApplyPhysicalBounds();
    }

    void ZoomReset()
    {
        SyncCenterFromWindow();
        _scale = 1.0;
        ApplyPhysicalBounds();
    }

    void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        Focus();
        if (e.ClickCount == 1)
        {
            try
            {
                DragMove();
                SyncCenterFromWindow();
            }
            catch { }
        }
    }

    void OnMouseWheel(object sender, MouseWheelEventArgs e)
    {
        // 支持精细触控板/滚轮，按标准 120 刻度平滑缩放
        double steps = e.Delta / 120.0;
        if (Math.Abs(steps) < 0.01)
            return;
        ZoomBy(Math.Pow(1.12, steps));
        e.Handled = true;
    }

    void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
        int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
}
