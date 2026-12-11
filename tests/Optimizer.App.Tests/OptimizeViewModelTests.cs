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
    public void AppliedPercent_IsZero_WithoutItems()
    {
        StaRunner.Run(() =>
        {
            var vm = new OptimizeViewModel();

            if (vm.TotalCount == 0)
            {
                Assert.Equal(0, vm.AppliedPercent);
            }
            else
            {
                Assert.InRange(vm.AppliedPercent, 0, 100);
            }
        });
    }
}
