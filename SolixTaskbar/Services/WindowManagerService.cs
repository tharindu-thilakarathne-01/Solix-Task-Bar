using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using SolixTaskbar.Core;
using SolixTaskbar.Models;

namespace SolixTaskbar.Services;

/// <summary>
/// Tracks visible and minimized Windows applications via Win32 EnumWindows
/// and restores/activates selected windows on click.
/// Excludes background cloaked UWP windows and Solix Taskbar itself.
/// </summary>
public sealed class WindowManagerService : IWindowManagerService
{
    private readonly IIconCacheService _iconCacheService;
    private readonly ILoggerService _logger;
    private readonly int _currentProcessId = Environment.ProcessId;

    public event EventHandler? WindowsChanged;

    public bool IsTracking { get; private set; }

    public WindowManagerService(IIconCacheService iconCacheService, ILoggerService logger)
    {
        _iconCacheService = iconCacheService;
        _logger = logger;
    }

    public void StartTracking()
    {
        IsTracking = true;
        WindowsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void StopTracking()
    {
        IsTracking = false;
    }

    public IReadOnlyList<RunningWindowItem> GetMinimizedOrRunningWindows(bool minimizedOnly = true)
    {
        var results = new List<RunningWindowItem>();

        EnumWindows((hWnd, _) =>
        {
            if (!IsWindowVisible(hWnd))
            {
                return true;
            }

            var isMinimized = IsIconic(hWnd);
            if (minimizedOnly && !isMinimized)
            {
                return true;
            }

            // Skip owned/tool windows
            if (GetWindow(hWnd, GW_OWNER) != IntPtr.Zero)
            {
                return true;
            }

            var exStyle = GetWindowLongPtr(hWnd, GWL_EXSTYLE).ToInt64();
            if ((exStyle & WS_EX_TOOLWINDOW) != 0)
            {
                return true;
            }

            // Skip cloaked UWP / virtual desktop hidden windows
            if (DwmGetWindowAttribute(hWnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
            {
                return true;
            }

            // Skip invisible/zero-size helper windows (common with Electron apps like Discord in tray)
            if (GetWindowRect(hWnd, out var rect) && !isMinimized)
            {
                if ((rect.Right - rect.Left) <= 2 || (rect.Bottom - rect.Top) <= 2)
                {
                    return true;
                }
            }

            var length = GetWindowTextLength(hWnd);
            if (length == 0)
            {
                return true;
            }

            GetWindowThreadProcessId(hWnd, out var pid);
            if (pid == 0 || pid == _currentProcessId)
            {
                return true;
            }

            var sb = new StringBuilder(length + 1);
            GetWindowText(hWnd, sb, sb.Capacity);
            var title = sb.ToString().Trim();
            if (string.IsNullOrEmpty(title))
            {
                return true;
            }

            var exePath = TryGetProcessPath((int)pid);
            var icon = !string.IsNullOrEmpty(exePath) ? _iconCacheService.GetIcon(exePath, 32) : null;

            results.Add(new RunningWindowItem
            {
                Handle = hWnd,
                Title = title,
                ExecutablePath = exePath ?? string.Empty,
                IsMinimized = isMinimized,
                IconSource = icon
            });

            return results.Count < 10; // Keep dock compact and uncluttered
        }, IntPtr.Zero);

        return results;
    }

    public void RestoreAndFocusWindow(IntPtr handle)
    {
        if (handle == IntPtr.Zero || !IsWindow(handle))
        {
            return;
        }

        if (IsIconic(handle))
        {
            ShowWindow(handle, SW_RESTORE);
        }

        SetForegroundWindow(handle);
        WindowsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ToggleMinimizeOrFocusWindow(IntPtr handle)
    {
        if (handle == IntPtr.Zero || !IsWindow(handle))
        {
            return;
        }

        if (IsIconic(handle))
        {
            ShowWindow(handle, SW_RESTORE);
            SetForegroundWindow(handle);
        }
        else if (GetForegroundWindow() == handle)
        {
            ShowWindow(handle, SW_MINIMIZE);
        }
        else
        {
            SetForegroundWindow(handle);
        }

        WindowsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void CloseWindow(IntPtr handle)
    {
        if (handle == IntPtr.Zero || !IsWindow(handle))
        {
            return;
        }

        PostMessage(handle, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        WindowsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SetWindowsTaskbarVisible(bool visible)
    {
        var cmd = visible ? SW_SHOW : SW_HIDE;

        var primary = FindWindow("Shell_TrayWnd", null);
        if (primary != IntPtr.Zero)
        {
            ShowWindow(primary, cmd);
        }

        // Also handle secondary monitor taskbars (multi-monitor safe)
        var secondary = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_SecondaryTrayWnd", null);
        while (secondary != IntPtr.Zero)
        {
            ShowWindow(secondary, cmd);
            secondary = FindWindowEx(IntPtr.Zero, secondary, "Shell_SecondaryTrayWnd", null);
        }

        _logger.Info(nameof(WindowManagerService), $"Set native Windows taskbar visible = {visible}.");
    }

    public void RestoreWindowsTaskbar() => SetWindowsTaskbarVisible(true);

    public void Dispose() => StopTracking();

    private static string? TryGetProcessPath(int processId)
    {
        try
        {
            using var proc = Process.GetProcessById(processId);
            return proc.MainModule?.FileName;
        }
        catch
        {
            // Access denied on elevated/system processes is normal on Windows.
            return null;
        }
    }

    #region Win32 Interop

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x00000080L;
    private const uint GW_OWNER = 4;
    private const int DWMWA_CLOAKED = 14;
    private const int SW_HIDE = 0;
    private const int SW_SHOW = 5;
    private const int SW_MINIMIZE = 6;
    private const int SW_RESTORE = 9;
    private const uint WM_CLOSE = 0x0010;

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string? lpszClass, string? lpszWindow);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

    #endregion
}
