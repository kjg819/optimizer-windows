using Optimizer.Core.Infrastructure;
using Optimizer.Core.Maintenance;

namespace Optimizer.Core.Tests;

public sealed class MaintenanceToolsTests
{
    [Fact]
    public void FlushDns_Success_ReturnsFriendlyMessage()
    {
        var result = MaintenanceTools.FlushDns(() => new ProcessOutput(0, "ok", false));

        Assert.True(result.Success);
        Assert.Contains("DNS 캐시를 비웠습니다", result.Message);
    }

    [Fact]
    public void FlushDns_NonZeroExit_ReportsFailureCode()
    {
        var result = MaintenanceTools.FlushDns(() => new ProcessOutput(5, "denied", false));

        Assert.False(result.Success);
        Assert.Contains("종료 코드 5", result.Message);
        Assert.Equal("denied", result.Output);
    }

    [Fact]
    public void FlushDns_Timeout_ReportsTimeout()
    {
        var result = MaintenanceTools.FlushDns(() => new ProcessOutput(-1, "partial", true));

        Assert.False(result.Success);
        Assert.Contains("시간 초과", result.Message);
    }

    [Fact]
    public void ResetStoreCache_Success_ReturnsFriendlyMessage()
    {
        var result = MaintenanceTools.ResetStoreCache(() => new ProcessOutput(0, string.Empty, false));

        Assert.True(result.Success);
        Assert.Contains("Microsoft Store 캐시를 초기화했습니다", result.Message);
    }

    [Fact]
    public void ResetStoreCache_NonZeroExit_ReportsFailureCode()
    {
        var result = MaintenanceTools.ResetStoreCache(() => new ProcessOutput(1, "error", false));

        Assert.False(result.Success);
        Assert.Contains("종료 코드 1", result.Message);
    }
}
