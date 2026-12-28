using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SolixTaskbar.Core;
using SolixTaskbar.Models;
using SolixTaskbar.Services;

namespace SolixTaskbar.Views;

public sealed class StartSearchResult
{
    public string Name { get; init; } = string.Empty;
    public string FullPath { get; init; } = string.Empty;
    public string Category { get; init; } = "App";
    public ImageSource? IconSource { get; init; }
}

public partial class StartMenuWindow : Window
{
    private static List<StartSearchResult>? _cachedApps;
    private static List<(string Name, string Path, string Category)>? _cachedSearchIndex;

    private readonly ISettingsService _settingsService;
    private readonly IIconCacheService _iconCacheService;
    private readonly IAppLauncherService _appLauncherService;
    private readonly Action _openControlCenter;
    private List<TaskbarAppItem> _allPinned = [];
    private bool _isClosing;
    private bool _suppressDeactivateClose;

    public StartMenuWindow(
        ISettingsService settingsService,
        IIconCacheService iconCacheService,
        IAppLauncherService appLauncherService,
        Action openControlCenter)
    {
        InitializeComponent();
        _settingsService = settingsService;
        _iconCacheService = iconCacheService;
        _appLauncherService = appLauncherService;
        _openControlCenter = openControlCenter;
        UserNameText.Text = Environment.UserName;
        Loaded += async (_, _) =>
        {
            LoadPinnedForSearch();
            SearchBox.Focus();
            await LoadMainAppsAsync();
        };
    }

    public void PositionAboveDock(Rect dockBounds)
    {
        var workArea = SystemParameters.WorkArea;
        Left = Math.Clamp(dockBounds.Left + 8, workArea.Left + 8, workArea.Right - Width - 8);
        Top = Math.Max(workArea.Top + 8, dockBounds.Top - Height + 24);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        if (Owner is not null)
        {
            var workArea = SystemParameters.WorkArea;
            Left = Math.Clamp(Owner.Left + 8, workArea.Left + 8, workArea.Right - ActualWidth - 8);
            Top = Math.Max(workArea.Top + 8, Owner.Top + 26 - ActualHeight);
        }
    }

    private void LoadPinnedForSearch()
    {
        _allPinned = _settingsService.Current.PinnedApps
            .OrderBy(a => a.SortOrder)
            .ToList();

        foreach (var item in _allPinned)
        {
            if (string.IsNullOrWhiteSpace(item.DisplayName))
            {
                item.DisplayName = Path.GetFileNameWithoutExtension(item.ExecutablePath);
            }
        }
    }

    private async Task LoadMainAppsAsync()
    {
        if (_cachedApps is not null)
        {
            PinnedGrid.ItemsSource = _cachedApps;
            return;
        }

        // Run expensive COM shortcut resolution OFF the UI thread so the Start Menu opens instantaneously.
        var scanned = await Task.Run(() =>
        {
            var results = new List<(string Name, string Target, DateTime LastWrite)>();
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var startDirs = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)
            };

            foreach (var startDir in startDirs)
            {
                if (!Directory.Exists(startDir))
                {
                    continue;
                }

                try
                {
                    foreach (var lnk in Directory.EnumerateFiles(startDir, "*.lnk", SearchOption.AllDirectories))
                    {
                        var name = Path.GetFileNameWithoutExtension(lnk);
                        if (string.IsNullOrWhiteSpace(name)
                            || name.Contains("Uninstall", StringComparison.OrdinalIgnoreCase)
                            || name.Contains("Remove", StringComparison.OrdinalIgnoreCase)
                            || name.Contains("Help", StringComparison.OrdinalIgnoreCase)
                            || name.Contains("ReadMe", StringComparison.OrdinalIgnoreCase)
                            || name.Contains("Update", StringComparison.OrdinalIgnoreCase)
                            || name.Contains("Documentation", StringComparison.OrdinalIgnoreCase)
                            || name.Contains("Release Notes", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        var target = ResolveShortcutTarget(lnk);
                        if (string.IsNullOrWhiteSpace(target)
                            || !target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                            || !File.Exists(target))
                        {
                            continue;
                        }

                        if (!seenNames.Add(name) || !seenTargets.Add(target))
                        {
                            continue;
                        }

                        results.Add((name, target, File.GetLastWriteTimeUtc(lnk)));
                    }
                }
                catch
                {
                    // Ignore protected folders safely.
                }
            }

            return results.OrderByDescending(c => c.LastWrite).Take(12).ToList();
        }).ConfigureAwait(true);

        var items = scanned
            .Select(app => new StartSearchResult
            {
                Name = app.Name,
                FullPath = app.Target,
                Category = "App",
                IconSource = _iconCacheService.GetIcon(app.Target, 48)
            })
            .ToList();

        _cachedApps = items;
        PinnedGrid.ItemsSource = items;
    }

