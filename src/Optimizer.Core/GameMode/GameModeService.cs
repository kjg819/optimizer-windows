using System.Diagnostics;
using System.Text.Json;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Journal;
using Optimizer.Core.Processes;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.GameMode;

/// <summary>게임 모드에서 켜고 끌 항목.</summary>
public sealed record GameModeItem(string Id, string Title, string Description);

/// <summary>세션 상태. 앱이 비정상 종료돼도 다음 실행에서 복원할 수 있게 파일로 남긴다.</summary>
public sealed record GameModeState(DateTimeOffset StartedAt, IReadOnlyList<string> Items)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static GameModeState? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            var state = JsonSerializer.Deserialize<GameModeState>(json, JsonOptions);
            return state is { Items.Count: > 0 } ? state : null;
        }
        catch
        {
            return null;
        }
    }
}

/// <summary>게임 모드 실행 결과.</summary>
public sealed record GameModeResult(
    bool Success,
    string Message,
    IReadOnlyList<string> Applied,
    IReadOnlyList<string> Failed);

/// <summary>
/// 게임 모드: 켜는 동안만 몇 가지 설정을 적용하고, 끄면 원래 값으로 되돌린다.
/// 세션 전용 저널을 따로 써서 일반 복원 기록과 섞이지 않게 한다.
/// </summary>
public sealed class GameModeService
{
    private const string StateFileName = "game-mode.json";
    private const string SessionFolder = "game-mode";

    /// <summary>게임 모드에서 적용하는 항목. 모두 HKCU/전원 계획이라 되돌리기 가능.</summary>
    public static IReadOnlyList<GameModeItem> Items { get; } = new[]
    {
        new GameModeItem("power.highperf", "고성능 전원 관리 옵션",
            "게임 중 CPU·GPU 클럭이 낮아지지 않도록 고성능 계획을 씁니다."),
        new GameModeItem("reg.notifications", "알림 끄기",
            "게임 중 토스트 알림이 뜨지 않도록 합니다.")
    };

    public static string StatePath => Path.Combine(AppPaths.Root, StateFileName);

    private static string SessionPath => Path.Combine(AppPaths.Root, SessionFolder);

    public bool IsActive => File.Exists(StatePath);

    /// <summary>게임 모드를 켠다. 이미 켜져 있으면 그대로 둔다.</summary>
    public async Task<GameModeResult> EnableAsync(CancellationToken ct = default)
    {
        if (IsActive)
        {
            return new GameModeResult(true, "이미 게임 모드가 켜져 있습니다.", Array.Empty<string>(), Array.Empty<string>());
        }

        AppPaths.EnsureCreated();
        Directory.CreateDirectory(SessionPath);

        var journal = new JournalStore(SessionPath);
        journal.Reload();
        var context = new TweakContext(journal);

        var applied = new List<string>();
        var failed = new List<string>();
        var already = new List<string>();

        foreach (var item in Items)
        {
            ct.ThrowIfCancellationRequested();

            var tweak = FindTweak(item.Id);
            if (tweak is null)
            {
                failed.Add(item.Id);
                continue;
            }

            try
            {
                // 이미 원하는 상태면 건드리지 않는다. (되돌릴 것도 없음)
                if (await tweak.CheckAsync(ct).ConfigureAwait(false) == TweakState.Applied)
                {
                    already.Add(item.Id);
                    continue;
                }

                var result = await tweak.ApplyAsync(context, ct).ConfigureAwait(false);
                if (result.IsSuccess)
                {
                    applied.Add(item.Id);
                }
                else
                {
                    failed.Add(item.Id);
                    Log.Warn($"게임 모드 적용 실패({item.Id}): {result.Message}");
                }
            }
            catch (Exception ex)
            {
                failed.Add(item.Id);
                Log.Error($"게임 모드 적용 예외({item.Id})", ex);
            }
        }

        journal.Save();

        // 사용자가 고른 백그라운드 앱을 일시중지한다. (종료와 달리 끄면 재개 가능)
        var suspended = SuspendConfiguredApps(ct);

        if (applied.Count == 0 && failed.Count == 0 && suspended.Count == 0)
        {
            TryDeleteSession();
            return new GameModeResult(true,
                "이미 게임용 설정이 적용되어 있습니다. (되돌릴 변경 없음)",
                applied, failed);
        }

        if (applied.Count == 0 && suspended.Count == 0)
        {
            TryDeleteSession();
            return new GameModeResult(false,
                "게임 모드를 적용하지 못했습니다. 관리자 권한으로 다시 시도해 보세요.",
                applied, failed);
        }

        File.WriteAllText(StatePath,
            new GameModeState(DateTimeOffset.Now, applied).ToJson());

        if (suspended.Count > 0)
        {
            var store = new GameModeSuspensionStore();
            var pending = store.Load();

            foreach (var process in suspended)
            {
                if (pending.All(item => item.Id != process.Id))
                {
                    pending.Add(process);
                }
            }

            store.Save(pending);
        }

        Log.Info($"게임 모드 켜짐: {string.Join(", ", applied)}" +
                 (already.Count > 0 ? $" (이미 적용: {string.Join(", ", already)})" : string.Empty) +
                 (suspended.Count > 0 ? $" · 일시중지: {string.Join(", ", suspended.Select(item => item.Name))}" : string.Empty));

        var parts = new List<string>();

        if (applied.Count > 0)
        {
            parts.Add($"{applied.Count}개 적용");
        }

        if (already.Count > 0)
        {
            parts.Add($"{already.Count}개는 이미 적용됨");
        }

        if (suspended.Count > 0)
        {
            parts.Add($"{suspended.Count}개 일시중지");
        }

        var message = $"게임 모드를 켰습니다. ({string.Join(", ", parts)})";

        if (failed.Count > 0)
        {
            message += $" · 설정 {failed.Count}개 실패";
        }

        return new GameModeResult(true, message, applied, failed);
    }

