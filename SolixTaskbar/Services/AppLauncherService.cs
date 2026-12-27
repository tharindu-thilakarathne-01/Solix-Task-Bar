using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using SolixTaskbar.Core;
using SolixTaskbar.Models;

namespace SolixTaskbar.Services;

/// <summary>
/// Reliably launches executables, shortcuts (.lnk), folders, and Store apps
/// using Windows shell execution with clear error reporting.
/// </summary>
public sealed class AppLauncherService : IAppLauncherService
{
    private readonly ILoggerService _logger;

    public AppLauncherService(ILoggerService logger)
    {
        _logger = logger;
    }

    public Task<(bool Success, string? ErrorMessage)> LaunchAsync(
        TaskbarAppItem item,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            if (string.IsNullOrWhiteSpace(item.ExecutablePath))
            {
                return (false, (string?)$"'{item.DisplayName}' has no executable path configured.");
            }

            var isShellTarget = item.ExecutablePath.StartsWith("shell:", StringComparison.OrdinalIgnoreCase);
            if (!isShellTarget && !File.Exists(item.ExecutablePath) && !Directory.Exists(item.ExecutablePath))
            {
                return (false, (string?)$"File not found:\n{item.ExecutablePath}");
            }

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = item.ExecutablePath,
                    Arguments = item.Arguments ?? string.Empty,
                    UseShellExecute = true
                };

                if (!string.IsNullOrWhiteSpace(item.WorkingDirectory) && Directory.Exists(item.WorkingDirectory))
                {
                    psi.WorkingDirectory = item.WorkingDirectory;
                }
                else if (!isShellTarget && File.Exists(item.ExecutablePath))
                {
                    psi.WorkingDirectory = Path.GetDirectoryName(item.ExecutablePath) ?? string.Empty;
                }

                Process.Start(psi);
                _logger.Info(nameof(AppLauncherService), $"Launched '{item.DisplayName}' ({item.ExecutablePath}).");
                return (true, (string?)null);
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                // User cancelled UAC prompt — not a hard error.
                return (false, (string?)null);
            }
            catch (Win32Exception ex)
            {
                _logger.Error(nameof(AppLauncherService), $"Win32 launch error for '{item.DisplayName}'.", ex);
                return (false, (string?)$"Could not launch '{item.DisplayName}': {ex.Message}");
            }
            catch (Exception ex)
            {
                _logger.Error(nameof(AppLauncherService), $"Unexpected launch error for '{item.DisplayName}'.", ex);
                return (false, (string?)$"Could not launch '{item.DisplayName}': {ex.Message}");
            }
        }, cancellationToken);
    }

    public bool OpenContainingFolder(TaskbarAppItem item, out string? errorMessage)
    {
        errorMessage = null;
        try
        {
            if (File.Exists(item.ExecutablePath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{item.ExecutablePath}\"",
                    UseShellExecute = true
                });
                return true;
            }

            if (Directory.Exists(item.ExecutablePath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"\"{item.ExecutablePath}\"",
                    UseShellExecute = true
                });
                return true;
            }

            errorMessage = $"Location not found:\n{item.ExecutablePath}";
            return false;
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
            return false;
        }
    }
}