    private static string? ResolveShortcutTarget(string shortcutPath)
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null)
            {
                return null;
            }

            dynamic? shell = Activator.CreateInstance(shellType);
            if (shell is null)
            {
                return null;
            }

            dynamic shortcut = shell.CreateShortcut(shortcutPath);
            string? target = shortcut.TargetPath;
            Marshal.FinalReleaseComObject(shortcut);
            Marshal.FinalReleaseComObject(shell);
            return target;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Builds a lightweight on-demand search index once per Start Menu open session
    /// (Pinned apps + Start Menu shortcuts + Desktop/Documents/Downloads top-level files).
    /// Zero background filesystem watchers or polling.
    /// </summary>
    private List<(string Name, string Path, string Category)> EnsureSearchIndex()
    {
        if (_cachedSearchIndex is not null)
        {
            return _cachedSearchIndex;
        }

        var list = new List<(string Name, string Path, string Category)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddEntry(string name, string path, string category)
        {
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(path) || !seen.Add(path))
            {
                return;
            }

            list.Add((name, path, category));
        }

        foreach (var pinned in _allPinned)
        {
            AddEntry(pinned.DisplayName, pinned.ExecutablePath, "Pinned");
        }

        // Start Menu Programs shortcuts
        var startDirs = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
            Environment.GetFolderPath(Environment.SpecialFolder.Programs)
        };

        foreach (var dir in startDirs)
        {
            if (!Directory.Exists(dir))
            {
                continue;
            }

            try
            {
                foreach (var lnk in Directory.EnumerateFiles(dir, "*.lnk", SearchOption.AllDirectories).Take(250))
                {
                    AddEntry(Path.GetFileNameWithoutExtension(lnk), lnk, "App");
                }
            }
            catch
            {
                // Skip protected folders safely.
            }
        }

        // Top-level files from Desktop, Documents, Downloads (fast & low-resource)
        var userFolders = new[]
        {
            (Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Desktop"),
            (Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Docs"),
            (Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), "Downloads")
        };

        foreach (var (folder, label) in userFolders)
        {
            if (!Directory.Exists(folder))
            {
                continue;
            }

            try
            {
                foreach (var file in Directory.EnumerateFiles(folder, "*.*", SearchOption.TopDirectoryOnly).Take(120))
                {
                    AddEntry(Path.GetFileName(file), file, label);
                }
            }
            catch
            {
                // Skip unreadable folders safely.
            }
        }

        _cachedSearchIndex = list;
        return list;
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var query = SearchBox.Text.Trim();
        SearchPlaceholder.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;

        if (string.IsNullOrEmpty(query))
        {
            PinnedSection.Visibility = Visibility.Visible;
            SearchResultsSection.Visibility = Visibility.Collapsed;
            return;
        }

        PinnedSection.Visibility = Visibility.Collapsed;
        SearchResultsSection.Visibility = Visibility.Visible;

        var index = EnsureSearchIndex();
        var matches = index
            .Where(item => item.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(item => item.Name.StartsWith(query, StringComparison.OrdinalIgnoreCase))
            .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .Take(16)
            .Select(item => new StartSearchResult
            {
                Name = item.Name,
                FullPath = item.Path,
                Category = item.Category,
                IconSource = _iconCacheService.GetIcon(item.Path, 32)
            })
            .ToList();

        SearchResultsList.ItemsSource = matches;
        SearchResultsHeader.Text = $"Results ({matches.Count})";
        NoResultsText.Visibility = matches.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RecentItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: StartSearchResult item })
        {
            return;
        }

        SafeClose();
        SafeStart(item.FullPath);
    }

    private void SearchResult_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: StartSearchResult result })
        {
            return;
        }

        SafeClose();
        SafeStart(result.FullPath);
    }

    private void ControlCenter_Click(object sender, RoutedEventArgs e)
    {
        SafeClose();
        _openControlCenter();
    }

    private void Explorer_Click(object sender, RoutedEventArgs e)
    {
        SafeStart("explorer.exe");
        SafeClose();
    }

    private void WinSettings_Click(object sender, RoutedEventArgs e)
    {
        SafeStart("ms-settings:");
        SafeClose();
    }

    private void NativeStart_Click(object sender, RoutedEventArgs e)
    {
        SafeClose();
        const byte VK_LWIN = 0x5B;
        const uint KEYEVENTF_KEYUP = 0x0002;
        keybd_event(VK_LWIN, 0, 0, UIntPtr.Zero);
        keybd_event(VK_LWIN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    private void Lock_Click(object sender, RoutedEventArgs e)
    {
        SafeClose();
        LockWorkStation();
    }

    private void Restart_Click(object sender, RoutedEventArgs e)
    {
        _suppressDeactivateClose = true;
        try
        {
            var result = MessageBox.Show(
                this,
                "Restart your PC now?",
                AppConstants.AppName,
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                RunShutdownCommand("/r /t 0");
                SafeClose();
            }
        }
        finally
        {
            _suppressDeactivateClose = false;
        }
    }

    private void Shutdown_Click(object sender, RoutedEventArgs e)
    {
        _suppressDeactivateClose = true;
        try
        {
            var result = MessageBox.Show(
                this,
                "Shut down your PC now?",
                AppConstants.AppName,
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                RunShutdownCommand("/s /t 0");
                SafeClose();
            }
        }
        finally
        {
            _suppressDeactivateClose = false;
        }
    }

    private static void RunShutdownCommand(string arguments)
    {
        try
        {
            var shutdownExe = Path.Combine(Environment.SystemDirectory, "shutdown.exe");
            Process.Start(new ProcessStartInfo
            {
                FileName = shutdownExe,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Power action failed: {ex.Message}", AppConstants.AppName, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static void SafeStart(string fileName, string arguments = "")
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignore shell launch errors safely.
        }
    }

    private void Window_Deactivated(object sender, EventArgs e)
    {
        if (!_suppressDeactivateClose)
        {
            SafeClose();
        }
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

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    [DllImport("user32.dll")]
    private static extern bool LockWorkStation();
}
