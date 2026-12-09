using Optimizer.Core.Infrastructure;

namespace Optimizer.Core.Tests;

public sealed class UptimeFormatTests
{
    [Theory]
    [InlineData(0, "1분")]
    [InlineData(90, "1분")]
    [InlineData(600, "10분")]
    [InlineData(3600, "1시간 0분")]
    [InlineData(9000, "2시간 30분")]
    [InlineData(90000, "1일 1시간")]
    public void FormatUptime_ReturnsExpectedText(int seconds, string expected)
    {
        var text = SystemInfoProvider.FormatUptime(TimeSpan.FromSeconds(seconds));
        Assert.Equal(expected, text);
    }
}
