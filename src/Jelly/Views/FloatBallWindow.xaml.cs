using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Jelly.Services;
using WinForms = System.Windows.Forms;

namespace Jelly.Views;

public partial class FloatBallWindow : Window
{
    const double DragThreshold = 5;

    const int GWL_EXSTYLE = -20;
    const int WS_EX_TOOLWINDOW = 0x00000080;
    const int WS_EX_NOACTIVATE = 0x08000000;

    public static readonly DependencyProperty LeftProxyProperty = DependencyProperty.Register(
        nameof(LeftProxy), typeof(double), typeof(FloatBallWindow),
        new PropertyMetadata(0d, (d, e) => ((FloatBallWindow)d).Left = (double)e.NewValue));

    public double LeftProxy
    {
        get => (double)GetValue(LeftProxyProperty);
        set => SetValue(LeftProxyProperty, value);
    }

    readonly DispatcherTimer _idleTimer;
    bool _isPressed;
    bool _dragging;
    Point _pressScreen;
    double _startLeft;
    double _startTop;
    long _lastClickTick;

    public FloatBallWindow()
    {
        InitializeComponent();
        Width = Height = ClampSize(ConfigService.Current.BallSize);

        _idleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _idleTimer.Tick += (_, _) =>
        {
            _idleTimer.Stop();
            FadeTo(0.4);
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        var style = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(style | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW));
    }

    void OnLoaded(object sender, RoutedEventArgs e)
    {
        var cfg = ConfigService.Current;
        if (cfg.BallLeft is double left && cfg.BallTop is double top)
        {
            Left = left;
            Top = top;
        }
        else
        {
            Left = SystemParameters.WorkArea.Right - Width - 24;
            Top = SystemParameters.WorkArea.Top + SystemParameters.WorkArea.Height / 2 - Height / 2;
        }
        ClampToVirtualScreen();
        _idleTimer.Start();
    }

    void FadeTo(double opacity)
    {
        if (Math.Abs(Opacity - opacity) < 0.01)
            return;
        BeginAnimation(OpacityProperty,
            new DoubleAnimation(opacity, TimeSpan.FromMilliseconds(300)));
    }

    void OnMouseEnter(object sender, MouseEventArgs e)
    {
        Face.PlayLookAround();
        FadeTo(1.0);
        _idleTimer.Stop();
    }

    void OnMouseLeave(object sender, MouseEventArgs e)
    {
        if (!_isPressed)
            _idleTimer.Start();
    }

    void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        long now = Environment.TickCount64;
        uint dblMs = Math.Max(300u, GetDoubleClickTime());
        bool isDoubleClick = e.ClickCount == 2 || (_lastClickTick > 0 && (now - _lastClickTick) <= dblMs);
        if (isDoubleClick)
        {
            _lastClickTick = 0;
            _isPressed = false;
            _dragging = false;
            ReleaseMouseCapture();
            ((App)Application.Current).StartScreenshot();
            return;
        }

