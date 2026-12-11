using System.IO;
using Optimizer.Core.Journal;
using Optimizer.Core.Tweaks;
using Optimizer.ViewModels;

namespace Optimizer.App.Tests;

public sealed class PersonalizeViewModelTests
{
    [Fact]
    public void ResetAll_WhenTweakThrows_ReleasesItemAndViewModelBusy()
    {
        StaRunner.Run(() =>
        {
            var directory = Path.Combine(
                Path.GetTempPath(), "optimizer-personalize-" + Guid.NewGuid().ToString("N"));

            try
            {
                var journal = new JournalStore(directory);
                var viewModel = new PersonalizeViewModel(new ITweak[] { new ThrowingTweak() }, journal);

                AsyncTestPump.Wait(viewModel.ResetAllAsync(confirm: false));

                Assert.False(viewModel.IsBusy);
                Assert.False(viewModel.Items[0].IsBusy);
                Assert.Contains("1개", viewModel.StatusMessage);
            }
            finally
            {
                try
                {
                    Directory.Delete(directory, recursive: true);
                }
                catch
                {
                    // 무시
                }
            }
        });
    }

    private sealed class ThrowingTweak : ITweak
    {
        public string Id => "test.personalize";
        public string Title => "테스트 항목";
        public string Description => "테스트";
        public TweakCategory Category => TweakCategory.Registry;
        public RiskLevel Risk => RiskLevel.Low;
        public string? EffectNote => null;
        public bool RequiresAdmin => false;
        public bool RequiresReboot => false;
        public TweakRestart Restart => TweakRestart.None;

        public Task<TweakState> CheckAsync(CancellationToken ct = default) =>
            Task.FromResult(TweakState.Applied);

        public Task<IReadOnlyList<TweakChange>> PreviewAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TweakChange>>(Array.Empty<TweakChange>());

        public Task<TweakResult> ApplyAsync(TweakContext context, CancellationToken ct = default) =>
            Task.FromResult(TweakResult.Success(Id, "적용"));

        public Task<TweakResult> RevertAsync(TweakContext context, CancellationToken ct = default) =>
            throw new InvalidOperationException("테스트 예외");
    }
}
