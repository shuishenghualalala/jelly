using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using Jelly.Services;
using Jelly.Views;

namespace Jelly;

public partial class App : Application
{
    Mutex? _mutex;
    HotkeyService? _hotkeys;
    TrayIconService? _tray;
    TagIpcService? _ipc;
    SidebarWindow? _sidebar;
    readonly List<PinWindow> _pins = new();
    readonly List<PinWindow> _hiddenPins = new();
    bool _capturing;

    public FloatBallWindow? Ball { get; private set; }
    public HotkeyService? Hotkeys => _hotkeys;

    protected override void OnStartup(StartupEventArgs e)
    {
        if (HandleCliArgs(e))
            return;

        _mutex = new Mutex(true, @"Local\Jelly.SingleInstance", out bool created);
        if (!created)
        {
            TagIpcService.TrySend("activate");
            Shutdown();
            return;
        }

        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        ConfigService.Load();

        Task.Run(() =>
        {
            try { TagService.EnsureInitialized(registerExplorer: true); }
            catch { }
        });

        Ball = new FloatBallWindow();
        Ball.Show();

        try
        {
            _hotkeys = new HotkeyService();
            _hotkeys.ToggleSidebarRequested += ToggleSidebar;
            _hotkeys.ScreenshotRequested += StartScreenshot;
        }
        catch { }

        try
        {
            _tray = new TrayIconService();
            _tray.ShowPanelRequested += ToggleSidebar;
            _tray.ScreenshotRequested += StartScreenshot;
            _tray.TagsRequested += OpenTags;
            _tray.OpenTagsSidebarRequested += () => TagService.OpenSidebarInExplorer();
            _tray.SettingsRequested += OpenSettings;
            _tray.ExitRequested += ExitApp;
        }
        catch { }

        try
        {
            _ipc = new TagIpcService();
            _ipc.MessageReceived += OnIpcMessage;
            _ipc.StartServer();
        }
        catch { }

        ScreenshotService.SessionClosed += RestoreAfterCapture;

        if (_hotkeys is { ConflictDetected: true } hk)
        {
            var notice = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1.5)
            };
            notice.Tick += (_, _) =>
            {
                notice.Stop();
                if (Ball is not null)
                    BubbleWindow.ShowNear(Ball,
                        $"热键被占用，已改用 {hk.SidebarHotkeyText} 侧边栏 / {hk.ScreenshotHotkeyText} 截图");
            };
            notice.Start();
        }
    }

    bool HandleCliArgs(StartupEventArgs e)
    {
        var args = e.Args;
        if (args.Length == 0)
            return false;

        string cmd = args[0].ToLowerInvariant();
        if (cmd == "--toggle-tag" && args.Length >= 3)
        {
            var (added, tagName, _, displayName) = TagService.ToggleTagOnPath(args[1], args[2]);
            if (!string.IsNullOrEmpty(tagName))
            {
                string verb = added ? "已添加" : "已移除";
                TagIpcService.TrySend($"toast:● {tagName} {verb}「{displayName}」");
            }
            Shutdown();
            return true;
        }

        if (cmd == "--clear-tags" && args.Length >= 2)
        {
            int count = TagService.ClearTagsOnPath(args[1]);
            string name = TagService.GetDisplayName(args[1]);
            TagIpcService.TrySend(count > 0 ? $"toast:已清除「{name}」的 {count} 个标签" : $"toast:「{name}」没有标签");
            Shutdown();
            return true;
        }

        if (cmd == "--tag-popup")
        {
            var paths = args.Skip(1).ToArray();
            if (paths.Length == 0)
            {
                TagIpcService.TrySend("open-tags");
                Shutdown();
                return true;
            }
            base.OnStartup(e);
            ShutdownMode = ShutdownMode.OnLastWindowClose;
            var popup = new TagPopupWindow(paths, closeOnDeactivate: true);
            popup.Show();
            return true;
        }

        if (cmd == "--open-tags")
        {
            if (TagIpcService.TrySend("open-tags"))
            {
                Shutdown();
                return true;
            }
            return false;
        }

        if (cmd == "--cleanup-tags")
        {
            try { TagService.CleanupAllRegistrationsAndIcons(); }
            catch { }
            Shutdown();
            return true;
        }

        if (cmd == "--sync-tags")
        {
            try { TagService.SyncAll(); }
            catch { }
            Shutdown();
            return true;
        }

        return false;
    }

    void OnIpcMessage(string msg)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (msg == "open-tags")
            {
                OpenTags();
            }
            else if (msg == "tags-changed")
            {
                foreach (Window w in Windows)
                {
                    if (w is TagsWindow tw)
                        tw.Reload();
                }
            }
            else if (msg.StartsWith("toast:", StringComparison.Ordinal))
            {
                string text = msg["toast:".Length..];
                if (Ball is not null && !string.IsNullOrEmpty(text))
                    BubbleWindow.ShowNear(Ball, text);
                foreach (Window w in Windows)
                {
                    if (w is TagsWindow tw)
                        tw.Reload();
                }
            }
            else if (msg == "activate")
            {
                ToggleSidebar();
            }
        });
    }

    public void ToggleSidebar()
    {
        if (Ball is null)
            return;
        _sidebar ??= new SidebarWindow();
        _sidebar.ToggleNear(Ball);
    }

    public async void StartScreenshot()
    {
        if (_capturing)   // 会话期间热键/托盘再触发直接忽略
            return;
        _capturing = true;

        // 先立即隐藏全部自有窗口，防止被 CopyFromScreen 拍进截图
        _sidebar?.HideImmediate();
        Ball?.CloseMenu();
        foreach (var bubble in Windows.OfType<BubbleWindow>().ToArray())
            bubble.Close();
        _hiddenPins.Clear();
        foreach (var pin in _pins)
        {
            if (pin.IsVisible)
            {
                _hiddenPins.Add(pin);
                pin.Hide();
            }
        }
        if (Ball?.IsVisible == true)
            Ball.Hide();

        // 等待 DWM 合成下一帧（通常 8~16ms），替代固定的 150ms 延迟，双击截图响应快很多
        await Task.Run(() =>
        {
            try
            {
                DwmFlush();
                DwmFlush();
            }
            catch
            {
                Thread.Sleep(40);
            }
        });

        if (!ScreenshotService.CaptureInteractive())
            RestoreAfterCapture();   // 没开成会话（取屏失败等），立即恢复
    }

    void RestoreAfterCapture()
    {
        _capturing = false;
        try { Ball?.Show(); }
        catch { }
        foreach (var pin in _hiddenPins)
        {
            try { pin.Show(); }
            catch { }
        }
        _hiddenPins.Clear();
    }

    public void AddPin(BitmapSource image, int physLeft, int physTop, int physWidth, int physHeight)
    {
        var pin = new PinWindow(image, physLeft, physTop, physWidth, physHeight);
        _pins.Add(pin);
        pin.Closed += (_, _) => _pins.Remove(pin);
        pin.Show();
    }

    public void OpenInbox()
    {
        try { System.Diagnostics.Process.Start("explorer.exe", ConfigService.Current.InboxPath); }
        catch { }
    }

    public void OpenTags()
    {
        foreach (Window w in Windows)
        {
            if (w is TagsWindow existing)
            {
                if (existing.WindowState == WindowState.Minimized)
                    existing.WindowState = WindowState.Normal;
                existing.Activate();
                return;
            }
        }
        new TagsWindow().Show();
    }

    public void OpenSettings()
    {
        foreach (Window w in Windows)
        {
            if (w is SettingsWindow existing)
            {
                existing.Activate();
                return;
            }
        }
        new SettingsWindow().Show();
    }

    public void ExitApp() => Shutdown();

    protected override void OnExit(ExitEventArgs e)
    {
        foreach (var pin in _pins.ToArray())
        {
            try { pin.Close(); }
            catch { }
        }
        _ipc?.Dispose();
        _hotkeys?.Dispose();
        _tray?.Dispose();
        try { _mutex?.ReleaseMutex(); }
        catch { }
        _mutex?.Dispose();
        base.OnExit(e);
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmFlush();
}
