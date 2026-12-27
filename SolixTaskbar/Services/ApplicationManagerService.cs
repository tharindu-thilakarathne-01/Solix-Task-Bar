using SolixTaskbar.Core;
using SolixTaskbar.Models;

namespace SolixTaskbar.Services;

/// <summary>
/// Manages pinned taskbar applications. Full implementation scheduled for Phase 3.
/// </summary>
public sealed class ApplicationManagerService : IApplicationManagerService
{
    private readonly ISettingsService _settingsService;
    private readonly ILoggerService _logger;

    public ApplicationManagerService(ISettingsService settingsService, ILoggerService logger)
    {
        _settingsService = settingsService;
        _logger = logger;
    }

    public IReadOnlyList<TaskbarAppItem> GetPinnedApps() =>
        _settingsService.Current.PinnedApps
            .OrderBy(a => a.SortOrder)
            .ToList();

    public Task AddAppAsync(TaskbarAppItem item)
    {
        _logger.Debug(nameof(ApplicationManagerService), $"AddApp '{item.DisplayName}' (Phase 3 pending).");
        return Task.CompletedTask;
    }

    public Task RemoveAppAsync(string appId)
    {
        _logger.Debug(nameof(ApplicationManagerService), $"RemoveApp '{appId}' (Phase 3 pending).");
        return Task.CompletedTask;
    }

    public Task ReorderAppsAsync(IReadOnlyList<string> orderedIds)
    {
        _logger.Debug(nameof(ApplicationManagerService), "ReorderApps (Phase 3 pending).");
        return Task.CompletedTask;
    }

    public Task UpdateAppAsync(TaskbarAppItem item)
    {
        _logger.Debug(nameof(ApplicationManagerService), $"UpdateApp '{item.DisplayName}' (Phase 3 pending).");
        return Task.CompletedTask;
    }
}

