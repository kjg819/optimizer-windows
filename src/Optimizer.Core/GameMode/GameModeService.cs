using System.Text.Json;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Journal;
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

        if (applied.Count == 0 && failed.Count == 0)
        {
            TryDeleteSession();
            return new GameModeResult(true,
                "이미 게임용 설정이 적용되어 있습니다. (되돌릴 변경 없음)",
                applied, failed);
        }

        if (applied.Count == 0)
        {
            TryDeleteSession();
            return new GameModeResult(false,
                "게임 모드를 적용하지 못했습니다. 관리자 권한으로 다시 시도해 보세요.",
                applied, failed);
        }

        File.WriteAllText(StatePath,
            new GameModeState(DateTimeOffset.Now, applied).ToJson());

        Log.Info($"게임 모드 켜짐: {string.Join(", ", applied)}" +
                 (already.Count > 0 ? $" (이미 적용: {string.Join(", ", already)})" : string.Empty));

        var message = $"게임 모드를 켰습니다. ({applied.Count}개 적용";
        if (already.Count > 0)
        {
            message += $", {already.Count}개는 이미 적용됨";
        }

        message += ")";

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
        TryDeleteSession();

        Log.Info($"게임 모드 꺼짐: 복원 {restored.Count}개, 실패 {failed.Count}개");

        return failed.Count == 0
            ? new GameModeResult(true, "게임 모드를 끄고 원래 설정으로 되돌렸습니다.", restored, failed)
            : new GameModeResult(false,
                $"{failed.Count}개 항목을 되돌리지 못했습니다. 앱을 관리자 권한으로 실행한 뒤 다시 시도하세요.",
                restored, failed);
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
