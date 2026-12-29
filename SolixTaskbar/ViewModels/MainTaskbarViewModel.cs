using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using SolixTaskbar.Core;
using SolixTaskbar.Models;
using SolixTaskbar.Services;

namespace SolixTaskbar.ViewModels;

/// <summary>
/// ViewModel for the floating Solix Taskbar dock window.
/// Manages pinned apps, minimized windows, system status (Wi-Fi, sound, battery, notifications),
/// and clock updates on a single lightweight low-frequency timer.
/// </summary>
public sealed class MainTaskbarViewModel : ObservableObject, IDisposable
{
    private readonly ISettingsService _settingsService;
    private readonly IIconCacheService _iconCacheService;
    private readonly IAppLauncherService _appLauncherService;
    private readonly ISystemTrayService _systemTrayService;
    private readonly IWindowManagerService _windowManagerService;
    private readonly ILoggerService _logger;
    private readonly DispatcherTimer _refreshTimer;
    private readonly DispatcherTimer _windowEventDebounceTimer;

    private string _timeText = string.Empty;
    private string _dateText = string.Empty;
    private NetworkKind _networkKind = NetworkKind.Disconnected;
    private string _networkTooltip = "Checking network...";
    private int _volumePercent;
    private bool _isMuted;
    private string _volumeTooltip = "Sound";
    private bool _hasBattery;
    private string _batteryText = string.Empty;
    private Action? _openSettingsAction;

    public ObservableCollection<TaskbarAppItem> PinnedApps { get; } = [];
    public ObservableCollection<RunningWindowItem> MinimizedApps { get; } = [];
    public ObservableCollection<RunningWindowItem> UnpinnedRunningApps { get; } = [];

    public bool HasMinimizedApps => MinimizedApps.Count > 0;
    public bool HasUnpinnedRunningApps => UnpinnedRunningApps.Count > 0;

    public string TimeText
    {
        get => _timeText;
        private set => SetProperty(ref _timeText, value);
    }

    public string DateText
    {
        get => _dateText;
        private set => SetProperty(ref _dateText, value);
    }

    public bool IsWifiConnected => _networkKind == NetworkKind.Wifi;
    public bool IsEthernetConnected => _networkKind == NetworkKind.Ethernet;
    public bool IsDisconnected => _networkKind == NetworkKind.Disconnected;

    public string NetworkTooltip
    {
        get => _networkTooltip;
        private set => SetProperty(ref _networkTooltip, value);
    }

    public int VolumePercent
    {
        get => _volumePercent;
        private set => SetProperty(ref _volumePercent, value);
    }

    public bool IsMuted
    {
        get => _isMuted;
        private set => SetProperty(ref _isMuted, value);
    }

    public string VolumeTooltip
    {
        get => _volumeTooltip;
        private set => SetProperty(ref _volumeTooltip, value);
    }

    public bool HasBattery
    {
        get => _hasBattery;
        private set => SetProperty(ref _hasBattery, value);
    }

    public string BatteryText
    {
        get => _batteryText;
        private set => SetProperty(ref _batteryText, value);
    }

    public AppSettings Settings => _settingsService.Current;

    // Live appearance properties driven by Control Center -> Appearance settings & themes
    public CornerRadius DockCornerRadius => new(Math.Clamp(Settings.Appearance.CornerRadius, 0, 28));

    public Brush DockBackgroundBrush
    {
        get
        {
            var baseColor = TryParseHexColor(Settings.Appearance.CustomDockColorHex)
                ?? Settings.Appearance.Theme switch
                {
                    AppTheme.Light => Color.FromRgb(0xF2, 0xF5, 0xFA),
                    AppTheme.FullGlass => Color.FromRgb(0xFF, 0xFF, 0xFF),
                    AppTheme.Midnight => Color.FromRgb(0x07, 0x09, 0x0E),
                    AppTheme.Ocean => Color.FromRgb(0x0C, 0x1E, 0x3A),
                    _ => Color.FromRgb(0x11, 0x16, 0x22)
                };

            var alpha = (byte)Math.Round(Math.Clamp(Settings.Appearance.Transparency, 0.08, 1.0) * 255.0);
            var brush = new SolidColorBrush(Color.FromArgb(alpha, baseColor.R, baseColor.G, baseColor.B));
            brush.Freeze();
            return brush;
        }
    }

