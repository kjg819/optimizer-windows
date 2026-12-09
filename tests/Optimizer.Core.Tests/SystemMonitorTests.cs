using Optimizer.Core.Monitoring;

namespace Optimizer.Core.Tests;

public sealed class SystemMonitorTests
{
    [Fact]
    public void Sample_ReturnsValuesWithinRange()
    {
        var monitor = new SystemMonitor();

        Thread.Sleep(60);
        var metrics = monitor.Sample();

        Assert.InRange(metrics.CpuPercent, 0, 100);
        Assert.InRange(metrics.MemoryPercent, 0, 100);
        Assert.True(metrics.MemoryTotalBytes > 0, "전체 메모리는 0보다 커야 한다.");
        Assert.InRange(metrics.DiskFreePercent, 0, 100);
        Assert.True(metrics.DiskTotalBytes >= metrics.DiskFreeBytes);
    }

    [Fact]
    public void SystemDrive_IsRooted()
    {
        var monitor = new SystemMonitor();

        Assert.EndsWith("\\", monitor.SystemDrive);
    }
}
