using System.Text.Json;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Processes;

namespace Optimizer.Core.GameMode;

/// <summary>게임 모드에서 일시중지할 앱. 이름으로 식별해 업데이트 후 경로가 바뀌어도 유지된다.</summary>
public sealed record GameModePauseTarget(string Name, string? Path);

/// <summary>일시중지 대상 목록. 사용자가 백그라운드 앱 화면에서 체크한 항목만 저장한다.</summary>
public sealed class GameModePauseList
{
    public const int MaxTargets = 50;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _filePath;
    private readonly List<GameModePauseTarget> _targets;

    public GameModePauseList(string? filePath = null)
    {
        _filePath = filePath ?? DefaultPath;
        _targets = Read(_filePath);
    }

    public static string DefaultPath => System.IO.Path.Combine(AppPaths.Root, "game-mode-pause-list.json");

    public IReadOnlyList<GameModePauseTarget> Targets => _targets;

    public bool Contains(string name)
    {
        var key = BackgroundProcessService.NormalizeName(name);
        return _targets.Any(target =>
            string.Equals(BackgroundProcessService.NormalizeName(target.Name), key,
                StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>대상을 추가/제거한다. 이름이 같으면 기존 항목을 교체한다.</summary>
    public void Set(string name, string? path, bool enabled)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        var key = BackgroundProcessService.NormalizeName(name);
        _targets.RemoveAll(target =>
            string.Equals(BackgroundProcessService.NormalizeName(target.Name), key,
                StringComparison.OrdinalIgnoreCase));

        if (enabled)
        {
            _targets.Add(new GameModePauseTarget(name, string.IsNullOrWhiteSpace(path) ? null : path));
        }

        while (_targets.Count > MaxTargets)
        {
            _targets.RemoveAt(_targets.Count - 1);
        }
    }

    public void Save()
    {
        try
        {
            AppPaths.EnsureCreated();
            File.WriteAllText(_filePath, JsonSerializer.Serialize(_targets, JsonOptions),
                new System.Text.UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            Log.Warn($"게임 모드 일시중지 목록 저장 실패: {ex.Message}");
        }
    }

    private static List<GameModePauseTarget> Read(string filePath)
    {
        try
        {
            if (!File.Exists(filePath))
            {
                return new List<GameModePauseTarget>();
            }

            var list = JsonSerializer.Deserialize<List<GameModePauseTarget>>(
                File.ReadAllText(filePath), JsonOptions);

            return list?
                .Where(target => !string.IsNullOrWhiteSpace(target.Name))
                .Take(MaxTargets)
                .ToList() ?? new List<GameModePauseTarget>();
        }
        catch (Exception ex)
        {
            Log.Warn($"게임 모드 일시중지 목록을 읽지 못했습니다: {ex.Message}");
            return new List<GameModePauseTarget>();
        }
    }
}

/// <summary>게임 모드가 일시중지한 프로세스. 앱이 죽어도 다음 실행에서 재개할 수 있게 남긴다.</summary>
public sealed record GameModeSuspendedProcess(int Id, string Name, string? Path);

/// <summary>일시중지된 프로세스 목록 파일.</summary>
public sealed class GameModeSuspensionStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _filePath;

    public GameModeSuspensionStore(string? filePath = null)
    {
        _filePath = filePath ?? DefaultPath;
    }

    public static string DefaultPath => System.IO.Path.Combine(AppPaths.Root, "game-mode-paused.json");

    public List<GameModeSuspendedProcess> Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return new List<GameModeSuspendedProcess>();
            }

            return JsonSerializer.Deserialize<List<GameModeSuspendedProcess>>(
                File.ReadAllText(_filePath), JsonOptions) ?? new List<GameModeSuspendedProcess>();
        }
        catch (Exception ex)
        {
            Log.Warn($"일시중지 상태를 읽지 못했습니다: {ex.Message}");
            return new List<GameModeSuspendedProcess>();
        }
    }

    public void Save(IReadOnlyList<GameModeSuspendedProcess> items)
    {
        try
        {
            if (items.Count == 0)
            {
                if (File.Exists(_filePath))
                {
                    File.Delete(_filePath);
                }

                return;
            }

            AppPaths.EnsureCreated();
            File.WriteAllText(_filePath, JsonSerializer.Serialize(items, JsonOptions),
                new System.Text.UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            Log.Warn($"일시중지 상태 저장 실패: {ex.Message}");
        }
    }
}
