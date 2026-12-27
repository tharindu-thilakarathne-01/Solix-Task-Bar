using System.Text.Json.Serialization;
using System.Windows.Media;
using SolixTaskbar.Core;

namespace SolixTaskbar.Models;

public enum TaskbarAppType
{
    Executable = 0,
    Shortcut = 1,
    StoreApp = 2,
    Folder = 3
}

/// <summary>
/// Represents a pinned or dynamically tracked application on Solix Taskbar.
/// </summary>
public sealed class TaskbarAppItem : ObservableObject
{
    private string _displayName = string.Empty;
    private string? _customIconPath;
    private bool _isPinned = true;
    private bool _isRunning;
    private bool _isActive;
    private int _sortOrder;
    private ImageSource? _iconSource;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string DisplayName
    {
        get => _displayName;
        set => SetProperty(ref _displayName, value);
    }

    public string ExecutablePath { get; set; } = string.Empty;

    public string Arguments { get; set; } = string.Empty;

    public string WorkingDirectory { get; set; } = string.Empty;

    public TaskbarAppType AppType { get; set; } = TaskbarAppType.Executable;

    public string? CustomIconPath
    {
        get => _customIconPath;
        set => SetProperty(ref _customIconPath, value);
    }

    public bool IsPinned
    {
        get => _isPinned;
        set => SetProperty(ref _isPinned, value);
    }

    public int SortOrder
    {
        get => _sortOrder;
        set => SetProperty(ref _sortOrder, value);
    }

    [JsonIgnore]
    public bool IsRunning
    {
        get => _isRunning;
        set => SetProperty(ref _isRunning, value);
    }

    [JsonIgnore]
    public bool IsActive
    {
        get => _isActive;
        set => SetProperty(ref _isActive, value);
    }

    [JsonIgnore]
    public ImageSource? IconSource
    {
        get => _iconSource;
        set => SetProperty(ref _iconSource, value);
    }
}

