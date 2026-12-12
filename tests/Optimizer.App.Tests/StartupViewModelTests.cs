using Optimizer.Core.Startup;
using Optimizer.ViewModels;

namespace Optimizer.App.Tests;

public sealed class StartupViewModelTests
{
    [Fact]
    public void ActivateAsync_LoadsOnlyOnce()
    {
        StaRunner.Run(() =>
        {
            var fake = new FakeStartupManager(Array.Empty<StartupEntry>());
            var viewModel = new StartupViewModel(fake);

            AsyncTestPump.Wait(viewModel.ActivateAsync());
            AsyncTestPump.Wait(viewModel.ActivateAsync());

            Assert.True(fake.GetCalls == 1,
                $"calls={fake.GetCalls}, busy={viewModel.IsBusy}, status={viewModel.StatusMessage}");
        });
    }

    [Fact]
    public void ActivateAsync_RetriesAfterFailure()
    {
        StaRunner.Run(() =>
        {
            var fake = new FakeStartupManager(Array.Empty<StartupEntry>())
            {
                FailuresRemaining = 1
            };
            var viewModel = new StartupViewModel(fake);

            AsyncTestPump.Wait(viewModel.ActivateAsync());
            AsyncTestPump.Wait(viewModel.ActivateAsync());

            Assert.Equal(2, fake.GetCalls);
        });
    }

    private sealed class FakeStartupManager : IStartupManager
    {
        private readonly IReadOnlyList<StartupEntry> _entries;

        public FakeStartupManager(IReadOnlyList<StartupEntry> entries) => _entries = entries;

        public int GetCalls { get; private set; }

        public int FailuresRemaining { get; set; }

        public IReadOnlyList<StartupEntry> GetEntries()
        {
            GetCalls++;

            if (FailuresRemaining > 0)
            {
                FailuresRemaining--;
                throw new InvalidOperationException("테스트 실패");
            }

            return _entries;
        }

        public (bool Success, string Message) SetEnabled(StartupEntry entry, bool enabled) =>
            (true, enabled ? "사용" : "사용 안 함");
    }
}
