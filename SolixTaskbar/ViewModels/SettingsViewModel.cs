using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using Microsoft.Win32;
using SolixTaskbar.Core;
using SolixTaskbar.Models;
using SolixTaskbar.Services;

namespace SolixTaskbar.ViewModels;

public enum SettingsPage
{
    Applications = 0,
    Appearance = 1,
    Performance = 2,
    Recovery = 3,
    General = 4,
    About = 5
}

public sealed class SettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settingsService;
    private readonly IIconCacheService _iconCacheService;
    private readonly IComponentCheckerService _componentCheckerService;
    private readonly IPerformanceService _performanceService;
    private readonly IWindowManagerService _windowManagerService;
    private readonly IStartupService _startupService;
    private readonly UpdateService _updateService;
    private readonly ILoggerService _logger;

    private SettingsPage _activePage = SettingsPage.Applications;
    private string _searchQuery = string.Empty;
    private string _statusMessage = "Ready";
    private string _updateStatusText = "Click 'Check for Updates' to check the latest release.";
    private bool _hasUpdateAvailable;
    private string? _updateDownloadUrl;
    private bool _isCheckingComponents;
    private PerformanceSnapshot? _latestSnapshot;

    public ObservableCollection<TaskbarAppItem> VisibleApps { get; } = [];
    public ObservableCollection<ComponentRequirement> Components { get; } = [];

    public SettingsPage ActivePage
    {
        get => _activePage;
        set
        {
            if (SetProperty(ref _activePage, value))
            {
                OnPropertyChanged(nameof(PageTitle));
                OnPropertyChanged(nameof(IsApplicationsPage));
                OnPropertyChanged(nameof(IsAppearancePage));
                OnPropertyChanged(nameof(IsPerformancePage));
                OnPropertyChanged(nameof(IsRecoveryPage));
                OnPropertyChanged(nameof(IsGeneralPage));
                OnPropertyChanged(nameof(IsAboutPage));

                if (value == SettingsPage.Performance)
                {
                    RefreshPerformance();
                }
            }
        }
    }

    public string PageTitle => ActivePage switch
    {
        SettingsPage.Applications => "Pinned Applications",
        SettingsPage.Appearance => "Appearance",
        SettingsPage.Performance => "Performance Monitor",
        SettingsPage.Recovery => "Windows Safety & Recovery",
        SettingsPage.General => "General",
        SettingsPage.About => "About Solix Taskbar",
        _ => "Settings"
    };

    public bool IsApplicationsPage => ActivePage == SettingsPage.Applications;
    public bool IsAppearancePage => ActivePage == SettingsPage.Appearance;
    public bool IsPerformancePage => ActivePage == SettingsPage.Performance;
    public bool IsRecoveryPage => ActivePage == SettingsPage.Recovery;
    public bool IsGeneralPage => ActivePage == SettingsPage.General;
    public bool IsAboutPage => ActivePage == SettingsPage.About;

    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            if (SetProperty(ref _searchQuery, value))
            {
                RebuildVisibleApps();
            }
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public bool IsCheckingComponents
    {
        get => _isCheckingComponents;
        set => SetProperty(ref _isCheckingComponents, value);
    }

    public int PinnedAppCount => _settingsService.Current.PinnedApps.Count;

    public AppSettings Settings => _settingsService.Current;

    public PerformanceSnapshot? LatestSnapshot
    {
        get => _latestSnapshot;
        private set => SetProperty(ref _latestSnapshot, value);
    }

    public string AboutAppName => ProtectedMetadata.AppName;
    public string AboutDeveloper => ProtectedMetadata.Developer;
    public string AboutCopyright => ProtectedMetadata.Copyright;
    public string AboutSummary => ProtectedMetadata.Summary;
    public string AboutIntegrityText => ProtectedMetadata.IsIntegrityValid ? "Verified" : "Modified Build Detected";
    public string AppVersionText => $"Version {AppConstants.AppVersion}";
    public string OsVersionText => $"Windows 10/11 (Build {Environment.OSVersion.Version.Build})";
    public string ArchitectureText => RuntimeInformation.ProcessArchitecture.ToString();
    public string RuntimeText => $".NET {Environment.Version.Major} LTS (WPF)";

    public string UpdateStatusText
    {
        get => _updateStatusText;
        private set => SetProperty(ref _updateStatusText, value);
    }

    public bool HasUpdateAvailable
    {
        get => _hasUpdateAvailable;
        private set => SetProperty(ref _hasUpdateAvailable, value);
    }

    public RelayCommand NavigateCommand { get; }
    public AsyncRelayCommand AddAppCommand { get; }
    public AsyncRelayCommand RemoveAppCommand { get; }
    public AsyncRelayCommand SaveSettingsCommand { get; }
    public AsyncRelayCommand ResetAppearanceCommand { get; }
    public AsyncRelayCommand CheckComponentsCommand { get; }
    public AsyncRelayCommand InstallComponentCommand { get; }
    public RelayCommand OpenDownloadUrlCommand { get; }
    public RelayCommand RefreshPerformanceCommand { get; }
    public RelayCommand RestoreWindowsTaskbarCommand { get; }
    public AsyncRelayCommand CheckForUpdatesCommand { get; }
    public RelayCommand DownloadUpdateCommand { get; }
    public RelayCommand OpenDataFolderCommand { get; }
    public RelayCommand OpenLogsFolderCommand { get; }
    public RelayCommand OpenGitHubCommand { get; }

    public SettingsViewModel(
        ISettingsService settingsService,
        IIconCacheService iconCacheService,
        IComponentCheckerService componentCheckerService,
        IPerformanceService performanceService,
        IWindowManagerService windowManagerService,
        IStartupService startupService,
        UpdateService updateService,
        ILoggerService logger)
    {
        _settingsService = settingsService;
        _iconCacheService = iconCacheService;
        _componentCheckerService = componentCheckerService;
        _performanceService = performanceService;
        _windowManagerService = windowManagerService;
        _startupService = startupService;
        _updateService = updateService;
        _logger = logger;

        // Keep checkbox synchronized with the actual Windows Startup Registry state.
        _settingsService.Current.General.StartWithWindows = _startupService.IsStartupEnabled();

        NavigateCommand = new RelayCommand(param =>
        {
            if (param is string key && Enum.TryParse<SettingsPage>(key, true, out var page))
            {
                ActivePage = page;
            }
        });

        AddAppCommand = new AsyncRelayCommand(AddAppAsync, onError: HandleError);
        RemoveAppCommand = new AsyncRelayCommand(RemoveAppAsync, onError: HandleError);
        SaveSettingsCommand = new AsyncRelayCommand(SaveSettingsAsync, onError: HandleError);
        ResetAppearanceCommand = new AsyncRelayCommand(ResetAppearanceAsync, onError: HandleError);
        CheckComponentsCommand = new AsyncRelayCommand(CheckComponentsAsync, onError: HandleError);
        InstallComponentCommand = new AsyncRelayCommand(InstallComponentAsync, onError: HandleError);
        OpenDownloadUrlCommand = new RelayCommand(param =>
        {
            if (param is ComponentRequirement comp)
            {
                _componentCheckerService.OpenOfficialDownloadPage(comp);
                StatusMessage = $"Opened official download page for {comp.Name}.";
            }
        });
        RefreshPerformanceCommand = new RelayCommand(RefreshPerformance);
        RestoreWindowsTaskbarCommand = new RelayCommand(() =>
        {
            _settingsService.Current.General.HideWindowsTaskbar = false;
            _windowManagerService.RestoreWindowsTaskbar();
            _ = _settingsService.SaveAsync(_settingsService.Current);
            StatusMessage = "Windows 10 taskbar restored and verified visible.";
        });
        CheckForUpdatesCommand = new AsyncRelayCommand(CheckForUpdatesAsync, onError: HandleError);
        DownloadUpdateCommand = new RelayCommand(() =>
        {
            if (!string.IsNullOrWhiteSpace(_updateDownloadUrl))
            {
                UpdateService.OpenDownloadUrl(_updateDownloadUrl);
            }
        });
        OpenDataFolderCommand = new RelayCommand(() => OpenFolderSafe(AppConstants.DataDirectory));
        OpenLogsFolderCommand = new RelayCommand(() => OpenFolderSafe(AppConstants.LogsDirectory));
        OpenGitHubCommand = new RelayCommand(() => UpdateService.OpenDownloadUrl(AppConstants.DeveloperGitHubUrl));

        RebuildVisibleApps();
        RefreshPerformance();
    }

    private void RebuildVisibleApps()
    {
        VisibleApps.Clear();
        var query = SearchQuery.Trim();
        var items = _settingsService.Current.PinnedApps
            .OrderBy(a => a.SortOrder)
            .Where(a => string.IsNullOrEmpty(query)
                || a.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
                || a.ExecutablePath.Contains(query, StringComparison.OrdinalIgnoreCase));

        foreach (var item in items)
        {
            if (item.IconSource is null)
            {
                var iconPath = !string.IsNullOrWhiteSpace(item.CustomIconPath)
                    ? item.CustomIconPath
                    : item.ExecutablePath;
                item.IconSource = _iconCacheService.GetIcon(iconPath, 48);
            }

            VisibleApps.Add(item);
        }

        OnPropertyChanged(nameof(PinnedAppCount));
    }

    private async Task AddAppAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select Application or Shortcut",
            Filter = "Applications & Shortcuts (*.exe;*.lnk)|*.exe;*.lnk|Executables (*.exe)|*.exe|Shortcuts (*.lnk)|*.lnk|All Files (*.*)|*.*"
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var path = dialog.FileName;
        var name = Path.GetFileNameWithoutExtension(path);
        var type = Path.GetExtension(path).Equals(".lnk", StringComparison.OrdinalIgnoreCase)
            ? TaskbarAppType.Shortcut
            : TaskbarAppType.Executable;

        var newItem = new TaskbarAppItem
        {
            DisplayName = name,
            ExecutablePath = path,
            WorkingDirectory = Path.GetDirectoryName(path) ?? string.Empty,
            AppType = type,
            IsPinned = true,
            SortOrder = _settingsService.Current.PinnedApps.Count
        };

        _settingsService.Current.PinnedApps.Add(newItem);
        await _settingsService.SaveAsync(_settingsService.Current).ConfigureAwait(true);
        RebuildVisibleApps();
        StatusMessage = $"Added '{name}' to Solix Taskbar.";
    }

    private async Task RemoveAppAsync(object? parameter)
    {
        if (parameter is not TaskbarAppItem item)
        {
            return;
        }

        var confirm = MessageBox.Show(
            $"Remove '{item.DisplayName}' from Solix Taskbar?\n\nThe original application and files will NOT be deleted.",
            AppConstants.AppName,
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        _settingsService.Current.PinnedApps.RemoveAll(a => a.Id == item.Id);
        await _settingsService.SaveAsync(_settingsService.Current).ConfigureAwait(true);
        RebuildVisibleApps();
        StatusMessage = $"Removed '{item.DisplayName}' from taskbar.";
    }

    private async Task SaveSettingsAsync()
    {
        await _settingsService.SaveAsync(_settingsService.Current).ConfigureAwait(true);
        _startupService.SetStartupEnabled(_settingsService.Current.General.StartWithWindows);
        _windowManagerService.SetWindowsTaskbarVisible(!_settingsService.Current.General.HideWindowsTaskbar);
        StatusMessage = _settingsService.Current.General.HideWindowsTaskbar
            ? "Settings saved. Original Windows taskbar is now hidden (auto-restores on exit)."
            : "Settings saved. Original Windows taskbar is visible.";
    }

    private async Task ResetAppearanceAsync()
    {
        var appearance = _settingsService.Current.Appearance;
        appearance.TaskbarHeight = 52;
        appearance.IconSize = 30;
        appearance.CornerRadius = 16;
        appearance.Transparency = 0.88;
        appearance.AnimationIntensity = 0.6;

        OnPropertyChanged(nameof(Settings));
        await _settingsService.SaveAsync(_settingsService.Current).ConfigureAwait(true);
        StatusMessage = "Appearance reset to default values.";
    }

    public async Task CheckComponentsAsync()
    {
        IsCheckingComponents = true;
        StatusMessage = "Checking installed runtimes and components...";
        try
        {
            var results = await _componentCheckerService.CheckAllAsync().ConfigureAwait(true);
            Components.Clear();
            foreach (var r in results)
            {
                Components.Add(r);
            }

            var missing = results.Count(c => c.Status == ComponentStatus.Missing);
            StatusMessage = missing == 0
                ? "All required components are ready."
                : $"{missing} required component(s) missing. You can install them below.";
        }
        finally
        {
            IsCheckingComponents = false;
        }
    }

    private async Task InstallComponentAsync(object? parameter)
    {
        if (parameter is not ComponentRequirement component || component.IsBusy)
        {
            return;
        }

        var confirm = MessageBox.Show(
            $"Install '{component.Name}' using Windows Package Manager (winget)?",
            AppConstants.AppName,
            MessageBoxButton.YesNo,
            MessageBoxImage.Information);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        component.IsBusy = true;
        StatusMessage = $"Installing {component.Name}...";
        try
        {
            var (_, message) = await _componentCheckerService.InstallViaWingetAsync(component).ConfigureAwait(true);
            StatusMessage = message;
            await CheckComponentsAsync().ConfigureAwait(true);
        }
        finally
        {
            component.IsBusy = false;
        }
    }

    private async Task CheckForUpdatesAsync()
    {
        UpdateStatusText = "Checking for updates...";
        HasUpdateAvailable = false;
        var result = await _updateService.CheckForUpdatesAsync().ConfigureAwait(true);
        UpdateStatusText = result.Message;
        HasUpdateAvailable = result.UpdateAvailable;
        _updateDownloadUrl = result.DownloadUrl;
        StatusMessage = result.Message;
    }

    private static void OpenFolderSafe(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = $"\"{path}\"", UseShellExecute = true });
        }
        catch
        {
            // Ignore shell failures safely.
        }
    }

    private void RefreshPerformance()
    {
        LatestSnapshot = _performanceService.CaptureSnapshot();
    }

    private void HandleError(Exception ex)
    {
        _logger.Error(nameof(SettingsViewModel), "Command failed.", ex);
        StatusMessage = $"Error: {ex.Message}";
    }
}

