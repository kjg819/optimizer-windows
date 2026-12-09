using System.Diagnostics;

namespace Optimizer.Core.Infrastructure;

/// <summary>관리자 권한으로 앱을 다시 실행한다.</summary>
public static class Elevation
{
    public const string ElevatedArgument = "--relaunched-elevated";

    public static bool TryRestartElevated(string? arguments = null)
    {
        try
        {
            var exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath))
            {
                Log.Warn("승격 실패: 실행 파일 경로를 확인할 수 없습니다.");
                return false;
            }

            var startInfo = new ProcessStartInfo(exePath)
            {
                UseShellExecute = true,
                Verb = "runas",
                Arguments = arguments ?? ElevatedArgument
            };

            Process.Start(startInfo);
            Log.Info("관리자 권한으로 재실행을 요청했습니다.");
            return true;
        }
        catch (Exception ex)
        {
            // 사용자가 UAC를 취소한 경우 포함.
            Log.Warn($"승격 재실행 실패: {ex.Message}");
            return false;
        }
    }
}
