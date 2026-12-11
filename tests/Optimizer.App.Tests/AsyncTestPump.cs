using System.Windows.Threading;

namespace Optimizer.App.Tests;

/// <summary>STA 스레드에서 비동기 작업이 끝날 때까지 Dispatcher를 돌린다.</summary>
internal static class AsyncTestPump
{
    public static void Wait(Task task)
    {
        if (!task.IsCompleted)
        {
            var frame = new DispatcherFrame();
            _ = task.ContinueWith(
                _ => frame.Continue = false,
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            Dispatcher.PushFrame(frame);
        }

        task.GetAwaiter().GetResult();
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
    }
}