    /// <summary>게임 모드를 끄고 원래 값으로 되돌린다. 앱이 비정상 종료된 뒤에도 호출할 수 있다.</summary>
    public async Task<GameModeResult> DisableAsync(CancellationToken ct = default)
    {
        var state = ReadState();
        var items = state?.Items ?? Array.Empty<string>();

        AppPaths.EnsureCreated();
        var journal = new JournalStore(SessionPath);
        journal.Reload();
        var context = new TweakContext(journal);

        var restored = new List<string>();
        var failed = new List<string>();

        foreach (var id in items)
        {
            ct.ThrowIfCancellationRequested();

            var tweak = FindTweak(id);
            if (tweak is null)
            {
                failed.Add(id);
                continue;
            }

            try
            {
                var result = await tweak.RevertAsync(context, ct).ConfigureAwait(false);
                if (result.IsSuccess)
                {
                    restored.Add(id);
                }
                else
                {
                    failed.Add(id);
                    Log.Warn($"게임 모드 복원 실패({id}): {result.Message}");
                }
            }
            catch (Exception ex)
            {
                failed.Add(id);
                Log.Error($"게임 모드 복원 예외({id})", ex);
            }
        }

        journal.Save();

        // 일시중지했던 앱을 먼저 되살린다. (프로세스가 이미 종료됐으면 조용히 넘어감)
        var (resumed, resumeFailed) = ResumePendingProcesses();
        TryDeleteSession();

        Log.Info($"게임 모드 꺼짐: 복원 {restored.Count}개, 실패 {failed.Count}개, " +
                 $"앱 재개 {resumed}개, 재개 실패 {resumeFailed}개");

        if (failed.Count > 0 || resumeFailed > 0)
        {
            var parts = new List<string>();
            if (failed.Count > 0) parts.Add($"설정 {failed.Count}개");
            if (resumeFailed > 0) parts.Add($"앱 {resumeFailed}개");

            return new GameModeResult(false,
                $"일부 항목을 되돌리지 못했습니다 ({string.Join(", ", parts)}). " +
                "앱을 관리자 권한으로 실행한 뒤 다시 시도하세요.",
                restored, failed);
        }

        var message = "게임 모드를 끄고 원래 설정으로 되돌렸습니다.";
        if (restored.Count > 0 || resumed > 0)
        {
            message += $" (설정 {restored.Count}개 복원, 앱 {resumed}개 재개)";
        }

        return new GameModeResult(true, message, restored, failed);
    }

