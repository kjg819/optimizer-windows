using System.Windows.Controls;
using Optimizer.ViewModels;

namespace Optimizer.App.Tests;

public sealed class MainViewModelTests
{
    [Fact]
    public void HasRunningWorkIn_DetectsBusyDataContext()
    {
        StaRunner.Run(() =>
        {
            var idle = new ContentControl { DataContext = new FakeRunningWork() };
            var busy = new ContentControl { DataContext = new FakeRunningWork { IsBusy = true } };

            Assert.False(MainViewModel.HasRunningWorkIn(new object[] { idle }));
            Assert.True(MainViewModel.HasRunningWorkIn(new object[] { idle, busy }));
        });
    }

    [Fact]
    public void Navigation_CachesViews()
    {
        StaRunner.Run(() =>
        {
            var first = new ContentControl();
            var second = new ContentControl();
            var viewModel = new MainViewModel(new[]
            {
                new NavItem("first", "First", () => first),
                new NavItem("second", "Second", () => second)
            });

            Assert.Same(first, viewModel.CurrentView);
            Assert.False(viewModel.HasRunningWork);

            Assert.True(viewModel.SelectByKey("second"));
            Assert.Same(second, viewModel.CurrentView);

            Assert.True(viewModel.SelectByKey("first"));
            Assert.Same(first, viewModel.CurrentView);
        });
    }

    private sealed class FakeRunningWork : IRunningWorkSource
    {
        public bool IsBusy { get; set; }
    }
}
