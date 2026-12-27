using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SolixTaskbar.Models;
using SolixTaskbar.Services;

namespace SolixTaskbar.Views;

public partial class WifiFlyoutWindow : Window
{
    private readonly WifiService _wifiService;
    private bool _isClosing;

    public WifiFlyoutWindow(WifiService wifiService)
    {
        InitializeComponent();
        _wifiService = wifiService;
        Loaded += async (_, _) => await RefreshAsync();
    }

    public void PositionAboveDock(Rect dockBounds)
    {
        var workArea = SystemParameters.WorkArea;
        var desiredLeft = dockBounds.Right - Width + 4;
        Left = Math.Clamp(desiredLeft, workArea.Left + 8, workArea.Right - Width - 8);
        Top = Math.Max(workArea.Top + 8, dockBounds.Top - Height + 24);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        if (Owner is not null)
        {
            var workArea = SystemParameters.WorkArea;
            var desiredLeft = Owner.Left + Owner.ActualWidth - ActualWidth - 4;
            Left = Math.Clamp(desiredLeft, workArea.Left + 8, workArea.Right - ActualWidth - 8);
            Top = Math.Max(workArea.Top + 8, Owner.Top + 26 - ActualHeight);
        }
    }

    private async Task RefreshAsync()
    {
        StatusText.Text = "Scanning networks...";
        var (connectedSsid, networks) = await _wifiService.ScanAsync().ConfigureAwait(true);

        NetworksList.ItemsSource = networks;

        if (!string.IsNullOrWhiteSpace(connectedSsid))
        {
            StatusText.Text = $"Connected to {connectedSsid}";
            StatusDot.Fill = (Brush)FindResource("SolixOnlineBrush");
        }
        else
        {
            StatusText.Text = networks.Count > 0 ? $"{networks.Count} network(s) available" : "Not connected";
            StatusDot.Fill = (Brush)FindResource("SolixWarningBrush");
        }
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        await RefreshAsync();
    }

    private async void ActionButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: WifiNetworkItem item })
        {
            return;
        }

        if (item.IsConnected)
        {
            StatusText.Text = $"Disconnecting from {item.Ssid}...";
            await _wifiService.DisconnectAsync().ConfigureAwait(true);
            await Task.Delay(500);
            await RefreshAsync();
        }
        else
        {
            StatusText.Text = $"Connecting to {item.Ssid}...";
            var (ok, message) = await _wifiService.ConnectAsync(item.Ssid).ConfigureAwait(true);
            StatusText.Text = message;
            if (!ok)
            {
                WifiService.OpenSettingsUri("ms-availablenetworks:");
                SafeClose();
                return;
            }

            await Task.Delay(900);
            await RefreshAsync();
        }
    }

    private void NativeFlyout_Click(object sender, RoutedEventArgs e)
    {
        WifiService.OpenSettingsUri("ms-availablenetworks:");
        SafeClose();
    }

    private void Hotspot_Click(object sender, RoutedEventArgs e)
    {
        WifiService.OpenSettingsUri("ms-settings:network-mobilehotspot");
        SafeClose();
    }

    private void Airplane_Click(object sender, RoutedEventArgs e)
    {
        WifiService.OpenSettingsUri("ms-settings:network-airplanemode");
        SafeClose();
    }

    private void NetworkSettings_Click(object sender, RoutedEventArgs e)
    {
        WifiService.OpenSettingsUri("ms-settings:network-wifi");
        SafeClose();
    }

    private void Window_Deactivated(object sender, EventArgs e)
    {
        SafeClose();
    }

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

