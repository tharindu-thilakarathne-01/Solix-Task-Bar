using SolixTaskbar.Core;

namespace SolixTaskbar.Services;

/// <summary>
/// Manages Windows startup registration safely (never modifies startup silently).
/// Full Registry HKCU\...\Run implementation scheduled for Phase 9.
/// </summary>
public sealed class StartupService : IStartupService
{
    private readonly ILoggerService _logger;

    public StartupService(ILoggerService logger)
    {
        _logger = logger;
    }

    public bool IsStartupEnabled() => false;

    public void SetStartupEnabled(bool enabled)
    {
        _logger.Info(nameof(StartupService), $"SetStartupEnabled({enabled}) deferred to Phase 9.");
    }
}