    /// <summary>일시중지된 앱을 재개한다. 앱이 비정상 종료된 뒤 다음 실행에서도 호출한다.</summary>
    public static (int Resumed, int Failed) ResumePendingProcesses()
    {
        var store = new GameModeSuspensionStore();
        var pending = store.Load();

        if (pending.Count == 0)
        {
            return (0, 0);
        }

        var remaining = new List<GameModeSuspendedProcess>();
        var resumed = 0;
        var failed = 0;

        foreach (var item in pending)
        {
            Process? process = null;

            try
            {
                process = Process.GetProcessById(item.Id);
            }
            catch (ArgumentException)
            {
                // 이미 종료됨 → 재개할 필요 없음
                continue;
            }
            catch (Exception ex)
            {
                failed++;
                remaining.Add(item);
                Log.Warn($"일시중지 앱 확인 실패({item.Name}, {item.Id}): {ex.Message}");
                continue;
            }

            try
            {
                if (!string.Equals(
                        BackgroundProcessService.NormalizeName(process.ProcessName),
                        BackgroundProcessService.NormalizeName(item.Name),
                        StringComparison.OrdinalIgnoreCase))
                {
                    // PID가 다른 프로세스에 재사용됨 → 건드리지 않는다.
                    Log.Warn($"PID {item.Id}가 다른 프로세스에 재사용되어 재개를 건너뜁니다.");
                    continue;
                }

                var (success, message) = ProcessSuspender.TryResume(item.Id, process.ProcessName);

                if (success)
                {
                    resumed++;
                }
                else
                {
                    failed++;
                    remaining.Add(item);
                    Log.Warn($"일시중지 앱 재개 실패({item.Name}): {message}");
                }
            }
            catch (Exception ex)
            {
                failed++;
                remaining.Add(item);
                Log.Warn($"일시중지 앱 재개 예외({item.Name}): {ex.Message}");
            }
            finally
            {
                process.Dispose();
            }
        }

        store.Save(remaining);
        return (resumed, failed);
    }

    private static List<GameModeSuspendedProcess> SuspendConfiguredApps(CancellationToken ct)
    {
        var targets = new GameModePauseList().Targets;

        if (targets.Count == 0)
        {
            return new List<GameModeSuspendedProcess>();
        }

        var running = new BackgroundProcessService().List(200);
        var suspended = new List<GameModeSuspendedProcess>();

        foreach (var target in targets)
        {
            ct.ThrowIfCancellationRequested();

            var process = running.FirstOrDefault(item =>
                string.Equals(
                    BackgroundProcessService.NormalizeName(item.Name),
                    BackgroundProcessService.NormalizeName(target.Name),
                    StringComparison.OrdinalIgnoreCase));

            if (process is null)
            {
                Log.Info($"게임 모드 일시중지 대상이 실행 중이 아닙니다: {target.Name}");
                continue;
            }

            var (success, message) = ProcessSuspender.TrySuspend(process.Id, process.Name);

            if (success)
            {
                suspended.Add(new GameModeSuspendedProcess(process.Id, process.Name, process.Path));
            }
            else
            {
                Log.Warn($"게임 모드 일시중지 실패({target.Name}): {message}");
            }
        }

        return suspended;
    }

    private GameModeState? ReadState()
    {
        try
        {
            return File.Exists(StatePath)
                ? GameModeState.Parse(File.ReadAllText(StatePath))
                : null;
        }
        catch (Exception ex)
        {
            Log.Warn($"게임 모드 상태를 읽지 못했습니다: {ex.Message}");
            return null;
        }
    }

    private static ITweak? FindTweak(string id) =>
        TweakCatalog.CreateAll().FirstOrDefault(t =>
            string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

    private void TryDeleteSession()
    {
        try
        {
            if (File.Exists(StatePath))
            {
                File.Delete(StatePath);
            }

            if (Directory.Exists(SessionPath))
            {
                Directory.Delete(SessionPath, recursive: true);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"게임 모드 세션 정리 실패: {ex.Message}");
        }
    }
}
