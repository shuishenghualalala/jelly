using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Jelly.Services;

public enum AppKind { Lnk, Uwp, Exe }

public sealed record AppEntry(string Name, string Path, AppKind Kind = AppKind.Lnk, ImageSource? Icon = null);

public static class AppLauncherService
{
    static readonly string[] ScanDirs =
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Windows\Start Menu\Programs"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            @"Microsoft\Windows\Start Menu\Programs"),
        Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
    ];

    static volatile IReadOnlyList<AppEntry> _cache = [];
    static readonly ConcurrentDictionary<string, ImageSource?> IconCache = new(StringComparer.OrdinalIgnoreCase);
    static int _scanStarted;
    static volatile bool _scanDone;

    public static event Action? ScanCompleted;

    public static void EnsureScanned()
    {
        if (Interlocked.CompareExchange(ref _scanStarted, 1, 0) != 0)
            return;
        Task.Run(Scan);
    }

    public static ImageSource? GetIcon(string path, AppKind kind = AppKind.Lnk)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        if (IconCache.TryGetValue(path, out var cached))
            return cached;

        if (kind == AppKind.Uwp)
            return null;

        var icon = TagShellHelper.GetSmallIconImageSource(path, isDirectory: false);
        IconCache[path] = icon;
        return icon;
    }

    static void Scan()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<AppEntry>();

        // UWP 先进索引：同名 DisplayName 去重时 UWP 优先
        int uwpCount = 0;
        foreach (var entry in ScanUwp())
        {
            if (seen.Add(entry.Name))
            {
                result.Add(entry);
                uwpCount++;
            }
        }

        foreach (var dir in ScanDirs)
        {
            IEnumerable<string> files;
            try
            {
                if (!Directory.Exists(dir))
                    continue;
                files = Directory.EnumerateFiles(dir, "*.lnk", SearchOption.AllDirectories);
            }
            catch
            {
                continue;
            }

            foreach (var file in files)
            {
                var name = Path.GetFileNameWithoutExtension(file);
                if (string.IsNullOrWhiteSpace(name) || !seen.Add(name))
                    continue;
                result.Add(new AppEntry(name, file, AppKind.Lnk));
            }
        }

        _cache = result;
        _scanDone = true;
        ScanCompleted?.Invoke();

        if (Environment.GetEnvironmentVariable("JELLY_DEBUG") is not null)
        {
            try
            {
                File.AppendAllText(Path.Combine(Path.GetTempPath(), "jelly-debug.log"),
                    $"{DateTime.Now:HH:mm:ss} launcher index: uwp={uwpCount} lnk={result.Count - uwpCount} total={result.Count}\n");
            }
            catch { }
        }
    }

    static List<AppEntry> ScanUwp()
    {
        var result = new List<AppEntry>();
        try
        {
            var pm = new Windows.Management.Deployment.PackageManager();
            var user = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value ?? "";
            foreach (var pkg in pm.FindPackagesForUser(user))
            {
                try
                {
                    if (pkg.IsFramework || pkg.IsResourcePackage)
                        continue;
                    foreach (var app in pkg.GetAppListEntries())
                    {
                        try
                        {
                            var name = app.DisplayInfo?.DisplayName;
                            var aumid = app.AppUserModelId;
                            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(aumid))
                                continue;
                            var icon = LoadUwpLogo(app);
                            if (icon is not null)
                                IconCache[aumid] = icon;
                            result.Add(new AppEntry(name, aumid, AppKind.Uwp, icon));
                        }
                        catch { }
                    }
                }
                catch { }
            }
        }
        catch
        {
            // WinRT 打包 API 不可用时降级为仅 .lnk
        }
        return result;
    }

    static ImageSource? LoadUwpLogo(Windows.ApplicationModel.Core.AppListEntry app)
    {
        try
        {
            var logoRef = app.DisplayInfo.GetLogo(new Windows.Foundation.Size(32, 32));
            using var stream = logoRef.OpenReadAsync().GetAwaiter().GetResult();
            using var netStream = stream.AsStreamForRead();
            using var ms = new MemoryStream();
            netStream.CopyTo(ms);
            ms.Position = 0;

            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = ms;
            bmp.DecodePixelWidth = 32;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    public static IReadOnlyList<AppEntry> Search(string? query)
    {
        if (!_scanDone)
            EnsureScanned();

        var items = _cache;
        IEnumerable<AppEntry> matches = string.IsNullOrWhiteSpace(query)
            ? items
            : items.Where(i => i.Name.Contains(query, StringComparison.OrdinalIgnoreCase));

        return matches
            .OrderByDescending(i => i.Name.StartsWith(query ?? "", StringComparison.OrdinalIgnoreCase))
            .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            .Take(8)
            .Select(i => i.Icon is not null ? i : i with { Icon = GetIcon(i.Path, i.Kind) })
            .ToList();
    }

    const string UwpTokenPrefix = "uwp:";

    public static string FormatPinnedToken(AppEntry entry) =>
        entry.Kind == AppKind.Uwp ? $"{UwpTokenPrefix}{entry.Path}|{entry.Name}" : entry.Path;

    public static bool PinnedMatches(string token, AppEntry entry)
    {
        if (string.Equals(token, entry.Path, StringComparison.OrdinalIgnoreCase))
            return true;
        if (entry.Kind == AppKind.Uwp && TryParseUwpToken(token, out var aumid, out _))
            return string.Equals(aumid, entry.Path, StringComparison.OrdinalIgnoreCase);
        return false;
    }

    static bool TryParseUwpToken(string token, out string aumid, out string displayName)
    {
        aumid = "";
        displayName = "";
        if (!token.StartsWith(UwpTokenPrefix, StringComparison.OrdinalIgnoreCase))
            return false;
        var rest = token[UwpTokenPrefix.Length..];
        int sep = rest.IndexOf('|');
        if (sep < 0)
        {
            aumid = rest;
            displayName = rest;
            return !string.IsNullOrWhiteSpace(aumid);
        }
        aumid = rest[..sep];
        displayName = rest[(sep + 1)..];
        if (string.IsNullOrWhiteSpace(displayName))
            displayName = aumid;
        return !string.IsNullOrWhiteSpace(aumid);
    }

    public static List<AppEntry> ResolvePinned(IReadOnlyList<string> tokens, out List<string> aliveTokens)
    {
        aliveTokens = new List<string>(tokens.Count);
        var entries = new List<AppEntry>(tokens.Count);

        foreach (var token in tokens)
        {
            if (string.IsNullOrWhiteSpace(token))
                continue;

            if (TryParseUwpToken(token, out var aumid, out var name))
            {
                if (_scanDone)
                {
                    var live = _cache.FirstOrDefault(i =>
                        i.Kind == AppKind.Uwp && string.Equals(i.Path, aumid, StringComparison.OrdinalIgnoreCase));
                    if (live is null)
                        continue; // 已卸载的 UWP 应用自动清理
                    aliveTokens.Add(token);
                    entries.Add(live);
                }
                else
                {
                    EnsureScanned();
                    aliveTokens.Add(token);
                    IconCache.TryGetValue(aumid, out var icon);
                    entries.Add(new AppEntry(name, aumid, AppKind.Uwp, icon));
                }
                continue;
            }

            if (!File.Exists(token))
                continue; // 文件已删，自动从固定列表清理

            aliveTokens.Add(token);
            var kind = token.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? AppKind.Exe : AppKind.Lnk;
            entries.Add(new AppEntry(Path.GetFileNameWithoutExtension(token), token, kind, GetIcon(token, kind)));
        }

        return entries;
    }

    public static void Launch(AppEntry entry)
    {
        try
        {
            if (entry.Kind == AppKind.Uwp)
                Process.Start(new ProcessStartInfo("explorer.exe",
                    $"shell:AppsFolder\\{entry.Path}") { UseShellExecute = true });
            else
                Process.Start(new ProcessStartInfo(entry.Path) { UseShellExecute = true });
        }
        catch { }
    }
}
