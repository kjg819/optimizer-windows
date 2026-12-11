using Optimizer.Core.Infrastructure;

namespace Optimizer.Core.Maintenance;

/// <summary>도구 실행 결과.</summary>
public sealed record MaintenanceResult(bool Success, string Message, string? Output = null);

/// <summary>
/// 시스템을 영구 변경하지 않는 정비 도구.
/// 캐시는 다음 사용 때 다시 쌓이므로 저널·복원 지점 대상이 아니다.
/// </summary>
public static class MaintenanceTools
{
    /// <summary>DNS 확인자 캐시를 비운다. 관리자 권한이 없어도 대부분 동작한다.</summary>
    public static MaintenanceResult FlushDns(Func<ProcessOutput>? run = null)
    {
        var output = run?.Invoke() ?? ProcessRunner.Run("ipconfig.exe", "/flushdns", 20000);

        if (output.TimedOut)
        {
            return new MaintenanceResult(
                false,
                "DNS 캐시 비우기가 시간 초과되었습니다. 잠시 후 다시 시도하세요.",
                output.Output);
        }

        if (output.ExitCode != 0)
        {
            return new MaintenanceResult(
                false,
                $"DNS 캐시를 비우지 못했습니다. (종료 코드 {output.ExitCode})",
                output.Output);
        }

        return new MaintenanceResult(
            true,
            "DNS 캐시를 비웠습니다. 다음 접속 때 주소를 다시 확인합니다.",
            output.Output);
    }

    /// <summary>Microsoft Store 캐시를 초기화한다. 설치한 앱과 설정은 유지된다.</summary>
    public static MaintenanceResult ResetStoreCache(Func<ProcessOutput>? run = null)
    {
        var output = run?.Invoke() ?? ProcessRunner.Run("wsreset.exe", string.Empty, 120000);

        if (output.TimedOut)
        {
            return new MaintenanceResult(
                false,
                "Store 캐시 초기화가 시간 초과되었습니다. Store 창을 닫고 다시 시도하세요.",
                output.Output);
        }

        if (output.ExitCode != 0)
        {
            return new MaintenanceResult(
                false,
                $"Store 캐시를 초기화하지 못했습니다. (종료 코드 {output.ExitCode})",
                output.Output);
        }

        return new MaintenanceResult(
            true,
            "Microsoft Store 캐시를 초기화했습니다. Store 창이 열리면 닫아도 됩니다.",
            output.Output);
    }
}
