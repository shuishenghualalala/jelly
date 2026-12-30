using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace Jelly.Views;

public partial class BubbleWindow : Window
{
    const int GWL_EXSTYLE = -20;
    const int WS_EX_TOOLWINDOW = 0x00000080;
    const int WS_EX_NOACTIVATE = 0x08000000;
    const uint SWP_NOACTIVATE = 0x0010;
    const uint SWP_SHOWWINDOW = 0x0040;
    static readonly IntPtr HWND_TOPMOST = new(-1);

    readonly DispatcherTimer _timer;

    public BubbleWindow()
    {
        InitializeComponent();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.4) };
        _timer.Tick += (_, _) => FadeOut();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        var style = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(style | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW));
    }

    public static void ShowNear(Window anchor, string message)
    {
        var bubble = new BubbleWindow();
        bubble.Msg.Text = message;
        bubble.Show();
        bubble.UpdateLayout();

        // 物理坐标定位：锚点（悬浮球）在副屏时，WPF 新窗口的逻辑坐标
        // 换算会按错误的 DPI 折算，和截图覆盖窗是同一类 bug
        var anchorHwnd = new WindowInteropHelper(anchor).Handle;
        uint dpi = GetDpiForWindow(anchorHwnd);
        if (dpi == 0)
            dpi = 96;
        double scale = dpi / 96.0;
        int bw = Math.Max(1, (int)Math.Round(bubble.ActualWidth * scale));
        int bh = Math.Max(1, (int)Math.Round(bubble.ActualHeight * scale));
        int margin = (int)Math.Round(10 * scale);

        GetWindowRect(anchorHwnd, out RECT ar);
        int left = ar.Left + (ar.Right - ar.Left) / 2 - bw / 2;
        int top = ar.Top - bh - margin;

        // 上方超出虚拟屏（物理并集，WinForms Screen 在 PerMonitorV2 下返回物理像素）则改到下方
        int vt = int.MaxValue;
        foreach (var s in WinForms.Screen.AllScreens)
            vt = Math.Min(vt, s.Bounds.Top);
        if (vt != int.MaxValue && top < vt)
            top = ar.Bottom + margin;

        var hwnd = new WindowInteropHelper(bubble).Handle;
        SetWindowPos(hwnd, HWND_TOPMOST, left, top, bw, bh, SWP_NOACTIVATE | SWP_SHOWWINDOW);

        bubble.BeginAnimation(OpacityProperty,
            new DoubleAnimation(1, TimeSpan.FromMilliseconds(150)));
        bubble._timer.Start();
    }

    void FadeOut()
    {
        _timer.Stop();
        var anim = new DoubleAnimation(0, TimeSpan.FromMilliseconds(250));
        anim.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, anim);
    }

    [DllImport("user32.dll")]
    static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll")]
    static extern uint GetDpiForWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
        int X, int Y, int cx, int cy, uint uFlags);

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }
}
