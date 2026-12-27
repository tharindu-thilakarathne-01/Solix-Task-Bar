using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using SolixTaskbar.Core;
using SolixTaskbar.Models;

namespace SolixTaskbar.Services;

/// <summary>
/// Safely detects user-facing background apps running in the current session
/// (e.g., Solix Viewer, NetMod, Discord, Solix Clock Widget) WITHOUT reading or
/// injecting into explorer.exe memory.
/// </summary>
public sealed class BackgroundAppsService
{
    private static readonly HashSet<string> ExcludedProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "dotnet", "node", "python", "pythonw", "cmd", "powershell", "pwsh", "conhost",
        "agy", "VBCSCompiler", "MSBuild", "badvpn-tun2socks", "nvcontainer", "nvsphelper64",
        "NVIDIA Web Helper", "NVIDIA Share", "mcp-for-blender", "SolixTaskbar",
        "OpenConsole", "WindowsTerminal", "RuntimeBroker", "SearchApp", "ShellExperienceHost",
        "StartMenuExperienceHost", "TextInputHost", "ApplicationFrameHost", "SystemSettings"
    };

    private static readonly string[] ExcludedSubstrings =
    [
        "helper", "updater", "crashpad", "telemetry", "broker", "daemon", "service", "tun2socks"
    ];

    private readonly IIconCacheService _iconCacheService;
    private readonly IWindowManagerService _windowManagerService;
    private readonly ILoggerService _logger;
    private readonly int _currentSessionId;

    public BackgroundAppsService(
        IIconCacheService iconCacheService,
        IWindowManagerService windowManagerService,
        ILoggerService logger)
    {
        _iconCacheService = iconCacheService;
        _windowManagerService = windowManagerService;
        _logger = logger;
        using var current = Process.GetCurrentProcess();
        _currentSessionId = current.SessionId;
    }

    public IReadOnlyList<BackgroundAppItem> GetBackgroundApps()
    {
        var results = new List<BackgroundAppItem>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var windowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

        // Exclude any app that already has a visible/minimized main window on the desktop
        // (eliminates Chromium/Electron child processes like Brave/Antigravity helpers).
        var visibleWindowPaths = _windowManagerService
            .GetMinimizedOrRunningWindows(minimizedOnly: false)
            .Select(w => w.ExecutablePath)
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var proc in Process.GetProcesses())
        {
            using (proc)
            {
                try
                {
                    if (proc.SessionId != _currentSessionId || proc.Id == Environment.ProcessId)
                    {
                        continue;
                    }

                    // Focus on apps living in the background (no main window handle).
                    if (proc.MainWindowHandle != IntPtr.Zero)
                    {
                        continue;
                    }

                    var name = proc.ProcessName;
                    var isKnownTrayApp = name.Equals("Discord", StringComparison.OrdinalIgnoreCase)
                        || name.Equals("NetMod", StringComparison.OrdinalIgnoreCase)
                        || name.Contains("Solix", StringComparison.OrdinalIgnoreCase);

                    if (!isKnownTrayApp)
                    {
                        if (ExcludedProcessNames.Contains(name))
                        {
                            continue;
                        }

                        if (ExcludedSubstrings.Any(s => name.Contains(s, StringComparison.OrdinalIgnoreCase)))
                        {
                            continue;
                        }
                    }

                    var path = TryGetProcessPathSafe(proc);
                    if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                    {
                        continue;
                    }

                    // Skip Windows core directory and WindowsApps internal stubs.
                    if (path.StartsWith(windowsDir, StringComparison.OrdinalIgnoreCase)
                        || path.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase)
                        || path.Contains(@"\System32\", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    // Skip apps that already have a normal taskbar window open.
                    if (visibleWindowPaths.Contains(path))
                    {
                        continue;
                    }

                    if (!seenPaths.Add(path))
                    {
                        continue;
                    }

                    var displayName = name;
                    try
                    {
                        var fileDesc = FileVersionInfo.GetVersionInfo(path).FileDescription;
                        if (!string.IsNullOrWhiteSpace(fileDesc))
                        {
                            displayName = fileDesc.Trim();
                        }
                    }
                    catch
                    {
                        // Keep process name as fallback.
                    }

                    results.Add(new BackgroundAppItem
                    {
                        Name = displayName,
                        ExecutablePath = path,
                        IconSource = _iconCacheService.GetIcon(path, 32)
                    });
                }
                catch
                {
                    // Process may have exited mid-scan.
                }
            }
        }

        return results
            .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .Take(16)
            .ToList();
    }

    public void OpenOrFocusApp(BackgroundAppItem item)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = item.ExecutablePath,
                WorkingDirectory = Path.GetDirectoryName(item.ExecutablePath) ?? string.Empty,
                UseShellExecute = true
            });
            _logger.Info(nameof(BackgroundAppsService), $"Activated background app '{item.Name}'.");
        }
        catch (Exception ex)
        {
            _logger.Debug(nameof(BackgroundAppsService), $"Failed opening '{item.Name}': {ex.Message}");
        }
    }

    public void OpenLocation(BackgroundAppItem item)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{item.ExecutablePath}\"",
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignore shell failures safely.
        }
    }

    public void CloseApp(BackgroundAppItem item)
    {
        foreach (var proc in Process.GetProcesses())
        {
            using (proc)
            {
                try
                {
                    if (proc.SessionId != _currentSessionId || proc.Id == Environment.ProcessId)
                    {
                        continue;
                    }

                    string? path;
                    try
                    {
                        path = proc.MainModule?.FileName;
                    }
                    catch
                    {
                        continue;
                    }

                    if (!string.Equals(path, item.ExecutablePath, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (!proc.CloseMainWindow())
                    {
                        proc.Kill(entireProcessTree: false);
                    }
                }
                catch
                {
                    // Process may have already exited.
                }
            }
        }

        _logger.Info(nameof(BackgroundAppsService), $"Closed background app '{item.Name}'.");
    }

    /// <summary>
    /// Reads a process executable path reliably even for elevated processes (e.g., VPN clients like NetMod)
    /// using PROCESS_QUERY_LIMITED_INFORMATION + QueryFullProcessImageName.
    /// </summary>
    private static string? TryGetProcessPathSafe(Process proc)
    {
        try
        {
            return proc.MainModule?.FileName;
        }
        catch
        {
            // Fall back to low-privilege Win32 query for elevated processes.
        }

        var handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, proc.Id);
        if (handle == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var sb = new StringBuilder(1024);
            var size = sb.Capacity;
            return QueryFullProcessImageName(handle, 0, sb, ref size)
                ? sb.ToString()
                : null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags, StringBuilder lpExeName, ref int lpdwSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);
}

