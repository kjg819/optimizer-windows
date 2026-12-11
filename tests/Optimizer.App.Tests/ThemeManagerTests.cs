using Optimizer.Infrastructure;

namespace Optimizer.App.Tests;

public sealed class ThemeManagerTests
{
    [Theory]
    [InlineData("light", "light")]
    [InlineData("LIGHT", "light")]
    [InlineData("dark", "dark")]
    [InlineData(null, "dark")]
    [InlineData("unknown", "dark")]
    public void Resolve_HandlesExplicitModes(string? mode, string expected)
    {
        Assert.Equal(expected, ThemeManager.Resolve(mode));
    }

    [Fact]
    public void Resolve_TrimsWhitespace()
    {
        Assert.Equal("light", ThemeManager.Resolve("  light  "));
    }

    [Fact]
    public void Resolve_SystemMode_ReturnsKnownTheme()
    {
        var resolved = ThemeManager.Resolve("system");

        Assert.Contains(resolved, new[] { "light", "dark" });
    }
}
