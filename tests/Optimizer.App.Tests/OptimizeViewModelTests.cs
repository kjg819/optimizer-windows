using System.Reflection;
using Optimizer.Core.Journal;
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

    [Fact]
    public void Items_AreSortedByRiskWithinCategory()
    {
        StaRunner.Run(() =>
        {
            var vm = new OptimizeViewModel();
            var items = vm.ItemsView.Cast<TweakItemViewModel>().ToList();

            foreach (var group in items.GroupBy(item => item.CategoryLabel))
            {
                var risks = group.Select(item => item.Risk).ToList();
                Assert.True(risks.SequenceEqual(risks.OrderBy(risk => risk)),
                    $"{group.Key} 카테고리가 권장 → 주의 → 위험 순이 아닙니다.");
            }
        });
    }

    [Fact]
    public void ViewModels_UseSharedJournal()
    {
        StaRunner.Run(() =>
        {
            var optimize = new OptimizeViewModel();
            var checks = new ChecksViewModel();

            var field = typeof(OptimizeViewModel).GetField("_journal",
                BindingFlags.Instance | BindingFlags.NonPublic);
            var checksField = typeof(ChecksViewModel).GetField("_journal",
                BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.Same(JournalStore.Shared, field?.GetValue(optimize));
            Assert.Same(JournalStore.Shared, checksField?.GetValue(checks));
        });
    }
}
