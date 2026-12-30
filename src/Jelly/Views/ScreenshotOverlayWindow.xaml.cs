using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Jelly.Services;
using Drawing = System.Drawing;
using WpfShapes = System.Windows.Shapes;

namespace Jelly.Views;

public partial class ScreenshotOverlayWindow : Window
{
    const uint SWP_NOACTIVATE = 0x0010;
    const uint SWP_SHOWWINDOW = 0x0040;
    const int WM_DPICHANGED = 0x02E0;
    static readonly IntPtr HWND_TOPMOST = new(-1);

    static readonly SolidColorBrush AnnBrush = new(Color.FromRgb(0xE8, 0x11, 0x23));
    const double AnnStroke = 2.5;

    sealed record Ann(string Kind, Point A, Point B, string? Text);

    readonly ScreenshotSession _session;
    readonly Drawing.Rectangle _monitor;

    Point _start;
    bool _selecting;
    bool _locked;
    Rect _selection;

    // 标注状态
    string? _activeTool;                 // null=指针，否则 text/rect/arrow
    readonly List<Ann> _annotations = new();
    bool _drawing;
    Point _drawStart;
    FrameworkElement? _preview;
    TextBox? _editing;
    Point _editingPos;

    public ScreenshotOverlayWindow(ScreenshotSession session, Drawing.Rectangle monitor)
    {
        InitializeComponent();
        _session = session;
        _monitor = monitor;
        Loaded += OnLoaded;
        SizeChanged += OnSizeChanged;
        UpdateUndoState();

        var region = new Int32Rect(
            monitor.Left - session.VirtualBounds.Left,
            monitor.Top - session.VirtualBounds.Top,
            monitor.Width,
            monitor.Height);
        ScreenImage.Source = new CroppedBitmap(session.Image, region);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // 绕开 WPF 的逻辑坐标换算：混合 DPI 下 Left/Top/Width/Height 会被按
        // 错误的 DPI 折算成物理像素（副屏覆盖窗因此变成偏移的小框）。
        // PerMonitorV2 应用的 user32 坐标就是物理像素，直接 SetWindowPos。
        if (HwndSource.FromVisual(this) is HwndSource source)
            source.AddHook(WndProc);
        PositionPhysical();
    }

    IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // 防范 WPF 处理 DPI 变更后把窗口挪走：hook 在 WPF 处理之前执行，
        // 同步 SetWindowPos 会被随后的 WPF DpiChanged 逻辑覆盖，
        // 必须 BeginInvoke 等 WPF 处理完再强制回物理矩形
        if (msg == WM_DPICHANGED)
            Dispatcher.BeginInvoke(new Action(PositionPhysical));
        return IntPtr.Zero;
    }

    void PositionPhysical()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
            SetWindowPos(hwnd, HWND_TOPMOST,
                _monitor.Left, _monitor.Top, _monitor.Width, _monitor.Height,
                SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    void OnLoaded(object sender, RoutedEventArgs e)
    {
        // 双保险：此时窗口已被 SetWindowPos 挪到目标显示器，
        // 再赋逻辑坐标时 WPF 会按正确的显示器 DPI 换算，收敛到同一物理矩形；
        // 即便之后 WPF 因 DpiChanged 重排，换算基准也已正确
        double scaleX = 96.0, scaleY = 96.0;
        var origin = new POINT { X = _monitor.Left + 1, Y = _monitor.Top + 1 };
        var hMon = MonitorFromPoint(origin, 2 /* MONITOR_DEFAULTTONEAREST */);
        if (hMon != IntPtr.Zero
            && GetDpiForMonitor(hMon, 0, out uint dpiX, out uint dpiY) == 0)
        {
            scaleX = dpiX;
            scaleY = dpiY;
        }
        Left = _monitor.Left / (scaleX / 96.0);
        Top = _monitor.Top / (scaleY / 96.0);
        Width = _monitor.Width / (scaleX / 96.0);
        Height = _monitor.Height / (scaleY / 96.0);

        // WPF 的异步重排（DpiChanged 等）时机不定，Loaded 后再强制两次：
        // Render 优先级一次，200ms 后兜底一次，保证最后一写一定是物理矩形
        Dispatcher.BeginInvoke(new Action(PositionPhysical),
            System.Windows.Threading.DispatcherPriority.Render);
        var final = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(200)
        };
        final.Tick += (_, _) =>
        {
            final.Stop();
            PositionPhysical();
        };
        final.Start();

        // SetWindowPos 后 WPF 的 Left/Width 属性可能与实际不符，显示尺寸一律用 Actual*
        Dim.Data = new RectangleGeometry(new Rect(0, 0, Root.ActualWidth, Root.ActualHeight));
        Opacity = 1;
        Activate();
        Keyboard.Focus(this);
    }

    void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!_selecting && !_locked)
            Dim.Data = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight));
    }

    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X, Y; }

    [DllImport("user32.dll")]
    static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("shcore.dll")]
    static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
        int X, int Y, int cx, int cy, uint uFlags);

    // ---------- 鼠标：框选 / 标注共用 ----------

    static bool IsOnToolbar(object? source)
    {
        for (var d = source as DependencyObject; d is not null;
             d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
        {
            if (d is Border { Name: "Toolbar" })
                return true;
        }
        return false;
    }

    Point ClampToSelection(Point p)
    {
        return new Point(
            Math.Clamp(p.X, _selection.Left, _selection.Right),
            Math.Clamp(p.Y, _selection.Top, _selection.Bottom));
    }

    void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (IsOnToolbar(e.OriginalSource))
            return;
        if (_locked)
        {
            if (_editing is not null)
            {
                CommitText();   // 点别处提交正在编辑的文字
                return;
            }
            if (_activeTool == "text")
            {
                StartText(ClampToSelection(e.GetPosition(Root)));
                return;
            }
            if (_activeTool is not null)
            {
                _drawStart = ClampToSelection(e.GetPosition(Root));
                _drawing = true;
                _preview = null;
                CaptureMouse();
                return;
            }
            // 选区已锁定（指针态）：双击选区内 = 完成，其余按下不重新开始框选
            if (e.ClickCount == 2 && _selection.Contains(e.GetPosition(Root)))
                Complete(false);
            return;
        }
        _start = e.GetPosition(Root);
        _selecting = true;
        CaptureMouse();
    }

    void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (_drawing)
        {
            UpdatePreview(ClampToSelection(e.GetPosition(Root)));
            return;
        }
        if (!_selecting)
            return;
        UpdateSelection(Normalize(_start, e.GetPosition(Root)));
    }

    void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_drawing)
        {
            _drawing = false;
            ReleaseMouseCapture();
            FinalizeDraw(ClampToSelection(e.GetPosition(Root)));
            return;
        }
        if (!_selecting)
            return;
        _selecting = false;
        ReleaseMouseCapture();

        var rect = Normalize(_start, e.GetPosition(Root));
        if (rect.Width < 4 || rect.Height < 4)
        {
            _session.CloseAll();
            return;
        }
        _selection = rect;
        _locked = true;
        Cursor = Cursors.Arrow;
        ShowToolbar(rect);
    }

    void ShowToolbar(Rect rect)
    {
        Toolbar.Visibility = Visibility.Visible;
        Toolbar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double tw = Toolbar.DesiredSize.Width;
        double th = Toolbar.DesiredSize.Height;
        double x = rect.Right - tw;
        double y = rect.Bottom + 8;
        if (y + th > Root.ActualHeight - 4)
            y = rect.Bottom - th - 8;   // 底部放不下就收进选区内
        x = Math.Clamp(x, 4, Math.Max(4, Root.ActualWidth - tw - 4));
        y = Math.Clamp(y, 4, Math.Max(4, Root.ActualHeight - th - 4));
        Toolbar.Margin = new Thickness(x, y, 0, 0);
    }

    void OnDoneClick(object sender, RoutedEventArgs e) => Complete(false);

    void OnPinClick(object sender, RoutedEventArgs e) => Complete(true);

    void OnCancelClick(object sender, RoutedEventArgs e) => _session.CloseAll();

    void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (_editing is not null)
                CancelText();          // 编辑文字时 Esc = 放弃文字
            else
                _session.CloseAll();   // 否则 = 取消整个截图
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && _locked && _editing is null)
        {
            Complete(false);
            e.Handled = true;
        }
        else if (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            Undo();
            e.Handled = true;
        }
    }

    // ---------- 标注 ----------

    void OnToolTextClick(object sender, RoutedEventArgs e) => ToggleTool("text");

    void OnToolRectClick(object sender, RoutedEventArgs e) => ToggleTool("rect");

    void OnToolArrowClick(object sender, RoutedEventArgs e) => ToggleTool("arrow");

    void ToggleTool(string tool)
    {
        CommitText();
        _activeTool = _activeTool == tool ? null : tool;
        var normal = (Style)FindResource("ToolBtn");
        var active = (Style)FindResource("ToolBtnActive");
        BtnText.Style = _activeTool == "text" ? active : normal;
        BtnRect.Style = _activeTool == "rect" ? active : normal;
        BtnArrow.Style = _activeTool == "arrow" ? active : normal;
        Cursor = _activeTool is null ? Cursors.Arrow
            : _activeTool == "text" ? Cursors.IBeam
            : Cursors.Cross;
        Keyboard.Focus(this);
    }

    void OnUndoClick(object sender, RoutedEventArgs e)
    {
        Undo();
        Keyboard.Focus(this);
    }

    void Undo()
    {
        if (_editing is not null)
        {
            CancelText();
            return;
        }
        if (_annotations.Count == 0)
            return;
        _annotations.RemoveAt(_annotations.Count - 1);
        AnnotLayer.Children.RemoveAt(AnnotLayer.Children.Count - 1);
        UpdateUndoState();
    }

    void UpdateUndoState() => BtnUndo.IsEnabled = _annotations.Count > 0;

    void UpdatePreview(Point current)
    {
        var ann = new Ann(_activeTool!, _drawStart, current, null);
        if (_preview is null)
        {
            _preview = CreateVisual(ann, 0, 0);
            _preview.Opacity = 0.5;
            AnnotLayer.Children.Add(_preview);
        }
        else
        {
            int idx = AnnotLayer.Children.Count - 1;
            AnnotLayer.Children.RemoveAt(idx);
            _preview = CreateVisual(ann, 0, 0);
            _preview.Opacity = 0.5;
            AnnotLayer.Children.Add(_preview);
        }
    }

    void FinalizeDraw(Point end)
    {
        // 丢掉预览，按定稿重画
        if (_preview is not null)
        {
            AnnotLayer.Children.Remove(_preview);
            _preview = null;
        }
        double dx = Math.Abs(end.X - _drawStart.X);
        double dy = Math.Abs(end.Y - _drawStart.Y);
        if (_activeTool == "rect" && (dx < 4 || dy < 4))
            return;
        if (_activeTool == "arrow" && Math.Sqrt(dx * dx + dy * dy) < 5)
            return;

        var ann = new Ann(_activeTool!, _drawStart, end, null);
        _annotations.Add(ann);
        AnnotLayer.Children.Add(CreateVisual(ann, 0, 0));
        UpdateUndoState();
    }

    void StartText(Point pos)
    {
        CommitText();
        var tb = new TextBox
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = AnnBrush,
            CaretBrush = AnnBrush,
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            MinWidth = 60,
            MaxWidth = Math.Max(60, _selection.Right - pos.X),
            Effect = new DropShadowEffect
            {
                Color = Colors.Black, BlurRadius = 3, ShadowDepth = 0, Opacity = 0.9
            },
            Margin = new Thickness(pos.X, pos.Y, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top
        };
        tb.KeyDown += OnTextKeyDown;
        tb.LostFocus += (_, _) => CommitText();
        Root.Children.Add(tb);
        _editing = tb;
        _editingPos = pos;
        tb.Focus();
    }

    void OnTextKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitText();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            CancelText();
            e.Handled = true;
        }
    }

    void CommitText()
    {
        if (_editing is null)
            return;
        var tb = _editing;
        _editing = null;
        Root.Children.Remove(tb);
        var text = tb.Text.Trim();
        if (text.Length > 0)
        {
            var ann = new Ann("text", _editingPos, default, text);
            _annotations.Add(ann);
            AnnotLayer.Children.Add(CreateVisual(ann, 0, 0));
            UpdateUndoState();
        }
        Keyboard.Focus(this);
    }

    void CancelText()
    {
        if (_editing is null)
            return;
        var tb = _editing;
        _editing = null;
        Root.Children.Remove(tb);
        Keyboard.Focus(this);
    }

    static FrameworkElement CreateVisual(Ann ann, double offX, double offY)
    {
        switch (ann.Kind)
        {
            case "rect":
            {
                double x = Math.Min(ann.A.X, ann.B.X) + offX;
                double y = Math.Min(ann.A.Y, ann.B.Y) + offY;
                var r = new WpfShapes.Rectangle
                {
                    Stroke = AnnBrush,
                    StrokeThickness = AnnStroke,
                    RadiusX = 2,
                    RadiusY = 2,
                    Width = Math.Abs(ann.A.X - ann.B.X),
                    Height = Math.Abs(ann.A.Y - ann.B.Y)
                };
                Canvas.SetLeft(r, x);
                Canvas.SetTop(r, y);
                return r;
            }
            case "arrow":
                return new WpfShapes.Path
                {
                    Stroke = AnnBrush,
                    StrokeThickness = AnnStroke,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    Data = BuildArrow(
                        new Point(ann.A.X + offX, ann.A.Y + offY),
                        new Point(ann.B.X + offX, ann.B.Y + offY))
                };
            default: // text
            {
                var t = new TextBlock
                {
                    Text = ann.Text,
                    Foreground = AnnBrush,
                    FontSize = 16,
                    FontWeight = FontWeights.SemiBold,
                    Effect = new DropShadowEffect
                    {
                        Color = Colors.Black, BlurRadius = 3, ShadowDepth = 0, Opacity = 0.9
                    }
                };
                Canvas.SetLeft(t, ann.A.X + offX);
                Canvas.SetTop(t, ann.A.Y + offY);
                return t;
            }
        }
    }

    static Geometry BuildArrow(Point a, Point b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        double len = Math.Sqrt(dx * dx + dy * dy);
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(a, false, false);
            ctx.LineTo(b, true, false);
            if (len >= 5)
            {
                // 头部两条短线：与主线夹 150°，长 12 逻辑像素
                double theta = Math.Atan2(dy, dx);
                const double headLen = 12;
                const double spread = Math.PI * 5 / 6;   // 150°
                var h1 = new Point(
                    b.X + headLen * Math.Cos(theta + spread),
                    b.Y + headLen * Math.Sin(theta + spread));
                var h2 = new Point(
                    b.X + headLen * Math.Cos(theta - spread),
                    b.Y + headLen * Math.Sin(theta - spread));
                ctx.BeginFigure(b, false, false);
                ctx.LineTo(h1, true, false);
                ctx.BeginFigure(b, false, false);
                ctx.LineTo(h2, true, false);
            }
        }
        g.Freeze();
        return g;
    }

    // ---------- 框选基础 ----------

    static Rect Normalize(Point a, Point b)
    {
        double x = Math.Min(a.X, b.X);
        double y = Math.Min(a.Y, b.Y);
        return new Rect(x, y, Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
    }

    void UpdateSelection(Rect rect)
    {
        var full = new RectangleGeometry(new Rect(0, 0, Root.ActualWidth, Root.ActualHeight));
        Dim.Data = new CombinedGeometry(GeometryCombineMode.Exclude, full, new RectangleGeometry(rect));

        SelectionBox.Margin = new Thickness(rect.X, rect.Y, 0, 0);
        SelectionBox.Width = rect.Width;
        SelectionBox.Height = rect.Height;
        SelectionBox.Visibility = Visibility.Visible;

        double sx = _monitor.Width / Root.ActualWidth;
        double sy = _monitor.Height / Root.ActualHeight;
        SizeText.Text = $"{(int)Math.Round(rect.Width * sx)} × {(int)Math.Round(rect.Height * sy)}";
        SizeTag.Margin = new Thickness(rect.X, Math.Max(2, rect.Y - 26), 0, 0);
        SizeTag.Visibility = Visibility.Visible;
    }

    Drawing.Rectangle ToPhysical(Rect rect)
    {
        double sx = _monitor.Width / Root.ActualWidth;
        double sy = _monitor.Height / Root.ActualHeight;
        var px = new Drawing.Rectangle(
            _monitor.Left - _session.VirtualBounds.Left + (int)Math.Round(rect.X * sx),
            _monitor.Top - _session.VirtualBounds.Top + (int)Math.Round(rect.Y * sy),
            (int)Math.Round(rect.Width * sx),
            (int)Math.Round(rect.Height * sy));
        px.Intersect(new Drawing.Rectangle(0, 0, _session.Bitmap.Width, _session.Bitmap.Height));
        return px;
    }

    // 把选区图像和标注烘焙成一张物理像素的 BitmapSource
    BitmapSource ComposeOutput(Rect rect, Drawing.Rectangle px)
    {
        var crop = new CroppedBitmap(_session.Image, new Int32Rect(px.X, px.Y, px.Width, px.Height));
        crop.Freeze();
        if (_annotations.Count == 0)
            return crop;

        var grid = new Grid { Width = rect.Width, Height = rect.Height };
        grid.Children.Add(new Image
        {
            Source = crop,
            Stretch = Stretch.Fill,
            Width = rect.Width,
            Height = rect.Height
        });
        var layer = new Canvas
        {
            Width = rect.Width,
            Height = rect.Height,
            ClipToBounds = true
        };
        foreach (var ann in _annotations)
            layer.Children.Add(CreateVisual(ann, -rect.X, -rect.Y));
        grid.Children.Add(layer);

        // RenderTargetBitmap 要求视觉树完成布局
        grid.Measure(new Size(rect.Width, rect.Height));
        grid.Arrange(new Rect(0, 0, rect.Width, rect.Height));
        grid.UpdateLayout();

        var src = PresentationSource.FromVisual(this);
        var m = src?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;
        int pixW = Math.Max(1, (int)Math.Ceiling(rect.Width * m.M11));
        int pixH = Math.Max(1, (int)Math.Ceiling(rect.Height * m.M22));
        var rtb = new RenderTargetBitmap(pixW, pixH, 96 * m.M11, 96 * m.M22, PixelFormats.Pbgra32);
        rtb.Render(grid);
        rtb.Freeze();
        return rtb;
    }

    void Complete(bool pin)
    {
        var rect = _selection;
        var px = ToPhysical(rect);
        if (px.Width <= 0 || px.Height <= 0)
        {
            _session.CloseAll();
            return;
        }

        var output = ComposeOutput(rect, px);

        var cfg = ConfigService.Current;
        if (cfg.SaveScreenshots)
        {
            try
            {
                Directory.CreateDirectory(cfg.ScreenshotDir);
                var path = Path.Combine(cfg.ScreenshotDir,
                    $"jelly-{DateTime.Now:yyyyMMdd-HHmmss-fff}.png");
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(output));
                using var fs = File.Create(path);
                encoder.Save(fs);
            }
            catch { }
        }

        // 覆盖窗物理矩形就是 _monitor 本身；贴图落点用物理坐标
        // （SetWindowPos 后 WPF 的 Left/Width 属性已不可信）
        var flashRect = _monitor;
        int pinX = _session.VirtualBounds.Left + px.X;
        int pinY = _session.VirtualBounds.Top + px.Y;
        int pinW = output.PixelWidth, pinH = output.PixelHeight;
        _session.CloseAll();
        Flash(flashRect);

        try
        {
            System.Windows.Clipboard.SetImage(output);
            var app = (App)Application.Current;
            if (app.Ball is not null)
                BubbleWindow.ShowNear(app.Ball, "截图已复制到剪贴板");
        }
        catch { }

        if (pin)
            ((App)Application.Current).AddPin(output, pinX, pinY, pinW, pinH);
    }

    static void Flash(Drawing.Rectangle phys)
    {
        var flash = new Window
        {
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.White,
            Topmost = true,
            ShowInTaskbar = false,
            Opacity = 0.6
        };
        flash.SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(flash).Handle;
            SetWindowPos(hwnd, HWND_TOPMOST, phys.Left, phys.Top, phys.Width, phys.Height,
                SWP_NOACTIVATE | SWP_SHOWWINDOW);
        };
        flash.Show();
        var anim = new DoubleAnimation(0, TimeSpan.FromMilliseconds(220));
        anim.Completed += (_, _) => flash.Close();
        flash.BeginAnimation(OpacityProperty, anim);
    }

    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(IntPtr hObject);
}
