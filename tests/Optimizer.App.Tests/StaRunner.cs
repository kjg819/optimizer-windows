using System.Windows.Threading;

namespace Optimizer.App.Tests;

/// <summary>
/// WPF 뷰모델은 STA 스레드가 필요하다. 창을 띄우지 않고 테스트 본문만 STA에서 실행한다.
/// </summary>
internal static class StaRunner
{
    public static void Run(Action action)
    {
        Exception? captured = null;

        var thread = new Thread(() =>
        {
            try
            {
                // Dispatcher가 없으면 일부 WPF 타입이 생성되지 않는다.
                var dispatcher = Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(dispatcher));
                action();
            }
            catch (Exception ex)
            {
                captured = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join(TimeSpan.FromSeconds(60));

        if (!thread.IsAlive && captured is not null)
        {
            throw new InvalidOperationException("STA 테스트 실행 실패", captured);
        }

        if (thread.IsAlive)
        {
            throw new TimeoutException("STA 테스트가 60초 안에 끝나지 않았습니다.");
        }
    }
}
