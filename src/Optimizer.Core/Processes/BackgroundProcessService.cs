using System.Diagnostics;

namespace Optimizer.Core.Processes;

/// <summary>백그라운드 프로세스 한 줄.</summary>
public sealed record BackgroundProcess(
    int Id,
    string Name,
    string? Path,
    long WorkingSetBytes,
    TimeSpan CpuTime,
    DateTime? StartedAt,
    bool CanKill);

/// <summary>
/// "창이 없는 사용자 앱"만 골라낸다. 시스템·서비스·안티치트·보안 프로그램은 제외한다.
/// 목록만 보여주고, 종료는 사용자가 개별적으로 확인 후 실행한다.
/// </summary>
public sealed class BackgroundProcessService
{
    /// <summary>종료하면 안 되는 프로세스. (시스템·셸·보안·안티치트)</summary>
    public static readonly IReadOnlySet<string> ProtectedNames = new HashSet<string>(
        new[]
        {
            "system", "registry", "memory compression", "idle",
            "smss", "csrss", "wininit", "winlogon", "services", "lsass", "lsm",
            "svchost", "dwm", "fontdrvhost", "sihost", "ctfmon", "explorer",
            "taskhostw", "searchhost", "startmenuexperiencehost",
            "shellexperiencehost", "runtimebroker", "dllhost", "conhost",
            "msmpeng", "securityhealthservice", "securityhealthsystray",
            "mpdefendercoreservice", "nissrv", "smartscreen",
            "vgc", "vgk", "vgtray", "easyanticheat", "easyanticheat_eos",
            "beservice", "battleye", "anticheatexpert",
            "avastui", "avastsvc", "avgsvc", "avgui", "nortonsecurity", "nortonui",
            "bdagent", "bdservicehost", "avp", "kavfs", "ekrn", "egui",
            "mcshield", "mcuicnt", "sophoshealth", "csagent", "sentinelagent",
            "cbdefense", "cylancesvc", "mbam", "malwarebytes", "xagt", "falcon-sensor",
            "v3main", "v3medic", "v3service", "v3ui", "ahnlab",
            "optimizer"
        },
        StringComparer.OrdinalIgnoreCase);

    /// <summary>목록에 넣을지 판단한다. (순수 함수 — 테스트 대상)</summary>
    public static bool IsBackgroundApp(
        string? name,
        string? path,
        int sessionId,
        int currentSessionId,
        bool hasMainWindow)
    {
        if (string.IsNullOrWhiteSpace(name) || ProtectedNames.Contains(NormalizeName(name)))
        {
            return false;
        }

        if (sessionId != currentSessionId || hasMainWindow)
        {
            return false;
        }

        // 경로를 확인할 수 없으면 시스템 프로세스일 수 있어 제외한다.
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (!string.IsNullOrWhiteSpace(windows) &&
            path.StartsWith(windows + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // Store 앱은 시스템이 관리하므로 건드리지 않는다.
        return !path.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase);
    }

    public static string NormalizeName(string name)
    {
        var trimmed = name.Trim();
        var withoutExtension = trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? trimmed[..^4]
            : trimmed;

        return withoutExtension.ToLowerInvariant();
    }

    /// <summary>현재 세션에서 창이 없는 사용자 앱을 메모리 사용량 순으로 돌려준다.</summary>
    public IReadOnlyList<BackgroundProcess> List(int max = 60)
    {
        var currentSession = Process.GetCurrentProcess().SessionId;
        var results = new List<BackgroundProcess>();

        foreach (var process in Process.GetProcesses())
        {
            try
            {
                // 자기 자신은 목록에서 뺀다. (이름이 바뀐 사본도 포함)
                if (process.Id == Environment.ProcessId)
                {
                    continue;
                }

                string? path = null;
                try
                {
                    path = process.MainModule?.FileName;
                }
                catch
                {
                    // 권한이 없으면 경로를 알 수 없다 → 제외
                }

                if (!IsBackgroundApp(process.ProcessName, path, process.SessionId,
                        currentSession, process.MainWindowHandle != IntPtr.Zero))
                {
                    continue;
                }

                results.Add(new BackgroundProcess(
                    process.Id,
                    process.ProcessName,
                    path,
                    process.WorkingSet64,
                    SafeCpu(process),
                    SafeStart(process),
                    CanKill: true));
            }
            catch
            {
                // 종료된 프로세스는 건너뛴다.
            }
            finally
            {
                process.Dispose();
            }
        }

        return results
            .OrderByDescending(p => p.WorkingSetBytes)
            .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Take(Math.Clamp(max, 1, 200))
            .ToList();
    }

    /// <summary>프로세스를 종료한다. 하위 프로세스는 건드리지 않는다.</summary>
    public static (bool Success, string Message) TryKill(int processId, string name)
    {
        if (ProtectedNames.Contains(NormalizeName(name)))
        {
            return (false, "보호된 프로세스는 종료할 수 없습니다.");
        }

        try
        {
            using var process = Process.GetProcessById(processId);
            process.Kill(entireProcessTree: false);
            return (true, $"{name}을(를) 종료했습니다.");
        }
        catch (ArgumentException)
        {
            return (true, $"{name}은(는) 이미 종료되었습니다.");
        }
        catch (Exception ex)
        {
            Infrastructure.Log.Warn($"프로세스 종료 실패({name}, {processId}): {ex.Message}");
            return (false, $"종료하지 못했습니다: {ex.Message}");
        }
    }

    private static TimeSpan SafeCpu(Process process)
    {
        try
        {
            return process.TotalProcessorTime;
        }
        catch
        {
            return TimeSpan.Zero;
        }
    }

    private static DateTime? SafeStart(Process process)
    {
        try
        {
            return process.StartTime;
        }
        catch
        {
            return null;
        }
    }
}
