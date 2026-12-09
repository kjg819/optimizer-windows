using Optimizer.Core.Journal;

namespace Optimizer.Core.Checks;

/// <summary>수정 동작 실행 결과.</summary>
public sealed record CheckFixResult(bool Success, string Message)
{
    public static CheckFixResult Ok(string message) => new(true, message);

    public static CheckFixResult Fail(string message) => new(false, message);
}

/// <summary>
/// 수정 동작에 넘기는 컨텍스트. 시스템 값을 바꾸기 전에 원래 값을 저널에 기록해 되돌릴 수 있게 한다.
/// </summary>
public sealed class CheckFixContext
{
    private readonly JournalStore? _journal;

    public CheckFixContext(string checkId, JournalStore? journal)
    {
        CheckId = checkId;
        _journal = journal;
    }

    public string CheckId { get; }

    public bool HasJournal => _journal is not null;

    /// <summary>변경 전 값을 기록한다. 같은 대상은 최초 값만 유지한다.</summary>
    public void Record(string target, string? originalValue, string? appliedValue, string valueType = "INT")
    {
        if (_journal is null)
        {
            return;
        }

        _journal.Record(new JournalEntry
        {
            TweakId = CheckId,
            Adapter = "check",
            Target = target,
            ExistedBefore = originalValue is not null,
            ValueType = valueType,
            OriginalValue = originalValue,
            AppliedValue = appliedValue
        });

        _journal.Save();
    }

    public JournalEntry? Find(string target) => _journal?.Find(CheckId, target);

    public IReadOnlyList<JournalEntry> FindAll() =>
        _journal is null ? Array.Empty<JournalEntry>() : _journal.FindAll(CheckId).ToList();

    public void Forget(string target)
    {
        if (_journal is null)
        {
            return;
        }

        var entry = _journal.Find(CheckId, target);
        if (entry is null)
        {
            return;
        }

        _journal.Remove(entry);
        _journal.Save();
    }
}

/// <summary>
/// 검사 결과에서 바로 실행할 수 있는 수정 동작.
/// 되돌리기 함수가 있으면 저널 기록을 근거로 원래 값으로 되돌린다.
/// </summary>
public sealed class CheckFix
{
    private readonly Func<CheckFixContext, CancellationToken, Task<CheckFixResult>> _apply;
    private readonly Func<CheckFixContext, CancellationToken, Task<CheckFixResult>>? _revert;

    public CheckFix(
        string label,
        string description,
        Func<CheckFixContext, CancellationToken, Task<CheckFixResult>> apply,
        Func<CheckFixContext, CancellationToken, Task<CheckFixResult>>? revert = null,
        bool requiresAdmin = true)
    {
        Label = label;
        Description = description;
        _apply = apply;
        _revert = revert;
        RequiresAdmin = requiresAdmin;
    }

    /// <summary>버튼에 표시할 짧은 동작 이름.</summary>
    public string Label { get; }

    /// <summary>실행 전에 보여줄 설명.</summary>
    public string Description { get; }

    public bool RequiresAdmin { get; }

    public bool Reversible => _revert is not null;

    public Task<CheckFixResult> ApplyAsync(CheckFixContext context, CancellationToken ct = default) =>
        _apply(context, ct);

    public Task<CheckFixResult> RevertAsync(CheckFixContext context, CancellationToken ct = default) =>
        _revert is null
            ? Task.FromResult(CheckFixResult.Fail("이 동작은 되돌릴 수 없습니다."))
            : _revert(context, ct);
}
