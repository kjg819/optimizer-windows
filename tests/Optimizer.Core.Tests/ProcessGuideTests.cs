using Optimizer.Core.Processes;

namespace Optimizer.Core.Tests;

public sealed class ProcessGuideTests
{
    [Theory]
    [InlineData("GoogleUpdate", ProcessCategory.Updater, KillAdvice.Recommended)]
    [InlineData("Discord", ProcessCategory.Messenger, KillAdvice.Caution)]
    [InlineData("onedrive", ProcessCategory.SyncBackup, KillAdvice.Avoid)]
    [InlineData("chrome", ProcessCategory.Browser, KillAdvice.Caution)]
    [InlineData("RazerSynapse", ProcessCategory.Peripheral, KillAdvice.Avoid)]
    [InlineData("steamwebhelper", ProcessCategory.GameLauncher, KillAdvice.Caution)]
    [InlineData("unknown-app", ProcessCategory.Other, KillAdvice.Caution)]
    public void Classify_ReturnsExpectedCategoryAndAdvice(
        string name,
        ProcessCategory category,
        KillAdvice advice)
    {
        var result = ProcessGuide.Classify(name);

        Assert.Equal(category, result.Category);
        Assert.Equal(advice, result.Advice);
        Assert.False(string.IsNullOrWhiteSpace(result.Reason));
    }

    [Fact]
    public void Updater_IsOnlyRecommendedGroup()
    {
        var result = ProcessGuide.Classify("MicrosoftEdgeUpdate");

        Assert.Equal(KillAdvice.Recommended, result.Advice);
        Assert.Equal("종료 권장", result.AdviceLabel);
    }
}
