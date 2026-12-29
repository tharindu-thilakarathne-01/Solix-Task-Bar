using System.Windows.Media;
using SolixTaskbar.Models;

namespace SolixTaskbar.Services;

public interface ISettingsService
{
    AppSettings Current { get; }
    event EventHandler<AppSettings>? SettingsChanged;
    Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default);
    Task<AppSettings> ResetToDefaultsAsync(CancellationToken cancellationToken = default);
    bool TryRestoreBackup(out AppSettings? restored);
}

public interface IAppLauncherService
{
    Task<(bool Success, string? ErrorMessage)> LaunchAsync(TaskbarAppItem item, CancellationToken cancellationToken = default);
    bool OpenContainingFolder(TaskbarAppItem item, out string? errorMessage);
}

public interface IApplicationManagerService
{
    IReadOnlyList<TaskbarAppItem> GetPinnedApps();
    Task AddAppAsync(TaskbarAppItem item);
    Task RemoveAppAsync(string appId);
    Task ReorderAppsAsync(IReadOnlyList<string> orderedIds);
    Task UpdateAppAsync(TaskbarAppItem item);
}

public interface IIconCacheService : IDisposable
{
    ImageSource? GetIcon(string path, int targetSize = 32);
    void Invalidate(string path);
    void Clear();
    int CachedCount { get; }
}

public interface IWindowManagerService : IDisposable
{
    event EventHandler? WindowsChanged;
    void StartTracking();
    void StopTracking();
    bool IsTracking { get; }
    IReadOnlyList<RunningWindowItem> GetMinimizedOrRunningWindows(bool minimizedOnly = true);
    void RestoreAndFocusWindow(IntPtr handle);
    void ToggleMinimizeOrFocusWindow(IntPtr handle);
    void CloseWindow(IntPtr handle);
    bool IsForegroundWindowFullscreen();
    void SetWindowsTaskbarVisible(bool visible);
    void RestoreWindowsTaskbar();
}

public interface ISystemTrayService : IDisposable
{
    bool IsInitialized { get; }
    event EventHandler? StatusChanged;
    void Initialize();
    void Shutdown();
    SystemStatusSnapshot CaptureStatus();
    void ToggleMute();
    void SetMasterVolume(int percent);
    void OpenAvailableNetworks();
    void OpenNetworkSettings();
    void OpenSoundSettings();
    void OpenVolumeMixer();
    void OpenNotifications();
}

public interface IPerformanceService : IDisposable
{
    PerformanceSnapshot CaptureSnapshot();
}

public interface IStartupService
{
    bool IsStartupEnabled();
    void SetStartupEnabled(bool enabled);
}

