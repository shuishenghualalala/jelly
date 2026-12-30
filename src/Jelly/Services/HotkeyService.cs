using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Jelly.Services;

public sealed class HotkeyService : IDisposable
{
    const int WM_HOTKEY = 0x0312;
    const uint MOD_ALT = 0x0001;
    const uint MOD_CTRL = 0x0002;
    const uint MOD_SHIFT = 0x0004;
    const uint MOD_NOREPEAT = 0x4000;
    const uint VK_J = 0x4A;
    const uint VK_A = 0x41;
    const int ID_SIDEBAR = 1;
    const int ID_SCREENSHOT = 2;

    static readonly (uint Mod, string Text)[] Fallbacks =
    [
        (MOD_ALT, "Alt"),
        (MOD_ALT | MOD_SHIFT, "Alt+Shift"),
        (MOD_CTRL | MOD_ALT, "Ctrl+Alt"),
        (MOD_CTRL | MOD_ALT | MOD_SHIFT, "Ctrl+Alt+Shift"),
    ];

    readonly HwndSource _source;
    readonly List<int> _registered = new();

    public event Action? ToggleSidebarRequested;
    public event Action? ScreenshotRequested;

    public string SidebarHotkeyText { get; }
    public string ScreenshotHotkeyText { get; }
    public bool ConflictDetected { get; }

    public HotkeyService()
    {
        var parameters = new HwndSourceParameters("JellyHotkeySink")
        {
            ParentWindow = new IntPtr(-3)
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
        SidebarHotkeyText = RegisterWithFallback(ID_SIDEBAR, VK_J, "J", out bool c1);
        ScreenshotHotkeyText = RegisterWithFallback(ID_SCREENSHOT, VK_A, "A", out bool c2);
        ConflictDetected = c1 || c2;
    }

    string RegisterWithFallback(int id, uint vk, string keyName, out bool conflict)
    {
        for (int i = 0; i < Fallbacks.Length; i++)
        {
            if (RegisterHotKey(_source.Handle, id, Fallbacks[i].Mod | MOD_NOREPEAT, vk))
            {
                _registered.Add(id);
                conflict = i > 0;
                return $"{Fallbacks[i].Text}+{keyName}";
            }
        }
        conflict = true;
        return "未注册";
    }

    IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY)
        {
            switch (wParam.ToInt32())
            {
                case ID_SIDEBAR:
                    ToggleSidebarRequested?.Invoke();
                    handled = true;
                    break;
                case ID_SCREENSHOT:
                    ScreenshotRequested?.Invoke();
                    handled = true;
                    break;
            }
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        foreach (var id in _registered)
            UnregisterHotKey(_source.Handle, id);
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
