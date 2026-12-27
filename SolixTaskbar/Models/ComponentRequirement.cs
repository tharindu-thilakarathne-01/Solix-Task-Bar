using SolixTaskbar.Core;

namespace SolixTaskbar.Models;

public enum ComponentStatus
{
    Checking = 0,
    Installed = 1,
    Missing = 2,
    Optional = 3
}

/// <summary>
/// Represents a Windows runtime, driver, or supporting component checked by Solix Taskbar.
/// </summary>
public sealed class ComponentRequirement : ObservableObject
{
    private ComponentStatus _status = ComponentStatus.Checking;
    private string _statusText = "Checking...";
    private string _detectedVersion = string.Empty;
    private bool _isBusy;

    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string? WingetPackageId { get; init; }
    public string OfficialDownloadUrl { get; init; } = string.Empty;
    public bool IsRequired { get; init; }

    public ComponentStatus Status
    {
        get => _status;
        set
        {
            if (SetProperty(ref _status, value))
            {
                OnPropertyChanged(nameof(NeedsAction));
                OnPropertyChanged(nameof(IsInstalled));
            }
        }
    }

    public string StatusText
    {
        get => _statusText;
        set => SetProperty(ref _statusText, value);
    }

    public string DetectedVersion
    {
        get => _detectedVersion;
        set => SetProperty(ref _detectedVersion, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        set => SetProperty(ref _isBusy, value);
    }

    public bool IsInstalled => Status == ComponentStatus.Installed;
    public bool NeedsAction => Status is ComponentStatus.Missing or ComponentStatus.Optional;
}

