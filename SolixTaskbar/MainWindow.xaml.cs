using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using SolixTaskbar.Models;
using SolixTaskbar.Services;
using SolixTaskbar.ViewModels;
using SolixTaskbar.Views;

namespace SolixTaskbar;

public partial class MainWindow : Window
{
    private const int HOTKEY_ID_TOGGLE_DOCK = 0x5101;
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint VK_H = 0x48;
    private const int WM_HOTKEY = 0x0312;

    private static readonly Duration HoverAnimDuration = new(TimeSpan.FromMilliseconds(110));
    private static readonly CubicEase HoverEase = new() { EasingMode = EasingMode.EaseOut };
    private readonly WifiService _wifiService;
    private readonly ISystemTrayService _systemTrayService;
    private readonly ISettingsService _settingsService;
    private readonly IIconCacheService _iconCacheService;
    private readonly IAppLauncherService _appLauncherService;
    private readonly BackgroundAppsService _backgroundAppsService;
    private readonly IWindowManagerService _windowManagerService;
    private WifiFlyoutWindow? _wifiFlyout;
    private VolumeFlyoutWindow? _volumeFlyout;
    private NotificationsFlyoutWindow? _notificationsFlyout;
    private StartMenuWindow? _startMenu;
    private BackgroundAppsFlyoutWindow? _backgroundAppsFlyout;
    private DispatcherTimer? _singleClickTimer;
    private TaskbarAppItem? _pendingClickItem;
    private HwndSource? _hwndSource;
    private bool _isManuallyHidden;
    private bool _isHiddenForFullscreen;

    public MainWindow(
        MainTaskbarViewModel viewModel,
        WifiService wifiService,
        ISystemTrayService systemTrayService,
        ISettingsService settingsService,
        IIconCacheService iconCacheService,
        IAppLauncherService appLauncherService,
        BackgroundAppsService backgroundAppsService,
        IWindowManagerService windowManagerService)
    {
        InitializeComponent();
        DataContext = viewModel;
        _wifiService = wifiService;
        _systemTrayService = systemTrayService;
        _settingsService = settingsService;
        _iconCacheService = iconCacheService;
        _appLauncherService = appLauncherService;
        _backgroundAppsService = backgroundAppsService;
        _windowManagerService = windowManagerService;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _settingsService.SettingsChanged += (_, _) =>
        {
            Dispatcher.BeginInvoke(PositionOnPrimaryMonitor);
        };
        _windowManagerService.WindowsChanged += (_, _) =>
        {
            Dispatcher.BeginInvoke(UpdateFullscreenVisibility);
        };
        RegisterToggleHotkey();
        PositionOnPrimaryMonitor();
        UpdateFullscreenVisibility();
    }

    protected override void OnClosed(EventArgs e)
    {
        UnregisterToggleHotkey();
        base.OnClosed(e);
    }

