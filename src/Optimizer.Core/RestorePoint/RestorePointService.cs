using System.Text.Json;
using Optimizer.Core.Infrastructure;

namespace Optimizer.Core.RestorePoint;

/// <summary>복원 지점 한 개.</summary>
public sealed record RestorePointInfo(int SequenceNumber, string Description, DateTimeOffset? CreatedAt)
{
    public string CreatedText => CreatedAt is null
        ? "시각 확인 불가"
        : CreatedAt.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
}

/// <summary>복원 지점 목록 조회 결과.</summary>
public sealed record RestorePointListResult(
    IReadOnlyList<RestorePointInfo> Points,
    string Message,
    bool NeedsElevation,
    bool IsDisabled)
{
    public bool HasAny => Points.Count > 0;
}

/// <summary>
/// 시스템 복원 지점 생성·조회·삭제.
/// Windows는 기본적으로 24시간에 1회만 생성하므로 실패해도 치명적으로 다루지 않는다.
/// </summary>
public static class RestorePointService
{
    public static Task<(bool Success, string Message)> TryCreateAsync(
        string description = "Optimizer 설정 변경",
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            if (!AdminGuard.IsElevated)
            {
                return (false, "관리자 권한이 없어 복원 지점을 만들지 못했습니다.");
            }

            var safeDescription = description.Replace("'", "''");
            var startedAt = DateTimeOffset.Now.AddMinutes(-2);
            var result = RunCheckpoint(safeDescription, ct);

            // Checkpoint-Computer는 보호/서비스가 꺼져 있어도 0을 반환할 수 있다.
            // 목록을 다시 읽어 "이번 시도 이후" 지점이 생겼는지 확인한다.
            if (WaitForPointSince(startedAt, ct))
            {
                Log.Info("시스템 복원 지점을 생성했습니다.");
                return (true, "시스템 복원 지점을 생성했습니다.");
            }

            Log.Warn($"복원 지점 생성 확인 실패(exit={result.ExitCode}): {result.Output}");

            var repair = ProcessRunner.RunPowerShell(ServiceAndProtectionScript(), 60_000, ct);
            if (repair.IsSuccess)
            {
                result = RunCheckpoint(safeDescription, ct);
                if (WaitForPointSince(startedAt, ct))
                {
                    Log.Info("복원 서비스를 켠 뒤 복원 지점을 생성했습니다.");
                    return (true, "시스템 복원 서비스를 켜고 복원 지점을 생성했습니다.");
                }
            }
            else
            {
                Log.Warn($"복원 서비스 자동 시작 실패: {repair.Output}");
            }

            if (HasRecentPoint(ct))
            {
                return (false, "24시간 안에 이미 복원 지점을 만들었습니다. Windows 제한이라 잠시 후 다시 시도하세요.");
            }

            return (false, "복원 지점을 만들지 못했습니다. 시스템 복원 서비스(SDRSVC)와 시스템 보호 상태를 확인하세요.");
        }, ct);
    }

    /// <summary>지정 시각 이후에 생성된 복원 지점이 목록에 나타날 때까지 잠시 기다린다.</summary>
    private static bool WaitForPointSince(DateTimeOffset since, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                var list = ListAsync(ct).GetAwaiter().GetResult();
                if (list.Points.Any(p => p.CreatedAt is { } created && created >= since))
                {
                    return true;
                }
            }
            catch
            {
                // 목록을 아직 읽지 못하면 다음 시도에서 다시 확인한다.
            }

            if (attempt < 4)
            {
                Thread.Sleep(1000);
            }
        }

        return false;
    }

    private static bool HasRecentPoint(CancellationToken ct)
    {
        try
        {
            var list = ListAsync(ct).GetAwaiter().GetResult();
            return list.Points.Any(p =>
                p.CreatedAt is { } created && created >= DateTimeOffset.Now.AddHours(-24));
        }
        catch
        {
            return false;
        }
    }

    private static ProcessOutput RunCheckpoint(string safeDescription, CancellationToken ct) =>
        ProcessRunner.RunPowerShell(
            $"Checkpoint-Computer -Description '{safeDescription}' -RestorePointType MODIFY_SETTINGS",
            120_000,
            ct);

    /// <summary>복원 서비스를 켜고 시스템 보호를 활성화하는 스크립트.</summary>
    private static string ServiceAndProtectionScript()
    {
        var drive = Environment.GetEnvironmentVariable("SystemDrive") ?? "C:";
        return
            "Set-Service -Name SDRSVC -StartupType Automatic -ErrorAction Stop; " +
            "Start-Service -Name SDRSVC -ErrorAction Stop; " +
            $"Enable-ComputerRestore -Drive '{drive}\\' -ErrorAction Stop";
    }

    public static Task<RestorePointListResult> ListAsync(CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            if (!AdminGuard.IsElevated)
            {
                return new RestorePointListResult(
                    Array.Empty<RestorePointInfo>(),
                    "복원 지점 목록은 관리자 권한이 있어야 확인할 수 있습니다.",
                    NeedsElevation: true,
                    IsDisabled: false);
            }

            var script =
                "$pts = @(Get-ComputerRestorePoint | ForEach-Object { " +
                "[pscustomobject]@{ s = [int]$_.SequenceNumber; d = [string]$_.Description; " +
                "t = [string]$_.ConvertToDateTime($_.CreationTime).ToString('o') } }); " +
                "ConvertTo-Json -InputObject $pts -Compress -Depth 3";

            var result = ProcessRunner.RunPowerShell(script, 60_000, ct);
            if (!result.IsSuccess)
            {
                if (ContainsDisabled(result.Output))
                {
                    return new RestorePointListResult(
                        Array.Empty<RestorePointInfo>(),
                        "시스템 복원 서비스(SDRSVC) 또는 시스템 보호가 꺼져 있습니다. '시스템 보호 켜기'를 누르면 서비스를 켜고 다시 시도합니다.",
                        NeedsElevation: false,
                        IsDisabled: true);
                }

                return new RestorePointListResult(
                    Array.Empty<RestorePointInfo>(),
                    $"복원 지점을 읽지 못했습니다: {FirstLine(result.Output)}",
                    NeedsElevation: false,
                    IsDisabled: false);
            }

            var points = ParsePoints(result.Output);
            var message = points.Count == 0
                ? "저장된 복원 지점이 없습니다. 필요할 때 지금 만들어 둘 수 있습니다."
                : $"복원 지점 {points.Count}개를 찾았습니다.";

            return new RestorePointListResult(points, message, NeedsElevation: false, IsDisabled: false);
        }, ct);
    }

    public static Task<(bool Success, string Message)> EnableAsync(CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            if (!AdminGuard.IsElevated)
            {
                return (false, "관리자 권한이 필요합니다.");
            }

            var result = ProcessRunner.RunPowerShell(ServiceAndProtectionScript(), 60_000, ct);

            return result.IsSuccess
                ? (true, "시스템 복원 서비스를 켜고 시스템 보호를 활성화했습니다.")
                : (false, $"시스템 보호를 켜지 못했습니다: {FirstLine(result.Output)}");
        }, ct);
    }

    /// <summary>모든 복원 지점 삭제. Windows는 개별 삭제 API를 제공하지 않는다.</summary>
    public static Task<(bool Success, string Message)> DeleteAllAsync(CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            if (!AdminGuard.IsElevated)
            {
                return (false, "관리자 권한이 필요합니다.");
            }

            var drive = Environment.GetEnvironmentVariable("SystemDrive") ?? "C:";
            var script =
                "Set-Service -Name SDRSVC -StartupType Automatic -ErrorAction SilentlyContinue; " +
                "Start-Service -Name SDRSVC -ErrorAction SilentlyContinue; " +
                $"Disable-ComputerRestore -Drive '{drive}\\' -ErrorAction Stop; " +
                $"Enable-ComputerRestore -Drive '{drive}\\' -ErrorAction Stop";

            var result = ProcessRunner.RunPowerShell(script, 180_000, ct);

            if (result.IsSuccess)
            {
                Log.Info("모든 복원 지점을 삭제했습니다.");
                return (true, "모든 복원 지점을 삭제하고 시스템 보호를 다시 켰습니다.");
            }

            Log.Warn($"복원 지점 삭제 실패: {result.Output}");
            return (false, $"복원 지점을 삭제하지 못했습니다: {FirstLine(result.Output)}");
        }, ct);
    }

    private static IReadOnlyList<RestorePointInfo> ParsePoints(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Trim() == "[]")
        {
            return Array.Empty<RestorePointInfo>();
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return Array.Empty<RestorePointInfo>();
            }

            var list = new List<RestorePointInfo>();
            foreach (var element in document.RootElement.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var number = element.TryGetProperty("s", out var s) && s.TryGetInt32(out var parsed) ? parsed : 0;
                var description = element.TryGetProperty("d", out var d) ? d.GetString() ?? string.Empty : string.Empty;
                DateTimeOffset? created = null;

                if (element.TryGetProperty("t", out var t) &&
                    DateTimeOffset.TryParse(t.GetString(), out var parsedDate))
                {
                    created = parsedDate;
                }

                list.Add(new RestorePointInfo(number, description, created));
            }

            return list.OrderByDescending(p => p.CreatedAt ?? DateTimeOffset.MinValue).ToList();
        }
        catch (Exception ex)
        {
            Log.Warn($"복원 지점 JSON 파싱 실패: {ex.Message}");
            return Array.Empty<RestorePointInfo>();
        }
    }

    private static bool ContainsDisabled(string text) =>
        text.Contains("사용하지 않도록", StringComparison.Ordinal) ||
        text.Contains("disabled", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("not enabled", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("꺼져", StringComparison.Ordinal);

    private static string FirstLine(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "알 수 없는 오류";
        }

        var line = text.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .FirstOrDefault(l => l.Length > 0);

        return line is null ? "알 수 없는 오류" : (line.Length > 200 ? line[..200] : line);
    }
}
