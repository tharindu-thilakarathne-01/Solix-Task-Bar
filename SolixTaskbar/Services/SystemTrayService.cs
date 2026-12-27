using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using SolixTaskbar.Core;

namespace SolixTaskbar.Services;

public enum NetworkKind
{
    Disconnected = 0,
    Wifi = 1,
    Ethernet = 2
}

public sealed record SystemStatusSnapshot(
    NetworkKind NetworkKind,
    string NetworkTooltip,
    int VolumePercent,
    bool IsMuted,
    bool HasBattery,
    int BatteryPercent,
    bool IsCharging);

/// <summary>
/// Lightweight native Windows 10 system integration service:
/// - Network / Wi-Fi status (event-driven via NetworkChange)
/// - Master volume & mute control (Core Audio COM interop, zero NuGet deps)
/// - Battery status where available (Win32 GetSystemPowerStatus)
/// - Quick actions for Network, Sound, and Action Center Notifications
/// </summary>
public sealed class SystemTrayService : ISystemTrayService
{
    private readonly ILoggerService _logger;
    private bool _isInitialized;

    public bool IsInitialized => _isInitialized;

    public event EventHandler? StatusChanged;

    public SystemTrayService(ILoggerService logger)
    {
        _logger = logger;
    }

    public void Initialize()
    {
        if (_isInitialized)
        {
            return;
        }

        _isInitialized = true;
        NetworkChange.NetworkAvailabilityChanged += OnNetworkChanged;
        NetworkChange.NetworkAddressChanged += OnNetworkChanged;
        _logger.Info(nameof(SystemTrayService), "System status integration initialized.");
    }

    public void Shutdown()
    {
        if (!_isInitialized)
        {
            return;
        }

        NetworkChange.NetworkAvailabilityChanged -= OnNetworkChanged;
        NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
        _isInitialized = false;
    }

    public void Dispose() => Shutdown();

