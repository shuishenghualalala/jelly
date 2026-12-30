using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Jelly.Services;

public sealed class AppConfig
{
    public string InboxPath { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "JellyInbox");

    public bool SaveScreenshots { get; set; } = true;

    public string ScreenshotDir { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Jelly");

    public bool AutoStart { get; set; }

    public double BallSize { get; set; } = 44;

    public double? BallLeft { get; set; }

    public double? BallTop { get; set; }

    public List<string> PinnedApps { get; set; } = new();
}

public static class ConfigService
{
    static readonly string Dir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Jelly");

    static readonly string FilePath = Path.Combine(Dir, "config.json");

    public static AppConfig Current { get; private set; } = new();

    public static void Load()
    {
        try
        {
            if (File.Exists(FilePath))
                Current = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(FilePath)) ?? new AppConfig();
        }
        catch
        {
            Current = new AppConfig();
        }
        EnsureDirectories();
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath,
                JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    public static void EnsureDirectories()
    {
        try { Directory.CreateDirectory(Current.InboxPath); }
        catch { }
        try
        {
            if (Current.SaveScreenshots)
                Directory.CreateDirectory(Current.ScreenshotDir);
        }
        catch { }
    }
}
