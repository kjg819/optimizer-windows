using Optimizer.Core.Diagnostics;

namespace Optimizer.Core.Tests;

public sealed class DisplayModeVerdictTests
{
    [Theory]
    [InlineData(60, 144)]
    [InlineData(60, 120)]
    [InlineData(100, 144)]
    [InlineData(120, 165)]
    public void BelowMax_IsDetected(int current, int max)
    {
        Assert.True(DisplayModeVerdict.IsBelowMax(current, max));
    }

    [Theory]
    [InlineData(144, 144)]
    [InlineData(60, 60)]
    [InlineData(60, 61)]
    [InlineData(144, 60)]
    public void AtOrAboveMax_IsNotReported(int current, int max)
    {
        Assert.False(DisplayModeVerdict.IsBelowMax(current, max));
    }
}
