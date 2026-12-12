using System.Diagnostics;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Journal;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Diagnostics;

/// <summary>자가 점검 단계 하나의 결과.</summary>
public sealed class SelfTestStep
{
    public string Id { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    /// <summary>자가 점검 단계가 이미 적용된 상태를 건너뛰었는지.</summary>
    public bool AlreadyApplied { get; init; }

    /// <summary>현재 시스템에서 지원하지 않아 건너뛰었는지.</summary>
    public bool Unavailable { get; init; }

    public bool Applied { get; init; }
    public bool VerifyApplied { get; init; }
    public bool Restored { get; init; }
    public bool VerifyRestored { get; init; }
    public string? Error { get; init; }

    public bool Passed => Unavailable || (AlreadyApplied
        ? Error is null
        : Applied && VerifyApplied && Restored && VerifyRestored && Error is null);
}

/// <summary>자가 점검 전체 결과.</summary>
public sealed class SelfTestReport
{
    public DateTime StartedAt { get; init; }
    public TimeSpan Duration { get; init; }
    public bool IsElevated { get; init; }
    public bool IncludeAdmin { get; init; }
    public IReadOnlyList<SelfTestStep> Steps { get; init; } = Array.Empty<SelfTestStep>();
    public int JournalCountBefore { get; init; }
    public int JournalCountAfter { get; init; }

    public int PassedCount => Steps.Count(s => s.Passed);
    public int FailedCount => Steps.Count(s => !s.Passed);
    public bool JournalClean => JournalCountAfter == JournalCountBefore;
    public bool Success => Steps.Count > 0 && FailedCount == 0 && JournalClean;

    public string ToText()
    {
        var lines = new List<string>
        {
            "Optimizer 자가 점검",
            $"일시: {StartedAt:yyyy-MM-dd HH:mm:ss}",
            $"관리자 권한: {(IsElevated ? "예" : "아니오")}",
            $"대상: {Steps.Count}개 ({(IncludeAdmin ? "관리자 포함" : "사용자 범위")}, 재부팅 불필요)",
            string.Empty
        };

        var index = 0;
        foreach (var step in Steps)
        {
            index++;
            var mark = step.Unavailable ? "SKIP" : step.Passed ? "PASS" : "FAIL";
            lines.Add($"[{index}/{Steps.Count}] {mark,-4} {step.Id,-24} {step.Title}");

            if (step.Unavailable)
            {
                lines.Add("        현재 시스템에서 지원하지 않아 건너뜀");
            }
            else if (step.AlreadyApplied)
            {
                lines.Add("        이미 적용됨 (건너뜀)");
            }

            if (!step.Passed)
            {
                if (!step.Applied)
                {
                    lines.Add($"        적용 실패{(step.Error is null ? string.Empty : ": " + step.Error)}");
                }
                else if (!step.VerifyApplied)
                {
                    lines.Add("        적용 후 상태 확인 실패");
                }
                else if (!step.Restored)
                {
                    lines.Add($"        복원 실패{(step.Error is null ? string.Empty : ": " + step.Error)}");
                }
                else if (!step.VerifyRestored)
                {
                    lines.Add("        복원 후 원래 값과 다름");
                }
            }
        }

        lines.Add(string.Empty);
        var journalText = JournalClean
            ? $"저널 변화 없음 ({JournalCountBefore}건)"
            : $"저널 불일치 ({JournalCountBefore}건 → {JournalCountAfter}건)";

        lines.Add($"결과: {PassedCount} 통과 / {FailedCount} 실패 · {Duration.TotalSeconds:0.00}초 · {journalText}");
        lines.Add(Success ? "판정: PASS" : "판정: FAIL");
        return string.Join(Environment.NewLine, lines);
    }
}

/// <summary>
/// 안전한 사용자 범위 항목을 적용 → 확인 → 복원해 이 PC에서 엔진이 정상 동작하는지 검사한다.
/// 관리자 권한·재부팅이 필요한 항목과 서비스/전원 항목은 대상에서 제외한다.
/// </summary>
public static class SelfTestRunner
{
    /// <summary>자가 점검 대상. 모두 HKCU이며 되돌리기만으로 원상복구된다.</summary>
    public static readonly IReadOnlyList<string> DefaultIds = new[]
    {
        "reg.vfx",
        "reg.menu.showdelay",
        "reg.taskbar.anim",
        "reg.transparency",
        "reg.startup.delay",
        "reg.gamedvr",
        "reg.keyboard.delay",
        "reg.preinstalled.apps",
        "reg.mouse.hover"
    };