        _lastClickTick = now;
        _isPressed = true;
        _dragging = false;
        _pressScreen = PointToScreen(e.GetPosition(this));
        _startLeft = Left;
        _startTop = Top;
        CaptureMouse();
        _idleTimer.Stop();
        FadeTo(1.0);
    }

    void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isPressed)
            return;

        var current = PointToScreen(e.GetPosition(this));
        var dpi = VisualTreeHelper.GetDpi(this);
        double dx = (current.X - _pressScreen.X) / dpi.DpiScaleX;
        double dy = (current.Y - _pressScreen.Y) / dpi.DpiScaleY;

        if (!_dragging && (Math.Abs(dx) > DragThreshold || Math.Abs(dy) > DragThreshold))
            _dragging = true;

        if (_dragging)
        {
            Left = _startLeft + dx;
            Top = _startTop + dy;
        }
    }

    void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isPressed)
            return;
        _isPressed = false;
        ReleaseMouseCapture();

        if (_dragging)
        {
            _lastClickTick = 0;
            _dragging = false;
            SnapToEdge();
        }
        else
        {
            // 单击立即切换侧边栏，不再等系统双击超时
            ((App)Application.Current).ToggleSidebar();
        }
        _idleTimer.Start();
    }

    void OnMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        AutoStartItem.IsChecked = AutostartService.IsEnabled();
        BallMenu.PlacementTarget = this;
        BallMenu.IsOpen = true;
        e.Handled = true;
    }

    public void ApplySize(double size)
    {
        Width = Height = ClampSize(size);
        ClampToVirtualScreen();
        SnapToEdge();
    }

    public void CloseMenu() => BallMenu.IsOpen = false;

    static double ClampSize(double size) => Math.Clamp(size, 24, 128);

    void SnapToEdge()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var center = new System.Drawing.Point(
            (int)((Left + Width / 2) * dpi.DpiScaleX),
            (int)((Top + Height / 2) * dpi.DpiScaleY));
        var area = WinForms.Screen.FromPoint(center).WorkingArea;
        double areaL = area.Left / dpi.DpiScaleX;
        double areaR = area.Right / dpi.DpiScaleX;
        double areaT = area.Top / dpi.DpiScaleY;
        double areaB = area.Bottom / dpi.DpiScaleY;

        double target = (Left - areaL) < (areaR - (Left + Width))
            ? areaL
            : areaR - Width;
        double clampedTop = Math.Clamp(Top, areaT, areaB - Height);
        if (Math.Abs(clampedTop - Top) > 0.5)
            Top = clampedTop;

        var anim = new DoubleAnimation(target, TimeSpan.FromMilliseconds(250))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        anim.Completed += (_, _) => SavePosition();
        BeginAnimation(LeftProxyProperty, anim);
    }

    void SavePosition()
    {
        var cfg = ConfigService.Current;
        cfg.BallLeft = Left;
        cfg.BallTop = Top;
        ConfigService.Save();
    }

    void ClampToVirtualScreen()
    {
        double vl = SystemParameters.VirtualScreenLeft;
        double vt = SystemParameters.VirtualScreenTop;
        double vr = vl + SystemParameters.VirtualScreenWidth;
        double vb = vt + SystemParameters.VirtualScreenHeight;
        Left = Math.Clamp(Left, vl, vr - Width);
        Top = Math.Clamp(Top, vt, vb - Height);
    }

    void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths || paths.Length == 0)
            return;

        int moved = 0;
        foreach (var path in paths)
        {
            if (MoveToInbox(path))
                moved++;
        }

        if (moved > 0)
        {
            PlaySquish();
            Face.PlayLookAround();
            BubbleWindow.ShowNear(this, $"已收进收件箱（{moved} 项）");
        }

        _idleTimer.Stop();
        _idleTimer.Start();
    }

    static bool MoveToInbox(string source)
    {
        try
        {
            var inbox = ConfigService.Current.InboxPath;
            Directory.CreateDirectory(inbox);
            var name = Path.GetFileName(source.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            var dest = Path.Combine(inbox, name);
            for (int i = 1; File.Exists(dest) || Directory.Exists(dest); i++)
            {
                var baseName = Path.GetFileNameWithoutExtension(name);
                var ext = Path.GetExtension(name);
                dest = Path.Combine(inbox, $"{baseName} ({i}){ext}");
            }

            if (File.Exists(source))
                File.Move(source, dest);
            else if (Directory.Exists(source))
                Directory.Move(source, dest);
            else
                return false;
            return true;
        }
        catch
        {
            return false;
        }
    }

    void PlaySquish()
    {
        var down = new DoubleAnimation(0.84, TimeSpan.FromMilliseconds(90));
        down.Completed += (_, _) =>
        {
            SquishScale.BeginAnimation(ScaleTransform.ScaleYProperty,
                new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(300))
                {
                    EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.8 }
                });
        };
        SquishScale.BeginAnimation(ScaleTransform.ScaleYProperty, down);

        var widen = new DoubleAnimation(1.14, TimeSpan.FromMilliseconds(90));
        widen.Completed += (_, _) =>
        {
            SquishScale.BeginAnimation(ScaleTransform.ScaleXProperty,
                new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(300))
                {
                    EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.8 }
                });
        };
        SquishScale.BeginAnimation(ScaleTransform.ScaleXProperty, widen);
    }

    void OnTagsClick(object sender, RoutedEventArgs e) =>
        ((App)Application.Current).OpenTags();

    void OnSettingsClick(object sender, RoutedEventArgs e) =>
        ((App)Application.Current).OpenSettings();

    void OnAutoStartClick(object sender, RoutedEventArgs e)
    {
        var enabled = AutoStartItem.IsChecked;
        try { AutostartService.SetEnabled(enabled); }
        catch { }
        ConfigService.Current.AutoStart = enabled;
        ConfigService.Save();
    }

    void OnExitClick(object sender, RoutedEventArgs e) =>
        ((App)Application.Current).ExitApp();

    [DllImport("user32.dll")]
    static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll")]
    static extern uint GetDoubleClickTime();
}
