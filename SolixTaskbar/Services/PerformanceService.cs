using System.Diagnostics;
using SolixTaskbar.Models;

namespace SolixTaskbar.Services;

/// <summary>
/// Lightweight on-demand resource sampler for Solix Taskbar.
/// Avoids permanent high-frequency polling threads.
/// </summary>
public sealed class PerformanceService : IPerformanceService
{
    private readonly IIconCacheService _iconCacheService;
    private TimeSpan _lastProcessorTime = TimeSpan.Zero;
    private DateTimeOffset _lastSampleTime = DateTimeOffset.MinValue;

    public PerformanceService(IIconCacheService iconCacheService)
    {
        _iconCacheService = iconCacheService;
    }

    public PerformanceSnapshot CaptureSnapshot()
    {
        using var process = Process.GetCurrentProcess();
        var now = DateTimeOffset.UtcNow;
        var currentCpuTime = process.TotalProcessorTime;
        double cpuPercent = 0.0;

        if (_lastSampleTime != DateTimeOffset.MinValue)
        {
            var elapsedMs = (now - _lastSampleTime).TotalMilliseconds;
            var cpuMs = (currentCpuTime - _lastProcessorTime).TotalMilliseconds;
            if (elapsedMs > 0)
            {
                cpuPercent = Math.Clamp(cpuMs / (elapsedMs * Environment.ProcessorCount) * 100.0, 0.0, 100.0);
            }
        }

        _lastSampleTime = now;
        _lastProcessorTime = currentCpuTime;

        return new PerformanceSnapshot(
            Timestamp: now,
            CpuUsagePercent: Math.Round(cpuPercent, 2),
            WorkingSetMb: Math.Round(process.WorkingSet64 / (1024.0 * 1024.0), 1),
            PrivateMemoryMb: Math.Round(process.PrivateMemorySize64 / (1024.0 * 1024.0), 1),
            ThreadCount: process.Threads.Count,
            CachedIconCount: _iconCacheService.CachedCount,
            Status: "Running");
    }

    public void Dispose()
    {
    }
}

