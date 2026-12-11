using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

public sealed class PowerSettingTweakTests
{
    [Fact]
    public void Parse_LegacyValue_UsesCurrentScheme()
    {
        Assert.True(PowerSettingTweak.TryParseOriginalValue("1;2", out var scheme, out var ac, out var dc));

        Assert.Equal("SCHEME_CURRENT", scheme);
        Assert.Equal(1u, ac);
        Assert.Equal(2u, dc);
    }

    [Fact]
    public void Parse_GuidValue_KeepsScheme()
    {
        var guid = Guid.NewGuid();

        Assert.True(PowerSettingTweak.TryParseOriginalValue($"{guid:D};3;4", out var scheme, out var ac, out var dc));

        Assert.Equal(guid.ToString("D"), scheme);
        Assert.Equal(3u, ac);
        Assert.Equal(4u, dc);
    }

    [Fact]
    public void Parse_CurrentSchemeValue_AllowsMissingDc()
    {
        Assert.True(PowerSettingTweak.TryParseOriginalValue("SCHEME_CURRENT;5;", out var scheme, out var ac, out var dc));

        Assert.Equal("SCHEME_CURRENT", scheme);
        Assert.Equal(5u, ac);
        Assert.Null(dc);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-number")]
    [InlineData("SCHEME_CURRENT;not-a-number;")]
    public void Parse_InvalidValue_ReturnsFalse(string? raw)
    {
        Assert.False(PowerSettingTweak.TryParseOriginalValue(raw, out _, out _, out _));
    }
}
