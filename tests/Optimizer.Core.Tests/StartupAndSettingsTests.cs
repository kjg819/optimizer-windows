using Optimizer.Core.Settings;
using Optimizer.Core.Startup;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

public sealed class StartupAndSettingsTests
{
    [Fact]
    public void SettingsCatalog_Has18Items_WithUniqueIds()
    {
        var items = SettingsCatalog.CreateAll();

        Assert.Equal(18, items.Count);
        Assert.Equal(items.Count, items.Select(i => i.Id).Distinct().Count());
        Assert.All(items, i => Assert.False(string.IsNullOrWhiteSpace(i.Title)));
    }

    [Theory]
    [InlineData("set.classic.menu")]
    [InlineData("set.home.hide")]
    [InlineData("set.gallery.hide")]
    [InlineData("set.taskbar.nocombine")]
    [InlineData("set.context.takeownership")]
    [InlineData("set.context.terminal")]
    public void SettingsCatalog_ContainsExplorerTweaks(string id)
    {
        var item = Assert.Single(SettingsCatalog.CreateAll().Where(i => i.Id == id));

        Assert.False(item.RequiresAdmin);
        Assert.Equal(TweakRestart.Explorer, item.Restart);
    }

    [Fact]
    public async Task SettingsCatalog_Check_ReportsState()
    {
        foreach (var item in SettingsCatalog.CreateAll())
        {
            var state = await item.CheckAsync();
            Assert.True(Enum.IsDefined(state));
        }
    }

    [Fact]
    public void Settings_HiddenIds_ExistInCatalog()
    {
        var ids = SettingsCatalog.CreateAll()
            .Select(i => i.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.NotEmpty(SettingsCatalog.HiddenIds);
        Assert.All(SettingsCatalog.HiddenIds, id => Assert.Contains(id, ids));
    }

    [Fact]
    public void StartupManager_ListsEntriesWithoutThrowing()
    {
        var entries = new StartupManager().GetEntries();

        Assert.All(entries, e =>
        {
            Assert.False(string.IsNullOrWhiteSpace(e.Name));
            Assert.False(string.IsNullOrWhiteSpace(e.ApprovedValueName));
            Assert.False(string.IsNullOrWhiteSpace(e.LocationLabel));
        });
    }
}
