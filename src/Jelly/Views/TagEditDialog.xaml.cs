using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Jelly.Services;

namespace Jelly.Views;

public partial class TagEditDialog : Window
{
    public string TagName { get; private set; } = "";
    public string ColorHex { get; private set; } = TagPalette.PresetHexColors[0];
    bool _updatingHex;

    public TagEditDialog(string? existingName = null, string? existingHex = null)
    {
        InitializeComponent();
        bool isEdit = existingName is not null;
        TitleText.Text = isEdit ? "编辑标签" : "新建标签";
        NameBox.Text = existingName ?? "";
        ColorHex = string.IsNullOrWhiteSpace(existingHex) ? TagPalette.PresetHexColors[0] : existingHex;

        BuildSwatches();
        ApplyHexPreview(ColorHex, updateTextBox: true);

        Loaded += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    void BuildSwatches()
    {
        SwatchPanel.Children.Clear();
        foreach (string hex in TagPalette.PresetHexColors)
        {
            var outer = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(14),
                Margin = new Thickness(0, 0, 8, 8),
                Padding = new Thickness(2),
                BorderThickness = new Thickness(2),
                BorderBrush = Brushes.Transparent,
                Cursor = Cursors.Hand,
                Tag = hex
            };

            var dot = new Ellipse
            {
                Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex))
            };
            outer.Child = dot;
            outer.MouseLeftButtonDown += (_, _) => ApplyHexPreview(hex, updateTextBox: true);
            SwatchPanel.Children.Add(outer);
        }
    }

    void ApplyHexPreview(string hex, bool updateTextBox)
    {
        string normalized = hex.Trim();
        if (!normalized.StartsWith('#'))
            normalized = "#" + normalized;
        try
        {
            var c = (Color)ColorConverter.ConvertFromString(normalized);
            ColorHex = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            PreviewDot.Fill = new SolidColorBrush(c);
            HighlightSwatch(ColorHex);
            if (updateTextBox)
            {
                _updatingHex = true;
                HexBox.Text = ColorHex;
                _updatingHex = false;
            }
        }
        catch { }
    }

    void HighlightSwatch(string hex)
    {
        foreach (var child in SwatchPanel.Children)
        {
            if (child is Border b && b.Tag is string tagHex)
            {
                b.BorderBrush = tagHex.Equals(hex, StringComparison.OrdinalIgnoreCase)
                    ? Brushes.White
                    : Brushes.Transparent;
            }
        }
    }

    void OnHexChanged(object sender, TextChangedEventArgs e)
    {
        if (!_updatingHex)
            ApplyHexPreview(HexBox.Text, updateTextBox: false);
    }

    void OnOkClick(object sender, RoutedEventArgs e)
    {
        string name = NameBox.Text.Trim();
        if (string.IsNullOrEmpty(name))
        {
            NameBox.Focus();
            return;
        }
        TagName = name;
        DialogResult = true;
        Close();
    }

    void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            Close();
            e.Handled = true;
        }
    }
}
