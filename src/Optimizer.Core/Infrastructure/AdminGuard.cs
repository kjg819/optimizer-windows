using System.Security.Principal;

namespace Optimizer.Core.Infrastructure;

/// <summary>관리자 권한 여부를 한 번만 판정해 캐시한다.</summary>
public static class AdminGuard
{
    public static bool IsElevated { get; } = Detect();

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
