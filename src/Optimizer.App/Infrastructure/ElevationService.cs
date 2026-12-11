using Optimizer.Core.Infrastructure;

namespace Optimizer.Infrastructure;

/// <summary>
/// 관리자 권한 재시작 요청을 한 곳에서 처리한다.
/// UAC를 취소하면 앱을 종료하지 않고 그대로 둔다.
/// </summary>
public static class ElevationService
{
    /// <summary>관리자 권한으로 재시작을 요청한다. 성공하면 현재 앱을 종료한다.</summary>
    /// <returns>재시작 요청이 시작됐는지 (UAC 취소 시 false).</returns>
    public static bool RestartElevated(string? arguments = null)
    {
        if (!Elevation.TryRestartElevated(arguments))
        {
            return false;
        }

        System.Windows.Application.Current?.Shutdown();
        return true;
    }
}
