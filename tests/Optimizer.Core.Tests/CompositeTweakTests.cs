using Optimizer.Core.Journal;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

public sealed class CompositeTweakTests : IDisposable
{
    private readonly string _journalDir = Path.Combine(
        Path.GetTempPath(), "optimizer-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task Revert_WithoutJournal_FallsBackToCurrentChildren()
    {
        var child = new FakeTweak(canRevertWithoutJournal: true);
        var composite = new CompositeTweak(
            "test.composite",
            "테스트 복합 항목",
            "설명",
            TweakCategory.Registry,
            RiskLevel.Low,
            () => new ITweak[] { child },
            revertProvider: _ => Array.Empty<ITweak>(),
            fallbackToProvider: true);

        var result = await composite.RevertAsync(
            new TweakContext(new JournalStore(_journalDir)));

        Assert.True(result.IsSuccess);
        Assert.Equal(1, child.RevertCount);
        Assert.True(composite.CanRevertWithoutJournal);
    }

    [Fact]
    public async Task Revert_WithoutJournal_DoesNotFallBack_WhenDisabled()
    {
        var child = new FakeTweak(canRevertWithoutJournal: true);
        var composite = new CompositeTweak(
            "test.composite",
            "테스트 복합 항목",
            "설명",
            TweakCategory.Registry,
            RiskLevel.Low,
            () => new ITweak[] { child },
            revertProvider: _ => Array.Empty<ITweak>());

        var result = await composite.RevertAsync(
            new TweakContext(new JournalStore(_journalDir)));

        Assert.True(result.IsSuccess);
        Assert.Equal(0, child.RevertCount);
        Assert.False(composite.CanRevertWithoutJournal);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_journalDir))
            {
                Directory.Delete(_journalDir, recursive: true);
            }
        }
        catch
        {
            // 무시
        }
    }

    private sealed class FakeTweak : ITweak
    {
        public FakeTweak(bool canRevertWithoutJournal)
        {
            CanRevertWithoutJournal = canRevertWithoutJournal;
        }

        public string Id => "test.child";
        public string Title => "테스트 하위 항목";
        public string Description => "설명";
        public TweakCategory Category => TweakCategory.Registry;
        public RiskLevel Risk => RiskLevel.Low;
        public bool RequiresAdmin => false;
        public bool RequiresReboot => false;
        public TweakRestart Restart => TweakRestart.None;
        public string? EffectNote => null;
        public bool CanRevertWithoutJournal { get; }
        public int RevertCount { get; private set; }

        public Task<TweakState> CheckAsync(CancellationToken ct = default) =>
            Task.FromResult(TweakState.Applied);

        public Task<IReadOnlyList<TweakChange>> PreviewAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TweakChange>>(Array.Empty<TweakChange>());

        public Task<TweakResult> ApplyAsync(TweakContext context, CancellationToken ct = default) =>
            Task.FromResult(TweakResult.Success(Id, "적용했습니다."));

        public Task<TweakResult> RevertAsync(TweakContext context, CancellationToken ct = default)
        {
            RevertCount++;
            return Task.FromResult(TweakResult.Success(Id, "복원했습니다."));
        }
    }
}
