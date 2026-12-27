using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SolixTaskbar.Models;
using SolixTaskbar.Services;

namespace SolixTaskbar.Views;

public partial class HiddenAppsFlyoutWindow : Window
{
    private readonly IWindowManagerService _windowManagerService;
    private readonly ISettingsService _settingsService;
    private bool _isClosing;

    public HiddenAppsFlyoutWindow(
        IWindowManagerService windowManagerService,
        ISettingsService settingsService)
    {
        InitializeComponent();
        _windowManagerService = windowManagerService;
        _settingsService = settingsService;
        Loaded += (_, _) => RefreshList();
    }

    public void PositionAboveDock(Rect dockBounds)
    {
        var workArea = SystemParameters.WorkArea;
        var desiredLeft = dockBounds.Right - Width - 40;
        Left = Math.Clamp(desiredLeft, workArea.Left + 8, workArea.Right - Width - 8);
        Top = Math.Max(workArea.Top + 8, dockBounds.Top - Height + 24);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        if (Owner is not null)
        {
            var workArea = SystemParameters.WorkArea;
            var desiredLeft = Owner.Left + Owner.ActualWidth - ActualWidth - 40;
            Left = Math.Clamp(desiredLeft, workArea.Left + 8, workArea.Right - ActualWidth - 8);
            Top = Math.Max(workArea.Top + 8, Owner.Top + 26 - ActualHeight);
        }
    }

    private void RefreshList()
    {
        var showAll = ShowAllToggle.IsChecked == true;
        var items = _windowManagerService.GetMinimizedOrRunningWindows(minimizedOnly: !showAll);
        AppsList.ItemsSource = items;
        EmptyText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SubtitleText.Text = showAll
            ? $"{items.Count} open window(s)"
            : $"{items.Count} minimized window(s)";
    }

    private void ShowAllToggle_Click(object sender, RoutedEventArgs e)
    {
        RefreshList();
    }

    private void OpenButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: RunningWindowItem item })
        {
            _windowManagerService.RestoreAndFocusWindow(item.Handle);
            SafeClose();
        }
    }

    private async void PinButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: RunningWindowItem item })
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(item.ExecutablePath) || !File.Exists(item.ExecutablePath))
        {
            SubtitleText.Text = "Cannot pin this system window.";
            return;
        }

        var exists = _settingsService.Current.PinnedApps
            .Any(a => a.ExecutablePath.Equals(item.ExecutablePath, StringComparison.OrdinalIgnoreCase));

        if (exists)
        {
            SubtitleText.Text = "Already pinned on the taskbar.";
            return;
        }

        var name = Path.GetFileNameWithoutExtension(item.ExecutablePath);
        _settingsService.Current.PinnedApps.Add(new TaskbarAppItem
        {
            DisplayName = name,
            ExecutablePath = item.ExecutablePath,
            WorkingDirectory = Path.GetDirectoryName(item.ExecutablePath) ?? string.Empty,
            AppType = TaskbarAppType.Executable,
            IsPinned = true,
            SortOrder = _settingsService.Current.PinnedApps.Count
        });

        await _settingsService.SaveAsync(_settingsService.Current).ConfigureAwait(true);
        SubtitleText.Text = $"Pinned '{name}' to taskbar!";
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

