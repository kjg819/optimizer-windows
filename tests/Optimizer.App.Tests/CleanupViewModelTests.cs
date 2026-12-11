using Optimizer.ViewModels;

namespace Optimizer.App.Tests;

public sealed class CleanupViewModelTests
{
    [Fact]
    public void SelectedOnly_ShowsOnlyCheckedItems()
    {
        StaRunner.Run(() =>
        {
            var vm = new CleanupViewModel();

            // 정의에 따라 기본 선택이 있을 수 있으므로 '선택 + 이 PC에 있음'을 기준으로 센다.
            var expected = vm.Items.Count(item => item.IsSelected && item.IsAvailable);

            vm.ToggleSelectedCommand.Execute(null);

            Assert.True(vm.ShowSelectedOnly);
            Assert.Equal($"{expected} / {vm.Items.Count}개 표시", vm.VisibleCountText);
        });
    }

    [Fact]
    public void SelectedOnly_ToggleOff_RestoresAll()
    {
        StaRunner.Run(() =>
        {
            var vm = new CleanupViewModel();
            var before = vm.VisibleCountText;

            vm.ToggleSelectedCommand.Execute(null);
            vm.ToggleSelectedCommand.Execute(null);

            Assert.False(vm.ShowSelectedOnly);
            Assert.Equal(before, vm.VisibleCountText);
        });
    }

    [Fact]
    public void SelectedOnly_AddsNewlyCheckedItem()
    {
        StaRunner.Run(() =>
        {
            var vm = new CleanupViewModel();
            var target = vm.Items.First(item => !item.IsSelected && item.IsAvailable);

            vm.ToggleSelectedCommand.Execute(null);
            var before = vm.Items.Count(item => item.IsSelected && item.IsAvailable);

            target.IsSelected = true;

            var after = vm.Items.Count(item => item.IsSelected && item.IsAvailable);

            Assert.Equal(before + 1, after);
            Assert.Equal($"{after} / {vm.Items.Count}개 표시", vm.VisibleCountText);
        });
    }
}
