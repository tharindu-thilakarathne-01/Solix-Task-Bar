using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SolixTaskbar.Models;
using SolixTaskbar.Services;

namespace SolixTaskbar.Views;

public partial class BackgroundAppsFlyoutWindow : Window
{
    private readonly BackgroundAppsService _backgroundAppsService;
    private readonly ISettingsService _settingsService;
    private bool _isClosing;

    public BackgroundAppsFlyoutWindow(
        BackgroundAppsService backgroundAppsService,
        ISettingsService settingsService)
    {
        InitializeComponent();
        _backgroundAppsService = backgroundAppsService;
        _settingsService = settingsService;
        Loaded += (_, _) => LoadApps();
    }

    public void PositionAboveDock(Rect dockBounds)
    {
        var workArea = SystemParameters.WorkArea;
        var desiredLeft = dockBounds.Right - Width - 90;
        Left = Math.Clamp(desiredLeft, workArea.Left + 8, workArea.Right - Width - 8);
        Top = Math.Max(workArea.Top + 8, dockBounds.Top - Height + 24);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        if (Owner is not null)
        {
            var workArea = SystemParameters.WorkArea;
            var desiredLeft = Owner.Left + Owner.ActualWidth - ActualWidth - 90;
            Left = Math.Clamp(desiredLeft, workArea.Left + 8, workArea.Right - ActualWidth - 8);
            Top = Math.Max(workArea.Top + 8, Owner.Top + 26 - ActualHeight);
        }
    }

    private void LoadApps()
    {
        var apps = _backgroundAppsService.GetBackgroundApps();
        IconsGrid.ItemsSource = apps;
        EmptyText.Visibility = apps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AppIcon_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: BackgroundAppItem item })
        {
            _backgroundAppsService.OpenOrFocusApp(item);
            SafeClose();
        }
    }

    private void ContextOpen_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: BackgroundAppItem item })
        {
            _backgroundAppsService.OpenOrFocusApp(item);
            SafeClose();
        }
    }

    private void ContextLocation_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: BackgroundAppItem item })
        {
            _backgroundAppsService.OpenLocation(item);
            SafeClose();
        }
    }

    private async void ContextPin_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: BackgroundAppItem item })
        {
            return;
        }

        var exists = _settingsService.Current.PinnedApps
            .Any(a => a.ExecutablePath.Equals(item.ExecutablePath, StringComparison.OrdinalIgnoreCase));
        if (!exists)
        {
            _settingsService.Current.PinnedApps.Add(new TaskbarAppItem
            {
                DisplayName = item.Name,
                ExecutablePath = item.ExecutablePath,
                WorkingDirectory = Path.GetDirectoryName(item.ExecutablePath) ?? string.Empty,
                AppType = TaskbarAppType.Executable,
                IsPinned = true,
                SortOrder = _settingsService.Current.PinnedApps.Count
            });
            await _settingsService.SaveAsync(_settingsService.Current).ConfigureAwait(true);
        }

        SafeClose();
    }

    private void ContextClose_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: BackgroundAppItem item })
        {
            _backgroundAppsService.CloseApp(item);
            SafeClose();
        }
    }

    private void Window_Deactivated(object sender, EventArgs e) => SafeClose();

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            SafeClose();
        }
    }

    private void SafeClose()
    {
        if (_isClosing)
        {
            return;
        }

        _isClosing = true;
        Close();
    }
}

