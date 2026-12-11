using System.Diagnostics;
using System.Runtime.InteropServices;
using Optimizer.Core.Infrastructure;

namespace Optimizer.Core.Processes;

/// <summary>
/// 프로세스 일시중지/재개. Windows 공식 API는 아니지만 널리 쓰이는 NtSuspendProcess를 사용한다.
/// 게임 모드에서 사용자가 고른 백그라운드 앱만 대상으로 하며, 종료와 달리 데이터가 남는다.
/// </summary>
public static class ProcessSuspender
{
    private const uint ProcessSuspendResume = 0x0800;

    /// <summary>보호 프로세스·자기 자신은 제어하지 않는다.</summary>
    public static bool CanControl(string? name, int processId)
    {
        if (processId <= 0 || processId == Environment.ProcessId || string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        return !BackgroundProcessService.ProtectedNames.Contains(
            BackgroundProcessService.NormalizeName(name));
    }

    public static (bool Success, string Message) TrySuspend(int processId, string name) =>
        Invoke(processId, name, suspend: true);

    public static (bool Success, string Message) TryResume(int processId, string name) =>
        Invoke(processId, name, suspend: false);

    private static (bool Success, string Message) Invoke(int processId, string name, bool suspend)
    {
        if (!CanControl(name, processId))
        {
            return (false, "보호된 프로세스는 일시중지할 수 없습니다.");
        }

        var action = suspend ? "일시중지" : "재개";
        var handle = OpenProcess(ProcessSuspendResume, false, processId);

        if (handle == IntPtr.Zero)
        {
            var error = Marshal.GetLastWin32Error();
            Log.Warn($"{name} {action} 실패 (PID {processId}, Win32 {error})");
            return (false, $"프로세스를 열지 못했습니다. (오류 {error})");
        }

        try
        {
            var status = suspend ? NtSuspendProcess(handle) : NtResumeProcess(handle);

            if (status != 0)
            {
                Log.Warn($"{name} {action} 실패 (PID {processId}, NTSTATUS 0x{status:X8})");
                return (false, $"{action}하지 못했습니다. (상태 0x{status:X8})");
            }

            Log.Info($"{name} {action} (PID {processId})");
            return (true, $"{name} {action} 완료");
        }
        catch (Exception ex)
        {
            Log.Error($"{name} {action} 예외", ex);
            return (false, ex.Message);
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint desiredAccess, bool inheritHandle, int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("ntdll.dll")]
    private static extern int NtSuspendProcess(IntPtr processHandle);

    [DllImport("ntdll.dll")]
    private static extern int NtResumeProcess(IntPtr processHandle);
}
