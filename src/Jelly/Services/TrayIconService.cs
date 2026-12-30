using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Jelly.Views;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace Jelly.Services;

public sealed class TrayIconService : IDisposable
{
    readonly WinForms.NotifyIcon _notifyIcon;

    public event Action? ShowPanelRequested;
    public event Action? ScreenshotRequested;
    public event Action? TagsRequested;
    public event Action? OpenTagsSidebarRequested;
    public event Action? SettingsRequested;
    public event Action? ExitRequested;

    public TrayIconService()
    {
        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("打开面板 (Alt+J)", null, (_, _) => ShowPanelRequested?.Invoke());
        menu.Items.Add("截图 (Alt+A)", null, (_, _) => ScreenshotRequested?.Invoke());
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("文件标签管理", null, (_, _) => TagsRequested?.Invoke());
        menu.Items.Add("打开左侧栏「标签」", null, (_, _) => OpenTagsSidebarRequested?.Invoke());
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("设置", null, (_, _) => SettingsRequested?.Invoke());
        menu.Items.Add("退出", null, (_, _) => ExitRequested?.Invoke());

        _notifyIcon = new WinForms.NotifyIcon
        {
            Text = "Jelly 果冻助手",
            Icon = RenderIcon(),
            Visible = true,
            ContextMenuStrip = menu
        };
        _notifyIcon.DoubleClick += (_, _) => ShowPanelRequested?.Invoke();
    }

    static Drawing.Icon RenderIcon()
    {
        const int size = 64;
        var face = new JellyFace { Width = size, Height = size };
        face.Measure(new Size(size, size));
        face.Arrange(new Rect(0, 0, size, size));
        face.UpdateLayout();

        var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(face);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        var png = ms.ToArray();

        IntPtr handle = CreateIconFromResourceEx(png, png.Length, true, 0x00030000, size, size, 0);
        if (handle == IntPtr.Zero)
        {
            using var bmp = new Drawing.Bitmap(new MemoryStream(png));
            handle = bmp.GetHicon();
        }
        try
        {
            return (Drawing.Icon)Drawing.Icon.FromHandle(handle).Clone();
        }
        finally
        {
            if (handle != IntPtr.Zero)
                DestroyIcon(handle);
        }
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr CreateIconFromResourceEx(byte[] pbIconBits, int cbIconBits, bool fIcon,
        int dwVersion, int cxDesired, int cyDesired, int uFlags);

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr handle);
}
