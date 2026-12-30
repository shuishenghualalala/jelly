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

public partial class TagPopupWindow : Window
{
    readonly List<string> _targetPaths;
    readonly bool _closeOnDeactivate;
    int _newColorIdx;
    bool _isClosing;

    public TagPopupWindow(IEnumerable<string> paths, bool closeOnDeactivate = true)
    {
        InitializeComponent();
        _targetPaths = paths
            .Where(p => !string.IsNullOrWhiteSpace(p) && (File.Exists(p) || Directory.Exists(p)))
            .Select(p => p.Trim().Trim('"'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        _closeOnDeactivate = closeOnDeactivate;

        if (_targetPaths.Count == 1)
        {
            string p = _targetPaths[0];
            bool isDir = Directory.Exists(p);
            HeaderTitle.Text = TagService.GetDisplayName(p);
            HeaderTitle.ToolTip = p;
            ItemIcon.Source = TagShellHelper.GetSmallIconImageSource(p, isDir);
        }
        else
        {
            HeaderTitle.Text = $"已选 {_targetPaths.Count} 项";
        }

        _newColorIdx = 4; // green/blue nice default
        UpdateNewTagDot();
        RebuildTagRows();

        Loaded += (_, _) => PositionNearCursor();
        if (_closeOnDeactivate)
        {
            Deactivated += (_, _) =>
            {
                if (!_isClosing)
                {
                    _isClosing = true;
                    Close();
                }
            };
        }
    }

    void PositionNearCursor()
    {
        var cursor = WinForms.Cursor.Position;
        var screen = WinForms.Screen.FromPoint(cursor).WorkingArea;
        var dpi = VisualTreeHelper.GetDpi(this);
        double sx = cursor.X / dpi.DpiScaleX;
        double sy = cursor.Y / dpi.DpiScaleY;
        double al = screen.Left / dpi.DpiScaleX;
        double at = screen.Top / dpi.DpiScaleY;
        double ar = screen.Right / dpi.DpiScaleX;
        double ab = screen.Bottom / dpi.DpiScaleY;

        Left = Math.Clamp(sx - 40, al + 8, Math.Max(al + 8, ar - ActualWidth - 8));
        Top = Math.Clamp(sy - 16, at + 8, Math.Max(at + 8, ab - ActualHeight - 8));
        Activate();
    }

    void RebuildTagRows()
    {
        TagListPanel.Children.Clear();
        var db = TagService.LoadSnapshot();

        var existingTagCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (string p in _targetPaths)
        {
            var found = db.Items.FirstOrDefault(i => i.Path.Equals(p, StringComparison.OrdinalIgnoreCase));
            if (found is null) continue;
            foreach (string id in found.TagIds)
            {
                existingTagCounts[id] = existingTagCounts.TryGetValue(id, out int c) ? c + 1 : 1;
            }
        }

        foreach (var tag in db.Tags.OrderBy(t => t.Order))
        {
            int count = existingTagCounts.TryGetValue(tag.Id, out int c) ? c : 0;
            bool allHave = count == _targetPaths.Count && _targetPaths.Count > 0;
            bool someHave = count > 0 && !allHave;

            var row = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 1, 0, 1),
                Cursor = Cursors.Hand,
                Background = allHave
                    ? new SolidColorBrush(Color.FromArgb(40, 10, 132, 255))
                    : Brushes.Transparent
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var dot = new Ellipse
            {
                Width = 12,
                Height = 12,
                Fill = tag.MediaBrush,
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(dot, 0);

            var label = new TextBlock
            {
                Text = tag.Name,
                Foreground = Brushes.White,
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(label, 1);

            var check = new TextBlock
            {
                Text = allHave ? "✓" : (someHave ? "−" : ""),
                Foreground = new SolidColorBrush(Color.FromRgb(10, 132, 255)),
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };
            Grid.SetColumn(check, 2);

            grid.Children.Add(dot);
            grid.Children.Add(label);
            grid.Children.Add(check);
            row.Child = grid;

            row.MouseEnter += (_, _) =>
            {
                if (!allHave)
                    row.Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255));
            };
            row.MouseLeave += (_, _) =>
            {
                row.Background = allHave
                    ? new SolidColorBrush(Color.FromArgb(40, 10, 132, 255))
                    : Brushes.Transparent;
            };
            row.MouseLeftButtonDown += (_, _) =>
            {
                ToggleTag(tag.Id, add: !allHave);
            };

            TagListPanel.Children.Add(row);
        }
    }

    void ToggleTag(string tagId, bool add)
    {
        foreach (string p in _targetPaths)
        {
            var db = TagService.LoadSnapshot();
            var item = db.Items.FirstOrDefault(i => i.Path.Equals(p, StringComparison.OrdinalIgnoreCase));
            var ids = item?.TagIds.ToList() ?? new List<string>();
            bool has = ids.Any(id => id.Equals(tagId, StringComparison.OrdinalIgnoreCase));
            if (add && !has)
                ids.Add(tagId);
            else if (!add && has)
                ids.RemoveAll(id => id.Equals(tagId, StringComparison.OrdinalIgnoreCase));
            TagService.SetTagsOnPath(p, ids);
        }
        TagIpcService.TrySend("tags-changed");
        RebuildTagRows();
    }

    void UpdateNewTagDot()
    {
        string hex = TagPalette.PresetHexColors[_newColorIdx % TagPalette.PresetHexColors.Length];
        NewTagDot.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    }

    void OnCycleNewTagColor(object sender, MouseButtonEventArgs e)
    {
        _newColorIdx = (_newColorIdx + 1) % TagPalette.PresetHexColors.Length;
        UpdateNewTagDot();
    }

    void CreateAndApplyNewTag()
    {
        string name = NewTagBox.Text.Trim();
        if (string.IsNullOrEmpty(name))
            return;
        string hex = TagPalette.PresetHexColors[_newColorIdx % TagPalette.PresetHexColors.Length];
        var created = TagService.CreateTag(name, hex);
        NewTagBox.Text = "";
        _newColorIdx = (_newColorIdx + 1) % TagPalette.PresetHexColors.Length;
        UpdateNewTagDot();
        ToggleTag(created.Id, add: true);
    }

    void OnNewTagTextChanged(object sender, TextChangedEventArgs e)
    {
        NewTagHint.Visibility = string.IsNullOrEmpty(NewTagBox.Text) ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnNewTagKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CreateAndApplyNewTag();
            e.Handled = true;
        }
    }

    void OnAddNewTagClick(object sender, RoutedEventArgs e) => CreateAndApplyNewTag();

    void OnClearClick(object sender, RoutedEventArgs e)
    {
        foreach (string p in _targetPaths)
            TagService.ClearTagsOnPath(p);
        TagIpcService.TrySend("tags-changed");
        RebuildTagRows();
    }

    void OnOpenManagerClick(object sender, RoutedEventArgs e)
    {
        _isClosing = true;
        if (!TagIpcService.TrySend("open-tags"))
        {
            var win = new TagsWindow();
            win.Show();
        }
        Close();
    }

    void OnCloseClick(object sender, RoutedEventArgs e)
    {
        _isClosing = true;
        Close();
    }

    void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            _isClosing = true;
            Close();
            e.Handled = true;
        }
    }
}
