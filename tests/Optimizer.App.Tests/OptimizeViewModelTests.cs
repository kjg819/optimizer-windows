using Optimizer.ViewModels;

namespace Optimizer.App.Tests;

public sealed class OptimizeViewModelTests
{
    [Fact]
    public void RestartSummary_IsEmpty_BeforeApplying()
    {
        StaRunner.Run(() =>
        {
            var vm = new OptimizeViewModel();

            Assert.False(vm.ShowRestartSummary);
            Assert.False(vm.RestartAfterApply);
            Assert.Equal(string.Empty, vm.RestartSummary);
            Assert.Empty(vm.RestartDetails);
            Assert.False(vm.HasRestartDetails);
            Assert.Equal(0, vm.RestartNeededCount);
        });
    }

    [Fact]
    public void RestartCounts_AreConsistent()
    {
        StaRunner.Run(() =>
        {
            var vm = new OptimizeViewModel();

            Assert.Equal(
                vm.RebootNeededCount + vm.LogoffNeededCount,
                vm.RestartNeededCount);
        });
    }

    [Fact]
    public void RestartHints_AreHidden_Initially()
    {
        StaRunner.Run(() =>
        {
            var vm = new OptimizeViewModel();

            Assert.False(vm.ShowRestartSummary);
            Assert.False(vm.RestartAfterApply);
            Assert.False(vm.ExplorerAfterApply);
            Assert.False(vm.HasRestartDetails);
        });
    }

    [Fact]
    public void Dismiss_KeepsSummaryClosed()
    {
        StaRunner.Run(() =>
        {
            var vm = new OptimizeViewModel();

            vm.DismissRestartCommand.Execute(null);

            Assert.False(vm.ShowRestartSummary);
            Assert.False(vm.RestartAfterApply);
        });
    }

    [Fact]
    public void Catalog_LoadsItems_NoneAppliedInitially()
    {
        StaRunner.Run(() =>
        {
            var vm = new OptimizeViewModel();

            Assert.True(vm.TotalCount > 0);
            Assert.Equal(0, vm.AppliedCount);
        });
    }
}
