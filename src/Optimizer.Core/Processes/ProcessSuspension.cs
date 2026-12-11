using System.Diagnostics;
using System.Text.Json;
using Optimizer.Core.Infrastructure;

namespace Optimizer.Core.Processes;

/// <summary>우리가 일시중지한 프로세스. 앱이 비정상 종료돼도 다음 실행에서 재개할 수 있게 남긴다.</summary>
public sealed record PausedProcess(int Id, string Name, string? Path);

/// <summary>일시중지된 프로세스 목록 파일.</summary>
public sealed class PausedProcessStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _filePath;

    public PausedProcessStore(string? filePath = null)
    {
        _filePath = filePath ?? DefaultPath;
    }

    public static string DefaultPath => Path.Combine(AppPaths.Root, "paused-processes.json");

    public List<PausedProcess> Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return new List<PausedProcess>();
            }

            return JsonSerializer.Deserialize<List<PausedProcess>>(
                File.ReadAllText(_filePath), JsonOptions) ?? new List<PausedProcess>();
        }
        catch (Exception ex)
        {
            Log.Warn($"일시중지 상태를 읽지 못했습니다: {ex.Message}");
            return new List<PausedProcess>();
        }
    }

    public void Save(IReadOnlyList<PausedProcess> items)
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

/// <summary>일시중지 상태를 관리한다. 앱 종료·비정상 종료 시 남은 프로세스를 재개한다.</summary>
public static class ProcessSuspension
{
    /// <summary>남아 있는 일시중지 프로세스를 재개한다. 이미 종료됐거나 PID가 재사용된 항목은 건너뛴다.</summary>
    public static (int Resumed, int Failed) ResumePending(PausedProcessStore? store = null) =>
        ResumeCore(null, store);

    /// <summary>지정한 앱 이름의 일시중지 프로세스만 재개한다.</summary>
    public static (int Resumed, int Failed) Resume(string name, PausedProcessStore? store = null) =>
        ResumeCore(name, store);

    private static (int Resumed, int Failed) ResumeCore(string? name, PausedProcessStore? store)
    {
        store ??= new PausedProcessStore();
        var pending = store.Load();

        if (pending.Count == 0)
        {
            return (0, 0);
        }

        var remaining = new List<PausedProcess>();
        var resumed = 0;
        var failed = 0;
        var key = string.IsNullOrWhiteSpace(name) ? null : BackgroundProcessService.NormalizeName(name);

        foreach (var item in pending)
        {
            if (key is not null &&
                !string.Equals(BackgroundProcessService.NormalizeName(item.Name), key,
                    StringComparison.OrdinalIgnoreCase))
            {
                remaining.Add(item);
                continue;
            }

            Process? process = null;

            try
            {
                process = Process.GetProcessById(item.Id);
            }
            catch (ArgumentException)
            {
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
}
