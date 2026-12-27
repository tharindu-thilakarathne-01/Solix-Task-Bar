using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using Microsoft.Win32;
using SolixTaskbar.Core;
using SolixTaskbar.Models;

namespace SolixTaskbar.Services;

public interface IComponentCheckerService
{
    Task<IReadOnlyList<ComponentRequirement>> CheckAllAsync(CancellationToken cancellationToken = default);
    Task<(bool Success, string Message)> InstallViaWingetAsync(ComponentRequirement component, CancellationToken cancellationToken = default);
    void OpenOfficialDownloadPage(ComponentRequirement component);
}

/// <summary>
/// Checks required and optional Windows runtimes/components locally and lets users
/// install or open official Microsoft download pages on demand.
/// Never downloads or executes untrusted third-party binaries automatically.
/// </summary>
public sealed class ComponentCheckerService : IComponentCheckerService
{
    private readonly ILoggerService _logger;

    public ComponentCheckerService(ILoggerService logger)
    {
        _logger = logger;
    }

    public Task<IReadOnlyList<ComponentRequirement>> CheckAllAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<ComponentRequirement>>(() =>
        {
            var items = new List<ComponentRequirement>
            {
                CheckWindowsBuild(),
                CheckDotNet10DesktopRuntime(),
                CheckVcRedistX64(),
                CheckWebView2Runtime(),
                CheckGpuAcceleration()
            };

            return items;
        }, cancellationToken);
    }

    public async Task<(bool Success, string Message)> InstallViaWingetAsync(
        ComponentRequirement component,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(component.WingetPackageId))
        {
            OpenOfficialDownloadPage(component);
            return (true, "Opened official download page in your browser.");
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "winget",
                Arguments = $"install --id {component.WingetPackageId} --exact --accept-package-agreements --accept-source-agreements",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var process = Process.Start(psi);
            if (process is null)
            {
                return (false, "Could not start winget installer.");
            }

            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            if (process.ExitCode == 0)
            {
                _logger.Info(nameof(ComponentCheckerService), $"Installed component '{component.Name}' via winget.");
                return (true, $"{component.Name} installed successfully.");
            }

            var err = await process.StandardError.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
            _logger.Warning(nameof(ComponentCheckerService), $"winget exited {process.ExitCode} for '{component.Name}': {err}");
            return (false, $"winget exited with code {process.ExitCode}. You can use the Download button instead.");
        }
        catch (Exception ex)
        {
            _logger.Error(nameof(ComponentCheckerService), $"Failed installing '{component.Name}'.", ex);
            return (false, $"Install failed: {ex.Message}");
        }
    }

    public void OpenOfficialDownloadPage(ComponentRequirement component)
    {
        if (string.IsNullOrWhiteSpace(component.OfficialDownloadUrl))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = component.OfficialDownloadUrl,
                UseShellExecute = true
            });
            _logger.Info(nameof(ComponentCheckerService), $"Opened download URL for '{component.Name}'.");
        }
        catch (Exception ex)
        {
            _logger.Error(nameof(ComponentCheckerService), $"Could not open URL for '{component.Name}'.", ex);
        }
    }

    private static ComponentRequirement CheckWindowsBuild()
    {
        var version = Environment.OSVersion.Version;
        var isSupported = version.Major >= 10 && version.Build >= 19041;
        return new ComponentRequirement
        {
            Id = "windows-os",
            Name = "Windows 10 / 11 OS Build",
            Description = "Required Windows 10 x64 (2004 / Build 19041 or newer) platform support.",
            OfficialDownloadUrl = "https://www.microsoft.com/software-download/windows10",
            IsRequired = true,
            Status = isSupported ? ComponentStatus.Installed : ComponentStatus.Missing,
            StatusText = isSupported ? "Compatible" : "Update Recommended",
            DetectedVersion = $"Build {version.Build}"
        };
    }

    private static ComponentRequirement CheckDotNet10DesktopRuntime()
    {
        var runtimeDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "dotnet", "shared", "Microsoft.WindowsDesktop.App");

        string? foundVersion = null;
        if (Directory.Exists(runtimeDir))
        {
            foundVersion = Directory.GetDirectories(runtimeDir)
                .Select(Path.GetFileName)
                .Where(name => name is not null && name.StartsWith("10.", StringComparison.Ordinal))
                .OrderByDescending(name => name)
                .FirstOrDefault();
        }

        var installed = foundVersion is not null;
        return new ComponentRequirement
        {
            Id = "dotnet-10-desktop",
            Name = ".NET 10 Desktop Runtime (x64)",
            Description = "Core WPF runtime required to run Solix Taskbar smoothly.",
            WingetPackageId = "Microsoft.DotNet.DesktopRuntime.10",
            OfficialDownloadUrl = "https://dotnet.microsoft.com/download/dotnet/10.0",
            IsRequired = true,
            Status = installed ? ComponentStatus.Installed : ComponentStatus.Missing,
            StatusText = installed ? "Installed" : "Not Installed",
            DetectedVersion = foundVersion ?? "Missing"
        };
    }

    private static ComponentRequirement CheckVcRedistX64()
    {
        string? version = null;
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64");
            if (key?.GetValue("Installed") is int installedFlag && installedFlag == 1)
            {
                version = key.GetValue("Version")?.ToString()?.TrimStart('v');
            }
        }
        catch
        {
            // Ignore registry access failures safely.
        }

        var installed = version is not null;
        return new ComponentRequirement
        {
            Id = "vc-redist-x64",
            Name = "Visual C++ Redistributable (x64)",
            Description = "Recommended native runtime libraries for Windows desktop components.",
            WingetPackageId = "Microsoft.VCRedist.2015+.x64",
            OfficialDownloadUrl = "https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist",
            IsRequired = false,
            Status = installed ? ComponentStatus.Installed : ComponentStatus.Optional,
            StatusText = installed ? "Installed" : "Optional / Missing",
            DetectedVersion = version ?? "Not detected"
        };
    }

    private static ComponentRequirement CheckWebView2Runtime()
    {
        string? version = null;
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}")
                ?? Registry.CurrentUser.OpenSubKey(
                    @"SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}");
            version = key?.GetValue("pv")?.ToString();
        }
        catch
        {
            // Ignore registry access failures safely.
        }

        var installed = !string.IsNullOrWhiteSpace(version) && version != "0.0.0.0";
        return new ComponentRequirement
        {
            Id = "webview2",
            Name = "Microsoft Edge WebView2 Runtime",
            Description = "Optional lightweight component for embedded help or web widgets.",
            WingetPackageId = "Microsoft.EdgeWebView2Runtime",
            OfficialDownloadUrl = "https://developer.microsoft.com/microsoft-edge/webview2/",
            IsRequired = false,
            Status = installed ? ComponentStatus.Installed : ComponentStatus.Optional,
            StatusText = installed ? "Installed" : "Optional / Missing",
            DetectedVersion = installed ? version! : "Not detected"
        };
    }

    private static ComponentRequirement CheckGpuAcceleration()
    {
        var tier = RenderCapability.Tier >> 16;
        var tierText = tier switch
        {
            2 => "Tier 2 (Full GPU)",
            1 => "Tier 1 (Partial GPU)",
            _ => "Tier 0 (Software)"
        };

        return new ComponentRequirement
        {
            Id = "gpu-tier",
            Name = "Graphics Hardware Acceleration",
            Description = "DirectX/WPF rendering capability. Update GPU drivers if stuck on Software mode.",
            OfficialDownloadUrl = "https://support.microsoft.com/windows/update-drivers-manually-in-windows-ec62f46c-ff14-c91d-eead-d7126dc1f7b6",
            IsRequired = false,
            Status = tier >= 1 ? ComponentStatus.Installed : ComponentStatus.Optional,
            StatusText = tier >= 1 ? "Hardware Active" : "Driver Update Recommended",
            DetectedVersion = tierText
        };
    }
}

