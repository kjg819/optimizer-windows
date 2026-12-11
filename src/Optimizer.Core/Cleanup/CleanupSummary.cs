namespace Optimizer.Core.Cleanup;

/// <summary>
/// 정리 후 일반 사용자에게 보여줄 안내 문구를 만든다.
/// 영문 예외 메시지·전체 경로 대신 원인과 해결 방법만 짧게 정리한다.
/// </summary>
public static class CleanupSummary
{
    /// <summary>
    /// 건너뛴 파일 수·용량·사유를 쉬운 문장으로 요약한다.
    /// 건너뛴 파일도 오류도 없으면 빈 문자열.
    /// </summary>
    public static string BuildSkipExplanation(
        int skippedFiles,
        long skippedBytes,
        int inUseFiles,
        int deniedFiles,
        int errorCount)
    {
        if (skippedFiles <= 0)
        {
            return errorCount > 0
                ? "일부 항목을 정리하지 못했습니다." + Environment.NewLine +
                  "잠시 후 다시 시도하거나, PC를 다시 시작한 뒤 시도해 보세요."
                : string.Empty;
        }

        var sizeText = skippedBytes > 0 ? $"약 {FormatBytes(skippedBytes)}" : string.Empty;
        var head = sizeText.Length > 0
            ? $"파일 {skippedFiles:N0}개({sizeText})를 정리하지 못했습니다."
            : $"파일 {skippedFiles:N0}개를 정리하지 못했습니다.";

        var lines = new List<string> { head };

        var protectedFiles = Math.Max(0, skippedFiles - inUseFiles - deniedFiles);
        var reasons = new List<string>();
        if (inUseFiles > 0)
        {
            reasons.Add($"다른 프로그램이 사용 중 · {inUseFiles:N0}개");
        }

        if (deniedFiles > 0)
        {
            reasons.Add($"권한이 없어 건너뜀 · {deniedFiles:N0}개");
        }

        if (protectedFiles > 0)
        {
            reasons.Add($"Windows가 보호하는 파일 등 · {protectedFiles:N0}개");
        }

        if (reasons.Count > 0)
        {
            lines.Add(string.Empty);
            lines.AddRange(reasons.Select(reason => "· " + reason));
        }

        var actions = new List<string>();
        if (inUseFiles > 0)
        {
            actions.Add("사용 중인 파일은 해당 프로그램을 닫은 뒤 다시 정리해 보세요.");
        }

        if (deniedFiles > 0)
        {
            actions.Add("권한이 필요한 파일은 앱을 관리자 권한으로 다시 실행한 뒤 시도해 보세요.");
        }

        if (protectedFiles > 0)
        {
            actions.Add("Windows가 보호하는 파일은 삭제되지 않습니다. 그대로 두어도 PC 사용에 문제가 없습니다.");
        }

        if (actions.Count > 0)
        {
            lines.Add(string.Empty);
            lines.AddRange(actions);
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// 휴지통 비우기가 선택됐을 때 정리 확인 창에 넣을 경고 문구.
    /// 선택되지 않았으면 빈 문자열을 돌려준다.
    /// </summary>
    public static string BuildRecycleBinWarning(bool includesRecycleBin, long bytes, int files)
    {
        if (!includesRecycleBin)
        {
            return string.Empty;
        }

        var sizeText = bytes > 0 && files > 0
            ? $"약 {FormatBytes(bytes)} · 파일 {files:N0}개"
            : bytes > 0
                ? $"약 {FormatBytes(bytes)}"
                : files > 0
                    ? $"파일 {files:N0}개"
                    : string.Empty;

        var targetText = sizeText.Length > 0 ? $" ({sizeText})" : string.Empty;

        return $"휴지통 비우기가 포함되어 있습니다{targetText}." + Environment.NewLine +
               "휴지통에 있던 파일은 영구 삭제되며, Windows의 '삭제 취소'로도 되돌릴 수 없습니다.";
    }

    private static string FormatBytes(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        var value = (double)bytes;
        var unit = 0;

        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return unit >= 3
            ? $"{value:0.0} {units[unit]}"
            : $"{value:0} {units[unit]}";
    }
}
