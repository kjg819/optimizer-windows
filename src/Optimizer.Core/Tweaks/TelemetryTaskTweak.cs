using System.Text;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Journal;

namespace Optimizer.Core.Tweaks;

/// <summary>
/// Windows 텔레메트리·호환성 예약 작업을 사용 안 함으로 바꾼다.
/// 작업은 삭제하지 않고 Enable/Disable만 바꾸며, 저널에 원래 상태를 기록한다.
/// </summary>
public sealed class TelemetryTaskTweak : ITweak
{
    private const string Adapter = "task";

    private sealed record TaskSpec(string Path, string Name, bool PrefixMatch);

    private sealed record TaskState(string Path, string Name, string State)
    {
        public string Target => $"{Path}{Name}";
        public bool IsDisabled => State.Equals("Disabled", StringComparison.OrdinalIgnoreCase);
    }

    private static readonly TaskSpec[] Specs =
    {
        new(@"\Microsoft\Windows\Application Experience\", "Microsoft Compatibility Appraiser", true),
        new(@"\Microsoft\Windows\Application Experience\", "ProgramDataUpdater", false),
        new(@"\Microsoft\Windows\Customer Experience Improvement Program\", "Consolidator", false),
        new(@"\Microsoft\Windows\Customer Experience Improvement Program\", "UsbCeip", false),
        new(@"\Microsoft\Windows\Feedback\Siuf\", "DmClient", false),
        new(@"\Microsoft\Windows\Feedback\Siuf\", "DmClientOnScenarioDownload", false),
        new(@"\Microsoft\Windows\DiskDiagnostic\", "Microsoft-Windows-DiskDiagnosticDataCollector", false),
        new(@"\Microsoft\Windows\Power Efficiency Diagnostics\", "AnalyzeSystem", false),
        new(@"\Microsoft\Windows\Windows Error Reporting\", "QueueReporting", false)
    };

    private static readonly object CacheGate = new();
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromSeconds(30);
    private static DateTime _cacheAt = DateTime.MinValue;
    private static IReadOnlyList<TaskState> _cache = Array.Empty<TaskState>();

    public string Id => "task.telemetry";

    public string Title => "텔레메트리 예약 작업 끄기";

    public string Description =>
        "Windows 호환성·사용 통계·진단 예약 작업을 사용 안 함으로 바꿉니다. " +
        "작업은 삭제하지 않으므로 언제든 복원할 수 있습니다.";

    public TweakCategory Category => TweakCategory.Tasks;

    public RiskLevel Risk => RiskLevel.Low;

    public bool RequiresAdmin => true;

    public bool RequiresReboot => false;

    public TweakRestart Restart => TweakRestart.None;

    public string? EffectNote => "백그라운드 부하 감소 · FPS 효과는 작음";

    /// <summary>기록이 없어도 대상 작업을 다시 사용으로 바꿔 Windows 기본값으로 되돌릴 수 있다.</summary>
    public bool CanRevertWithoutJournal => true;

    public async Task<TweakState> CheckAsync(CancellationToken ct = default)
    {
        var tasks = await QueryAsync(ct);

        if (tasks.Count == 0)
        {
            return TweakState.Unavailable;
        }

        return tasks.All(task => task.IsDisabled) ? TweakState.Applied : TweakState.NotApplied;
    }

    public async Task<IReadOnlyList<TweakChange>> PreviewAsync(CancellationToken ct = default)
    {
        var tasks = await QueryAsync(ct);

        return tasks
            .Where(task => !task.IsDisabled)
            .Select(task => new TweakChange($"{task.Path}{task.Name}", "사용", "사용 안 함"))
            .ToList();
    }

    public async Task<TweakResult> ApplyAsync(TweakContext context, CancellationToken ct = default)
    {
        InvalidateCache();

        var tasks = await QueryAsync(ct);
        if (tasks.Count == 0)
        {
            return TweakResult.Skipped(Id, "이 PC에서 해당 예약 작업을 찾지 못했습니다.");
        }

        var targets = tasks.Where(task => !task.IsDisabled).ToList();
        if (targets.Count == 0)
        {
            return TweakResult.Skipped(Id, "이미 모든 텔레메트리 작업이 꺼져 있습니다.");
        }

        var entries = new List<JournalEntry>();
        foreach (var task in targets)
        {
            var entry = new JournalEntry
            {
                TweakId = Id,
                Adapter = Adapter,
                Target = task.Target,
                ExistedBefore = true,
                ValueType = "TASK_STATE",
                OriginalValue = task.State,
                AppliedValue = "Disabled"
            };

            context.Journal.Record(entry);
            entries.Add(entry);
        }

        if (!context.TrySave())
        {
            foreach (var entry in entries)
            {
                context.Journal.Remove(entry);
            }

            return TweakResult.Failed(Id,
                "복원 기록을 저장하지 못해 적용하지 않았습니다. 디스크 공간과 권한을 확인하세요.");
        }

        var result = await RunScriptAsync(BuildChangeScript(targets, enable: false), 60000, ct);
        InvalidateCache();
        var after = await QueryAsync(ct);
        var remaining = targets
            .Where(target => after.Any(task => task.Target == target.Target && !task.IsDisabled))
            .ToList();

        if (remaining.Count == 0)
        {
            Log.Info($"텔레메트리 예약 작업 {targets.Count}개를 사용 안 함으로 변경했습니다.");
            return TweakResult.Success(Id,
                $"텔레메트리 예약 작업 {targets.Count}개를 사용 안 함으로 변경했습니다.");
        }

        var remainingTargets = remaining
            .Select(task => task.Target)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in entries.Where(entry => remainingTargets.Contains(entry.Target)))
        {
            context.Journal.Remove(entry);
        }

        context.Journal.Save();

        var detail = string.IsNullOrWhiteSpace(result.Output) ? string.Empty : $" ({result.Output.Trim()})";
        return TweakResult.Failed(Id,
            $"{remaining.Count}개 작업을 변경하지 못했습니다: {string.Join(", ", remaining.Select(t => t.Name))}{detail}");
    }

    public async Task<TweakResult> RevertAsync(TweakContext context, CancellationToken ct = default)
    {
        InvalidateCache();

        var entries = context.Journal.FindAll(Id)
            .Where(entry => string.Equals(entry.Adapter, Adapter, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var tasks = await QueryAsync(ct);

        if (entries.Count == 0)
        {
            // 기록이 없어도 '끄기'를 요청한 것이므로 대상 작업을 Windows 기본값(사용)으로 되돌린다.
            var disabled = tasks.Where(task => task.IsDisabled).ToList();
            if (disabled.Count == 0)
            {
                return TweakResult.Skipped(Id, "이미 모든 텔레메트리 작업이 사용 중입니다.");
            }

            await RunScriptAsync(BuildChangeScript(disabled, enable: true), 60000, ct);
            InvalidateCache();
            var afterEnable = await QueryAsync(ct);
            var stillDisabledAfterEnable = disabled
                .Where(task => afterEnable.Any(current => current.Target == task.Target && current.IsDisabled))
                .ToList();

            if (stillDisabledAfterEnable.Count == 0)
            {
                Log.Info($"텔레메트리 예약 작업 {disabled.Count}개를 Windows 기본값(사용)으로 되돌렸습니다.");
                return TweakResult.Success(Id,
                    $"텔레메트리 예약 작업 {disabled.Count}개를 Windows 기본값(사용)으로 되돌렸습니다.");
            }

            return TweakResult.Failed(Id,
                $"{stillDisabledAfterEnable.Count}개 작업을 다시 켜지 못했습니다: {string.Join(", ", stillDisabledAfterEnable.Select(t => t.Name))}");
        }

        var targets = new List<TaskState>();

        foreach (var entry in entries)
        {
            var task = tasks.FirstOrDefault(t => string.Equals(t.Target, entry.Target, StringComparison.OrdinalIgnoreCase));
            if (task is null)
            {
                context.Journal.Remove(entry);
                continue;
            }

            if (string.Equals(entry.OriginalValue, "Disabled", StringComparison.OrdinalIgnoreCase))
            {
                context.Journal.Remove(entry);
                continue;
            }

            targets.Add(task);
        }

        context.Journal.Save();

        if (targets.Count == 0)
        {
            return TweakResult.Skipped(Id, "복원할 작업이 없습니다.");
        }

        await RunScriptAsync(BuildChangeScript(targets, enable: true), 60000, ct);
        InvalidateCache();
        var after = await QueryAsync(ct);
        var stillDisabled = targets
            .Where(task => after.Any(current => current.Target == task.Target && current.IsDisabled))
            .Select(task => task.Name)
            .ToList();

        // 다시 켜진 작업의 저널 항목만 지운다. 실패한 항목은 다음 복원을 위해 남긴다.
        var stillDisabledNames = stillDisabled.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var restoredTargets = targets
            .Where(task => !stillDisabledNames.Contains(task.Name))
            .Select(task => task.Target)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in entries.Where(entry => restoredTargets.Contains(entry.Target)))
        {
            context.Journal.Remove(entry);
        }

        context.Journal.Save();

        if (stillDisabled.Count == 0)
        {
            Log.Info($"텔레메트리 예약 작업 {targets.Count}개를 다시 사용으로 변경했습니다.");
            return TweakResult.Success(Id,
                $"텔레메트리 예약 작업 {targets.Count}개를 다시 사용으로 변경했습니다.");
        }

        return TweakResult.Failed(Id,
            $"{stillDisabled.Count}개 작업을 다시 켜지 못했습니다: {string.Join(", ", stillDisabled)}");
    }

    private static async Task<IReadOnlyList<TaskState>> QueryAsync(CancellationToken ct)
    {
        lock (CacheGate)
        {
            if (DateTime.UtcNow - _cacheAt < CacheLifetime)
            {
                return _cache;
            }
        }

        var result = await RunScriptAsync(BuildQueryScript(), 30000, ct);
        var tasks = new List<TaskState>();

        if (!result.IsSuccess && string.IsNullOrWhiteSpace(result.Output))
        {
            return tasks;
        }

        foreach (var line in result.Output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!line.StartsWith("TASK|", StringComparison.Ordinal))
            {
                continue;
            }

            var parts = line.Split('|');
            if (parts.Length < 4)
            {
                continue;
            }

            tasks.Add(new TaskState(parts[1], parts[2], parts[3]));
        }

        if (tasks.Count > 0)
        {
            lock (CacheGate)
            {
                _cache = tasks;
                _cacheAt = DateTime.UtcNow;
            }
        }

        return tasks;
    }

    private static void InvalidateCache()
    {
        lock (CacheGate)
        {
            _cacheAt = DateTime.MinValue;
        }
    }

    private static string BuildQueryScript()
    {
        var script = new StringBuilder();
        script.AppendLine(BuildSpecs());
        script.AppendLine("foreach ($d in $defs) {");
        script.AppendLine("  Get-ScheduledTask -TaskPath $d[0] -ErrorAction SilentlyContinue |");
        script.AppendLine("    Where-Object { $_.TaskName -eq $d[1] -or ($d[2] -and $_.TaskName -like ($d[1] + '*')) } |");
        script.AppendLine("    ForEach-Object { Write-Output ('TASK|' + $_.TaskPath + '|' + $_.TaskName + '|' + $_.State) }");
        script.AppendLine("}");
        return script.ToString();
    }

    private static string BuildChangeScript(IEnumerable<TaskState> tasks, bool enable)
    {
        var script = new StringBuilder();
        script.AppendLine("$targets = @(");

        var items = tasks
            .Select(task => $"  [pscustomobject]@{{ Path = '{Escape(task.Path)}'; Name = '{Escape(task.Name)}' }}")
            .ToList();

        script.AppendLine(string.Join("," + Environment.NewLine, items));
        script.AppendLine(")");
        script.AppendLine("$ok = 0; $fail = @()");
        script.AppendLine("foreach ($t in $targets) {");
        script.AppendLine("  try {");
        script.AppendLine($"    { (enable ? "Enable-ScheduledTask" : "Disable-ScheduledTask") } -TaskPath $t.Path -TaskName $t.Name -ErrorAction Stop | Out-Null");
        script.AppendLine("    $ok++");
        script.AppendLine("  } catch { $fail += ($t.Name + ': ' + $_.Exception.Message) }");
        script.AppendLine("}");
        script.AppendLine("Write-Output ('OK|' + $ok)");
        script.AppendLine("if ($fail.Count -gt 0) { Write-Output ('FAIL|' + ($fail -join ' / ')) }");
        return script.ToString();
    }

    private static string BuildSpecs()
    {
        var script = new StringBuilder();
        script.AppendLine("$defs = @(");

        var items = Specs
            .Select(spec => $"  @('{Escape(spec.Path)}','{Escape(spec.Name)}',{(spec.PrefixMatch ? "$true" : "$false")})")
            .ToList();

        script.AppendLine(string.Join("," + Environment.NewLine, items));
        script.AppendLine(")");
        return script.ToString();
    }

    private static string Escape(string value) => value.Replace("'", "''");

    private static async Task<ProcessOutput> RunScriptAsync(string script, int timeoutMs, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));

        return await Task.Run(() => ProcessRunner.Run(
            "powershell.exe",
            $"-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand {encoded}",
            timeoutMs,
            ct), ct);
    }
}