    private void OnNetworkChanged(object? sender, EventArgs e)
    {
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    public SystemStatusSnapshot CaptureStatus()
    {
        var (netKind, netTooltip) = ReadNetworkStatus();
        var (volume, isMuted) = ReadMasterVolume();
        var (hasBattery, batteryPct, isCharging) = ReadBatteryStatus();
        return new SystemStatusSnapshot(netKind, netTooltip, volume, isMuted, hasBattery, batteryPct, isCharging);
    }

    public void ToggleMute()
    {
        try
        {
            var endpoint = GetDefaultAudioEndpoint();
            if (endpoint is null)
            {
                return;
            }

            try
            {
                endpoint.GetMute(out var muted);
                endpoint.SetMute(!muted, Guid.Empty);
                StatusChanged?.Invoke(this, EventArgs.Empty);
            }
            finally
            {
                Marshal.ReleaseComObject(endpoint);
            }
        }
        catch (Exception ex)
        {
            _logger.Debug(nameof(SystemTrayService), $"ToggleMute failed: {ex.Message}");
        }
    }

    public void SetMasterVolume(int percent)
    {
        try
        {
            var endpoint = GetDefaultAudioEndpoint();
            if (endpoint is null)
            {
                return;
            }

            try
            {
                var scalar = Math.Clamp(percent, 0, 100) / 100f;
                var ctx = Guid.Empty;
                endpoint.SetMasterVolumeLevelScalar(scalar, ref ctx);
                if (percent > 0)
                {
                    endpoint.SetMute(false, Guid.Empty);
                }
                StatusChanged?.Invoke(this, EventArgs.Empty);
            }
            finally
            {
                Marshal.ReleaseComObject(endpoint);
            }
        }
        catch (Exception ex)
        {
            _logger.Debug(nameof(SystemTrayService), $"SetMasterVolume failed: {ex.Message}");
        }
    }

    public void OpenVolumeMixer()
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = "sndvol.exe", UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _logger.Debug(nameof(SystemTrayService), $"OpenVolumeMixer failed: {ex.Message}");
            OpenSoundSettings();
        }
    }

    public void OpenAvailableNetworks() => OpenUri("ms-availablenetworks:");

    public void OpenNetworkSettings() => OpenUri("ms-settings:network-wifi");

    public void OpenSoundSettings() => OpenUri("ms-settings:sound");

    public void OpenNotifications()
    {
        try
        {
            // Trigger Windows 10 Action Center (Win + A)
            const byte VK_LWIN = 0x5B;
            const byte VK_A = 0x41;
            const uint KEYEVENTF_KEYUP = 0x0002;

            keybd_event(VK_LWIN, 0, 0, UIntPtr.Zero);
            keybd_event(VK_A, 0, 0, UIntPtr.Zero);
            keybd_event(VK_A, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            keybd_event(VK_LWIN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }
        catch (Exception ex)
        {
            _logger.Debug(nameof(SystemTrayService), $"Action Center shortcut failed: {ex.Message}");
            OpenUri("ms-settings:notifications");
        }
    }

    private void OpenUri(string uri)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = uri, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _logger.Debug(nameof(SystemTrayService), $"Failed opening '{uri}': {ex.Message}");
        }
    }

    private static (NetworkKind Kind, string Tooltip) ReadNetworkStatus()
    {
        try
        {
            var interfaces = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up
                    && n.NetworkInterfaceType != NetworkInterfaceType.Loopback
                    && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                .ToList();

            var wifi = interfaces.FirstOrDefault(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211);
            if (wifi is not null)
            {
                return (NetworkKind.Wifi, $"Wi-Fi: Connected ({wifi.Name})");
            }

            var ethernet = interfaces.FirstOrDefault(n => n.NetworkInterfaceType == NetworkInterfaceType.Ethernet);
            if (ethernet is not null)
            {
                return (NetworkKind.Ethernet, $"Ethernet: Connected ({ethernet.Name})");
            }

            if (interfaces.Count > 0)
            {
                return (NetworkKind.Wifi, $"Connected ({interfaces[0].Name})");
            }

            return (NetworkKind.Disconnected, "No Internet / Disconnected");
        }
        catch
        {
            return (NetworkKind.Disconnected, "Network status unavailable");
        }
    }

    private static (int VolumePercent, bool IsMuted) ReadMasterVolume()
    {
        try
        {
            var endpoint = GetDefaultAudioEndpoint();
            if (endpoint is null)
            {
                return (0, false);
            }

            try
            {
                endpoint.GetMasterVolumeLevelScalar(out var level);
                endpoint.GetMute(out var muted);
                return ((int)Math.Round(Math.Clamp(level, 0f, 1f) * 100f), muted);
            }
            finally
            {
                Marshal.ReleaseComObject(endpoint);
            }
        }
        catch
        {
            return (0, false);
        }
    }

    private static (bool HasBattery, int Percent, bool IsCharging) ReadBatteryStatus()
    {
        try
        {
            if (!GetSystemPowerStatus(out var status))
            {
                return (false, 0, false);
            }

            // 128 = No system battery
            if ((status.BatteryFlag & 128) != 0 || status.BatteryLifePercent > 100)
            {
                return (false, 0, false);
            }

            return (true, status.BatteryLifePercent, status.ACLineStatus == 1);
        }
        catch
        {
            return (false, 0, false);
        }
    }

    private static IAudioEndpointVolume? GetDefaultAudioEndpoint()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        try
        {
            // eRender = 0, eMultimedia = 1
            var hr = enumerator.GetDefaultAudioEndpoint(0, 1, out var device);
            if (hr != 0 || device is null)
            {
                return null;
            }

            try
            {
                var iid = typeof(IAudioEndpointVolume).GUID;
                device.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out var obj);
                return obj as IAudioEndpointVolume;
            }
            finally
            {
                Marshal.ReleaseComObject(device);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(enumerator);
        }
    }

    #region Native Win32 & Core Audio COM Interop

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator { }

    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IntPtr ppDevices);
        [PreserveSig]
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
    }

    [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
    }

    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IntPtr pNotify);
        int UnregisterControlChangeNotify(IntPtr pNotify);
        int GetChannelCount(out uint pnChannelCount);
        int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);
        int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);
        int GetMasterVolumeLevel(out float pfLevelDB);
        int GetMasterVolumeLevelScalar(out float pfLevel);
        int SetChannelVolumeLevel(uint nChannel, float fLevelDB, ref Guid pguidEventContext);
        int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);
        int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
        int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, Guid pguidEventContext);
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
    }

    #endregion
}
