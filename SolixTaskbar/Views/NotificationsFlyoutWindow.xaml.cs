using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using SolixTaskbar.Services;

namespace SolixTaskbar.Views;

public partial class NotificationsFlyoutWindow : Window
{
    private readonly ISystemTrayService _systemTrayService;
    private readonly Action _openControlCenter;
    private bool _isClosing;

    public NotificationsFlyoutWindow(ISystemTrayService systemTrayService, Action openControlCenter)
    {
        InitializeComponent();
        _systemTrayService = systemTrayService;
        _openControlCenter = openControlCenter;
        Loaded += (_, _) => PopulateStatus();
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

    private void PopulateStatus()
    {
        DateHeaderText.Text = DateTime.Now.ToString("dddd, MMMM d");
        var status = _systemTrayService.CaptureStatus();
        NetworkSummaryText.Text = status.NetworkTooltip;
        VolumeSummaryText.Text = status.IsMuted
            ? "Sound: Muted"
            : $"Sound: {status.VolumePercent}%";

        if (status.HasBattery)
        {
            BatterySummaryText.Visibility = Visibility.Visible;
            BatterySummaryText.Text = $"Battery: {status.BatteryPercent}%{(status.IsCharging ? " (Charging)" : string.Empty)}";
        }
    }

    private void ActionCenter_Click(object sender, RoutedEventArgs e)
    {
        _systemTrayService.OpenNotifications();
        SafeClose();
    }

    private void FocusAssist_Click(object sender, RoutedEventArgs e)
    {
        OpenUri("ms-settings:quiethours");
        SafeClose();
    }

    private void NotificationSettings_Click(object sender, RoutedEventArgs e)
    {
        OpenUri("ms-settings:notifications");
        SafeClose();
    }

    private void ControlCenter_Click(object sender, RoutedEventArgs e)
    {
        _openControlCenter();
        SafeClose();
    }

    private static void OpenUri(string uri)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = uri, UseShellExecute = true });
        }
        catch
        {
            // Ignore shell launch errors safely.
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

