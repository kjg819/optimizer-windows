namespace Optimizer.Core.Cleanup;

/// <summary>정리 프리셋.</summary>
public enum CleanupPreset
{
    Safe,
    Standard,
    Max
}

/// <summary>선택·스캔 상태 계산에 필요한 항목 값만 담는다. (ViewModel과 분리해 테스트 가능)</summary>
public readonly record struct CleanupItemState(
    bool IsSelected,
    bool IsAvailable,
    bool IsScanned,
    long Bytes,
    bool DefaultEnabled,
    bool IsLowRisk);

/// <summary>선택 요약. 화면 표시 숫자는 모두 여기서 나온다.</summary>
public sealed record CleanupSelectionSummary(
    int SelectedCount,
    int CleanableCount,
    int UnscannedSelectedCount,
    long SelectedBytes);

/// <summary>
/// 정리 화면의 선택 규칙. 프리셋이 어떤 항목을 고르는지, 숫자를 어떻게 세는지를
/// UI 없이 검증할 수 있도록 순수 함수로 둔다.
/// </summary>
public static class CleanupSelection
{
    /// <summary>프리셋 키(Safe/Standard/Max)를 해석한다. 모르는 값은 표준으로 본다.</summary>
    public static CleanupPreset Parse(string? key) => key switch
    {
        "Safe" => CleanupPreset.Safe,
        "Max" => CleanupPreset.Max,
        _ => CleanupPreset.Standard
    };

    /// <summary>
    /// 프리셋이 이 항목을 선택하는지. 선택 불가(관리자 권한 없음)이거나 경로가 없으면 항상 false.
    /// </summary>
    public static bool ShouldSelect(
        CleanupPreset preset,
        bool defaultEnabled,
        bool isLowRisk,
        bool canSelect,
        bool isAvailable)
    {
        if (!canSelect || !isAvailable)
        {
            return false;
        }

        return preset switch
        {
            CleanupPreset.Safe => defaultEnabled && isLowRisk,
            CleanupPreset.Max => true,
            _ => defaultEnabled
        };
    }

    /// <summary>
    /// 선택·정리 가능 개수를 센다.
    /// - 선택: 선택 + 경로 있음
    /// - 정리 가능: 선택 + 경로 있음 + 이번 스캔에서 확인됨
    /// - 미확인: 선택 + 경로 있음 + 스캔 안 됨 (정리에서 제외)
    /// </summary>
    public static CleanupSelectionSummary Summarize(IEnumerable<CleanupItemState> items)
    {
        var selected = 0;
        var cleanable = 0;
        var unscanned = 0;
        long bytes = 0;

        foreach (var item in items)
        {
            if (!item.IsSelected || !item.IsAvailable)
            {
                continue;
            }

            selected++;

            if (item.IsScanned)
            {
                cleanable++;
                bytes += item.Bytes;
            }
            else
            {
                unscanned++;
            }
        }

        return new CleanupSelectionSummary(selected, cleanable, unscanned, bytes);
    }
}
