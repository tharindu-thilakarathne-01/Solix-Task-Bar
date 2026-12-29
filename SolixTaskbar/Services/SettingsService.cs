using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using SolixTaskbar.Core;
using SolixTaskbar.Models;

namespace SolixTaskbar.Services;

/// <summary>
/// Thread-safe JSON settings persistence with atomic writes, automatic backups,
/// and safe recovery when a config file is corrupted.
/// </summary>
public sealed class SettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private readonly ILoggerService _logger;
    private readonly SemaphoreSlim _ioLock = new(1, 1);

    public AppSettings Current { get; private set; } = new();

    public event EventHandler<AppSettings>? SettingsChanged;

    public SettingsService(ILoggerService logger)
    {
        _logger = logger;
    }

    public async Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _ioLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(AppConstants.DataDirectory);

            if (File.Exists(AppConstants.SettingsFilePath))
            {
                var loaded = await TryReadFileAsync(AppConstants.SettingsFilePath, cancellationToken).ConfigureAwait(false);
                if (loaded is not null)
                {
                    NormalizeSettings(loaded);
                    Current = loaded;
                    _logger.Info(nameof(SettingsService), "Settings loaded successfully.");
                    return Current;
                }

                _logger.Warning(nameof(SettingsService), "Primary settings file was invalid. Attempting backup restore.");
            }

            if (TryRestoreBackup(out var backup) && backup is not null)
            {
                NormalizeSettings(backup);
                Current = backup;
                await WriteAtomicallyAsync(Current, cancellationToken).ConfigureAwait(false);
                _logger.Info(nameof(SettingsService), "Settings restored from backup.");
                return Current;
            }

            Current = CreateDefaultSettings();
            await WriteAtomicallyAsync(Current, cancellationToken).ConfigureAwait(false);
            _logger.Info(nameof(SettingsService), "Created default settings file.");
            return Current;
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        await _ioLock.WaitAsync(cancellationToken).ConfigureAwait(true);
        try
        {
            NormalizeSettings(settings);
            Directory.CreateDirectory(AppConstants.DataDirectory);

            if (File.Exists(AppConstants.SettingsFilePath))
            {
                File.Copy(AppConstants.SettingsFilePath, AppConstants.SettingsBackupPath, overwrite: true);
            }

            await WriteAtomicallyAsync(settings, cancellationToken).ConfigureAwait(true);
            Current = settings;
            _logger.Info(nameof(SettingsService), "Settings saved successfully.");
        }
        catch (Exception ex)
        {
            _logger.Error(nameof(SettingsService), "Failed to save settings.", ex);
            throw;
        }
        finally
        {
            _ioLock.Release();
        }

        SettingsChanged?.Invoke(this, Current);
    }

    public async Task<AppSettings> ResetToDefaultsAsync(CancellationToken cancellationToken = default)
    {
        var defaults = CreateDefaultSettings();
        await SaveAsync(defaults, cancellationToken).ConfigureAwait(false);
        return defaults;
    }

    public bool TryRestoreBackup(out AppSettings? restored)
    {
        restored = null;
        try
        {
            if (!File.Exists(AppConstants.SettingsBackupPath))
            {
                return false;
            }

            var json = File.ReadAllText(AppConstants.SettingsBackupPath);
            restored = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            return restored is not null;
        }
        catch (Exception ex)
        {
            _logger.Error(nameof(SettingsService), "Failed to read settings backup.", ex);
            return false;
        }
    }

    private async Task<AppSettings?> TryReadFileAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            var json = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
            return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
        }
        catch (Exception ex)
        {
            _logger.Error(nameof(SettingsService), $"Failed to parse settings file: {path}", ex);
            return null;
        }
    }

    private static async Task WriteAtomicallyAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        var tempPath = AppConstants.SettingsFilePath + ".tmp";
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        await File.WriteAllTextAsync(tempPath, json, cancellationToken).ConfigureAwait(false);
        File.Move(tempPath, AppConstants.SettingsFilePath, overwrite: true);
    }

    private static AppSettings CreateDefaultSettings()
    {
        var defaultTemplate = Path.Combine(AppContext.BaseDirectory, "Configuration", "default-settings.json");
        if (File.Exists(defaultTemplate))
        {
            try
            {
                var json = File.ReadAllText(defaultTemplate);
                var parsed = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (parsed is not null)
                {
                    NormalizeSettings(parsed);
                    return parsed;
                }
            }
            catch
            {
                // Fall back to compiled defaults if template is missing or unreadable.
            }
        }

        return new AppSettings();
    }

    private static void NormalizeSettings(AppSettings settings)
    {
        settings.General ??= new GeneralSettings();
        settings.Appearance ??= new AppearanceSettings();
        settings.Performance ??= new PerformanceSettings();
        settings.PinnedApps ??= [];

        settings.Appearance.Transparency = Math.Clamp(settings.Appearance.Transparency, 0.08, 1.0);
        settings.Appearance.TaskbarHeight = Math.Clamp(settings.Appearance.TaskbarHeight, 36, 96);
        settings.Appearance.IconSize = Math.Clamp(settings.Appearance.IconSize, 20, 64);
        settings.Appearance.CornerRadius = Math.Clamp(settings.Appearance.CornerRadius, 0, 32);
        settings.Appearance.AnimationIntensity = Math.Clamp(settings.Appearance.AnimationIntensity, 0.0, 1.0);
        settings.Appearance.CustomDockColorHex ??= string.Empty;
        settings.Appearance.CustomIconFrameColorHex ??= string.Empty;
        settings.Appearance.CustomRunningIndicatorColorHex ??= string.Empty;
        settings.Appearance.CustomStartButtonColorHex ??= string.Empty;
        settings.Performance.SystemPollIntervalSeconds = Math.Clamp(settings.Performance.SystemPollIntervalSeconds, 2, 60);
        settings.Performance.PerformanceSampleIntervalSeconds = Math.Clamp(settings.Performance.PerformanceSampleIntervalSeconds, 1, 60);
        settings.Performance.MaxIconCacheEntries = Math.Clamp(settings.Performance.MaxIconCacheEntries, 16, 512);
    }
}

