using Optimizer.Core.GameMode;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

public sealed class GameModeTests
{
    [Fact]
    public void State_RoundTrips()
    {
        var state = new GameModeState(DateTimeOffset.Parse("2026-12-11T20:00:00+09:00"),
            new[] { "power.highperf", "reg.notifications" });

        var parsed = GameModeState.Parse(state.ToJson());

        Assert.NotNull(parsed);
        Assert.Equal(state.StartedAt, parsed!.StartedAt);
        Assert.Equal(state.Items, parsed.Items);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData("{ \"Items\": [] }")]
    public void Parse_RejectsInvalidJson(string json)
    {
        Assert.Null(GameModeState.Parse(json));
    }

    [Fact]
    public void Items_ExistInCatalog_AndAreReversible()
    {
        var byId = TweakCatalog.CreateAll().ToDictionary(t => t.Id);

        Assert.NotEmpty(GameModeService.Items);

        foreach (var item in GameModeService.Items)
        {
            Assert.True(byId.TryGetValue(item.Id, out var tweak), $"카탈로그에 없는 ID: {item.Id}");
            Assert.False(tweak!.RequiresAdmin, $"{item.Id}는 관리자 권한이 필요해 게임 모드 대상이 될 수 없다.");
            Assert.False(tweak.RequiresReboot, $"{item.Id}는 재부팅이 필요해 게임 모드 대상이 될 수 없다.");
        }
    }

    [Fact]
    public void Items_HaveUniqueIds()
    {
        Assert.Equal(
            GameModeService.Items.Count,
            GameModeService.Items.Select(i => i.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }
}
