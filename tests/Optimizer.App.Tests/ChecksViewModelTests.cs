using Optimizer.ViewModels;

namespace Optimizer.App.Tests;

public sealed class ChecksViewModelTests
{
    [Fact]
    public void Summary_IsEmpty_UntilScan()
    {
        StaRunner.Run(() =>
        {
            var vm = new ChecksViewModel();
            Assert.Equal("아직 검사하지 않았습니다.", vm.SummaryText);
        });
    }

    [Fact]
    public void Search_FiltersGroupsByTitle()
    {
        StaRunner.Run(() =>
        {
            var vm = new ChecksViewModel();
            vm.SearchText = "TRIM";

            var items = vm.Groups.SelectMany(g => g.Items).ToList();

            Assert.NotEmpty(items);
            Assert.All(items, item =>
                Assert.Contains("TRIM", item.Title, StringComparison.OrdinalIgnoreCase));
        });
    }

    [Fact]
    public void ClearSearch_RestoresAllGroups()
    {
        StaRunner.Run(() =>
        {
            var vm = new ChecksViewModel();
            var before = vm.Groups.Count;

            vm.SearchText = "TRIM";
            Assert.True(vm.Groups.Count <= before);

            vm.ClearSearchCommand.Execute(null);

            Assert.False(vm.HasSearch);
            Assert.Equal(before, vm.Groups.Count);
        });
    }

    [Fact]
    public void IssuesFilter_WithoutRun_ShowsNothing()
    {
        StaRunner.Run(() =>
        {
            var vm = new ChecksViewModel();
            vm.FilterCommand.Execute("Issues");

            Assert.Equal("Issues", vm.Filter);
            Assert.Empty(vm.Groups);
            Assert.True(vm.HasNoResults);
            Assert.Equal("문제·권장 0", vm.IssuesFilterText);
        });
    }

    [Fact]
    public void Search_Whitespace_DoesNotFilter()
    {
        StaRunner.Run(() =>
        {
            var vm = new ChecksViewModel();
            var before = vm.Groups.Count;

            vm.SearchText = "   ";

            Assert.False(vm.HasSearch);
            Assert.Equal(before, vm.Groups.Count);
        });
    }

    [Fact]
    public void ButtonText_StartsAsScanPrompt()
    {
        StaRunner.Run(() =>
        {
            var vm = new ChecksViewModel();
            Assert.Equal("검사 시작", vm.ButtonText);
        });
    }
}