    private void RegisterToggleHotkey()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        _hwndSource = HwndSource.FromHwnd(handle);
        _hwndSource?.AddHook(WndProc);
        RegisterHotKey(handle, HOTKEY_ID_TOGGLE_DOCK, MOD_CONTROL | MOD_ALT, VK_H);
    }

    private void UnregisterToggleHotkey()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero)
        {
            UnregisterHotKey(handle, HOTKEY_ID_TOGGLE_DOCK);
        }

        if (_hwndSource is not null)
        {
            _hwndSource.RemoveHook(WndProc);
            _hwndSource = null;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID_TOGGLE_DOCK)
        {
            ToggleDockVisibility();
            handled = true;
        }

        return IntPtr.Zero;
    }

    private void ToggleDockVisibility()
    {
        if (Visibility == Visibility.Visible)
        {
            _isManuallyHidden = true;
            _isHiddenForFullscreen = false;
            CloseAllFlyouts();
            Visibility = Visibility.Hidden;
        }
        else
        {
            _isManuallyHidden = false;
            _isHiddenForFullscreen = false;
            Topmost = true;
            Visibility = Visibility.Visible;
            PositionOnPrimaryMonitor();
        }
    }

    private void HideSolixTaskbar_Click(object sender, RoutedEventArgs e)
    {
        _isManuallyHidden = true;
        _isHiddenForFullscreen = false;
        CloseAllFlyouts();
        Visibility = Visibility.Hidden;
    }

    private void UpdateFullscreenVisibility()
    {
        if (_isManuallyHidden)
        {
            return;
        }

        var isFullscreen = _windowManagerService.IsForegroundWindowFullscreen();
        if (isFullscreen && !_isHiddenForFullscreen)
        {
            _isHiddenForFullscreen = true;
            CloseAllFlyouts();
            Topmost = false;
            Visibility = Visibility.Hidden;
        }
        else if (!isFullscreen && _isHiddenForFullscreen)
        {
            _isHiddenForFullscreen = false;
            Topmost = true;
            Visibility = Visibility.Visible;
            PositionOnPrimaryMonitor();
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private void MainWindow_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        PositionOnPrimaryMonitor();
    }

    /// <summary>
    /// Positions the floating dock cleanly centered at the bottom of the primary monitor.
    /// Uses full screen bottom when the native Windows taskbar is hidden, or WorkArea otherwise.
    /// </summary>
    private void PositionOnPrimaryMonitor()
    {
        var hideNative = (DataContext as MainTaskbarViewModel)?.Settings.General.HideWindowsTaskbar == true;
        if (hideNative)
        {
            Left = (SystemParameters.PrimaryScreenWidth - ActualWidth) / 2.0;
            Top = SystemParameters.PrimaryScreenHeight - ActualHeight - 6;
            return;
        }

        var workArea = SystemParameters.WorkArea;
        Left = workArea.Left + (workArea.Width - ActualWidth) / 2.0;
        Top = workArea.Bottom - ActualHeight - 2;
    }

    /// <summary>
    /// Smooth magnification + lift effect ONLY on the currently hovered app icon.
    /// Driven purely by MouseEnter/MouseLeave (minimal CPU overhead, zero polling).
    /// </summary>
    private void DockItem_MouseEnter(object sender, MouseEventArgs e)
    {
        if (sender is not Button button || DataContext is not MainTaskbarViewModel vm)
        {
            return;
        }

        if (vm.Settings.Performance.LowResourceMode || !vm.Settings.Performance.AnimationsEnabled)
        {
            ApplyIconTransform(button, 1.0, 0.0, animate: false);
            return;
        }

        var intensity = Math.Clamp(vm.Settings.Appearance.AnimationIntensity, 0.0, 1.0);
        if (intensity <= 0.01)
        {
            return;
        }

        var targetScale = 1.0 + (0.42 * intensity);
        var targetLift = -14.0 * intensity;
        ApplyIconTransform(button, targetScale, targetLift, animate: true);
    }

    private void DockItem_MouseLeave(object sender, MouseEventArgs e)
    {
        if (sender is Button button)
        {
            ApplyIconTransform(button, 1.0, 0.0, animate: true);
        }
    }

    /// <summary>
    /// Single-click on a running app toggles minimize/restore/focus (like Windows taskbar).
    /// Single-click on a closed app launches immediately.
    /// Double-click always launches a new instance.
    /// </summary>
    private void DockItem_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Button { DataContext: TaskbarAppItem item }
            || DataContext is not MainTaskbarViewModel vm)
        {
            return;
        }

        if (e.ClickCount == 2)
        {
            _singleClickTimer?.Stop();
            _pendingClickItem = null;
            vm.LaunchAppCommand.Execute(item);
            e.Handled = true;
            return;
        }

        // Closed app: launch immediately with zero delay.
        if (!item.IsRunning)
        {
            vm.LaunchAppCommand.Execute(item);
            e.Handled = true;
            return;
        }

        // Running app: brief delay lets double-click cancel minimize/focus toggle.
        _pendingClickItem = item;
        _singleClickTimer ??= new DispatcherTimer(DispatcherPriority.Input)
        {
            Interval = TimeSpan.FromMilliseconds(220)
        };
        _singleClickTimer.Stop();
        _singleClickTimer.Tick -= OnSingleClickTimerTick;
        _singleClickTimer.Tick += OnSingleClickTimerTick;
        _singleClickTimer.Start();
        e.Handled = true;
    }

    private void OnSingleClickTimerTick(object? sender, EventArgs e)
    {
        _singleClickTimer?.Stop();
        var item = _pendingClickItem;
        _pendingClickItem = null;

        if (item is not null && DataContext is MainTaskbarViewModel vm)
        {
            vm.ActivateOrLaunchAppCommand.Execute(item);
        }
    }

    private void CloseAllFlyouts()
    {
        _wifiFlyout?.Close();
        _wifiFlyout = null;
        _volumeFlyout?.Close();
        _volumeFlyout = null;
        _notificationsFlyout?.Close();
        _notificationsFlyout = null;
        _startMenu?.Close();
        _startMenu = null;
        _backgroundAppsFlyout?.Close();
        _backgroundAppsFlyout = null;
    }

    private void BackgroundAppsButton_Click(object sender, RoutedEventArgs e)
    {
        if (_backgroundAppsFlyout is not null && _backgroundAppsFlyout.IsVisible)
        {
            CloseAllFlyouts();
            return;
        }

        CloseAllFlyouts();
        _backgroundAppsFlyout = new BackgroundAppsFlyoutWindow(_backgroundAppsService, _settingsService)
        {
            Owner = this
        };
        _backgroundAppsFlyout.Closed += (_, _) => _backgroundAppsFlyout = null;
        _backgroundAppsFlyout.PositionAboveDock(new Rect(Left, Top, ActualWidth, ActualHeight));
        _backgroundAppsFlyout.Show();
        _backgroundAppsFlyout.Activate();
    }

    private void StartButton_Click(object sender, RoutedEventArgs e)
    {
        if (_startMenu is not null && _startMenu.IsVisible)
        {
            CloseAllFlyouts();
            return;
        }

        CloseAllFlyouts();
        var openSettings = () =>
        {
            if (DataContext is MainTaskbarViewModel vm)
            {
                vm.OpenSettingsCommand.Execute(null);
            }
        };

        _startMenu = new StartMenuWindow(_settingsService, _iconCacheService, _appLauncherService, openSettings)
        {
            Owner = this
        };
        _startMenu.Closed += (_, _) => _startMenu = null;
        _startMenu.PositionAboveDock(new Rect(Left, Top, ActualWidth, ActualHeight));
        _startMenu.Show();
        _startMenu.Activate();
    }

    private void StartButton_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is MainTaskbarViewModel vm)
        {
            vm.OpenSettingsCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void WifiButton_Click(object sender, RoutedEventArgs e)
    {
        if (_wifiFlyout is not null && _wifiFlyout.IsVisible)
        {
            CloseAllFlyouts();
            return;
        }

        CloseAllFlyouts();

        _wifiFlyout = new WifiFlyoutWindow(_wifiService)
        {
            Owner = this
        };
        _wifiFlyout.Closed += (_, _) => _wifiFlyout = null;
        _wifiFlyout.PositionAboveDock(new Rect(Left, Top, ActualWidth, ActualHeight));
        _wifiFlyout.Show();
        _wifiFlyout.Activate();
    }

    private void VolumeButton_Click(object sender, RoutedEventArgs e)
    {
        if (_volumeFlyout is not null && _volumeFlyout.IsVisible)
        {
            CloseAllFlyouts();
            return;
        }

        CloseAllFlyouts();

        _volumeFlyout = new VolumeFlyoutWindow(_systemTrayService)
        {
            Owner = this
        };
        _volumeFlyout.Closed += (_, _) => _volumeFlyout = null;
        _volumeFlyout.PositionAboveDock(new Rect(Left, Top, ActualWidth, ActualHeight));
        _volumeFlyout.Show();
        _volumeFlyout.Activate();
    }

    private void NotificationsButton_Click(object sender, RoutedEventArgs e)
    {
        if (_notificationsFlyout is not null && _notificationsFlyout.IsVisible)
        {
            CloseAllFlyouts();
            return;
        }

        CloseAllFlyouts();

        var openSettings = () =>
        {
            if (DataContext is MainTaskbarViewModel vm)
            {
                vm.OpenSettingsCommand.Execute(null);
            }
        };

        _notificationsFlyout = new NotificationsFlyoutWindow(_systemTrayService, openSettings)
        {
            Owner = this
        };
        _notificationsFlyout.Closed += (_, _) => _notificationsFlyout = null;
        _notificationsFlyout.PositionAboveDock(new Rect(Left, Top, ActualWidth, ActualHeight));
        _notificationsFlyout.Show();
        _notificationsFlyout.Activate();
    }

    private void NetworkButton_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is MainTaskbarViewModel vm)
        {
            vm.OpenNetworkCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void VolumeButton_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is MainTaskbarViewModel vm)
        {
            vm.OpenSoundSettingsCommand.Execute(null);
            e.Handled = true;
        }
    }

    private static void ApplyIconTransform(Button button, double scale, double liftY, bool animate)
    {
        // WPF freezes TransformGroup instances declared inside a DataTemplate.
        // Replace once with a mutable per-button instance before animating.
        if (button.RenderTransform is not TransformGroup group
            || group.IsFrozen
            || group.Children.Count < 2
            || group.Children[0].IsFrozen
            || group.Children[1].IsFrozen)
        {
            var newGroup = new TransformGroup();
            newGroup.Children.Add(new ScaleTransform(1.0, 1.0));
            newGroup.Children.Add(new TranslateTransform(0.0, 0.0));
            button.RenderTransform = newGroup;
            group = newGroup;
        }

        if (group.Children[0] is not ScaleTransform scaleTransform
            || group.Children[1] is not TranslateTransform translateTransform)
        {
            return;
        }

        if (!animate)
        {
            scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            translateTransform.BeginAnimation(TranslateTransform.YProperty, null);
            scaleTransform.ScaleX = scale;
            scaleTransform.ScaleY = scale;
            translateTransform.Y = liftY;
            return;
        }

        scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(scale, HoverAnimDuration) { EasingFunction = HoverEase });
        scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(scale, HoverAnimDuration) { EasingFunction = HoverEase });
        translateTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(liftY, HoverAnimDuration) { EasingFunction = HoverEase });
    }
}
