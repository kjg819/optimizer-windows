namespace Optimizer.Core.Checks;

/// <summary>
/// 검사 카드의 '고치기'를 실행하기 전에 확인 창에 보여줄 내용.
/// 실제 대화상자는 App 계층에서 띄우고, 문구는 여기서 만든다.
/// </summary>
public sealed record CheckFixPrompt(
    string Title,
    string Message,
    string Detail,
    bool Danger,
    string YesText,
    string NoText)
{
    public static CheckFixPrompt For(
        SystemCheck check,
        string statusText,
        string? evidence,
        string? advice)
    {
        if (check.Fix is not { } fix)
        {
            throw new ArgumentException("수정 동작이 없는 검사입니다.", nameof(check));
        }

        var lines = new List<string>
        {
            $"동작: {fix.Label}",
            fix.Description
        };

        if (!string.IsNullOrWhiteSpace(evidence))
        {
            lines.Add($"현재 상태: {statusText} · {evidence}");
        }

        if (!string.IsNullOrWhiteSpace(advice))
        {
            lines.Add($"권장 조치: {advice}");
        }

        lines.Add(fix.RequiresAdmin
            ? "관리자 권한이 필요합니다."
            : "관리자 권한은 필요하지 않습니다.");
        lines.Add(fix.Reversible
            ? "실행 후 '되돌리기'로 원래 상태로 복구할 수 있습니다."
            : "이 동작은 되돌릴 수 없습니다.");

        return new CheckFixPrompt(
            $"{check.Title} 고치기",
            $"{check.Title} 항목을 지금 고칠까요?",
            string.Join(Environment.NewLine, lines),
            Danger: !fix.Reversible,
            YesText: "고치기",
            NoText: "취소");
    }
}
