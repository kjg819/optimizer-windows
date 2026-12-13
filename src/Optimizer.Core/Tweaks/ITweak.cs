using Optimizer.Core.Journal;

namespace Optimizer.Core.Tweaks;

public sealed class TweakContext
{
    public TweakContext(JournalStore journal)
    {
        Journal = journal;
    }

    public JournalStore Journal { get; }

    /// <summary>
    /// 원래 값을 기록하고 즉시 디스크에 저장한다. 저장에 실패하면 기록을 되돌리고 false를 반환한다.
    /// 호출자는 false일 때 시스템 값을 바꾸지 않아야 한다.
    /// </summary>
    public bool TryRecord(JournalEntry entry)
    {
        Journal.Record(entry);

        if (Journal.Save())
        {
            return true;
        }

        Journal.Remove(entry);
        return false;
    }

    /// <summary>현재 기록 전체를 저장한다. 실패하면 false.</summary>
    public bool TrySave() => Journal.Save();
}

/// <summary>
/// 최적화 항목 하나. Check는 항상 실제 시스템을 읽어 판정한다.
/// </summary>
public interface ITweak
{
    string Id { get; }

    string Title { get; }

    string Description { get; }

    TweakCategory Category { get; }

    RiskLevel Risk { get; }

    bool RequiresAdmin { get; }

    bool RequiresReboot { get; }

    /// <summary>실제 동작에 반영되는 시점 (없음/로그오프/재부팅).</summary>
    TweakRestart Restart { get; }

    /// <summary>효과 근거가 약한 항목에 대한 정직성 라벨.</summary>
    string? EffectNote { get; }

    Task<TweakState> CheckAsync(CancellationToken ct = default);

    /// <summary>적용 전 변경 내용 미리보기. 적용할 것이 없으면 빈 목록.</summary>
    Task<IReadOnlyList<TweakChange>> PreviewAsync(CancellationToken ct = default);

    Task<TweakResult> ApplyAsync(TweakContext context, CancellationToken ct = default);

    Task<TweakResult> RevertAsync(TweakContext context, CancellationToken ct = default);

    /// <summary>
    /// 복원 기록이 없을 때도 Windows 기본값으로 되돌릴 수 있는지.
    /// 원래 사용자 값을 알 수 없는 항목은 false로 두어 무리하게 변경하지 않는다.
    /// </summary>
    bool CanRevertWithoutJournal => false;
}
