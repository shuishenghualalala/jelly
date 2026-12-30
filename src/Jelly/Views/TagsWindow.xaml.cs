using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Jelly.Services;
using WinForms = System.Windows.Forms;

namespace Jelly.Views;

public sealed class TaggedItemViewModel
{
    public string Path { get; init; } = "";
    public string Name { get; init; } = "";
    public bool IsDirectory { get; init; }
    public string TypeLabel { get; init; } = "";
    public string ParentDir { get; init; } = "";
    public bool Exists { get; init; }
    public ImageSource? Icon { get; init; }
    public List<TagDefinition> Badges { get; init; } = new();
    public Brush NameBrush => Exists ? Brushes.White : new SolidColorBrush(Color.FromRgb(255, 110, 110));
}

public partial class TagsWindow : Window
{
    // Filter keys: "__all__", "__dirs__", "__files__", or a tag ID
    string _activeFilter = "__all__";
    TagDatabase _db = new();

    public TagsWindow()
    {
        InitializeComponent();
        TagService.DataChanged += OnExternalDataChanged;
        Closed += (_, _) => TagService.DataChanged -= OnExternalDataChanged;
        Reload();
    }

    void OnExternalDataChanged()
    {
        Dispatcher.BeginInvoke(Reload);
    }

    public void Reload()
    {
        _db = TagService.LoadSnapshot();

        // Keep filter valid if a tag was deleted
        if (_activeFilter != "__all__" && _activeFilter != "__dirs__" && _activeFilter != "__files__"
            && !_db.Tags.Any(t => t.Id.Equals(_activeFilter, StringComparison.OrdinalIgnoreCase)))
        {
            _activeFilter = "__all__";
        }

        BuildSidebar();
        BuildItemsList();
    }

    void BuildSidebar()
    {
        QuickFiltersPanel.Children.Clear();
        QuickFiltersPanel.Children.Add(MakeFilterRow("__all__", "全部已标记", _db.Items.Count, null, isTag: false));
        QuickFiltersPanel.Children.Add(MakeFilterRow("__dirs__", "文件夹", _db.Items.Count(i => i.IsDirectory), null, isTag: false));
        QuickFiltersPanel.Children.Add(MakeFilterRow("__files__", "文件", _db.Items.Count(i => !i.IsDirectory), null, isTag: false));

        TagSidebarPanel.Children.Clear();
        foreach (var tag in _db.Tags.OrderBy(t => t.Order))
        {
            int count = _db.Items.Count(i => i.TagIds.Any(id => id.Equals(tag.Id, StringComparison.OrdinalIgnoreCase)));
            TagSidebarPanel.Children.Add(MakeFilterRow(tag.Id, tag.Name, count, tag, isTag: true));
        }
    }

