using Optimizer.Core.Tweaks;

namespace Optimizer.ViewModels;

/// <summary>여러 항목의 현재 상태를 병렬로 조회하고, 끝나는 항목부터 UI에 반영한다.</summary>
internal static class TweakStateLoader
{
    public static async Task LoadAsync(
        IReadOnlyList<TweakItemViewModel> items,
        int parallelism = 6,
        Action? onItemUpdated = null)
    {
        if (items.Count == 0)
        {
            return;
        }

        foreach (var item in items)
        {
            item.SetBusy(true);
        }

        using var gate = new SemaphoreSlim(parallelism);

        var tasks = items.Select(async item =>
        {
            await gate.WaitAsync();

            TweakState state;
            try
            {
                state = await Task.Run(() => item.Tweak.CheckAsync());
            }
            catch
            {
                state = TweakState.Unknown;
            }
            finally
            {
                gate.Release();
            }

            item.SetBusy(false);
            item.SetState(state);
            onItemUpdated?.Invoke();
        });

        await Task.WhenAll(tasks);
    }
}
