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

    [Fact]
    public void MinProcessor_DefaultFallback_IsAvailable()
    {
        var tweak = new PowerSettingTweak(
            "power.minproc",
            "최소 프로세서 상태 100%",
            "설명",
            Guid.Parse("54533251-82be-4824-96c1-47b60b740d00"),
            Guid.Parse("893dee8e-2bef-41e0-89c6-b55d0929964c"),
            "최소 프로세서 상태",
            100,
            RiskLevel.High,
            defaultAc: 0,
            defaultDc: 5);

        Assert.True(tweak.CanRevertWithoutJournal);
    }

    [Fact]
    public void WithoutDefaults_CannotRevertWithoutJournal()
    {
        var tweak = new PowerSettingTweak(
            "power.coreparking",
            "코어 파킹 해제",
            "설명",
            Guid.Parse("54533251-82be-4824-96c1-47b60b740d00"),
            Guid.Parse("0cc5b647-c1df-4637-891a-dec35c318583"),
            "코어 파킹 최소 코어",
            100);

        Assert.False(tweak.CanRevertWithoutJournal);
    }
}
