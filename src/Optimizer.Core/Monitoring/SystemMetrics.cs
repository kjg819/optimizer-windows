namespace Optimizer.Core.Monitoring;

/// <summary>한 번의 샘플링 결과.</summary>
public sealed record SystemMetrics(
    double CpuPercent,
    double MemoryPercent,
    ulong MemoryUsedBytes,
    ulong MemoryTotalBytes,
    double DiskFreePercent,
    long DiskFreeBytes,
    long DiskTotalBytes)
{
    public static SystemMetrics Empty { get; } =
        new(0, 0, 0, 0, 0, 0, 0);
}