    public Brush DockBorderBrush
    {
        get
        {
            var color = Settings.Appearance.Theme switch
            {
                AppTheme.Light => Color.FromArgb(0x40, 0x11, 0x18, 0x27),
                AppTheme.FullGlass => Color.FromArgb(0x58, 0xFF, 0xFF, 0xFF),
                AppTheme.Ocean => Color.FromArgb(0x55, 0x38, 0xBD, 0xF8),
                AppTheme.Midnight => Color.FromArgb(0x38, 0x3B, 0x82, 0xF6),
                _ => Color.FromArgb(0xFF, 0x24, 0x2B, 0x3D)
            };
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }

    public Brush DockTextPrimaryBrush
    {
        get
        {
            var color = Settings.Appearance.Theme == AppTheme.Light
                ? Color.FromRgb(0x11, 0x18, 0x27)
                : Color.FromRgb(0xF4, 0xF6, 0xFA);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }

    public Brush DockTextSecondaryBrush
    {
        get
        {
            var color = Settings.Appearance.Theme == AppTheme.Light
                ? Color.FromRgb(0x4B, 0x55, 0x63)
                : Color.FromRgb(0xA7, 0xB0, 0xC0);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }

    public Brush DockIconStrokeBrush
    {
        get
        {
            var color = Settings.Appearance.Theme == AppTheme.Light
                ? Color.FromRgb(0x1F, 0x29, 0x37)
                : Color.FromRgb(0xE2, 0xE8, 0xF0);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }

    public Brush IconFrameBackgroundBrush
    {
        get
        {
            if (!Settings.Appearance.ShowIconFrame)
            {
                return Brushes.Transparent;
            }

            var custom = TryParseHexColor(Settings.Appearance.CustomIconFrameColorHex);
            var color = custom.HasValue
                ? Color.FromArgb(0x4D, custom.Value.R, custom.Value.G, custom.Value.B)
                : Settings.Appearance.Theme == AppTheme.Light
                    ? Color.FromArgb(0x1C, 0x11, 0x18, 0x27)
                    : Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }

    public Brush IconFrameBorderBrush
    {
        get
        {
            if (!Settings.Appearance.ShowIconFrame)
            {
                return Brushes.Transparent;
            }

            var custom = TryParseHexColor(Settings.Appearance.CustomIconFrameColorHex);
            var color = custom.HasValue
                ? Color.FromArgb(0x88, custom.Value.R, custom.Value.G, custom.Value.B)
                : Settings.Appearance.Theme == AppTheme.Light
                    ? Color.FromArgb(0x28, 0x11, 0x18, 0x27)
                    : Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }

    public Brush IconFrameRunningBackgroundBrush
    {
        get
        {
            if (!Settings.Appearance.ShowIconFrame)
            {
                return Brushes.Transparent;
            }

            var custom = TryParseHexColor(Settings.Appearance.CustomIconFrameColorHex);
            var color = custom.HasValue
                ? Color.FromArgb(0x70, custom.Value.R, custom.Value.G, custom.Value.B)
                : Color.FromArgb(0x30, 0x3B, 0x82, 0xF6);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }

    public Brush IconFrameRunningBorderBrush
    {
        get
        {
            if (!Settings.Appearance.ShowIconFrame)
            {
                return Brushes.Transparent;
            }

            var custom = TryParseHexColor(Settings.Appearance.CustomIconFrameColorHex);
            var color = custom.HasValue
                ? Color.FromArgb(0xCC, custom.Value.R, custom.Value.G, custom.Value.B)
                : Color.FromArgb(0x66, 0x60, 0xA5, 0xFA);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }

    public Thickness IconFrameBorderThickness => Settings.Appearance.ShowIconFrame
        ? new Thickness(1)
        : new Thickness(0);

    public bool ShowRunningIndicator => Settings.Appearance.ShowRunningIndicator;

    public Brush RunningIndicatorBrush
    {
        get
        {
            var custom = TryParseHexColor(Settings.Appearance.CustomRunningIndicatorColorHex);
            var color = custom ?? Color.FromRgb(0x2F, 0x7C, 0xF6);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }

    public Brush StartButtonFrameBackgroundBrush
    {
        get
        {
            if (!Settings.Appearance.ShowStartButtonFrame)
            {
                return Brushes.Transparent;
            }

            var custom = TryParseHexColor(Settings.Appearance.CustomStartButtonColorHex);
            var color = custom.HasValue
                ? Color.FromArgb(0x45, custom.Value.R, custom.Value.G, custom.Value.B)
                : Color.FromRgb(0x1C, 0x24, 0x38);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }

    public Brush StartButtonFrameBorderBrush
    {
        get
        {
            if (!Settings.Appearance.ShowStartButtonFrame)
            {
                return Brushes.Transparent;
            }

            var custom = TryParseHexColor(Settings.Appearance.CustomStartButtonColorHex);
            var color = custom.HasValue
                ? Color.FromArgb(0x88, custom.Value.R, custom.Value.G, custom.Value.B)
                : Color.FromArgb(0x33, 0x4B, 0x82, 0xF6);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }

    public Thickness StartButtonFrameBorderThickness => Settings.Appearance.ShowStartButtonFrame
        ? new Thickness(1)
        : new Thickness(0);

    public Brush StartButtonLogoBrush
    {
        get
        {
            var custom = TryParseHexColor(Settings.Appearance.CustomStartButtonColorHex);
            var color = custom ?? Color.FromRgb(0x60, 0xA5, 0xFA);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }

    private static Color? TryParseHexColor(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return null;
        }

        try
        {
            var normalized = hex.Trim();
            if (!normalized.StartsWith('#'))
            {
                normalized = "#" + normalized;
            }

            var converted = ColorConverter.ConvertFromString(normalized);
            return converted is Color c ? c : null;
        }
        catch
        {
            return null;
        }
    }

    public double DockIconImageSize => Math.Clamp(Settings.Appearance.IconSize, 20, 48);

    public double DockItemSize => Math.Clamp(Settings.Appearance.IconSize + 10, 32, 58);

    public Thickness DockPadding
    {
        get
        {
            var extraHeight = Math.Max(0, Settings.Appearance.TaskbarHeight - DockItemSize);
            var padY = Math.Clamp(extraHeight / 2.0, 4, 22);
            return new Thickness(14, padY, 14, padY);
        }
    }

    public RelayCommand OpenSettingsCommand { get; }
    public AsyncRelayCommand LaunchAppCommand { get; }
    public AsyncRelayCommand ActivateOrLaunchAppCommand { get; }
    public RelayCommand RunAppAsAdminCommand { get; }
    public RelayCommand OpenAppLocationCommand { get; }
    public RelayCommand CloseAppCommand { get; }
    public AsyncRelayCommand UnpinAppCommand { get; }
    public RelayCommand RestoreWindowCommand { get; }
    public RelayCommand ToggleRunningWindowCommand { get; }
    public RelayCommand CloseRunningWindowCommand { get; }
    public AsyncRelayCommand PinRunningWindowCommand { get; }
    public RelayCommand OpenAvailableNetworksCommand { get; }
    public RelayCommand OpenNetworkCommand { get; }
    public RelayCommand ToggleMuteCommand { get; }
    public RelayCommand OpenSoundSettingsCommand { get; }
    public RelayCommand OpenNotificationsCommand { get; }
    public RelayCommand OpenTaskManagerCommand { get; }
    public RelayCommand ShowDesktopCommand { get; }
    public RelayCommand OpenWindowsTaskbarSettingsCommand { get; }
    public AsyncRelayCommand ToggleHideWindowsTaskbarCommand { get; }
    public RelayCommand RestoreWindowsTaskbarCommand { get; }
    public RelayCommand ExitAppCommand { get; }

    public string ToggleHideTaskbarMenuText => Settings.General.HideWindowsTaskbar
        ? "Show Windows Taskbar"
        : "Hide Windows Taskbar";

    public MainTaskbarViewModel(
        ISettingsService settingsService,
        IIconCacheService iconCacheService,
        IAppLauncherService appLauncherService,
        ISystemTrayService systemTrayService,
        IWindowManagerService windowManagerService,
        ILoggerService logger)
    {
        _settingsService = settingsService;
        _iconCacheService = iconCacheService;
        _appLauncherService = appLauncherService;
        _systemTrayService = systemTrayService;
        _windowManagerService = windowManagerService;
        _logger = logger;

        OpenSettingsCommand = new RelayCommand(() => _openSettingsAction?.Invoke());
        LaunchAppCommand = new AsyncRelayCommand(LaunchAppAsync);
        ActivateOrLaunchAppCommand = new AsyncRelayCommand(ActivateOrLaunchAppAsync);
        RunAppAsAdminCommand = new RelayCommand(RunAppAsAdmin);
        OpenAppLocationCommand = new RelayCommand(OpenAppLocation);
        CloseAppCommand = new RelayCommand(CloseApp);
        UnpinAppCommand = new AsyncRelayCommand(UnpinAppAsync);
        RestoreWindowCommand = new RelayCommand(param =>
        {
            if (param is RunningWindowItem win)
            {
                _windowManagerService.RestoreAndFocusWindow(win.Handle);
                RefreshMinimizedApps();
            }
        });
        ToggleRunningWindowCommand = new RelayCommand(param =>
        {
            if (param is RunningWindowItem win)
            {
                _windowManagerService.ToggleMinimizeOrFocusWindow(win.Handle);
                RefreshMinimizedApps();
            }
        });
        CloseRunningWindowCommand = new RelayCommand(param =>
        {
            if (param is RunningWindowItem win)
            {
                _windowManagerService.CloseWindow(win.Handle);
                UnpinnedRunningApps.Remove(win);
                OnPropertyChanged(nameof(HasUnpinnedRunningApps));
            }
        });
        PinRunningWindowCommand = new AsyncRelayCommand(PinRunningWindowAsync);
        OpenAvailableNetworksCommand = new RelayCommand(() => _systemTrayService.OpenAvailableNetworks());
        OpenNetworkCommand = new RelayCommand(() => _systemTrayService.OpenNetworkSettings());
        ToggleMuteCommand = new RelayCommand(() =>
        {
            _systemTrayService.ToggleMute();
            RefreshSystemStatus();
        });
        OpenSoundSettingsCommand = new RelayCommand(() => _systemTrayService.OpenSoundSettings());
        OpenNotificationsCommand = new RelayCommand(() => _systemTrayService.OpenNotifications());
        OpenTaskManagerCommand = new RelayCommand(() => SafeStartProcess("taskmgr.exe"));
        ShowDesktopCommand = new RelayCommand(TriggerShowDesktop);
        OpenWindowsTaskbarSettingsCommand = new RelayCommand(() => SafeStartProcess("ms-settings:taskbar"));
        ToggleHideWindowsTaskbarCommand = new AsyncRelayCommand(ToggleHideWindowsTaskbarAsync);
        RestoreWindowsTaskbarCommand = new RelayCommand(() =>
        {
            _settingsService.Current.General.HideWindowsTaskbar = false;
            _windowManagerService.RestoreWindowsTaskbar();
            OnPropertyChanged(nameof(ToggleHideTaskbarMenuText));
            _ = _settingsService.SaveAsync(_settingsService.Current);
        });
        ExitAppCommand = new RelayCommand(() => Application.Current?.Shutdown());

        _settingsService.SettingsChanged += (_, _) => RunOnUiThread(() =>
        {
            OnPropertyChanged(nameof(Settings));
            OnPropertyChanged(nameof(ToggleHideTaskbarMenuText));
            OnPropertyChanged(nameof(DockCornerRadius));
            OnPropertyChanged(nameof(DockBackgroundBrush));
            OnPropertyChanged(nameof(DockBorderBrush));
            OnPropertyChanged(nameof(DockTextPrimaryBrush));
            OnPropertyChanged(nameof(DockTextSecondaryBrush));
            OnPropertyChanged(nameof(DockIconStrokeBrush));
            OnPropertyChanged(nameof(IconFrameBackgroundBrush));
            OnPropertyChanged(nameof(IconFrameBorderBrush));
            OnPropertyChanged(nameof(IconFrameRunningBackgroundBrush));
            OnPropertyChanged(nameof(IconFrameRunningBorderBrush));
            OnPropertyChanged(nameof(IconFrameBorderThickness));
            OnPropertyChanged(nameof(ShowRunningIndicator));
            OnPropertyChanged(nameof(RunningIndicatorBrush));
            OnPropertyChanged(nameof(StartButtonFrameBackgroundBrush));
            OnPropertyChanged(nameof(StartButtonFrameBorderBrush));
            OnPropertyChanged(nameof(StartButtonFrameBorderThickness));
            OnPropertyChanged(nameof(StartButtonLogoBrush));
            OnPropertyChanged(nameof(DockIconImageSize));
            OnPropertyChanged(nameof(DockItemSize));
            OnPropertyChanged(nameof(DockPadding));
            SyncPinnedApps();
            UpdateTimerInterval();
        });

        // Debounced event-driven refresh (80ms) for instant open/close/minimize updates at minimal CPU cost.
        _windowEventDebounceTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(80)
        };
        _windowEventDebounceTimer.Tick += (_, _) =>
        {
            _windowEventDebounceTimer.Stop();
            RefreshMinimizedApps();
        };

        _systemTrayService.StatusChanged += (_, _) => RunOnUiThread(RefreshSystemStatus);
        _windowManagerService.WindowsChanged += (_, _) => RunOnUiThread(() =>
        {
            _windowEventDebounceTimer.Stop();
            _windowEventDebounceTimer.Start();
        });

        _systemTrayService.Initialize();
        _windowManagerService.StartTracking();

        UpdateClock();
        SyncPinnedApps();
        RefreshSystemStatus();
        RefreshMinimizedApps();

        // Single lightweight timer for clock + minimized windows + volume snapshot.
        _refreshTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = GetConfiguredInterval()
        };
        _refreshTimer.Tick += (_, _) =>
        {
            UpdateClock();
            RefreshSystemStatus();
            RefreshMinimizedApps();
        };
        _refreshTimer.Start();
    }

    public void AttachOpenSettingsHandler(Action handler)
    {
        _openSettingsAction = handler;
    }

    public void SyncPinnedApps()
    {
        PinnedApps.Clear();
        foreach (var app in _settingsService.Current.PinnedApps.OrderBy(a => a.SortOrder))
        {
            if (app.IconSource is null)
            {
                var iconPath = !string.IsNullOrWhiteSpace(app.CustomIconPath)
                    ? app.CustomIconPath
                    : app.ExecutablePath;
                app.IconSource = _iconCacheService.GetIcon(iconPath, 48);
            }

            PinnedApps.Add(app);
        }

        _logger.Debug(nameof(MainTaskbarViewModel), $"Synced {PinnedApps.Count} pinned app(s) to taskbar dock.");
    }

    private void RefreshSystemStatus()
    {
        var snapshot = _systemTrayService.CaptureStatus();
        _networkKind = snapshot.NetworkKind;
        OnPropertyChanged(nameof(IsWifiConnected));
        OnPropertyChanged(nameof(IsEthernetConnected));
        OnPropertyChanged(nameof(IsDisconnected));
        NetworkTooltip = snapshot.NetworkTooltip;

        VolumePercent = snapshot.VolumePercent;
        IsMuted = snapshot.IsMuted;
        VolumeTooltip = snapshot.IsMuted
            ? "Muted (Click for volume • Right-click for settings)"
            : $"Volume: {snapshot.VolumePercent}% (Click for volume • Right-click for settings)";

        HasBattery = snapshot.HasBattery;
        BatteryText = snapshot.HasBattery
            ? $"{snapshot.BatteryPercent}%{(snapshot.IsCharging ? " ⚡" : string.Empty)}"
            : string.Empty;
    }

    private void RefreshMinimizedApps()
    {
        var allOpen = _windowManagerService.GetMinimizedOrRunningWindows(minimizedOnly: false);

        // Update running state on pinned dock apps so open apps show a subtle lifted indicator.
        foreach (var pinned in PinnedApps)
        {
            var match = allOpen.Any(w =>
                (!string.IsNullOrWhiteSpace(w.ExecutablePath)
                    && w.ExecutablePath.Equals(pinned.ExecutablePath, StringComparison.OrdinalIgnoreCase))
                || (!string.IsNullOrWhiteSpace(pinned.DisplayName)
                    && w.Title.Contains(pinned.DisplayName, StringComparison.OrdinalIgnoreCase)));
            pinned.IsRunning = match;
        }

        // Track currently open apps that are NOT pinned so they appear dynamically on the dock
        // and disappear automatically when closed.
        var unpinnedList = new List<RunningWindowItem>();
        var seenUnpinned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var win in allOpen)
        {
            var isPinned = PinnedApps.Any(p =>
                (!string.IsNullOrWhiteSpace(win.ExecutablePath)
                    && win.ExecutablePath.Equals(p.ExecutablePath, StringComparison.OrdinalIgnoreCase))
                || (!string.IsNullOrWhiteSpace(p.DisplayName)
                    && win.Title.Contains(p.DisplayName, StringComparison.OrdinalIgnoreCase)));

            if (isPinned)
            {
                continue;
            }

            var dedupKey = !string.IsNullOrWhiteSpace(win.ExecutablePath)
                ? win.ExecutablePath
                : win.Handle.ToString();
            if (seenUnpinned.Add(dedupKey))
            {
                unpinnedList.Add(win);
            }
        }

        var unpinnedChanged = unpinnedList.Count != UnpinnedRunningApps.Count;
        if (!unpinnedChanged)
        {
            for (var i = 0; i < unpinnedList.Count; i++)
            {
                if (unpinnedList[i].Handle != UnpinnedRunningApps[i].Handle)
                {
                    unpinnedChanged = true;
                    break;
                }
            }
        }

        if (unpinnedChanged)
        {
            UnpinnedRunningApps.Clear();
            foreach (var u in unpinnedList)
            {
                UnpinnedRunningApps.Add(u);
            }
            OnPropertyChanged(nameof(HasUnpinnedRunningApps));
        }

        var items = allOpen.Where(w => w.IsMinimized).ToList();

        // Skip rebuilding if window handles haven't changed (prevents unnecessary UI allocations).
        if (items.Count == MinimizedApps.Count)
        {
            var same = true;
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i].Handle != MinimizedApps[i].Handle)
                {
                    same = false;
                    break;
                }
            }

            if (same)
            {
                return;
            }
        }

        MinimizedApps.Clear();
        foreach (var item in items)
        {
            MinimizedApps.Add(item);
        }

        OnPropertyChanged(nameof(HasMinimizedApps));
    }

    private void RunAppAsAdmin(object? parameter)
    {
        if (parameter is not TaskbarAppItem item || string.IsNullOrWhiteSpace(item.ExecutablePath))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = item.ExecutablePath,
                Arguments = item.Arguments ?? string.Empty,
                UseShellExecute = true,
                Verb = "runas"
            });
        }
        catch (Exception ex)
        {
            _logger.Debug(nameof(MainTaskbarViewModel), $"Run as admin cancelled/failed: {ex.Message}");
        }
    }

    private void CloseApp(object? parameter)
    {
        if (parameter is not TaskbarAppItem item)
        {
            return;
        }

        var existingWindow = FindMatchingWindow(item);
        if (existingWindow is not null)
        {
            _windowManagerService.CloseWindow(existingWindow.Handle);
            item.IsRunning = false;
            RefreshMinimizedApps();
        }
    }

    private void OpenAppLocation(object? parameter)
    {
        if (parameter is not TaskbarAppItem item)
        {
            return;
        }

        if (!_appLauncherService.OpenContainingFolder(item, out var error) && !string.IsNullOrWhiteSpace(error))
        {
            MessageBox.Show(error, AppConstants.AppName, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async Task PinRunningWindowAsync(object? parameter)
    {
        if (parameter is not RunningWindowItem win
            || string.IsNullOrWhiteSpace(win.ExecutablePath)
            || !System.IO.File.Exists(win.ExecutablePath))
        {
            return;
        }

        var exists = _settingsService.Current.PinnedApps
            .Any(a => a.ExecutablePath.Equals(win.ExecutablePath, StringComparison.OrdinalIgnoreCase));
        if (exists)
        {
            return;
        }

        var name = System.IO.Path.GetFileNameWithoutExtension(win.ExecutablePath);
        _settingsService.Current.PinnedApps.Add(new TaskbarAppItem
        {
            DisplayName = name,
            ExecutablePath = win.ExecutablePath,
            WorkingDirectory = System.IO.Path.GetDirectoryName(win.ExecutablePath) ?? string.Empty,
            AppType = TaskbarAppType.Executable,
            IsPinned = true,
            SortOrder = _settingsService.Current.PinnedApps.Count
        });
        await _settingsService.SaveAsync(_settingsService.Current).ConfigureAwait(true);
        RefreshMinimizedApps();
    }

    private async Task ToggleHideWindowsTaskbarAsync()
    {
        var newHideState = !_settingsService.Current.General.HideWindowsTaskbar;
        _settingsService.Current.General.HideWindowsTaskbar = newHideState;
        _windowManagerService.SetWindowsTaskbarVisible(!newHideState);
        OnPropertyChanged(nameof(ToggleHideTaskbarMenuText));
        await _settingsService.SaveAsync(_settingsService.Current).ConfigureAwait(true);
    }

    private async Task UnpinAppAsync(object? parameter)
    {
        if (parameter is not TaskbarAppItem item)
        {
            return;
        }

        var confirm = MessageBox.Show(
            $"Unpin '{item.DisplayName}' from Solix Taskbar?\n\nThe original application will NOT be deleted.",
            AppConstants.AppName,
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        _settingsService.Current.PinnedApps.RemoveAll(a => a.Id == item.Id);
        await _settingsService.SaveAsync(_settingsService.Current).ConfigureAwait(true);
    }

    private static void SafeStartProcess(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true });
        }
        catch
        {
            // Ignore shell launch failures safely.
        }
    }

    private static void TriggerShowDesktop()
    {
        const byte VK_LWIN = 0x5B;
        const byte VK_D = 0x44;
        const uint KEYEVENTF_KEYUP = 0x0002;
        keybd_event(VK_LWIN, 0, 0, UIntPtr.Zero);
        keybd_event(VK_D, 0, 0, UIntPtr.Zero);
        keybd_event(VK_D, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        keybd_event(VK_LWIN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    private async Task ActivateOrLaunchAppAsync(object? parameter)
    {
        if (parameter is not TaskbarAppItem item)
        {
            return;
        }

        var existingWindow = FindMatchingWindow(item);
        if (existingWindow is not null)
        {
            _windowManagerService.ToggleMinimizeOrFocusWindow(existingWindow.Handle);
            RefreshMinimizedApps();
            return;
        }

        await LaunchAppAsync(item).ConfigureAwait(true);
    }

    private RunningWindowItem? FindMatchingWindow(TaskbarAppItem item)
    {
        var allOpen = _windowManagerService.GetMinimizedOrRunningWindows(minimizedOnly: false);
        return allOpen.FirstOrDefault(w =>
            (!string.IsNullOrWhiteSpace(w.ExecutablePath)
                && w.ExecutablePath.Equals(item.ExecutablePath, StringComparison.OrdinalIgnoreCase))
            || (!string.IsNullOrWhiteSpace(item.DisplayName)
                && w.Title.Contains(item.DisplayName, StringComparison.OrdinalIgnoreCase)));
    }

    private async Task LaunchAppAsync(object? parameter)
    {
        if (parameter is not TaskbarAppItem item)
        {
            return;
        }

        var (success, error) = await _appLauncherService.LaunchAsync(item).ConfigureAwait(true);
        if (!success && !string.IsNullOrWhiteSpace(error))
        {
            MessageBox.Show(error, AppConstants.AppName, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void UpdateClock()
    {
        var now = DateTime.Now;
        TimeText = now.ToString("HH:mm");
        DateText = now.ToString("ddd, MMM d");
    }

    private TimeSpan GetConfiguredInterval()
    {
        var seconds = _settingsService.Current.Performance.LowResourceMode
            ? Math.Max(10, _settingsService.Current.Performance.SystemPollIntervalSeconds)
            : Math.Clamp(_settingsService.Current.Performance.SystemPollIntervalSeconds, 3, 30);
        return TimeSpan.FromSeconds(seconds);
    }

    private void UpdateTimerInterval()
    {
        _refreshTimer.Interval = GetConfiguredInterval();
    }

    private static void RunOnUiThread(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            dispatcher.Invoke(action);
            return;
        }

        action();
    }

    public void Dispose()
    {
        _windowEventDebounceTimer.Stop();
        _refreshTimer.Stop();
        _systemTrayService.Shutdown();
        _windowManagerService.StopTracking();
    }
}
