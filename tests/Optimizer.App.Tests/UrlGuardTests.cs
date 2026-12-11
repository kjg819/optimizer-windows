using Optimizer.Infrastructure;

namespace Optimizer.App.Tests;

public sealed class UrlGuardTests
{
    [Theory]
    [InlineData("https://github.com/kjg819/optimizer-windows/releases/tag/v2.0.0", true)]
    [InlineData("https://www.github.com/kjg819/optimizer-windows", true)]
    [InlineData("http://github.com/kjg819/optimizer-windows", false)]
    [InlineData("https://github.com.evil.example/release", false)]
    [InlineData("https://evil.example/github.com", false)]
    [InlineData("file:///C:/Windows/System32/calc.exe", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData(null, false)]
    public void IsTrustedReleaseUrl_ChecksHostAndScheme(string? url, bool expected)
    {
        Assert.Equal(expected, UrlGuard.IsTrustedReleaseUrl(url));
    }
}
