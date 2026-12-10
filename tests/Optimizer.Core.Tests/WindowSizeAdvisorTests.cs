using Optimizer.Core.Infrastructure;

namespace Optimizer.Core.Tests;

public sealed class WindowSizeAdvisorTests
{
    [Fact]
    public void Recommend_1080p_UsesComfortableSize()
    {
        var (width, height) = WindowSizeAdvisor.Recommend(1920, 1032);

        Assert.Equal(1632, width);
        Assert.Equal(877, height);
    }

    [Fact]
    public void Recommend_4K_IsCappedAt1920x1200()
    {
        var (width, height) = WindowSizeAdvisor.Recommend(3840, 2120);

        Assert.Equal(1920, width);
        Assert.Equal(1200, height);
    }

    [Fact]
    public void Recommend_SmallScreen_StaysAboveMinimum()
    {
        var (width, height) = WindowSizeAdvisor.Recommend(1366, 728);

        Assert.Equal(1161, width);
        Assert.Equal(619, height);
        Assert.True(width >= 1024);
        Assert.True(height >= 480);
    }

    [Fact]
    public void Recommend_TinyWorkArea_ClampsToMinimum()
    {
        var (width, height) = WindowSizeAdvisor.Recommend(900, 450);

        Assert.Equal(1024, width);
        Assert.Equal(480, height);
    }

    [Fact]
    public void Recommend_InvalidWorkArea_FallsBackToMinimum()
    {
        var (width, height) = WindowSizeAdvisor.Recommend(0, 0);

        Assert.Equal(1024, width);
        Assert.Equal(480, height);
    }
}
