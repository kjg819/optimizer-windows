using System.Text.RegularExpressions;

namespace Optimizer.Core.Diagnostics;

/// <summary>블루스크린 코드 하나의 이름과 확인 방향.</summary>
public sealed record BugCheckInfo(uint Code, string Name, string Hint);

/// <summary>
/// 블루스크린(버그체크) 코드를 사람이 읽을 수 있는 이름과 점검 방향으로 바꾼다.
/// 읽기 전용이며 흔한 코드만 다룬다. 모르는 코드는 이름만 표시하지 않는다.
/// </summary>
public static class BugCheckCatalog
{
    private static readonly Regex CodeRegex = new(
        @"0x([0-9a-fA-F]{1,8})",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Dictionary<uint, BugCheckInfo> Codes = new()
    {
        [0x0000000A] = new(0x0000000A, "IRQL_NOT_LESS_OR_EQUAL",
            "드라이버가 잘못된 메모리 주소에 접근했습니다. 최근 설치한 드라이버·백신·오버클럭을 확인하세요."),
        [0x0000001A] = new(0x0000001A, "MEMORY_MANAGEMENT",
            "메모리 관리 오류입니다. Windows 메모리 진단을 실행하고 램 오버클럭(XMP/EXPO)을 기본값으로 되돌려 보세요."),
        [0x0000001E] = new(0x0000001E, "KMODE_EXCEPTION_NOT_HANDLED",
            "커널 모드 예외입니다. 문제가 된 드라이버를 업데이트하거나 제거하세요. 그래픽 드라이버가 흔한 원인입니다."),
        [0x0000003B] = new(0x0000003B, "SYSTEM_SERVICE_EXCEPTION",
            "시스템 서비스 예외입니다. 그래픽 드라이버 재설치와 Windows 업데이트를 먼저 확인하세요."),
        [0x00000050] = new(0x00000050, "PAGE_FAULT_IN_NONPAGED_AREA",
            "없는 메모리를 참조했습니다. 램 불량 또는 드라이버 문제일 수 있어 메모리 진단을 권장합니다."),
        [0x0000007A] = new(0x0000007A, "KERNEL_DATA_INPAGE_ERROR",
            "디스크에서 데이터를 읽지 못했습니다. SSD·HDD 상태와 케이블을 확인하고 CHKDSK를 실행하세요."),
        [0x0000007E] = new(0x0000007E, "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED",
            "시스템 스레드 예외입니다. 최근 설치한 드라이버·소프트웨어를 제거해 보세요."),
        [0x0000009C] = new(0x0000009C, "MACHINE_CHECK_EXCEPTION",
            "CPU·하드웨어 수준 오류입니다. 오버클럭과 발열, 전원 공급을 확인하세요."),
        [0x0000009F] = new(0x0000009F, "DRIVER_POWER_STATE_FAILURE",
            "절전·종료 중 드라이버가 응답하지 않았습니다. 절전 관련 드라이버(네트워크·USB·그래픽)를 업데이트하세요."),
        [0x000000A0] = new(0x000000A0, "INTERNAL_POWER_ERROR",
            "전원 관리 오류입니다. 최대 절전 모드 파일과 전원 설정을 확인하세요."),
        [0x000000BE] = new(0x000000BE, "ATTEMPTED_WRITE_TO_READONLY_MEMORY",
            "읽기 전용 메모리에 쓰기를 시도했습니다. 드라이버·백신 충돌을 확인하세요."),
        [0x000000C2] = new(0x000000C2, "BAD_POOL_CALLER",
            "드라이버가 메모리 풀을 잘못 사용했습니다. 최근 설치한 드라이버·백신을 확인하세요."),
        [0x000000C5] = new(0x000000C5, "DRIVER_CORRUPTED_EXPOOL",
            "드라이버가 시스템 메모리를 손상시켰습니다. 드라이버 업데이트와 메모리 진단을 권장합니다."),
        [0x000000D1] = new(0x000000D1, "DRIVER_IRQL_NOT_LESS_OR_EQUAL",
            "드라이버가 잘못된 IRQL에서 메모리에 접근했습니다. 네트워크·저장장치 드라이버가 흔한 원인입니다."),
        [0x000000ED] = new(0x000000ED, "UNMOUNTABLE_BOOT_VOLUME",
            "부팅 볼륨을 읽지 못했습니다. 파일 시스템 손상 여부를 확인하고 CHKDSK를 실행하세요."),
        [0x000000EF] = new(0x000000EF, "CRITICAL_PROCESS_DIED",
            "핵심 시스템 프로세스가 종료되었습니다. 시스템 파일 검사(SFC)와 악성코드 검사를 권장합니다."),
        [0x000000F4] = new(0x000000F4, "CRITICAL_OBJECT_TERMINATION",
            "핵심 개체가 강제 종료되었습니다. 저장장치·드라이버·시스템 파일 손상을 확인하세요."),
        [0x00000101] = new(0x00000101, "CLOCK_WATCHDOG_TIMEOUT",
            "CPU 코어가 응답하지 않았습니다. 오버클럭 해제, 발열·전원 확인을 권장합니다."),
        [0x00000116] = new(0x00000116, "VIDEO_TDR_FAILURE",
            "GPU가 응답하지 않아 드라이버를 복구했습니다. 그래픽 드라이버를 재설치하고 오버클럭을 해제하세요."),
        [0x00000124] = new(0x00000124, "WHEA_UNCORRECTABLE_ERROR",
            "하드웨어 오류입니다. 오버클럭 해제와 발열·전원 점검이 필요합니다."),
        [0x00000133] = new(0x00000133, "DPC_WATCHDOG_VIOLATION",
            "드라이버가 오래 응답하지 않았습니다. SSD 펌웨어·저장장치 드라이버를 업데이트하세요."),
        [0x00000139] = new(0x00000139, "KERNEL_SECURITY_CHECK_FAILURE",
            "커널 구조가 손상되었습니다. 드라이버 업데이트와 시스템 파일 검사를 권장합니다."),
        [0x0000013A] = new(0x0000013A, "KERNEL_MODE_HEAP_CORRUPTION",
            "커널 힙이 손상되었습니다. 최근 설치한 드라이버·백신을 확인하세요."),
        [0x00000144] = new(0x00000144, "BUGCODE_USB3_DRIVER",
            "USB 3.0 드라이버 오류입니다. USB 드라이버·허브·연결 장치를 확인하세요."),
        [0x00000154] = new(0x00000154, "UNEXPECTED_STORE_EXCEPTION",
            "저장소 구성 요소 오류입니다. 디스크 상태와 시스템 파일 검사를 확인하세요."),
        [0xC000021A] = new(0xC000021A, "STATUS_SYSTEM_PROCESS_TERMINATED",
            "시스템 프로세스가 종료되었습니다. 시스템 파일 검사와 업데이트 제거를 확인하세요.")
    };

    /// <summary>문자열에서 첫 번째 0x 코드를 읽는다.</summary>
    public static bool TryParse(string? text, out uint code)
    {
        code = 0;

        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var match = CodeRegex.Match(text);
        return match.Success &&
               uint.TryParse(match.Groups[1].Value, System.Globalization.NumberStyles.HexNumber,
                   System.Globalization.CultureInfo.InvariantCulture, out code);
    }

    public static BugCheckInfo? Find(uint code) =>
        Codes.TryGetValue(code, out var info) ? info : null;

    /// <summary>"블루스크린 0x0000009F" 같은 문장에서 설명을 만든다.</summary>
    public static string? DescribeFromText(string? text)
    {
        if (!TryParse(text, out var code))
        {
            return null;
        }

        var info = Find(code);
        return info is null
            ? $"0x{code:X8} — 알려진 코드 목록에 없습니다. 덤프 파일과 이벤트 뷰어를 확인하세요."
            : $"0x{code:X8} {info.Name} — {info.Hint}";
    }
}
