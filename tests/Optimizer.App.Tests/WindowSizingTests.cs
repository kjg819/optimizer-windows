using Optimizer.Infrastructure;

namespace Optimizer.App.Tests;

public sealed class WindowSizingTests
{
    [Fact]
    public void Clamp_LeavesWindowThatFits()
    {
        var (width, height) = WindowSizing.Clamp(760, 640, 1920, 1040);

        Assert.Equal(760, width);
        Assert.Equal(640, height);
    }

    [Fact]
    public void Clamp_ShrinksToSmallWorkArea()
    {
        var (width, height) = WindowSizing.Clamp(900, 660, 910, 614);

        Assert.Equal(886, width);
        Assert.Equal(590, height);
    }

    [Fact]
    public void Clamp_KeepsUsableMinimum()
    {
        var (width, height) = WindowSizing.Clamp(760, 640, 500, 300);

        Assert.Equal(640, width);
        Assert.Equal(420, height);
    }
}
