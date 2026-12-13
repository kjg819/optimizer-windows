using System.Diagnostics;
using System.Globalization;
using System.Security;
using Microsoft.Win32;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Journal;

namespace Optimizer.Core.Tweaks;

/// <summary>Windows 서비스 시작 유형(레지스트리 Start 값) 항목.</summary>
public sealed class ServiceTweak : ITweak
{
    private const string ServicesRoot = @"SYSTEM\CurrentControlSet\Services";

    private readonly string _serviceName;
    private readonly int _desiredStart;
    private readonly int _defaultStart;

    public ServiceTweak(
        string id,
        string serviceName,
        string title,
        string description,
        int desiredStart,
        int defaultStart,
        RiskLevel risk = RiskLevel.Low,
        string? effectNote = null)
    {
        Id = id;
        _serviceName = serviceName;
        _desiredStart = desiredStart;
        _defaultStart = defaultStart;
        Title = title;
        Description = description;
        Risk = risk;
        EffectNote = effectNote;
    }

    public string Id { get; }
    public string Title { get; }
    public string Description { get; }
    public TweakCategory Category => TweakCategory.Service;
    public RiskLevel Risk { get; }
    public string? EffectNote { get; }
    public bool RequiresAdmin => true;
    public bool RequiresReboot => false;
    public TweakRestart Restart => TweakRestart.None;

    /// <summary>기록이 없어도 이 서비스의 Windows 기본 시작 유형으로 되돌릴 수 있다.</summary>
    public bool CanRevertWithoutJournal => true;

    private string KeyPath => $"{ServicesRoot}\\{_serviceName}";
    private string TargetPath => $"HKLM\\{KeyPath}\\Start";

    public Task<TweakState> CheckAsync(CancellationToken ct = default)
    {
        try
        {
            using var baseKey = RegistryValueCodec.OpenBase(RegistryHive.LocalMachine);
            using var key = baseKey.OpenSubKey(KeyPath, writable: false);
            if (key is null)
            {
                return Task.FromResult(TweakState.Unavailable);
            }

            var start = key.GetValue("Start") as int?;
            if (start is null)
            {
                return Task.FromResult(TweakState.Unavailable);
            }

            return Task.FromResult(start.Value == _desiredStart ? TweakState.Applied : TweakState.NotApplied);
        }
        catch (SecurityException)
        {
            return Task.FromResult(TweakState.Unknown);
        }
        catch (UnauthorizedAccessException)
        {
            return Task.FromResult(TweakState.Unknown);
        }
        catch (Exception ex)
        {
            Log.Warn($"{Id} 상태 확인 실패: {ex.Message}");
            return Task.FromResult(TweakState.Unknown);
        }
    }

    public Task<IReadOnlyList<TweakChange>> PreviewAsync(CancellationToken ct = default)
    {
        IReadOnlyList<TweakChange> changes = Array.Empty<TweakChange>();

        try
        {
            using var baseKey = RegistryValueCodec.OpenBase(RegistryHive.LocalMachine);
            using var key = baseKey.OpenSubKey(KeyPath, writable: false);
            var current = key?.GetValue("Start") as int?;

            if (current != _desiredStart)
            {
                changes = new[]
                {
                    new TweakChange($"{_serviceName} (Start)",
                        StartText(current), StartText(_desiredStart))
                };
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"{Id} 미리보기 실패: {ex.Message}");
        }

        return Task.FromResult(changes);
    }

