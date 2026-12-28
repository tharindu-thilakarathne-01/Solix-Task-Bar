using Microsoft.Win32;
using SolixTaskbar.Core;

namespace SolixTaskbar.Services;

/// <summary>
/// Manages per-user Windows startup registration safely via HKCU\...\Run
/// (no Administrator privileges required, never modifies startup silently).
/// Passes --startup so Solix Taskbar launches cleanly straight into the dock on reboot.
/// </summary>
public sealed class StartupService : IStartupService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "SolixTaskbar";

    private readonly ILoggerService _logger;

    public StartupService(ILoggerService logger)
    {
        _logger = logger;
    }

    public bool IsStartupEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            var value = key?.GetValue(ValueName) as string;
            return !string.IsNullOrWhiteSpace(value);
        }
        catch (Exception ex)
        {
            _logger.Warning(nameof(StartupService), $"Failed reading startup registry key: {ex.Message}");
            return false;
        }
    }

    public void SetStartupEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                ?? Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);

            if (key is null)
            {
                _logger.Warning(nameof(StartupService), "Could not open HKCU Run key.");
                return;
            }

            if (enabled)
            {
                var exePath = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath))
                {
                    _logger.Warning(nameof(StartupService), "Could not determine executable path for startup registration.");
                    return;
                }

                // Quote path safely and pass --startup so reboot launches straight into the dock.
                key.SetValue(ValueName, $"\"{exePath}\" --startup", RegistryValueKind.String);
                _logger.Info(nameof(StartupService), $"Enabled Windows startup for '{exePath}'.");
            }
            else
            {
                if (key.GetValue(ValueName) is not null)
                {
                    key.DeleteValue(ValueName, throwOnMissingValue: false);
                    _logger.Info(nameof(StartupService), "Disabled Windows startup.");
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Error(nameof(StartupService), $"Failed updating startup setting ({enabled}).", ex);
        }
    }
}
