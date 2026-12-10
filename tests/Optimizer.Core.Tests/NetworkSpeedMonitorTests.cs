using Optimizer.Core.Monitoring;

namespace Optimizer.Core.Tests;

public sealed class NetworkSpeedMonitorTests
{
    [Fact]
    public void FirstSample_ReturnsZero()
    {
        var monitor = new NetworkSpeedMonitor();

        var sample = monitor.Sample();

        Assert.Equal(0, sample.DownBytesPerSecond);
        Assert.Equal(0, sample.UpBytesPerSecond);
    }

    [Fact]
    public void SecondSample_IsNonNegative()
    {
        var monitor = new NetworkSpeedMonitor();
        monitor.Sample();

        var sample = monitor.Sample();

        Assert.True(sample.DownBytesPerSecond >= 0);
        Assert.True(sample.UpBytesPerSecond >= 0);
    }
}
