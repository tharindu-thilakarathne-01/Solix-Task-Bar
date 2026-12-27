namespace SolixTaskbar.Models;

/// <summary>
/// Point-in-time resource usage snapshot for Solix Taskbar.
/// </summary>
public sealed record PerformanceSnapshot(
    DateTimeOffset Timestamp,
    double CpuUsagePercent,
    double WorkingSetMb,
    double PrivateMemoryMb,
    int ThreadCount,
    int CachedIconCount,
    string Status);

