using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SolixTaskbar.Core;

namespace SolixTaskbar.Services;

/// <summary>
/// Thread-safe bounded LRU icon cache using native Windows Shell API (SHGetFileInfo).
/// Supports .exe, .lnk shortcuts, folders, and custom .ico/.png files.
/// Destroys native HICON handles immediately to prevent GDI leaks.
/// </summary>
public sealed class IconCacheService : IIconCacheService
{
    private const uint SHGFI_ICON = 0x000000100;
    private const uint SHGFI_LARGEICON = 0x000000000;
    private const uint SHGFI_SMALLICON = 0x000000001;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(
        string pszPath,
        uint dwFileAttributes,
        ref SHFILEINFO psfi,
        uint cbSizeFileInfo,
        uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private readonly ILoggerService _logger;
    private readonly ISettingsService _settingsService;
    private readonly object _lock = new();
    private readonly Dictionary<string, LinkedListNode<CacheEntry>> _map = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<CacheEntry> _lru = new();

    private sealed record CacheEntry(string Key, ImageSource Icon);

    public int CachedCount
    {
        get
        {
            lock (_lock)
            {
                return _map.Count;
            }
        }
    }

    public IconCacheService(ILoggerService logger, ISettingsService settingsService)
    {
        _logger = logger;
        _settingsService = settingsService;
    }

    public ImageSource? GetIcon(string path, int targetSize = 32)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var key = $"{path}|{targetSize}";
        lock (_lock)
        {
            if (_map.TryGetValue(key, out var existing))
            {
                _lru.Remove(existing);
                _lru.AddFirst(existing);
                return existing.Value.Icon;
            }
        }

        var extracted = ExtractIcon(path, targetSize);
        if (extracted is null)
        {
            return null;
        }

        lock (_lock)
        {
            if (_map.TryGetValue(key, out var duplicate))
            {
                return duplicate.Value.Icon;
            }

            var maxEntries = Math.Max(16, _settingsService.Current.Performance.MaxIconCacheEntries);
            while (_map.Count >= maxEntries && _lru.Last is not null)
            {
                var oldest = _lru.Last;
                _lru.RemoveLast();
                _map.Remove(oldest.Value.Key);
            }

            var node = _lru.AddFirst(new CacheEntry(key, extracted));
            _map[key] = node;
        }

        return extracted;
    }

    public void Invalidate(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        lock (_lock)
        {
            var keysToRemove = _map.Keys
                .Where(k => k.StartsWith(path + "|", StringComparison.OrdinalIgnoreCase))
                .ToList();

            foreach (var key in keysToRemove)
            {
                if (_map.Remove(key, out var node))
                {
                    _lru.Remove(node);
                }
            }
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _map.Clear();
            _lru.Clear();
        }
    }

    public void Dispose() => Clear();

    private ImageSource? ExtractIcon(string path, int targetSize)
    {
        try
        {
            // Direct image files (PNG/JPG/BMP)
            var ext = Path.GetExtension(path);
            if (File.Exists(path) && (ext.Equals(".png", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".bmp", StringComparison.OrdinalIgnoreCase)))
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = Math.Max(targetSize, 48);
                bmp.UriSource = new Uri(path, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }

            // Native shell icon extraction (supports .exe, .lnk, .ico, folders)
            var shinfo = new SHFILEINFO();
            var flags = SHGFI_ICON | (targetSize <= 20 ? SHGFI_SMALLICON : SHGFI_LARGEICON);
            var result = SHGetFileInfo(path, 0, ref shinfo, (uint)Marshal.SizeOf<SHFILEINFO>(), flags);
            if (result == IntPtr.Zero || shinfo.hIcon == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                var source = Imaging.CreateBitmapSourceFromHIcon(
                    shinfo.hIcon,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            finally
            {
                DestroyIcon(shinfo.hIcon);
            }
        }
        catch (Exception ex)
        {
            _logger.Debug(nameof(IconCacheService), $"Could not extract icon for '{path}': {ex.Message}");
            return null;
        }
    }
}
