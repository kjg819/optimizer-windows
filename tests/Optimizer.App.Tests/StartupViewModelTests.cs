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

            Assert.Equal(1, fake.GetCalls);
        });
    }

    private sealed class FakeStartupManager : IStartupManager
    {
        private readonly IReadOnlyList<StartupEntry> _entries;

        public FakeStartupManager(IReadOnlyList<StartupEntry> entries) => _entries = entries;

        public int GetCalls { get; private set; }

        public IReadOnlyList<StartupEntry> GetEntries()
        {
            GetCalls++;
            return _entries;
        }

        public (bool Success, string Message) SetEnabled(StartupEntry entry, bool enabled) =>
            (true, enabled ? "사용" : "사용 안 함");
    }
}
