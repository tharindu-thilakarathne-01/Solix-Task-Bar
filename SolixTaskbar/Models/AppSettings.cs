using SolixTaskbar.Core;

namespace SolixTaskbar.Models;

public enum AppTheme
{
    Dark = 0,
    Light = 1,
    FullGlass = 2,
    Midnight = 3,
    Ocean = 4
}

public enum TaskbarPosition
{
    Bottom = 0,
    Top = 1
}

/// <summary>
/// Root persistent configuration model serialized to JSON.
/// </summary>
public sealed class AppSettings
{
    public int SchemaVersion { get; set; } = AppConstants.CurrentSettingsSchemaVersion;
    public GeneralSettings General { get; set; } = new();
    public AppearanceSettings Appearance { get; set; } = new();
    public PerformanceSettings Performance { get; set; } = new();
    public List<TaskbarAppItem> PinnedApps { get; set; } = [];
}

public sealed class GeneralSettings
{
    public bool StartWithWindows { get; set; }
    public bool LaunchMinimized { get; set; }
    public bool IsTaskbarVisible { get; set; } = true;
    public bool HideWindowsTaskbar { get; set; }
    public string Language { get; set; } = "en-US";
}

public sealed class AppearanceSettings
{
    public AppTheme Theme { get; set; } = AppTheme.Dark;
    public double Transparency { get; set; } = 0.88;
    public double TaskbarHeight { get; set; } = 52;
    public double IconSize { get; set; } = 32;
    public double CornerRadius { get; set; } = 14;
    public TaskbarPosition Position { get; set; } = TaskbarPosition.Bottom;
    public double AnimationIntensity { get; set; } = 0.6;
    public int MonitorIndex { get; set; }
    public string CustomDockColorHex { get; set; } = string.Empty;
    public bool ShowIconFrame { get; set; } = true;
    public string CustomIconFrameColorHex { get; set; } = string.Empty;
    public bool ShowRunningIndicator { get; set; } = true;
    public string CustomRunningIndicatorColorHex { get; set; } = string.Empty;
    public bool ShowStartButtonFrame { get; set; } = true;
    public string CustomStartButtonColorHex { get; set; } = string.Empty;
}

public sealed class PerformanceSettings
{
    public bool AnimationsEnabled { get; set; } = true;
    public bool LowResourceMode { get; set; }
    public bool ReduceBackgroundActivity { get; set; }
    public int SystemPollIntervalSeconds { get; set; } = 5;
    public int PerformanceSampleIntervalSeconds { get; set; } = 3;
    public int MaxIconCacheEntries { get; set; } = 128;
}

