using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using Microsoft.Win32;

namespace Jelly.Services;

public static class TagService
{
    public const string SidebarClsid = "{B8D4E6F2-7A1C-4C8B-9E3D-2F6A8B0C4D1E}";
    const string MutexName = @"Local\Jelly.TagsLock";
    const string MenuVerbKey = "JellyTags";

    static readonly string BaseDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Jelly");

    static readonly string DataPath = Path.Combine(BaseDir, "tags.json");
    static readonly string InitStampPath = Path.Combine(BaseDir, ".init_sig");
    static readonly string IconsDir = Path.Combine(BaseDir, "TagIcons");
    static readonly string FolderIconsDir = Path.Combine(IconsDir, "folders");
    public static readonly string TagsRootDir = Path.Combine(BaseDir, "Tags");
    public static readonly string RootIconPath = Path.Combine(IconsDir, "root_tag.ico");

    static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public static event Action? DataChanged;

    public static string GetTagDotIconPath(string tagId) =>
        Path.Combine(IconsDir, $"dot_{SanitizeId(tagId)}.ico");

    public static string GetTagFolderDir(TagDefinition tag)
    {
        int orderPrefix = Math.Max(0, Math.Min(99, tag.Order + 1));
        string safeName = TagShellHelper.SanitizeFileName(tag.Name);
        return Path.Combine(TagsRootDir, $"{orderPrefix:00}_{safeName}_{SanitizeId(tag.Id)}");
    }

    static string SanitizeId(string id)
    {
        var sb = new StringBuilder(id.Length);
        foreach (char c in id)
        {
            if (char.IsLetterOrDigit(c) || c == '_' || c == '-')
                sb.Append(c);
        }
        return sb.Length == 0 ? "tag" : sb.ToString();
    }

    public static TagDatabase LoadSnapshot()
    {
        return WithLock(() => LoadUnsafe());
    }

    public static void EnsureInitialized(bool registerExplorer = true)
    {
        WithLock(() =>
        {
            var db = LoadUnsafe();
            string exe = Environment.ProcessPath ?? "";
            bool hasDataFile = File.Exists(DataPath);
            string sig = ComputeInitSignature(db, exe, registerExplorer);

            if (hasDataFile && CanSkipStartupInit(db, sig, registerExplorer))
                return;

            SaveUnsafe(db);
            EnsureAllIconsUnsafe(db);
            SyncShortcutFoldersUnsafe(db);
            if (registerExplorer)
                ApplyExplorerIntegrationUnsafe(db);

            try { File.WriteAllText(InitStampPath, sig, Encoding.UTF8); }
            catch { }
        });
    }

