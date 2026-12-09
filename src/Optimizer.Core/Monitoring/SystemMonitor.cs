namespace Optimizer.Core.Monitoring;

/// <summary>
/// CPU / 메모리 / 시스템 드라이브 사용량 샘플러.
/// CPU는 이전 호출과의 커널·유저 시간 델타로 계산한다 (성능 카운터 의존성 없음).
/// </summary>
public sealed class SystemMonitor
{
    private readonly object _gate = new();
    private long _prevIdle;
    private long _prevTotal;
    private double _lastCpuPercent;
    private readonly string _systemDrive;

    public SystemMonitor()
    {
        var root = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
        _systemDrive = root;
        Prime();
    }

    public string SystemDrive => _systemDrive;

    /// <summary>직전 호출 이후의 사용률을 반환한다.</summary>
    public SystemMetrics Sample()
    {
        lock (_gate)
        {
            var cpu = SampleCpu();
            var (used, total) = SampleMemory();
            var memoryPercent = total == 0 ? 0 : used * 100.0 / total;

            long diskTotal = 0;
            long diskFree = 0;
            try
            {
                var drive = new DriveInfo(_systemDrive);
                if (drive.IsReady)
                {
                    diskTotal = drive.TotalSize;
                    diskFree = drive.TotalFreeSpace;
                }
            }
            catch
            {
                // 드라이브 조회 실패는 무시한다.
            }

            var diskFreePercent = diskTotal == 0 ? 0 : diskFree * 100.0 / diskTotal;
            return new SystemMetrics(cpu, memoryPercent, used, total, diskFreePercent, diskFree, diskTotal);
        }
    }

    /// <summary>첫 샘플이 0%로 보이지 않도록 기준값만 잡아 둔다. (UI 스레드를 막지 않는다)</summary>
    private void Prime() => SampleCpu();

    private double SampleCpu()
    {
        try
        {
            if (!NativeMethods.GetSystemTimes(out var idle, out var kernel, out var user))
            {
                return _lastCpuPercent;
            }

            var idleTicks = NativeMethods.FileTime.ToLong(idle);
            var totalTicks = NativeMethods.FileTime.ToLong(kernel) + NativeMethods.FileTime.ToLong(user);

            var idleDelta = idleTicks - _prevIdle;
            var totalDelta = totalTicks - _prevTotal;
            _prevIdle = idleTicks;
            _prevTotal = totalTicks;

            if (totalDelta <= 0)
            {
                return _lastCpuPercent;
            }

            var busy = totalDelta - idleDelta;
            _lastCpuPercent = Math.Clamp(busy * 100.0 / totalDelta, 0, 100);
            return _lastCpuPercent;
        }
        catch
        {
            return _lastCpuPercent;
        }
    }

    private static (ulong used, ulong total) SampleMemory()
    {
        try
        {
            var status = NativeMethods.MemoryStatusEx.Create();
            if (!NativeMethods.GlobalMemoryStatusEx(ref status) || status.TotalPhys == 0)
            {
                return (0, 0);
            }

            return (status.TotalPhys - status.AvailPhys, status.TotalPhys);
        }
        catch
        {
            return (0, 0);
        }
    }
}
