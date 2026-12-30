using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Jelly.Services;
using WinForms = System.Windows.Forms;

namespace Jelly.Views;

public partial class SidebarWindow : Window
{
    public static readonly DependencyProperty LeftProxyProperty = DependencyProperty.Register(
        nameof(LeftProxy), typeof(double), typeof(SidebarWindow),
        new PropertyMetadata(0d, (d, e) => ((SidebarWindow)d).Left = (double)e.NewValue));

    public double LeftProxy
    {
        get => (double)GetValue(LeftProxyProperty);
        set => SetValue(LeftProxyProperty, value);
    }

    bool _hiding;
    bool _suppressDeactivate;

    public SidebarWindow()
    {
        InitializeComponent();
        Deactivated += (_, _) =>
        {
            if (!_suppressDeactivate)
                BeginHide();
        };
        AppLauncherService.ScanCompleted += OnAppScanCompleted;
        Closed += (_, _) => AppLauncherService.ScanCompleted -= OnAppScanCompleted;
    }

    void OnAppScanCompleted()
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (IsVisible && !_hiding)
                RefreshResults();
        });
    }

    public void ToggleNear(FloatBallWindow ball)
    {
        if (IsVisible && !_hiding)
        {
            BeginHide();
            return;
        }

        _hiding = false;
        AppLauncherService.EnsureScanned();
        var dpi = VisualTreeHelper.GetDpi(ball);
        var center = new System.Drawing.Point(
            (int)((ball.Left + ball.Width / 2) * dpi.DpiScaleX),
            (int)((ball.Top + ball.Height / 2) * dpi.DpiScaleY));
        var area = WinForms.Screen.FromPoint(center).WorkingArea;
        double areaL = area.Left / dpi.DpiScaleX;
        double areaR = area.Right / dpi.DpiScaleX;
        double areaT = area.Top / dpi.DpiScaleY;
        double areaB = area.Bottom / dpi.DpiScaleY;

        bool fromRight = ball.Left + ball.Width + 12 + Width > areaR;
        double targetX = fromRight ? ball.Left - Width - 12 : ball.Left + ball.Width + 12;
        if (targetX < areaL)
            targetX = areaL;
        double targetY = Math.Clamp(ball.Top + ball.Height / 2 - Height / 2, areaT + 8, areaB - Height - 8);

        Left = fromRight ? targetX + 28 : targetX - 28;
        Top = targetY;
        Opacity = 0;

        Show();
        Activate();
        SearchBox.Text = "";
        RefreshResults();
        Keyboard.Focus(SearchBox);

        BeginAnimation(LeftProxyProperty, new DoubleAnimation(targetX, TimeSpan.FromMilliseconds(160))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
        BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(120)));
    }

    public void HideImmediate()
    {
        // 截图前用：无动画立即隐藏，清掉进行中的动画与 _hiding 状态，
        // 避免随后 ToggleNear 被遗留状态干扰
        _hiding = false;
        BeginAnimation(OpacityProperty, null);
        BeginAnimation(LeftProxyProperty, null);
        Opacity = 1;
        Hide();
    }

    void BeginHide()
    {
        if (!IsVisible || _hiding)
            return;
        _hiding = true;
        var anim = new DoubleAnimation(0, TimeSpan.FromMilliseconds(140));
        anim.Completed += (_, _) =>
        {
            Hide();
            _hiding = false;
            BeginAnimation(OpacityProperty, null);
            Opacity = 1;
        };
        BeginAnimation(OpacityProperty, anim);
    }

    void RefreshResults()
    {
        var query = SearchBox.Text.Trim();
        bool searching = query.Length > 0;

        IReadOnlyList<AppEntry> matches;
        if (searching)
        {
            matches = AppLauncherService.Search(query);
            SectionTitle.Text = "搜索结果";
            AddPinBtn.Visibility = Visibility.Collapsed;
            EmptyHint.Text = "没有匹配的应用";
        }
        else
        {
            matches = LoadPinned();
            SectionTitle.Text = "固定应用";
            AddPinBtn.Visibility = Visibility.Visible;
            EmptyHint.Text = "输入以搜索应用，或点右上角「＋ 添加」";
        }

        Results.ItemsSource = matches;
        if (matches.Count > 0)
            Results.SelectedIndex = 0;
        EmptyHint.Visibility = matches.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    static List<AppEntry> LoadPinned()
    {
        var cfg = ConfigService.Current;
        var entries = AppLauncherService.ResolvePinned(cfg.PinnedApps, out var alive);
        if (alive.Count != cfg.PinnedApps.Count)
        {
            cfg.PinnedApps = alive;
            ConfigService.Save();
        }
        return entries;
    }

    void OnAddPinClick(object sender, RoutedEventArgs e)
    {
        _suppressDeactivate = true;
        try
        {
            using var dialog = new WinForms.OpenFileDialog
            {
                Filter = "应用|*.exe;*.lnk",
                Title = "选择要固定的应用"
            };
            if (dialog.ShowDialog() == WinForms.DialogResult.OK)
            {
                var cfg = ConfigService.Current;
                if (!cfg.PinnedApps.Any(p => string.Equals(p, dialog.FileName, StringComparison.OrdinalIgnoreCase)))
                {
                    cfg.PinnedApps.Add(dialog.FileName);
                    ConfigService.Save();
                }
                RefreshResults();
            }
        }
        finally
        {
            _suppressDeactivate = false;
        }
        Activate();
    }

    void OnItemContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not ListBoxItem item || item.DataContext is not AppEntry entry)
            return;
        bool pinned = ConfigService.Current.PinnedApps.Any(
            p => AppLauncherService.PinnedMatches(p, entry));
        var menu = new ContextMenu();
        var toggle = new MenuItem { Header = pinned ? "取消固定" : "固定" };
        toggle.Click += (_, _) => TogglePin(entry, pinned);
        menu.Items.Add(toggle);
        item.ContextMenu = menu;
    }

    void TogglePin(AppEntry entry, bool pinned)
    {
        var cfg = ConfigService.Current;
        if (pinned)
            cfg.PinnedApps.RemoveAll(p => AppLauncherService.PinnedMatches(p, entry));
        else if (!cfg.PinnedApps.Any(p => AppLauncherService.PinnedMatches(p, entry)))
            cfg.PinnedApps.Add(AppLauncherService.FormatPinnedToken(entry));
        ConfigService.Save();
        RefreshResults();
    }

    void OnSearchTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        SearchHint.Visibility = string.IsNullOrEmpty(SearchBox.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;
        RefreshResults();
    }

    void OnSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            LaunchSelected();
            e.Handled = true;
        }
        else if (e.Key == Key.Down && Results.Items.Count > 0)
        {
            Results.SelectedIndex = Math.Min(Results.SelectedIndex + 1, Results.Items.Count - 1);
            Results.Focus();
            e.Handled = true;
        }
    }

    void OnResultKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            LaunchSelected();
            e.Handled = true;
        }
    }

    void OnResultDoubleClick(object sender, MouseButtonEventArgs e) => LaunchSelected();

    void LaunchSelected()
    {
        var entry = Results.SelectedItem as AppEntry;
        if (entry is null && Results.Items.Count > 0)
            entry = Results.Items[0] as AppEntry;
        if (entry is null)
            return;
        AppLauncherService.Launch(entry);
        BeginHide();
    }

    void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            BeginHide();
            e.Handled = true;
        }
    }

    void OnScreenshotClick(object sender, RoutedEventArgs e)
    {
        BeginHide();
        ((App)Application.Current).StartScreenshot();
    }

    void OnInboxClick(object sender, RoutedEventArgs e)
    {
        BeginHide();
        ((App)Application.Current).OpenInbox();
    }

    void OnTagsClick(object sender, RoutedEventArgs e)
    {
        BeginHide();
        ((App)Application.Current).OpenTags();
    }

    void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        BeginHide();
        ((App)Application.Current).OpenSettings();
    }
}
