using System.Text.RegularExpressions;

namespace Optimizer.Core.Checks;

/// <summary>검사 결과 해석 규칙. 값 파싱만 담당해 테스트할 수 있게 분리한다.</summary>
public static class CheckSignals
{
    private static readonly Regex NtfsTrim = new(
        @"NTFS\s+DisableDeleteNotify\s*=\s*(\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex AnyTrim = new(
        @"DisableDeleteNotify\s*=\s*(\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// `fsutil behavior query DisableDeleteNotify` 출력에서 NTFS TRIM 상태를 읽는다.
    /// 0이면 켜짐, 1이면 꺼짐, 해석할 수 없으면 null.
    /// </summary>
    public static bool? TrimEnabled(string? output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return null;
        }

        var match = NtfsTrim.Match(output);
        if (!match.Success)
        {
            match = AnyTrim.Match(output);
        }

        return match.Success ? match.Groups[1].Value == "0" : null;
    }

    /// <summary>FKF_FILTERKEYSON(0x1) 비트로 필터 키 사용 여부를 판정한다.</summary>
    public static bool FilterKeysEnabled(int flags) => (flags & 0x1) != 0;

    /// <summary>메모리 모듈이 1개면 싱글 채널로 동작한다.</summary>
    public static bool IsSingleChannel(int moduleCount) => moduleCount == 1;

    public static string MemoryChannelSummary(int moduleCount, int slotCount) =>
        slotCount > 0 ? $"{moduleCount}개 장착 / {slotCount}슬롯" : $"{moduleCount}개 장착";
}
