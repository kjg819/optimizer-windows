using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

public sealed class TweakCatalogTests
{
    private readonly ITestOutputHelper _output;

    public TweakCatalogTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void Catalog_Has63Items_WithUniqueIds()
    {
        var items = TweakCatalog.CreateAll();

        Assert.Equal(63, items.Count);
        Assert.All(items, i => Assert.False(string.IsNullOrWhiteSpace(i.Id)));
        Assert.All(items, i => Assert.False(string.IsNullOrWhiteSpace(i.Title)));
        Assert.Equal(items.Count, items.Select(i => i.Id).Distinct().Count());
    }

    [Fact]
    public void Hidden_Ids_ExistInCatalog()
    {
        var ids = TweakCatalog.CreateAll()
            .Select(t => t.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.NotEmpty(TweakCatalog.HiddenIds);
        Assert.All(TweakCatalog.HiddenIds, id => Assert.Contains(id, ids));
    }

    [Fact]
    public async Task Check_AllItems_ReportAState()
    {
        var items = TweakCatalog.CreateAll();

        foreach (var item in items)
        {
            var state = await item.CheckAsync();
            _output.WriteLine($"{item.Id,-20} {item.Category,-10} {state}");
            Assert.True(Enum.IsDefined(state));
        }
    }

    [Fact]
    public async Task Preview_AllItems_DoesNotThrow()
    {
        foreach (var item in TweakCatalog.CreateAll())
        {
            var changes = await item.PreviewAsync();
            Assert.NotNull(changes);
        }
    }

    [Fact]
    public void RevertWithoutJournal_IsLimitedToKnownDefaults()
    {
        var items = TweakCatalog.CreateAll()
            .ToDictionary(i => i.Id, StringComparer.OrdinalIgnoreCase);

        Assert.True(items["svc.sysmain"].CanRevertWithoutJournal);
        Assert.True(items["reg.vfx"].CanRevertWithoutJournal);
        Assert.True(items["power.highperf"].CanRevertWithoutJournal);
        Assert.True(items["power.minproc"].CanRevertWithoutJournal);
        Assert.True(items["task.telemetry"].CanRevertWithoutJournal);
        Assert.True(items["net.nagle"].CanRevertWithoutJournal);

        // 나머지 전원 세부 설정은 원래 값을 알 수 없어 기본값 복원 대상에서 제외한다.
        foreach (var id in new[]
                 {
                     "power.coreparking",
                     "power.pcieaspm",
                     "power.usbsuspend",
                     "power.diskidle"
                 })
        {
            Assert.False(items[id].CanRevertWithoutJournal, id);
        }
    }
}
