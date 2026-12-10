using Optimizer.Core.Journal;

namespace Optimizer.ViewModels;

/// <summary>변경 이력 한 줄. 같은 항목(TweakId)의 저널 기록을 묶어 보여준다.</summary>
public sealed class JournalRowViewModel
{
    public JournalRowViewModel(IReadOnlyList<JournalEntry> entries, string title, bool canRevert)
    {
        Entries = entries;
        Title = title;
        CanRevert = canRevert;

        var first = entries[0];
        TweakId = first.TweakId;
        IsCheck = string.Equals(first.Adapter, "check", StringComparison.OrdinalIgnoreCase);
        AppliedAt = entries.Max(e => e.AppliedAt);
        RequiresReboot = entries.Any(e => e.RebootRequired);

        TargetText = entries.Count == 1 ? Shorten(first.Target) : $"{entries.Count}개 대상";
        TargetTooltip = string.Join(Environment.NewLine, entries.Select(e => e.Target));
        ValueText = entries.Count == 1
            ? $"{Show(first.OriginalValue)} → {Show(first.AppliedValue)}"
            : $"{entries.Count}개 값 변경";
    }

    public IReadOnlyList<JournalEntry> Entries { get; }

    public string TweakId { get; }

    public bool IsCheck { get; }

    public string Title { get; }

    public string BadgeText => IsCheck ? "검사" : "최적화";

    public string TargetText { get; }

    public string TargetTooltip { get; }

    public string ValueText { get; }

    public DateTimeOffset AppliedAt { get; }

    public string AppliedText => AppliedAt.ToLocalTime().ToString("M월 d일 HH:mm");

    public bool RequiresReboot { get; }

    public bool CanRevert { get; }

    public string RevertHint => CanRevert
        ? "이 항목을 적용 전 값으로 되돌립니다."
        : IsCheck
            ? "시스템 검사에서 관리하는 항목입니다."
            : "되돌릴 수 없는 항목입니다.";

    private static string Show(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "(값 없음)";
        }

        return value.Length <= 24 ? value : value[..24] + "…";
    }

    private static string Shorten(string target)
    {
        if (target.Length <= 48)
        {
            return target;
        }

        return "…" + target[^47..];
    }
}
