using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Jelly.Services;

public static class TagShellHelper
{
    const uint SHGFI_ICON = 0x000000100;
    const uint SHGFI_SMALLICON = 0x000000001;
    const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;
    const uint FILE_ATTRIBUTE_DIRECTORY = 0x00000010;
    const uint FILE_ATTRIBUTE_NORMAL = 0x00000080;

    const int SHCNE_UPDATEDIR = 0x00001000;
    const int SHCNE_ATTRIBUTES = 0x00000800;
    const int SHCNE_ASSOCCHANGED = 0x08000000;
    const uint SHCNF_PATHW = 0x0005;
    const uint SHCNF_IDLIST = 0x0000;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SHGetFileInfo(
        string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern void SHChangeNotify(int wEventId, uint uFlags, string dwItem1, string? dwItem2);

    [DllImport("shell32.dll")]
    static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    class ShellLink { }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
        void Resolve(IntPtr hwnd, uint fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    public static void CreateShortcut(
        string lnkPath,
        string targetPath,
        string? description = null,
        string? iconPath = null,
        string? arguments = null)
    {
        var dir = Path.GetDirectoryName(lnkPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var link = (IShellLinkW)new ShellLink();
        link.SetPath(targetPath);
        if (!string.IsNullOrEmpty(description))
            link.SetDescription(description);
        if (!string.IsNullOrEmpty(arguments))
            link.SetArguments(arguments);
        if (!string.IsNullOrEmpty(iconPath))
            link.SetIconLocation(iconPath, 0);

        try
        {
            string? workDir = Directory.Exists(targetPath) ? targetPath : Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(workDir))
                link.SetWorkingDirectory(workDir);
        }
        catch { }

        ((IPersistFile)link).Save(lnkPath, false);
    }

    public static ImageSource? GetSmallIconImageSource(string path, bool isDirectory)
    {
        try
        {
            var shinfo = new SHFILEINFO();
            uint flags = SHGFI_ICON | SHGFI_SMALLICON;
            uint attrs = isDirectory ? FILE_ATTRIBUTE_DIRECTORY : FILE_ATTRIBUTE_NORMAL;

            string queryPath = path;
            bool exists = isDirectory ? Directory.Exists(path) : File.Exists(path);
            if (!exists)
            {
                flags |= SHGFI_USEFILEATTRIBUTES;
                queryPath = isDirectory ? "folder" : ("file" + Path.GetExtension(path));
            }

            IntPtr result = SHGetFileInfo(queryPath, attrs, ref shinfo, (uint)Marshal.SizeOf<SHFILEINFO>(), flags);
            if (result != IntPtr.Zero && shinfo.hIcon != IntPtr.Zero)
            {
                try
                {
                    var src = Imaging.CreateBitmapSourceFromHIcon(
                        shinfo.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    src.Freeze();
                    return src;
                }
                finally
                {
                    DestroyIcon(shinfo.hIcon);
                }
            }
        }
        catch { }
        return null;
    }

    public static void NotifyFolderUpdated(string folderPath)
    {
        try
        {
            SHChangeNotify(SHCNE_ATTRIBUTES, SHCNF_PATHW, folderPath, null);
            SHChangeNotify(SHCNE_UPDATEDIR, SHCNF_PATHW, folderPath, null);
        }
        catch { }
    }

    public static void NotifyAssocChanged()
    {
        try { SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero); }
        catch { }
    }

    public static void WriteDesktopIni(string folderPath, string? iconPath, int iconIndex, string? localizedName = null)
    {
        if (!Directory.Exists(folderPath))
            return;

        string iniPath = Path.Combine(folderPath, "desktop.ini");
        var lines = new List<string>();
        bool hasShellSection = false;
        bool wroteIcon = false;
        bool wroteName = false;

        if (File.Exists(iniPath))
        {
            try
            {
                File.SetAttributes(iniPath, FileAttributes.Normal);
                bool inShell = false;
                foreach (string rawLine in File.ReadAllLines(iniPath))
                {
                    string trimmed = rawLine.Trim();
                    if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
                    {
                        if (inShell)
                        {
                            if (!wroteIcon && iconPath != null)
                            {
                                lines.Add($"IconResource={iconPath},{iconIndex}");
                                wroteIcon = true;
                            }
                            if (!wroteName && !string.IsNullOrEmpty(localizedName))
                            {
                                lines.Add($"LocalizedResourceName={localizedName}");
                                wroteName = true;
                            }
                        }
                        inShell = trimmed.Equals("[.ShellClassInfo]", StringComparison.OrdinalIgnoreCase);
                        if (inShell)
                            hasShellSection = true;
                        lines.Add(rawLine);
                        continue;
                    }

                    if (inShell)
                    {
                        if (trimmed.StartsWith("IconResource=", StringComparison.OrdinalIgnoreCase) ||
                            trimmed.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase) ||
                            trimmed.StartsWith("IconIndex=", StringComparison.OrdinalIgnoreCase))
                        {
                            if (!wroteIcon && iconPath != null)
                            {
                                lines.Add($"IconResource={iconPath},{iconIndex}");
                                wroteIcon = true;
                            }
                            continue;
                        }
                        if (!string.IsNullOrEmpty(localizedName) &&
                            trimmed.StartsWith("LocalizedResourceName=", StringComparison.OrdinalIgnoreCase))
                        {
                            if (!wroteName)
                            {
                                lines.Add($"LocalizedResourceName={localizedName}");
                                wroteName = true;
                            }
                            continue;
                        }
                    }

                    lines.Add(rawLine);
                }

                if (inShell)
                {
                    if (!wroteIcon && iconPath != null)
                        lines.Add($"IconResource={iconPath},{iconIndex}");
                    if (!wroteName && !string.IsNullOrEmpty(localizedName))
                        lines.Add($"LocalizedResourceName={localizedName}");
                }
            }
            catch
            {
                lines.Clear();
                hasShellSection = false;
            }
        }

        if (!hasShellSection)
        {
            lines.Add("[.ShellClassInfo]");
            if (iconPath != null)
                lines.Add($"IconResource={iconPath},{iconIndex}");
            if (!string.IsNullOrEmpty(localizedName))
                lines.Add($"LocalizedResourceName={localizedName}");
        }

        // UTF-16 LE with BOM is required by Windows Explorer for Unicode LocalizedResourceName
        File.WriteAllText(iniPath, string.Join("\r\n", lines) + "\r\n", Encoding.Unicode);
        File.SetAttributes(iniPath, FileAttributes.Hidden | FileAttributes.System);

        var dirAttr = File.GetAttributes(folderPath);
        if ((dirAttr & FileAttributes.ReadOnly) == 0)
            File.SetAttributes(folderPath, dirAttr | FileAttributes.ReadOnly);

        NotifyFolderUpdated(folderPath);
    }

    public static string? ReadDesktopIniIconResource(string folderPath)
    {
        string iniPath = Path.Combine(folderPath, "desktop.ini");
        if (!File.Exists(iniPath))
            return null;
        try
        {
            bool inShell = false;
            foreach (string line in File.ReadAllLines(iniPath))
            {
                string t = line.Trim();
                if (t.StartsWith('[') && t.EndsWith(']'))
                {
                    inShell = t.Equals("[.ShellClassInfo]", StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                if (inShell && t.StartsWith("IconResource=", StringComparison.OrdinalIgnoreCase))
                    return t["IconResource=".Length..].Trim();
            }
        }
        catch { }
        return null;
    }

    public static void RestoreFolderIcon(
        string folderPath,
        bool hadDesktopIni,
        bool hadReadOnlyAttr,
        string? originalIconResource)
    {
        if (!Directory.Exists(folderPath))
            return;

        string iniPath = Path.Combine(folderPath, "desktop.ini");
        try
        {
            if (!hadDesktopIni)
            {
                if (File.Exists(iniPath))
                {
                    File.SetAttributes(iniPath, FileAttributes.Normal);
                    File.Delete(iniPath);
                }
            }
            else if (File.Exists(iniPath))
            {
                File.SetAttributes(iniPath, FileAttributes.Normal);
                var lines = new List<string>();
                bool inShell = false;
                bool replaced = false;
                foreach (string raw in File.ReadAllLines(iniPath))
                {
                    string t = raw.Trim();
                    if (t.StartsWith('[') && t.EndsWith(']'))
                    {
                        if (inShell && !replaced && !string.IsNullOrEmpty(originalIconResource))
                        {
                            lines.Add("IconResource=" + originalIconResource);
                            replaced = true;
                        }
                        inShell = t.Equals("[.ShellClassInfo]", StringComparison.OrdinalIgnoreCase);
                        lines.Add(raw);
                        continue;
                    }
                    if (inShell && t.StartsWith("IconResource=", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!string.IsNullOrEmpty(originalIconResource) && !replaced)
                        {
                            lines.Add("IconResource=" + originalIconResource);
                            replaced = true;
                        }
                        continue;
                    }
                    lines.Add(raw);
                }
                if (inShell && !replaced && !string.IsNullOrEmpty(originalIconResource))
                    lines.Add("IconResource=" + originalIconResource);

                File.WriteAllText(iniPath, string.Join("\r\n", lines) + "\r\n", Encoding.Unicode);
                File.SetAttributes(iniPath, FileAttributes.Hidden | FileAttributes.System);
            }

            var attr = File.GetAttributes(folderPath);
            if (!hadReadOnlyAttr && (attr & FileAttributes.ReadOnly) != 0)
                File.SetAttributes(folderPath, attr & ~FileAttributes.ReadOnly);

            NotifyFolderUpdated(folderPath);
        }
        catch { }
    }

    public static bool PinFolderToQuickAccess(string folderPath)
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType is null)
                return false;
            dynamic? shell = Activator.CreateInstance(shellType);
            dynamic? folder = shell?.Namespace(folderPath);
            if (folder?.Self != null)
            {
                folder.Self.InvokeVerb("pintohome");
                return true;
            }
        }
        catch { }
        return false;
    }

    public static void OpenItem(string path)
    {
        try
        {
            if (File.Exists(path) || Directory.Exists(path))
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch { }
    }

    public static void RevealInExplorer(string path)
    {
        try
        {
            if (File.Exists(path) || Directory.Exists(path))
                Process.Start("explorer.exe", $"/select,\"{path}\"");
            else
            {
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    Process.Start("explorer.exe", $"\"{dir}\"");
            }
        }
        catch { }
    }

    public static string SanitizeFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "未命名";
        char[] invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(name.Length);
        foreach (char c in name.Trim())
            sb.Append(Array.IndexOf(invalid, c) >= 0 ? '_' : c);
        string res = sb.ToString().Trim('.', ' ');
        return string.IsNullOrEmpty(res) ? "未命名" : res;
    }
}
