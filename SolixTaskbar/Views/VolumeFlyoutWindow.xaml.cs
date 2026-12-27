using System.Windows;
using System.Windows.Input;
using SolixTaskbar.Services;

namespace SolixTaskbar.Views;

public partial class VolumeFlyoutWindow : Window
{
    private readonly ISystemTrayService _systemTrayService;
    private bool _suppressSliderEvent;
    private bool _isClosing;

    public VolumeFlyoutWindow(ISystemTrayService systemTrayService)
    {
        InitializeComponent();
        _systemTrayService = systemTrayService;
        Loaded += (_, _) => SyncFromSystem();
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

    private void SyncFromSystem()
    {
        var status = _systemTrayService.CaptureStatus();
        _suppressSliderEvent = true;
        VolumeSlider.Value = status.VolumePercent;
        _suppressSliderEvent = false;
        UpdateLabels(status.VolumePercent, status.IsMuted);
    }

    private void UpdateLabels(int volumePercent, bool isMuted)
    {
        VolumePercentText.Text = isMuted ? "Muted" : $"{volumePercent}%";
        VolumeStatusText.Text = isMuted ? "Audio output is muted" : "Master Output Volume";
        UnmutedIcon.Visibility = isMuted ? Visibility.Collapsed : Visibility.Visible;
        MutedIcon.Visibility = isMuted ? Visibility.Visible : Visibility.Collapsed;
        QuickMuteButton.Content = isMuted ? "Unmute" : "Mute";
    }

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressSliderEvent || !IsLoaded)
        {
            return;
        }

        var value = (int)Math.Round(e.NewValue);
        _systemTrayService.SetMasterVolume(value);
        UpdateLabels(value, isMuted: value == 0);
    }

    private void MuteButton_Click(object sender, RoutedEventArgs e)
    {
        _systemTrayService.ToggleMute();
        SyncFromSystem();
    }

    private void VolumeMixer_Click(object sender, RoutedEventArgs e)
    {
        _systemTrayService.OpenVolumeMixer();
        SafeClose();
    }

    private void SoundSettings_Click(object sender, RoutedEventArgs e)
    {
        _systemTrayService.OpenSoundSettings();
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