    Border MakeFilterRow(string filterKey, string label, int count, TagDefinition? tag, bool isTag)
    {
        bool selected = _activeFilter.Equals(filterKey, StringComparison.OrdinalIgnoreCase);
        var normalBg = selected
            ? new SolidColorBrush(Color.FromArgb(52, 10, 132, 255))
            : Brushes.Transparent;

        var row = new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(9, 6, 9, 6),
            Margin = new Thickness(0, 1, 0, 1),
            Background = normalBg,
            Cursor = Cursors.Hand,
            AllowDrop = isTag
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        if (tag is not null)
        {
            var dot = new Ellipse
            {
                Width = 11,
                Height = 11,
                Fill = tag.MediaBrush,
                Margin = new Thickness(0, 0, 9, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(dot, 0);
            grid.Children.Add(dot);
        }
        else
        {
            string glyph = filterKey switch
            {
                "__dirs__" => "\uE8B7",
                "__files__" => "\uE8A5",
                _ => "\uE8EC"
            };
            var icon = new TextBlock
            {
                Text = glyph,
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 12,
                Foreground = selected ? Brushes.White : new SolidColorBrush(Color.FromArgb(180, 255, 255, 255)),
                Margin = new Thickness(0, 0, 9, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);
        }

        var nameText = new TextBlock
        {
            Text = label,
            FontSize = 13,
            Foreground = selected ? Brushes.White : new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)),
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(nameText, 1);
        grid.Children.Add(nameText);

        var countText = new TextBlock
        {
            Text = count.ToString(),
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.FromArgb(128, 255, 255, 255)),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0)
        };
        Grid.SetColumn(countText, 2);
        grid.Children.Add(countText);

        row.Child = grid;

        row.MouseEnter += (_, _) =>
        {
            if (!selected)
                row.Background = new SolidColorBrush(Color.FromArgb(22, 255, 255, 255));
        };
        row.MouseLeave += (_, _) => row.Background = normalBg;
        row.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                _activeFilter = filterKey;
                BuildSidebar();
                BuildItemsList();
            }
        };

        if (tag is not null)
        {
            row.DragOver += (_, e) =>
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Effects = DragDropEffects.Link;
                    row.Background = new SolidColorBrush(Color.FromArgb(75, tag.MediaColor.R, tag.MediaColor.G, tag.MediaColor.B));
                }
                else
                {
                    e.Effects = DragDropEffects.None;
                }
                e.Handled = true;
            };
            row.DragLeave += (_, _) => row.Background = normalBg;
            row.Drop += (_, e) =>
            {
                row.Background = normalBg;
                if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
                {
                    int added = 0;
                    foreach (string p in paths)
                    {
                        var cur = TagService.LoadSnapshot().Items
                            .FirstOrDefault(i => i.Path.Equals(p, StringComparison.OrdinalIgnoreCase));
                        var ids = cur?.TagIds.ToList() ?? new List<string>();
                        if (!ids.Any(id => id.Equals(tag.Id, StringComparison.OrdinalIgnoreCase)))
                        {
                            ids.Add(tag.Id);
                            if (TagService.SetTagsOnPath(p, ids))
                                added++;
                        }
                    }
                    StatusText.Text = $"已为 {added} 项添加标签「{tag.Name}」";
                }
                e.Handled = true;
            };

            row.ContextMenu = BuildTagContextMenu(tag);
        }

        return row;
    }

    ContextMenu BuildTagContextMenu(TagDefinition tag)
    {
        var menu = new ContextMenu();

        var editItem = new MenuItem { Header = "编辑 / 换颜色…" };
        editItem.Click += (_, _) => EditTag(tag);
        menu.Items.Add(editItem);

        var openExplorer = new MenuItem { Header = "在资源管理器中打开" };
        openExplorer.Click += (_, _) => TagService.OpenTagFolderInExplorer(tag.Id);
        menu.Items.Add(openExplorer);

        var pinQa = new MenuItem { Header = "固定到快速访问" };
        pinQa.Click += (_, _) =>
        {
            bool ok = TagService.PinTagFolderToQuickAccess(tag.Id);
            StatusText.Text = ok
                ? $"已尝试将「{tag.Name}」固定到资源管理器快速访问"
                : "固定到快速访问失败，请直接在左侧栏「标签」下使用";
        };
        menu.Items.Add(pinQa);

        menu.Items.Add(new Separator());

        var moveUp = new MenuItem { Header = "上移" };
        moveUp.Click += (_, _) => TagService.MoveTag(tag.Id, -1);
        menu.Items.Add(moveUp);

        var moveDown = new MenuItem { Header = "下移" };
        moveDown.Click += (_, _) => TagService.MoveTag(tag.Id, 1);
        menu.Items.Add(moveDown);

        menu.Items.Add(new Separator());

        var deleteItem = new MenuItem { Header = "删除标签" };
        deleteItem.Click += (_, _) =>
        {
            var r = MessageBox.Show(
                this,
                $"确定删除标签「{tag.Name}」吗？\n\n不会删除你的任何文件或文件夹，只移除该标签标记。",
                "删除标签",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (r == MessageBoxResult.Yes)
                TagService.DeleteTag(tag.Id);
        };
        menu.Items.Add(deleteItem);

        return menu;
    }

    void BuildItemsList()
    {
        string query = SearchBox.Text.Trim();
        IEnumerable<TaggedItem> items = _db.Items;

        TagDefinition? activeTag = null;
        if (_activeFilter == "__dirs__")
        {
            CurrentFilterTitle.Text = "文件夹";
            CurrentFilterDot.Visibility = Visibility.Collapsed;
            items = items.Where(i => i.IsDirectory);
        }
        else if (_activeFilter == "__files__")
        {
            CurrentFilterTitle.Text = "文件";
            CurrentFilterDot.Visibility = Visibility.Collapsed;
            items = items.Where(i => !i.IsDirectory);
        }
        else if (_activeFilter == "__all__")
        {
            CurrentFilterTitle.Text = "全部已标记";
            CurrentFilterDot.Visibility = Visibility.Collapsed;
        }
        else
        {
            activeTag = _db.Tags.FirstOrDefault(t => t.Id.Equals(_activeFilter, StringComparison.OrdinalIgnoreCase));
            if (activeTag is not null)
            {
                CurrentFilterTitle.Text = activeTag.Name;
                CurrentFilterDot.Fill = activeTag.MediaBrush;
                CurrentFilterDot.Visibility = Visibility.Visible;
                items = items.Where(i => i.TagIds.Any(id => id.Equals(activeTag.Id, StringComparison.OrdinalIgnoreCase)));
            }
        }

        var tagMap = _db.Tags.ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
        var vms = new List<TaggedItemViewModel>();
        foreach (var item in items.OrderByDescending(i => i.IsDirectory).ThenBy(i => TagService.GetDisplayName(i.Path), StringComparer.OrdinalIgnoreCase))
        {
            var badges = item.TagIds
                .Where(tagMap.ContainsKey)
                .Select(id => tagMap[id])
                .OrderBy(t => t.Order)
                .ToList();

            string name = TagService.GetDisplayName(item.Path);
            if (!string.IsNullOrEmpty(query))
            {
                bool hit = name.Contains(query, StringComparison.OrdinalIgnoreCase)
                           || item.Path.Contains(query, StringComparison.OrdinalIgnoreCase)
                           || badges.Any(b => b.Name.Contains(query, StringComparison.OrdinalIgnoreCase));
                if (!hit) continue;
            }

            bool exists = item.IsDirectory ? Directory.Exists(item.Path) : File.Exists(item.Path);
            string typeLabel = item.IsDirectory
                ? "文件夹"
                : (string.IsNullOrEmpty(System.IO.Path.GetExtension(item.Path))
                    ? "文件"
                    : System.IO.Path.GetExtension(item.Path).TrimStart('.').ToUpperInvariant());

            vms.Add(new TaggedItemViewModel
            {
                Path = item.Path,
                Name = exists ? name : $"{name}（已移动或删除）",
                IsDirectory = item.IsDirectory,
                TypeLabel = typeLabel,
                ParentDir = System.IO.Path.GetDirectoryName(item.Path) ?? "",
                Exists = exists,
                Icon = TagShellHelper.GetSmallIconImageSource(item.Path, item.IsDirectory),
                Badges = badges
            });
        }

        ItemsList.ItemsSource = vms;
        CurrentFilterCount.Text = $"{vms.Count} 项";
        EmptyState.Visibility = vms.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void EditTag(TagDefinition tag)
    {
        var dlg = new TagEditDialog(tag.Name, tag.ColorHex) { Owner = this };
        if (dlg.ShowDialog() == true)
            TagService.UpdateTag(tag.Id, dlg.TagName, dlg.ColorHex);
    }

    void OnNewTagClick(object sender, RoutedEventArgs e)
    {
        var dlg = new TagEditDialog { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            var created = TagService.CreateTag(dlg.TagName, dlg.ColorHex);
            _activeFilter = created.Id;
            Reload();
        }
    }

    void OnAddFilesClick(object sender, RoutedEventArgs e)
    {
        using var dlg = new WinForms.OpenFileDialog
        {
            Multiselect = true,
            Title = "选择要打标签的文件"
        };
        if (dlg.ShowDialog() == WinForms.DialogResult.OK)
            PromptOrTagPaths(dlg.FileNames);
    }

    void OnAddFolderClick(object sender, RoutedEventArgs e)
    {
        using var dlg = new WinForms.FolderBrowserDialog
        {
            Description = "选择要打标签的文件夹",
            ShowNewFolderButton = false
        };
        if (dlg.ShowDialog() == WinForms.DialogResult.OK)
            PromptOrTagPaths([dlg.SelectedPath]);
    }

    void PromptOrTagPaths(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
            return;

        if (_activeFilter != "__all__" && _activeFilter != "__dirs__" && _activeFilter != "__files__")
        {
            var tag = _db.Tags.FirstOrDefault(t => t.Id.Equals(_activeFilter, StringComparison.OrdinalIgnoreCase));
            if (tag is not null)
            {
                foreach (string p in paths)
                {
                    var cur = TagService.LoadSnapshot().Items
                        .FirstOrDefault(i => i.Path.Equals(p, StringComparison.OrdinalIgnoreCase));
                    var ids = cur?.TagIds.ToList() ?? new List<string>();
                    if (!ids.Any(id => id.Equals(tag.Id, StringComparison.OrdinalIgnoreCase)))
                        ids.Add(tag.Id);
                    TagService.SetTagsOnPath(p, ids);
                }
                StatusText.Text = $"已为 {paths.Count} 项添加标签「{tag.Name}」";
                return;
            }
        }

        var popup = new TagPopupWindow(paths, closeOnDeactivate: true);
        popup.Show();
    }

    void OnWindowDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None;
        e.Handled = true;
    }

    void OnWindowDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0)
            PromptOrTagPaths(paths);
        e.Handled = true;
    }

    void OnOpenExplorerSidebarClick(object sender, RoutedEventArgs e)
    {
        TagService.OpenSidebarInExplorer();
        StatusText.Text = "已在资源管理器中打开左侧栏「标签」";
    }

    void OnSyncClick(object sender, RoutedEventArgs e)
    {
        TagService.SyncAll();
        StatusText.Text = "已刷新（图标、左侧栏快捷方式、右键菜单和文件夹颜色）";
    }

    void OnCleanupClick(object sender, RoutedEventArgs e)
    {
        int removed = TagService.CleanupInvalidPaths();
        StatusText.Text = removed > 0 ? $"已清理 {removed} 个失效路径" : "没有需要清理的失效路径";
    }

    void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        BuildItemsList();
    }

    void OnItemDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ItemsList.SelectedItem is TaggedItemViewModel vm)
            TagShellHelper.OpenItem(vm.Path);
    }

    void OnItemsKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ItemsList.SelectedItem is TaggedItemViewModel vm)
        {
            TagShellHelper.OpenItem(vm.Path);
            e.Handled = true;
        }
        else if (e.Key == Key.Delete)
        {
            ClearSelectedItems();
            e.Handled = true;
        }
    }

    void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    void OnMaximizeClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    void OnCloseWindowClick(object sender, RoutedEventArgs e) => Close();

    void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
    }

    List<TaggedItemViewModel> SelectedViewModels() =>
        ItemsList.SelectedItems.OfType<TaggedItemViewModel>().ToList();

    void OnCtxOpenClick(object sender, RoutedEventArgs e)
    {
        foreach (var vm in SelectedViewModels())
            TagShellHelper.OpenItem(vm.Path);
    }

    void OnCtxRevealClick(object sender, RoutedEventArgs e)
    {
        var first = SelectedViewModels().FirstOrDefault();
        if (first is not null)
            TagShellHelper.RevealInExplorer(first.Path);
    }

    void OnCtxEditTagsClick(object sender, RoutedEventArgs e)
    {
        var paths = SelectedViewModels().Select(v => v.Path).ToList();
        if (paths.Count > 0)
            new TagPopupWindow(paths, closeOnDeactivate: true).Show();
    }

    void OnCtxClearTagsClick(object sender, RoutedEventArgs e) => ClearSelectedItems();

    void ClearSelectedItems()
    {
        var selected = SelectedViewModels();
        if (selected.Count == 0)
            return;
        foreach (var vm in selected)
            TagService.ClearTagsOnPath(vm.Path);
        StatusText.Text = $"已移除 {selected.Count} 项的所有标签（原文件未受影响）";
    }
}
