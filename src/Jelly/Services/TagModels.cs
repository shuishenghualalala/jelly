using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using System.Windows.Media;
using DrawingColor = System.Drawing.Color;

namespace Jelly.Services;

public sealed class TagDefinition
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "";
    public string ColorHex { get; set; } = "#0A84FF";
    public int Order { get; set; }

    public DrawingColor GetDrawingColor()
    {
        try
        {
            var c = System.Drawing.ColorTranslator.FromHtml(ColorHex);
            return DrawingColor.FromArgb(255, c.R, c.G, c.B);
        }
        catch
        {
            return DrawingColor.FromArgb(255, 10, 132, 255);
        }
    }

    [JsonIgnore]
    public Color MediaColor
    {
        get
        {
            var c = GetDrawingColor();
            return Color.FromRgb(c.R, c.G, c.B);
        }
    }

    [JsonIgnore]
    public Brush MediaBrush
    {
        get
        {
            var b = new SolidColorBrush(MediaColor);
            b.Freeze();
            return b;
        }
    }
}

public sealed class TaggedItem
{
    public string Path { get; set; } = "";
    public bool IsDirectory { get; set; }
    public List<string> TagIds { get; set; } = new();
    public string UpdatedAt { get; set; } = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

    // Backup metadata so folder icons can always be restored safely
    public bool IconManaged { get; set; }
    public bool HadDesktopIni { get; set; }
    public bool HadReadOnlyAttr { get; set; }
    public string? OriginalIconResource { get; set; }
}

public sealed class TagSettings
{
    public bool SidebarEnabled { get; set; } = true;
    public bool ContextMenuEnabled { get; set; } = true;
    public bool SendToEnabled { get; set; } = true;
    public bool ColorizeFolders { get; set; } = true;
    // "badge" = yellow folder with 1-3 colored dot(s); "solid" = tinted folder
    public string FolderIconStyle { get; set; } = "badge";
    public string SidebarRootName { get; set; } = "标签";
}

public sealed class TagDatabase
{
    public int Version { get; set; } = 1;
    public List<TagDefinition> Tags { get; set; } = new();
    public List<TaggedItem> Items { get; set; } = new();
    public TagSettings Settings { get; set; } = new();

    public static TagDatabase CreateDefault() => new()
    {
        Version = 1,
        Tags = new List<TagDefinition>
        {
            new() { Id = "red",    Name = "红色", ColorHex = "#FF453A", Order = 0 },
            new() { Id = "orange", Name = "橙色", ColorHex = "#FF9F0A", Order = 1 },
            new() { Id = "yellow", Name = "黄色", ColorHex = "#FFD60A", Order = 2 },
            new() { Id = "green",  Name = "绿色", ColorHex = "#30D158", Order = 3 },
            new() { Id = "blue",   Name = "蓝色", ColorHex = "#0A84FF", Order = 4 },
            new() { Id = "purple", Name = "紫色", ColorHex = "#BF5AF2", Order = 5 },
            new() { Id = "gray",   Name = "灰色", ColorHex = "#8E8E93", Order = 6 },
        },
        Items = new List<TaggedItem>(),
        Settings = new TagSettings()
    };
}

public static class TagPalette
{
    public static readonly string[] PresetHexColors =
    [
        "#FF453A", // Red
        "#FF6B6B", // Coral
        "#FF9F0A", // Orange
        "#FFD60A", // Yellow
        "#30D158", // Green
        "#00C7BE", // Mint
        "#64D2FF", // Cyan
        "#0A84FF", // Blue
        "#5E5CE6", // Indigo
        "#BF5AF2", // Purple
        "#FF375F", // Pink
        "#8E8E93", // Gray
    ];
}
