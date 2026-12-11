using Optimizer.Core.Cleanup;

namespace Optimizer.Core.Tests;

public sealed class CleanupSelectionTests
{
    [Theory]
    [InlineData("Safe", CleanupPreset.Safe)]
    [InlineData("Max", CleanupPreset.Max)]
    [InlineData("Standard", CleanupPreset.Standard)]
    [InlineData("All", CleanupPreset.Standard)]
    [InlineData(null, CleanupPreset.Standard)]
    public void Parse_UnknownFallsBackToStandard(string? key, CleanupPreset expected)
    {
        Assert.Equal(expected, CleanupSelection.Parse(key));
    }

    [Theory]
    [InlineData(CleanupPreset.Safe, true, true, true)]
    [InlineData(CleanupPreset.Safe, true, false, false)]
    [InlineData(CleanupPreset.Safe, false, true, false)]
    [InlineData(CleanupPreset.Standard, true, false, true)]
    [InlineData(CleanupPreset.Standard, false, true, false)]
    [InlineData(CleanupPreset.Max, false, false, true)]
    public void ShouldSelect_FollowsPresetRules(
        CleanupPreset preset,
        bool defaultEnabled,
        bool isLowRisk,
        bool expected)
    {
        Assert.Equal(expected, CleanupSelection.ShouldSelect(
            preset, defaultEnabled, isLowRisk, canSelect: true, isAvailable: true));
    }

    [Theory]
    [InlineData(CleanupPreset.Safe)]
    [InlineData(CleanupPreset.Standard)]
    [InlineData(CleanupPreset.Max)]
    public void ShouldSelect_NeverSelectsUnavailableOrLocked(CleanupPreset preset)
    {
        Assert.False(CleanupSelection.ShouldSelect(
            preset, defaultEnabled: true, isLowRisk: true, canSelect: false, isAvailable: true));

        Assert.False(CleanupSelection.ShouldSelect(
            preset, defaultEnabled: true, isLowRisk: true, canSelect: true, isAvailable: false));
    }

    [Fact]
    public void Summarize_CountsSelectedAvailableAndScanned()
    {
        var items = new[]
        {
            // 선택 + 경로 있음 + 스캔됨 → 선택/정리 가능/용량
            new CleanupItemState(true, true, true, 1024, true, true),
            new CleanupItemState(true, true, true, 2048, true, true),
            // 선택 + 경로 있음 + 미확인 → 선택/미확인
            new CleanupItemState(true, true, false, 0, true, true),
            // 선택했지만 경로 없음 → 어디에도 세지 않음
            new CleanupItemState(true, false, true, 4096, true, true),
            // 선택 안 함 → 제외
            new CleanupItemState(false, true, true, 8192, true, true)
        };

        var summary = CleanupSelection.Summarize(items);

        Assert.Equal(3, summary.SelectedCount);
        Assert.Equal(2, summary.CleanableCount);
        Assert.Equal(1, summary.UnscannedSelectedCount);
        Assert.Equal(3072, summary.SelectedBytes);
    }

    [Fact]
    public void Summarize_Empty_ReturnsZeros()
    {
        var summary = CleanupSelection.Summarize(Array.Empty<CleanupItemState>());

        Assert.Equal(0, summary.SelectedCount);
        Assert.Equal(0, summary.CleanableCount);
        Assert.Equal(0, summary.UnscannedSelectedCount);
        Assert.Equal(0, summary.SelectedBytes);
    }
}
