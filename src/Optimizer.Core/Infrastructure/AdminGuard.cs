using System.Security.Principal;

namespace Optimizer.Core.Infrastructure;

/// <summary>관리자 권한 여부를 한 번만 판정해 캐시한다.</summary>
public static class AdminGuard
{
    private static readonly bool Detected = Detect();

    public static bool IsElevated => !UseStandardUserPreview && Detected;

    /// <summary>
    /// 검증용: 관리자 권한이 없는 상태를 흉내 낸다. 실제 권한을 올리는 방향으로는 쓸 수 없다.
    /// (미리보기 렌더링에서 비관리자 화면을 확인할 때만 사용)
    /// </summary>
    public static bool UseStandardUserPreview { get; set; }

    private static bool Detect()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch (Exception ex)
        {
            Log.Warn($"권한 확인 실패: {ex.Message}");
            return false;
        }
    }
}
