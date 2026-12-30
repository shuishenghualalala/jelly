using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Jelly.Services;
using WinForms = System.Windows.Forms;

namespace Jelly.Views;

public partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();
        var cfg = ConfigService.Current;
        InboxBox.Text = cfg.InboxPath;
        SaveShotsBox.IsChecked = cfg.SaveScreenshots;
        ShotDirBox.Text = cfg.ScreenshotDir;
        AutoStartBox.IsChecked = AutostartService.IsEnabled();

        if (cfg.BallSize < 40) SizeSmall.IsChecked = true;
        else if (cfg.BallSize > 50) SizeLarge.IsChecked = true;
        else SizeMedium.IsChecked = true;

        var hk = ((App)Application.Current).Hotkeys;
        HotkeyText.Text = hk is null
            ? "热键不可用（双击球截图）"
            : $"{hk.SidebarHotkeyText} 侧边栏  ·  {hk.ScreenshotHotkeyText} 截图"
              + (hk.ConflictDetected ? " (已降级)" : "");

        string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "Jelly.lnk");
        ShortcutStatusText.Text = File.Exists(desktopLnk)
            ? "桌面已有 Jelly.lnk（点击可刷新图标与路径）"
            : "在桌面生成带 Jelly 图标的启动快捷方式";

        RefreshPinned();
        AppLauncherService.ScanCompleted += OnAppScanCompleted;
        Closed += (_, _) => AppLauncherService.ScanCompleted -= OnAppScanCompleted;

        var tagCfg = TagService.LoadSnapshot().Settings;
        TagSidebarBox.IsChecked = tagCfg.SidebarEnabled;
        TagContextMenuBox.IsChecked = tagCfg.ContextMenuEnabled;
        TagSendToBox.IsChecked = tagCfg.SendToEnabled;
        TagColorFoldersBox.IsChecked = tagCfg.ColorizeFolders;
        if (tagCfg.FolderIconStyle == "solid") FolderStyleSolid.IsChecked = true;
        else FolderStyleBadge.IsChecked = true;
    }

    void OnNavChecked(object sender, RoutedEventArgs e)
    {
        if (PageGeneral is null || PageStorage is null || PageTags is null || PagePinned is null)
            return;
        PageGeneral.Visibility = NavGeneral.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageStorage.Visibility = NavStorage.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageTags.Visibility = NavTags.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PagePinned.Visibility = NavPinned.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnAppScanCompleted() => Dispatcher.BeginInvoke(RefreshPinned);

    void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    void OnCreateDesktopShortcutClick(object sender, RoutedEventArgs e)
    {
        try
        {
            string exe = Environment.ProcessPath ?? "";
            if (string.IsNullOrEmpty(exe)) return;
            string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "Jelly.lnk");
            TagShellHelper.CreateShortcut(desktopLnk, exe, "Jelly 果冻助手", $"{exe}");
            ShortcutStatusText.Text = "已创建到桌面：Jelly.lnk ✓";
            TagShellHelper.NotifyAssocChanged();
        }
        catch
        {
            ShortcutStatusText.Text = "创建桌面快捷方式失败";
        }
    }

    void OnOpenTagsClick(object sender, RoutedEventArgs e) =>
        ((App)Application.Current).OpenTags();

    void OnOpenTagsSidebarClick(object sender, RoutedEventArgs e) =>
        TagService.OpenSidebarInExplorer();

    void RefreshPinned()
    {
        var cfg = ConfigService.Current;
        var entries = AppLauncherService.ResolvePinned(cfg.PinnedApps, out var alive);
        if (alive.Count != cfg.PinnedApps.Count)
        {
            cfg.PinnedApps = alive;
            ConfigService.Save();
        }
        PinnedList.ItemsSource = entries;
        PinnedEmpty.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnRemovePinClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string path })
            return;
        var cfg = ConfigService.Current;
        cfg.PinnedApps.RemoveAll(p =>
            string.Equals(p, path, StringComparison.OrdinalIgnoreCase)
            || p.StartsWith($"uwp:{path}|", StringComparison.OrdinalIgnoreCase)
            || string.Equals(p, $"uwp:{path}", StringComparison.OrdinalIgnoreCase));
        ConfigService.Save();
        RefreshPinned();
    }

    void OnAddPinClick(object sender, RoutedEventArgs e)
    {
        using var dialog = new WinForms.OpenFileDialog
        {
            Filter = "应用|*.exe;*.lnk",
            Title = "选择要固定的应用"
        };
        if (dialog.ShowDialog() != WinForms.DialogResult.OK)
            return;
        var cfg = ConfigService.Current;
        if (!cfg.PinnedApps.Any(p => string.Equals(p, dialog.FileName, StringComparison.OrdinalIgnoreCase)))
        {
            cfg.PinnedApps.Add(dialog.FileName);
            ConfigService.Save();
        }
        RefreshPinned();
    }

    void OnBrowseInbox(object sender, RoutedEventArgs e) => BrowseInto(InboxBox);

    void OnBrowseShotDir(object sender, RoutedEventArgs e) => BrowseInto(ShotDirBox);

    static void BrowseInto(System.Windows.Controls.TextBox box)
    {
        using var dialog = new WinForms.FolderBrowserDialog
        {
            SelectedPath = box.Text,
            ShowNewFolderButton = true
        };
        if (dialog.ShowDialog() == WinForms.DialogResult.OK)
            box.Text = dialog.SelectedPath;
    }

    void OnSaveClick(object sender, RoutedEventArgs e)
    {
        var cfg = ConfigService.Current;
        if (!string.IsNullOrWhiteSpace(InboxBox.Text))
            cfg.InboxPath = InboxBox.Text.Trim();
        cfg.SaveScreenshots = SaveShotsBox.IsChecked == true;
        if (!string.IsNullOrWhiteSpace(ShotDirBox.Text))
            cfg.ScreenshotDir = ShotDirBox.Text.Trim();
        cfg.AutoStart = AutoStartBox.IsChecked == true;
        cfg.BallSize = SizeSmall.IsChecked == true ? 36 : (SizeLarge.IsChecked == true ? 56 : 44);

        ConfigService.Save();
        ConfigService.EnsureDirectories();
        try { AutostartService.SetEnabled(cfg.AutoStart); }
        catch { }
        ((App)Application.Current).Ball?.ApplySize(cfg.BallSize);

        string style = FolderStyleSolid.IsChecked == true ? "solid" : "badge";
        TagService.UpdateSettings(s =>
        {
            s.SidebarEnabled = TagSidebarBox.IsChecked == true;
            s.ContextMenuEnabled = TagContextMenuBox.IsChecked == true;
            s.SendToEnabled = TagSendToBox.IsChecked == true;
            s.ColorizeFolders = TagColorFoldersBox.IsChecked == true;
            s.FolderIconStyle = style;
        });

        Close();
    }

    void OnCancelClick(object sender, RoutedEventArgs e) => Close();
}
