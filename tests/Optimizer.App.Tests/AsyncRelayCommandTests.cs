using System.Windows.Threading;
using Optimizer.Infrastructure;

namespace Optimizer.App.Tests;

public sealed class AsyncRelayCommandTests
{
    [Fact]
    public void Execute_DoesNotReenter_AndReleasesCanExecute()
    {
        StaRunner.Run(() =>
        {
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var count = 0;

            var command = new AsyncRelayCommand(async () =>
            {
                Interlocked.Increment(ref count);
                started.TrySetResult();
                await release.Task;
            });

            command.Execute(null);
            AsyncTestPump.Wait(started.Task);

            Assert.False(command.CanExecute(null));
            command.Execute(null);
            Assert.Equal(1, count);

            release.SetResult();
            PumpUntil(() => command.CanExecute(null));

            Assert.True(command.CanExecute(null));
            Assert.Equal(1, count);
        });
    }

    [Fact]
    public void GenericExecute_BlocksOnlySameItem()
    {
        StaRunner.Run(() =>
        {
            var first = new Item("first");
            var second = new Item("second");
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var count = 0;

            var command = new AsyncRelayCommand<Item>(async _ =>
            {
                Interlocked.Increment(ref count);
                started.TrySetResult();
                await release.Task;
            });

            command.Execute(first);
            AsyncTestPump.Wait(started.Task);

            Assert.False(command.CanExecute(first));
            Assert.True(command.CanExecute(second));

            command.Execute(first);
            command.Execute(second);
            Assert.Equal(2, count);

            release.SetResult();
            PumpUntil(() => command.CanExecute(first));

            Assert.True(command.CanExecute(first));
            Assert.True(command.CanExecute(second));
        });
    }

    private static void PumpUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(3);

        while (!condition() && DateTime.UtcNow < deadline)
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
            Thread.Sleep(5);
        }
    }

    private sealed class Item
    {
        public Item(string name) => Name = name;

        public string Name { get; }
    }
}