    public Task<TweakResult> ApplyAsync(TweakContext context, CancellationToken ct = default)
    {
        try
        {
            using var baseKey = RegistryValueCodec.OpenBase(RegistryHive.LocalMachine);
            using var key = baseKey.OpenSubKey(KeyPath, writable: true);
            if (key is null)
            {
                return Task.FromResult(TweakResult.Failed(Id, $"서비스를 찾을 수 없습니다: {_serviceName}"));
            }

            var current = key.GetValue("Start") as int?;
            if (current == _desiredStart)
            {
                return Task.FromResult(TweakResult.Skipped(Id, "이미 적용되어 있습니다."));
            }

            var entry = new JournalEntry
            {
                TweakId = Id,
                Adapter = "service",
                Target = TargetPath,
                ExistedBefore = current is not null,
                ValueType = "INT",
                OriginalValue = current?.ToString(CultureInfo.InvariantCulture),
                AppliedValue = _desiredStart.ToString(CultureInfo.InvariantCulture)
            };

            if (!context.TryRecord(entry))
            {
                return Task.FromResult(TweakResult.Failed(Id,
                    "복원 기록을 저장하지 못해 적용하지 않았습니다. 디스크 공간과 권한을 확인하세요."));
            }

            key.SetValue("Start", _desiredStart, RegistryValueKind.DWord);

            if (_desiredStart == 4)
            {
                var stopped = TryStopService(_serviceName);
                var stopMessage = stopped
                    ? "사용 안 함으로 변경하고 서비스를 중지했습니다."
                    : "사용 안 함으로 변경했습니다. 실행 중인 서비스는 재부팅 후 완전히 중지됩니다.";
                return Task.FromResult(TweakResult.Success(Id, stopMessage));
            }

            var started = TryStartService(_serviceName);
            var message = started
                ? $"시작 유형을 {StartText(_desiredStart)}(으)로 변경하고 서비스를 시작했습니다."
                : $"시작 유형을 {StartText(_desiredStart)}(으)로 변경했습니다.";

            return Task.FromResult(TweakResult.Success(Id, message));
        }
        catch (Exception ex)
        {
            Log.Error($"{Id} 적용 실패", ex);
            return Task.FromResult(TweakResult.Failed(Id, ex.Message));
        }
    }

    public Task<TweakResult> RevertAsync(TweakContext context, CancellationToken ct = default)
    {
        var entry = context.Journal.Find(Id, TargetPath);

        try
        {
            using var baseKey = RegistryValueCodec.OpenBase(RegistryHive.LocalMachine);
            using var key = baseKey.OpenSubKey(KeyPath, writable: true);
            if (key is null)
            {
                return Task.FromResult(TweakResult.Skipped(Id, "서비스를 찾을 수 없습니다."));
            }

            var restoreStart = entry is not null && entry.ExistedBefore
                ? int.TryParse(entry.OriginalValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                    ? parsed
                    : _defaultStart
                : _defaultStart;

            key.SetValue("Start", restoreStart, RegistryValueKind.DWord);

            if (restoreStart != 4)
            {
                TryStartService(_serviceName);
            }

            if (entry is not null)
            {
                context.Journal.Remove(entry);
                context.Journal.Save();
            }

            return Task.FromResult(TweakResult.Success(Id, $"시작 유형을 {StartText(restoreStart)}(으)로 복원했습니다."));
        }
        catch (Exception ex)
        {
            Log.Error($"{Id} 복원 실패", ex);
            return Task.FromResult(TweakResult.Failed(Id, ex.Message));
        }
    }

    private static bool TryStopService(string serviceName)
    {
        try
        {
            var startInfo = new ProcessStartInfo("sc.exe", $"stop \"{serviceName}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return false;
            }

            if (!process.WaitForExit(4000))
            {
                try
                {
                    process.Kill();
                }
                catch
                {
                    // 무시
                }

                return false;
            }

            return process.ExitCode == 0;
        }
        catch (Exception ex)
        {
            Log.Warn($"서비스 중지 실패({serviceName}): {ex.Message}");
            return false;
        }
    }

    private static bool TryStartService(string serviceName)
    {
        try
        {
            var startInfo = new ProcessStartInfo("sc.exe", $"start \"{serviceName}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return false;
            }

            if (!process.WaitForExit(5000))
            {
                try
                {
                    process.Kill();
                }
                catch
                {
                    // 무시
                }

                return false;
            }

            // 1056 = 이미 실행 중
            return process.ExitCode is 0 or 1056;
        }
        catch (Exception ex)
        {
            Log.Warn($"서비스 시작 실패({serviceName}): {ex.Message}");
            return false;
        }
    }

    private static string StartText(int? start) => start switch
    {
        0 => "부팅 시작",
        1 => "시스템 시작",
        2 => "자동",
        3 => "수동",
        4 => "사용 안 함",
        _ => "(없음)"
    };
}