    public static async Task<SelfTestReport> RunAsync(
        IEnumerable<string>? ids = null,
        bool includeAdmin = false,
        CancellationToken ct = default)
    {
        var startedAt = DateTime.Now;
        var stopwatch = Stopwatch.StartNew();

        var wanted = (ids ?? DefaultIds).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var tweaks = TweakCatalog.CreateAll()
            .Where(t => wanted.Contains(t.Id))
            .Where(t => !t.RequiresReboot)
            .Where(t => includeAdmin || !t.RequiresAdmin)
            .ToList();

        AppPaths.EnsureCreated();
        var journal = JournalStore.Shared;
        journal.Reload();
        var countBefore = journal.Count;
        var context = new TweakContext(journal);

        var steps = new List<SelfTestStep>(tweaks.Count);

        foreach (var tweak in tweaks)
        {
            ct.ThrowIfCancellationRequested();

            var state = await tweak.CheckAsync(ct).ConfigureAwait(false);
            if (state == TweakState.Unavailable)
            {
                steps.Add(new SelfTestStep
                {
                    Id = tweak.Id,
                    Title = tweak.Title,
                    Unavailable = true
                });

                continue;
            }

            // 이미 앱으로 적용해 둔 항목은 저널에 원래 값이 있다.
            // 이 상태에서 되돌리면 사용자가 적용해 둔 설정이 풀리므로 건너뛴다.
            if (journal.FindAll(tweak.Id).Any())
            {
                steps.Add(new SelfTestStep
                {
                    Id = tweak.Id,
                    Title = tweak.Title,
                    AlreadyApplied = true
                });

                continue;
            }

            string? error = null;
            var appliedOk = false;
            var verifyApplied = false;
            var restoredOk = false;
            var verifyRestored = false;

            string before;
            try
            {
                before = await SignatureAsync(tweak, ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                steps.Add(new SelfTestStep
                {
                    Id = tweak.Id,
                    Title = tweak.Title,
                    Error = $"사전 확인 실패: {ex.Message}"
                });
                continue;
            }

            try
            {
                var apply = await tweak.ApplyAsync(context, ct).ConfigureAwait(false);
                appliedOk = apply.IsSuccess;
                if (!appliedOk)
                {
                    error = apply.Message;
                }
                else
                {
                    verifyApplied = await tweak.CheckAsync(ct).ConfigureAwait(false) == TweakState.Applied;
                }
            }
            finally
            {
                // 적용이 실패해도 복원은 시도한다. (저널에 일부만 기록된 경우 대비)
                try
                {
                    var revert = await tweak.RevertAsync(context, ct).ConfigureAwait(false);
                    restoredOk = revert.IsSuccess;
                    error ??= restoredOk ? null : revert.Message;
                }
                catch (Exception ex)
                {
                    error ??= ex.Message;
                }

                if (restoredOk)
                {
                    try
                    {
                        verifyRestored = string.Equals(
                            before,
                            await SignatureAsync(tweak, ct).ConfigureAwait(false),
                            StringComparison.Ordinal);
                    }
                    catch (Exception ex)
                    {
                        error ??= $"복원 확인 실패: {ex.Message}";
                    }
                }
            }

            steps.Add(new SelfTestStep
            {
                Id = tweak.Id,
                Title = tweak.Title,
                Applied = appliedOk,
                VerifyApplied = verifyApplied,
                Restored = restoredOk,
                VerifyRestored = verifyRestored,
                Error = error
            });
        }

        stopwatch.Stop();
        journal.Reload();

        return new SelfTestReport
        {
            StartedAt = startedAt,
            Duration = stopwatch.Elapsed,
            IsElevated = AdminGuard.IsElevated,
            IncludeAdmin = includeAdmin,
            Steps = steps,
            JournalCountBefore = countBefore,
            JournalCountAfter = journal.Count
        };
    }

    private static async Task<string> SignatureAsync(ITweak tweak, CancellationToken ct)
    {
        var changes = await tweak.PreviewAsync(ct).ConfigureAwait(false);
        return string.Join("|", changes.Select(c => $"{c.Target}={c.CurrentText}"));
    }
}
