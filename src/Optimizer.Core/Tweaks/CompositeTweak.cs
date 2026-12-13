using Optimizer.Core.Infrastructure;

namespace Optimizer.Core.Tweaks;

/// <summary>
/// 여러 하위 항목을 하나로 묶는 항목. 하위 목록은 매 호출 시 생성해
/// 네트워크 인터페이스처럼 환경이 변하는 대상을 따라간다.
/// </summary>
public sealed class CompositeTweak : ITweak
{
    private readonly Func<IReadOnlyList<ITweak>> _provider;
    private readonly Func<TweakContext, IReadOnlyList<ITweak>>? _revertProvider;
    private readonly bool _fallbackToProvider;

    public CompositeTweak(
        string id,
        string title,
        string description,
        TweakCategory category,
        RiskLevel risk,
        Func<IReadOnlyList<ITweak>> provider,
        string? effectNote = null,
        Func<TweakContext, IReadOnlyList<ITweak>>? revertProvider = null,
        bool fallbackToProvider = false)
    {
        Id = id;
        Title = title;
        Description = description;
        Category = category;
        Risk = risk;
        _provider = provider;
        _revertProvider = revertProvider;
        _fallbackToProvider = fallbackToProvider;
        EffectNote = effectNote;
    }

    public string Id { get; }
    public string Title { get; }
    public string Description { get; }
    public TweakCategory Category { get; }
    public RiskLevel Risk { get; }
    public string? EffectNote { get; }
    public bool RequiresAdmin => _provider().Any(t => t.RequiresAdmin);
    public bool RequiresReboot => _provider().Any(t => t.RequiresReboot);
    public TweakRestart Restart => _provider()
        .Select(t => t.Restart)
        .DefaultIfEmpty(TweakRestart.None)
        .Max();

    /// <summary>
    /// 모든 하위 항목이 기본값 복원을 지원하고, 기록 기반 복원에만 의존하지 않을 때 true.
    /// </summary>
    public bool CanRevertWithoutJournal =>
        _provider().All(t => t.CanRevertWithoutJournal) &&
        (_revertProvider is null || _fallbackToProvider);

    public async Task<TweakState> CheckAsync(CancellationToken ct = default)
    {
        var children = _provider();
        if (children.Count == 0)
        {
            return TweakState.Unavailable;
        }

        var states = new List<TweakState>(children.Count);
        foreach (var child in children)
        {
            states.Add(await child.CheckAsync(ct).ConfigureAwait(false));
        }

        if (states.All(s => s == TweakState.Applied))
        {
            return TweakState.Applied;
        }

        // 일부만 적용됨 / 일부만 미적용 → 아직 적용되지 않은 상태로 본다.
        if (states.Any(s => s is TweakState.Applied or TweakState.NotApplied))
        {
            return TweakState.NotApplied;
        }

        return TweakState.Unknown;
    }

    public async Task<IReadOnlyList<TweakChange>> PreviewAsync(CancellationToken ct = default)
    {
        var changes = new List<TweakChange>();
        foreach (var child in _provider())
        {
            changes.AddRange(await child.PreviewAsync(ct).ConfigureAwait(false));
        }

        return changes;
    }

    public async Task<TweakResult> ApplyAsync(TweakContext context, CancellationToken ct = default)
    {
        var failed = new List<string>();
        var messages = new List<string>();

        foreach (var child in _provider())
        {
            var result = await child.ApplyAsync(context, ct).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                failed.Add(result.Message);
            }
            else
            {
                messages.Add(result.Message);
            }
        }

        if (failed.Count > 0)
        {
            Log.Warn($"{Id} 일부 실패: {string.Join(" / ", failed)}");
            return TweakResult.Failed(Id, string.Join(" / ", failed));
        }

        return TweakResult.Success(Id, messages.Count > 0 ? messages[0] : "적용했습니다.");
    }

    public async Task<TweakResult> RevertAsync(TweakContext context, CancellationToken ct = default)
    {
        var failed = new List<string>();
        var messages = new List<string>();

        // 어댑터처럼 적용 시점에만 존재하던 대상을 저널에서 복원한다.
        var children = _revertProvider?.Invoke(context) ?? _provider();

        // 기록이 없을 때도 현재 하위 항목을 기본값으로 되돌릴 수 있게 한다.
        if (_revertProvider is not null && children.Count == 0 && _fallbackToProvider)
        {
            children = _provider();
        }

        foreach (var child in children)
        {
            var result = await child.RevertAsync(context, ct).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                failed.Add(result.Message);
            }
            else
            {
                messages.Add(result.Message);
            }
        }

        if (failed.Count > 0)
        {
            return TweakResult.Failed(Id, string.Join(" / ", failed));
        }

        return TweakResult.Success(Id, messages.Count > 0 ? messages[0] : "복원했습니다.");
    }
}