    static string ComputeInitSignature(TagDatabase db, string exePath, bool registerExplorer)
    {
        string payload = JsonSerializer.Serialize(db) + "|" + exePath + "|" + (registerExplorer ? "1" : "0");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)))[..16];
    }

    static bool CanSkipStartupInit(TagDatabase db, string expectedSig, bool registerExplorer)
    {
        try
        {
            if (!File.Exists(InitStampPath) || !File.Exists(RootIconPath) || !Directory.Exists(TagsRootDir))
                return false;
            if (!string.Equals(File.ReadAllText(InitStampPath, Encoding.UTF8).Trim(), expectedSig, StringComparison.Ordinal))
                return false;
            foreach (var tag in db.Tags)
            {
                if (!File.Exists(GetTagDotIconPath(tag.Id)) || !Directory.Exists(GetTagFolderDir(tag)))
                    return false;
            }
            if (registerExplorer && db.Settings.SidebarEnabled)
            {
                using var k = Registry.CurrentUser.OpenSubKey($@"Software\Classes\CLSID\{SidebarClsid}");
                if (k is null)
                    return false;
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static (bool Added, string TagName, string ColorHex, string DisplayName) ToggleTagOnPath(string tagId, string rawPath)
    {
        string path = NormalizePath(rawPath);
        bool added = false;
        string tagName = "";
        string colorHex = "#0A84FF";
        string displayName = GetDisplayName(path);

        WithLock(() =>
        {
            var db = LoadUnsafe();
            var tag = db.Tags.FirstOrDefault(t => t.Id.Equals(tagId, StringComparison.OrdinalIgnoreCase));
            if (tag is null)
                return;

            tagName = tag.Name;
            colorHex = tag.ColorHex;

            bool isDir = Directory.Exists(path);
            bool isFile = File.Exists(path);
            if (!isDir && !isFile)
                return;

            var item = db.Items.FirstOrDefault(i => i.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
            if (item is null)
            {
                item = new TaggedItem
                {
                    Path = path,
                    IsDirectory = isDir,
                    TagIds = new List<string>()
                };
                db.Items.Add(item);
            }
            else
            {
                item.IsDirectory = isDir;
            }

            if (item.TagIds.Any(id => id.Equals(tag.Id, StringComparison.OrdinalIgnoreCase)))
            {
                item.TagIds.RemoveAll(id => id.Equals(tag.Id, StringComparison.OrdinalIgnoreCase));
                added = false;
            }
            else
            {
                item.TagIds.Add(tag.Id);
                added = true;
            }

            item.UpdatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            ApplyFolderIconUnsafe(db, item);

            if (item.TagIds.Count == 0)
                db.Items.Remove(item);

            SaveUnsafe(db);
            SyncTagFolderUnsafe(db, tag);
        });

        DataChanged?.Invoke();
        return (added, tagName, colorHex, displayName);
    }

    public static bool SetTagsOnPath(string rawPath, IEnumerable<string> tagIds)
    {
        string path = NormalizePath(rawPath);
        var desired = tagIds.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        bool changed = false;

        WithLock(() =>
        {
            var db = LoadUnsafe();
            bool isDir = Directory.Exists(path);
            bool isFile = File.Exists(path);
            if (!isDir && !isFile)
                return;

            var validIds = db.Tags
                .Where(t => desired.Any(d => d.Equals(t.Id, StringComparison.OrdinalIgnoreCase)))
                .Select(t => t.Id)
                .ToList();

            var item = db.Items.FirstOrDefault(i => i.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
            if (item is null)
            {
                if (validIds.Count == 0)
                    return;
                item = new TaggedItem
                {
                    Path = path,
                    IsDirectory = isDir,
                    TagIds = validIds,
                    UpdatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
                };
                db.Items.Add(item);
            }
            else
            {
                item.IsDirectory = isDir;
                item.TagIds = validIds;
                item.UpdatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            }

            ApplyFolderIconUnsafe(db, item);
            if (item.TagIds.Count == 0)
                db.Items.Remove(item);

            SaveUnsafe(db);
            SyncShortcutFoldersUnsafe(db);
            changed = true;
        });

        if (changed)
            DataChanged?.Invoke();
        return changed;
    }

    public static int ClearTagsOnPath(string rawPath)
    {
        string path = NormalizePath(rawPath);
        int removed = 0;

        WithLock(() =>
        {
            var db = LoadUnsafe();
            var item = db.Items.FirstOrDefault(i => i.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
            if (item is null)
                return;

            removed = item.TagIds.Count;
            item.TagIds.Clear();
            ApplyFolderIconUnsafe(db, item);
            db.Items.Remove(item);
            SaveUnsafe(db);
            SyncShortcutFoldersUnsafe(db);
        });

        if (removed > 0)
            DataChanged?.Invoke();
        return removed;
    }

    public static TagDefinition CreateTag(string name, string colorHex)
    {
        TagDefinition created = new();
        WithLock(() =>
        {
            var db = LoadUnsafe();
            int maxOrder = db.Tags.Count == 0 ? -1 : db.Tags.Max(t => t.Order);
            created = new TagDefinition
            {
                Id = Guid.NewGuid().ToString("N")[..8],
                Name = string.IsNullOrWhiteSpace(name) ? "新标签" : name.Trim(),
                ColorHex = string.IsNullOrWhiteSpace(colorHex) ? "#0A84FF" : colorHex.Trim(),
                Order = maxOrder + 1
            };
            db.Tags.Add(created);
            NormalizeOrders(db);
            SaveUnsafe(db);
            EnsureAllIconsUnsafe(db);
            SyncShortcutFoldersUnsafe(db);
            ApplyExplorerIntegrationUnsafe(db);
        });

        DataChanged?.Invoke();
        return created;
    }

    public static void UpdateTag(string tagId, string name, string colorHex)
    {
        WithLock(() =>
        {
            var db = LoadUnsafe();
            var tag = db.Tags.FirstOrDefault(t => t.Id.Equals(tagId, StringComparison.OrdinalIgnoreCase));
            if (tag is null)
                return;

            tag.Name = string.IsNullOrWhiteSpace(name) ? tag.Name : name.Trim();
            tag.ColorHex = string.IsNullOrWhiteSpace(colorHex) ? tag.ColorHex : colorHex.Trim();
            SaveUnsafe(db);
            EnsureAllIconsUnsafe(db);
            SyncShortcutFoldersUnsafe(db);
            ReapplyAllFolderIconsUnsafe(db);
            ApplyExplorerIntegrationUnsafe(db);
        });

        DataChanged?.Invoke();
    }

    public static void DeleteTag(string tagId)
    {
        WithLock(() =>
        {
            var db = LoadUnsafe();
            db.Tags.RemoveAll(t => t.Id.Equals(tagId, StringComparison.OrdinalIgnoreCase));
            foreach (var item in db.Items.ToList())
            {
                item.TagIds.RemoveAll(id => id.Equals(tagId, StringComparison.OrdinalIgnoreCase));
                ApplyFolderIconUnsafe(db, item);
                if (item.TagIds.Count == 0)
                    db.Items.Remove(item);
            }
            NormalizeOrders(db);
            SaveUnsafe(db);
            try
            {
                var dot = GetTagDotIconPath(tagId);
                if (File.Exists(dot)) File.Delete(dot);
            }
            catch { }
            SyncShortcutFoldersUnsafe(db);
            ApplyExplorerIntegrationUnsafe(db);
        });

        DataChanged?.Invoke();
    }

    public static void MoveTag(string tagId, int delta)
    {
        WithLock(() =>
        {
            var db = LoadUnsafe();
            NormalizeOrders(db);
            var ordered = db.Tags.OrderBy(t => t.Order).ToList();
            int idx = ordered.FindIndex(t => t.Id.Equals(tagId, StringComparison.OrdinalIgnoreCase));
            int target = idx + delta;
            if (idx < 0 || target < 0 || target >= ordered.Count)
                return;

            var item = ordered[idx];
            ordered.RemoveAt(idx);
            ordered.Insert(target, item);
            for (int i = 0; i < ordered.Count; i++)
                ordered[i].Order = i;
            db.Tags = ordered;

            SaveUnsafe(db);
            SyncShortcutFoldersUnsafe(db);
            ReapplyAllFolderIconsUnsafe(db);
            ApplyExplorerIntegrationUnsafe(db);
        });

        DataChanged?.Invoke();
    }

    public static void UpdateSettings(Action<TagSettings> mutate)
    {
        WithLock(() =>
        {
            var db = LoadUnsafe();
            mutate(db.Settings);
            SaveUnsafe(db);
            EnsureAllIconsUnsafe(db);
            SyncShortcutFoldersUnsafe(db);
            ReapplyAllFolderIconsUnsafe(db);
            ApplyExplorerIntegrationUnsafe(db);
        });

        DataChanged?.Invoke();
    }

    public static int CleanupInvalidPaths()
    {
        int removed = 0;
        WithLock(() =>
        {
            var db = LoadUnsafe();
            var invalid = db.Items.Where(i => !(i.IsDirectory ? Directory.Exists(i.Path) : File.Exists(i.Path))).ToList();
            removed = invalid.Count;
            foreach (var item in invalid)
                db.Items.Remove(item);
            if (removed > 0)
            {
                SaveUnsafe(db);
                SyncShortcutFoldersUnsafe(db);
            }
        });

        if (removed > 0)
            DataChanged?.Invoke();
        return removed;
    }

    public static void SyncAll()
    {
        WithLock(() =>
        {
            var db = LoadUnsafe();
            EnsureAllIconsUnsafe(db);
            SyncShortcutFoldersUnsafe(db);
            ReapplyAllFolderIconsUnsafe(db);
            ApplyExplorerIntegrationUnsafe(db);
        });
        DataChanged?.Invoke();
    }

    public static void CleanupAllRegistrationsAndIcons()
    {
        WithLock(() =>
        {
            var db = LoadUnsafe();
            foreach (var item in db.Items)
            {
                if (item.IsDirectory && item.IconManaged)
                {
                    TagShellHelper.RestoreFolderIcon(
                        item.Path, item.HadDesktopIni, item.HadReadOnlyAttr, item.OriginalIconResource);
                    item.IconManaged = false;
                }
            }
            SaveUnsafe(db);
            RemoveSidebarNode();
            RemoveContextMenu();
            RemoveSendToShortcut();
            TagShellHelper.NotifyAssocChanged();
        });
    }

    public static void OpenSidebarInExplorer()
    {
        EnsureInitialized(registerExplorer: true);
        try
        {
            Process.Start("explorer.exe", $"shell:::{{{SidebarClsid.Trim('{', '}')}}}");
        }
        catch
        {
            Process.Start("explorer.exe", TagsRootDir);
        }
    }

    public static void OpenTagFolderInExplorer(string tagId)
    {
        var db = LoadSnapshot();
        var tag = db.Tags.FirstOrDefault(t => t.Id.Equals(tagId, StringComparison.OrdinalIgnoreCase));
        if (tag is null)
            return;
        string dir = GetTagFolderDir(tag);
        Directory.CreateDirectory(dir);
        Process.Start("explorer.exe", $"\"{dir}\"");
    }

    public static bool PinTagFolderToQuickAccess(string tagId)
    {
        var db = LoadSnapshot();
        var tag = db.Tags.FirstOrDefault(t => t.Id.Equals(tagId, StringComparison.OrdinalIgnoreCase));
        if (tag is null)
            return false;
        string dir = GetTagFolderDir(tag);
        Directory.CreateDirectory(dir);
        return TagShellHelper.PinFolderToQuickAccess(dir);
    }

    public static string GetDisplayName(string path)
    {
        string trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string name = Path.GetFileName(trimmed);
        return string.IsNullOrEmpty(name) ? path : name;
    }

    static string NormalizePath(string rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
            return "";
        string p = rawPath.Trim().Trim('"');
        try
        {
            p = Path.GetFullPath(p);
        }
        catch { }
        // Preserve drive root slash (e.g. D:\)
        if (p.Length > 3)
            p = p.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return p;
    }

    static void WithLock(Action action)
    {
        using var mutex = new Mutex(false, MutexName);
        bool acquired = false;
        try
        {
            acquired = mutex.WaitOne(TimeSpan.FromSeconds(6));
        }
        catch (AbandonedMutexException)
        {
            acquired = true;
        }
        try
        {
            action();
        }
        finally
        {
            if (acquired)
            {
                try { mutex.ReleaseMutex(); } catch { }
            }
        }
    }

    static T WithLock<T>(Func<T> func)
    {
        T result = default!;
        WithLock(() => { result = func(); });
        return result;
    }

    static TagDatabase LoadUnsafe()
    {
        try
        {
            if (File.Exists(DataPath))
            {
                var db = JsonSerializer.Deserialize<TagDatabase>(File.ReadAllText(DataPath, Encoding.UTF8));
                if (db is not null)
                {
                    db.Tags ??= new List<TagDefinition>();
                    db.Items ??= new List<TaggedItem>();
                    db.Settings ??= new TagSettings();
                    NormalizeOrders(db);
                    return db;
                }
            }
        }
        catch { }
        return TagDatabase.CreateDefault();
    }

    static void SaveUnsafe(TagDatabase db)
    {
        Directory.CreateDirectory(BaseDir);
        string tmp = DataPath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(db, JsonOpts), Encoding.UTF8);
        File.Move(tmp, DataPath, overwrite: true);
    }

    static void NormalizeOrders(TagDatabase db)
    {
        var ordered = db.Tags.OrderBy(t => t.Order).ToList();
        for (int i = 0; i < ordered.Count; i++)
            ordered[i].Order = i;
        db.Tags = ordered;
    }

    static void EnsureAllIconsUnsafe(TagDatabase db)
    {
        Directory.CreateDirectory(IconsDir);
        TagIconFactory.EnsureRootIcon(RootIconPath);
        foreach (var tag in db.Tags)
            TagIconFactory.EnsureDotIcon(GetTagDotIconPath(tag.Id), tag.GetDrawingColor());
    }

    static void SyncShortcutFoldersUnsafe(TagDatabase db)
    {
        Directory.CreateDirectory(TagsRootDir);
        TagShellHelper.WriteDesktopIni(TagsRootDir, RootIconPath, 0, db.Settings.SidebarRootName);

        var expectedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var tag in db.Tags.OrderBy(t => t.Order))
        {
            string dir = GetTagFolderDir(tag);
            expectedDirs.Add(Path.GetFullPath(dir));
            SyncTagFolderUnsafe(db, tag);
        }

        // Remove stale tag folders that no longer match current tags
        try
        {
            foreach (string existing in Directory.GetDirectories(TagsRootDir))
            {
                if (!expectedDirs.Contains(Path.GetFullPath(existing)))
                {
                    try { ClearReadOnlyRecursive(existing); Directory.Delete(existing, true); }
                    catch { }
                }
            }
        }
        catch { }

        TagShellHelper.NotifyFolderUpdated(TagsRootDir);
    }

    static void SyncTagFolderUnsafe(TagDatabase db, TagDefinition tag)
    {
        string dir = GetTagFolderDir(tag);
        Directory.CreateDirectory(dir);
        string dotIcon = GetTagDotIconPath(tag.Id);
        if (!File.Exists(dotIcon))
            TagIconFactory.EnsureDotIcon(dotIcon, tag.GetDrawingColor());

        TagShellHelper.WriteDesktopIni(dir, dotIcon, 0, tag.Name);

        var items = db.Items
            .Where(i => i.TagIds.Any(id => id.Equals(tag.Id, StringComparison.OrdinalIgnoreCase)))
            .Where(i => i.IsDirectory ? Directory.Exists(i.Path) : File.Exists(i.Path))
            .OrderByDescending(i => i.IsDirectory)
            .ThenBy(i => GetDisplayName(i.Path), StringComparer.OrdinalIgnoreCase)
            .ToList();

        var expectedLinks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var usedBaseNames = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in items)
        {
            string baseName = TagShellHelper.SanitizeFileName(GetDisplayName(item.Path));
            string lnkName = baseName;
            if (usedBaseNames.TryGetValue(baseName, out int count))
            {
                count++;
                usedBaseNames[baseName] = count;
                string parent = GetDisplayName(Path.GetDirectoryName(item.Path) ?? "");
                lnkName = string.IsNullOrEmpty(parent)
                    ? $"{baseName} ({count})"
                    : $"{baseName} ({TagShellHelper.SanitizeFileName(parent)})";
                if (expectedLinks.Contains(Path.GetFullPath(Path.Combine(dir, lnkName + ".lnk"))))
                    lnkName = $"{baseName} ({count})";
            }
            else
            {
                usedBaseNames[baseName] = 1;
            }

            string lnkPath = Path.Combine(dir, lnkName + ".lnk");
            expectedLinks.Add(Path.GetFullPath(lnkPath));
            TagShellHelper.CreateShortcut(lnkPath, item.Path, item.Path);
        }

        // Remove stale .lnk files
        try
        {
            foreach (string existing in Directory.GetFiles(dir, "*.lnk"))
            {
                if (!expectedLinks.Contains(Path.GetFullPath(existing)))
                {
                    try { File.Delete(existing); } catch { }
                }
            }
        }
        catch { }

        TagShellHelper.NotifyFolderUpdated(dir);
    }

    static void ReapplyAllFolderIconsUnsafe(TagDatabase db)
    {
        foreach (var item in db.Items)
        {
            if (item.IsDirectory)
                ApplyFolderIconUnsafe(db, item);
        }
    }

    static void ApplyFolderIconUnsafe(TagDatabase db, TaggedItem item)
    {
        if (!item.IsDirectory || !Directory.Exists(item.Path))
            return;

        // Avoid modifying system/root drives or our own Tags folder
        string full = Path.GetFullPath(item.Path);
        if (full.Length <= 3)
            return;
        if (full.StartsWith(Path.GetFullPath(TagsRootDir), StringComparison.OrdinalIgnoreCase))
            return;

        var activeTags = db.Tags
            .Where(t => item.TagIds.Any(id => id.Equals(t.Id, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(t => t.Order)
            .ToList();

        if (!db.Settings.ColorizeFolders || activeTags.Count == 0)
        {
            if (item.IconManaged)
            {
                TagShellHelper.RestoreFolderIcon(
                    item.Path, item.HadDesktopIni, item.HadReadOnlyAttr, item.OriginalIconResource);
                item.IconManaged = false;
            }
            return;
        }

        try
        {
            if (!item.IconManaged)
            {
                string iniPath = Path.Combine(item.Path, "desktop.ini");
                item.HadDesktopIni = File.Exists(iniPath);
                item.OriginalIconResource = TagShellHelper.ReadDesktopIniIconResource(item.Path);
                item.HadReadOnlyAttr = (File.GetAttributes(item.Path) & FileAttributes.ReadOnly) != 0;
                item.IconManaged = true;
            }

            var colors = activeTags.Select(t => t.GetDrawingColor()).ToList();
            string style = db.Settings.FolderIconStyle == "solid" ? "solid" : "badge";
            string sig = style + "_" + string.Join("_", activeTags.Take(3).Select(t => t.ColorHex.TrimStart('#')));
            string hash = Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(sig)))[..10];
            string icoPath = Path.Combine(FolderIconsDir, $"folder_{hash}.ico");

            if (!File.Exists(icoPath))
            {
                if (style == "solid")
                    TagIconFactory.EnsureFolderSolidIcon(icoPath, colors[0], colors);
                else
                    TagIconFactory.EnsureFolderBadgeIcon(icoPath, colors);
            }

            TagShellHelper.WriteDesktopIni(item.Path, icoPath, 0);
        }
        catch { }
    }

    static void ClearReadOnlyRecursive(string dir)
    {
        try
        {
            var di = new DirectoryInfo(dir);
            if (!di.Exists) return;
            di.Attributes &= ~FileAttributes.ReadOnly;
            foreach (var f in di.GetFiles("*", SearchOption.AllDirectories))
                f.Attributes = FileAttributes.Normal;
            foreach (var d in di.GetDirectories("*", SearchOption.AllDirectories))
                d.Attributes &= ~FileAttributes.ReadOnly;
        }
        catch { }
    }

    static void ApplyExplorerIntegrationUnsafe(TagDatabase db)
    {
        if (db.Settings.SidebarEnabled)
            InstallSidebarNode(db.Settings.SidebarRootName);
        else
            RemoveSidebarNode();

        if (db.Settings.ContextMenuEnabled)
            InstallContextMenu(db);
        else
            RemoveContextMenu();

        if (db.Settings.SendToEnabled)
            InstallSendToShortcut();
        else
            RemoveSendToShortcut();

        TagShellHelper.NotifyAssocChanged();
    }

    static void InstallSidebarNode(string displayName)
    {
        string clsidKeyPath = $@"Software\Classes\CLSID\{SidebarClsid}";
        using (var clsid = Registry.CurrentUser.CreateSubKey(clsidKeyPath))
        {
            clsid.SetValue("", string.IsNullOrWhiteSpace(displayName) ? "标签" : displayName);
            clsid.SetValue("System.IsPinnedToNameSpaceTree", 1, RegistryValueKind.DWord);
            clsid.SetValue("SortOrderIndex", 0x42, RegistryValueKind.DWord);

            using (var icon = clsid.CreateSubKey("DefaultIcon"))
                icon.SetValue("", $"{RootIconPath},0");

            using (var proc = clsid.CreateSubKey("InProcServer32"))
                proc.SetValue("", Path.Combine(Environment.SystemDirectory, "shell32.dll"));

            using (var inst = clsid.CreateSubKey("Instance"))
            {
                inst.SetValue("CLSID", "{0E5AAE11-A475-4c5b-AB00-C66DE400274E}");
                using var bag = inst.CreateSubKey("InitPropertyBag");
                bag.SetValue("Attributes", 0x11, RegistryValueKind.DWord);
                bag.SetValue("TargetFolderPath", TagsRootDir);
            }

            using (var sf = clsid.CreateSubKey("ShellFolder"))
            {
                sf.SetValue("FolderValueFlags", 0x28, RegistryValueKind.DWord);
                sf.SetValue("Attributes", unchecked((int)0xF080004D), RegistryValueKind.DWord);
            }
        }

        using (var ns = Registry.CurrentUser.CreateSubKey($@"Software\Microsoft\Windows\CurrentVersion\Explorer\Desktop\NameSpace\{SidebarClsid}"))
        {
            ns.SetValue("", string.IsNullOrWhiteSpace(displayName) ? "标签" : displayName);
        }

        using (var hide = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel"))
        {
            hide.SetValue(SidebarClsid, 1, RegistryValueKind.DWord);
        }
    }

    static void RemoveSidebarNode()
    {
        try { Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\CLSID\{SidebarClsid}", false); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree($@"Software\Microsoft\Windows\CurrentVersion\Explorer\Desktop\NameSpace\{SidebarClsid}", false); } catch { }
        try
        {
            using var hide = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel", true);
            hide?.DeleteValue(SidebarClsid, false);
        }
        catch { }
    }

    static void InstallContextMenu(TagDatabase db)
    {
        string exe = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? "";
        if (string.IsNullOrEmpty(exe))
            return;

        string[] roots =
        [
            $@"Software\Classes\*\shell\{MenuVerbKey}",
            $@"Software\Classes\Directory\shell\{MenuVerbKey}"
        ];

        foreach (string rootPath in roots)
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(rootPath, false); } catch { }
            using var root = Registry.CurrentUser.CreateSubKey(rootPath);
            root.SetValue("MUIVerb", "Jelly 标签");
            root.SetValue("Icon", $"{RootIconPath},0");
            root.SetValue("SubCommands", "");

            using var subShell = root.CreateSubKey("shell");
            var tags = db.Tags.OrderBy(t => t.Order).Take(12).ToList();
            for (int i = 0; i < tags.Count; i++)
            {
                var t = tags[i];
                using var itemKey = subShell.CreateSubKey($"{i + 1:00}_{SanitizeId(t.Id)}");
                itemKey.SetValue("MUIVerb", t.Name);
                itemKey.SetValue("Icon", $"{GetTagDotIconPath(t.Id)},0");
                using var cmd = itemKey.CreateSubKey("command");
                cmd.SetValue("", $"\"{exe}\" --toggle-tag \"{t.Id}\" \"%1\"");
            }

            using (var popupKey = subShell.CreateSubKey("98_popup"))
            {
                popupKey.SetValue("MUIVerb", "管理标签…");
                popupKey.SetValue("CommandFlags", 0x20, RegistryValueKind.DWord); // separator above
                popupKey.SetValue("Icon", $"{RootIconPath},0");
                using var cmd = popupKey.CreateSubKey("command");
                cmd.SetValue("", $"\"{exe}\" --tag-popup \"%1\"");
            }

            using (var clearKey = subShell.CreateSubKey("99_clear"))
            {
                clearKey.SetValue("MUIVerb", "清除所有标签");
                using var cmd = clearKey.CreateSubKey("command");
                cmd.SetValue("", $"\"{exe}\" --clear-tags \"%1\"");
            }
        }
    }

    static void RemoveContextMenu()
    {
        try { Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\*\shell\{MenuVerbKey}", false); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\Directory\shell\{MenuVerbKey}", false); } catch { }
    }

    static void InstallSendToShortcut()
    {
        string exe = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? "";
        if (string.IsNullOrEmpty(exe))
            return;
        string sendToDir = Environment.GetFolderPath(Environment.SpecialFolder.SendTo);
        string lnk = Path.Combine(sendToDir, "Jelly 标签.lnk");
        TagShellHelper.CreateShortcut(lnk, exe, "用 Jelly 给文件/文件夹打标签", RootIconPath, "--tag-popup");
    }

    static void RemoveSendToShortcut()
    {
        try
        {
            string sendToDir = Environment.GetFolderPath(Environment.SpecialFolder.SendTo);
            string lnk = Path.Combine(sendToDir, "Jelly 标签.lnk");
            if (File.Exists(lnk))
                File.Delete(lnk);
        }
        catch { }
    }
}
