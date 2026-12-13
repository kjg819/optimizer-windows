using System.Security;
using Microsoft.Win32;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Journal;

namespace Optimizer.Core.Tweaks;

/// <summary>
/// 레지스트리 키의 존재 여부만으로 동작하는 항목.
/// (예: Windows 11 클래식 우클릭 메뉴는 CLSID 키가 있으면 켜진 것으로 본다.)
/// 복원 시 값이 아니라 키 자체를 지우므로 흔적이 남지 않는다.
/// </summary>
public sealed class RegistryKeyTweak : ITweak
{
    private readonly RegistryHive _hive;
    private readonly string _keyPath;
    private readonly string? _defaultValue;

    public RegistryKeyTweak(
        string id,
        string title,
        string description,
        RegistryHive hive,
        string keyPath,
        string? defaultValue = "",
        string? effectNote = null,
        TweakRestart restart = TweakRestart.Explorer,
        RiskLevel risk = RiskLevel.Low,
        TweakCategory category = TweakCategory.Registry)
    {
        Id = id;
        Title = title;
        Description = description;
        _hive = hive;
        _keyPath = keyPath;
        _defaultValue = defaultValue;
        EffectNote = effectNote;
        Restart = restart;
        Risk = risk;
        Category = category;
    }

    public string Id { get; }
    public string Title { get; }
    public string Description { get; }
    public TweakCategory Category { get; }
    public RiskLevel Risk { get; }
    public bool RequiresAdmin => _hive is RegistryHive.LocalMachine;
    public bool RequiresReboot => false;
    public TweakRestart Restart { get; }
    public string? EffectNote { get; }

    /// <summary>기록이 없어도 키를 지워 Windows 기본값(키 없음)으로 되돌릴 수 있다.</summary>
    public bool CanRevertWithoutJournal => true;

    internal string TargetPath => $"{RegistryValueCodec.HiveName(_hive)}\\{_keyPath}";

    public Task<TweakState> CheckAsync(CancellationToken ct = default)
    {
        try
        {
            using var baseKey = RegistryValueCodec.OpenBase(_hive);
            using var key = baseKey.OpenSubKey(_keyPath, writable: false);
            return Task.FromResult(key is null ? TweakState.NotApplied : TweakState.Applied);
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
            using var baseKey = RegistryValueCodec.OpenBase(_hive);
            using var key = baseKey.OpenSubKey(_keyPath, writable: false);
            if (key is null)
            {
                changes = new[] { new TweakChange(TargetPath, "(키 없음)", "(키 생성)") };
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
            using var baseKey = RegistryValueCodec.OpenBase(_hive);

            using var existing = baseKey.OpenSubKey(_keyPath, writable: false);
            var existed = existing is not null;
            object? originalDefault = null;
            var originalKind = RegistryValueKind.String;
            var hasDefault = false;

            if (existing is not null)
            {
                hasDefault = Array.Exists(existing.GetValueNames(), name => name.Length == 0);
                if (hasDefault)
                {
                    originalDefault = existing.GetValue(
                        string.Empty, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                    originalKind = existing.GetValueKind(string.Empty);
                }
            }

            existing?.Dispose();

            var entry = new JournalEntry
            {
                TweakId = Id,
                Adapter = "registry-key",
                Target = TargetPath,
                ExistedBefore = existed,
                ValueType = hasDefault ? RegistryValueCodec.KindName(originalKind) : "REG_NONE",
                OriginalValue = RegistryValueCodec.Raw(originalDefault),
                AppliedValue = "created"
            };

            if (!context.TryRecord(entry))
            {
                return Task.FromResult(TweakResult.Failed(Id,
                    "복원 기록을 저장하지 못해 적용하지 않았습니다. 디스크 공간과 권한을 확인하세요."));
            }

            using var key = baseKey.CreateSubKey(_keyPath, writable: true);
            if (key is null)
            {
                return Task.FromResult(TweakResult.Failed(Id, $"키를 만들 수 없습니다: {TargetPath}"));
            }

            if (_defaultValue is not null)
            {
                key.SetValue(string.Empty, _defaultValue, RegistryValueKind.String);
            }

            return Task.FromResult(TweakResult.Success(Id, "적용했습니다. 탐색기를 다시 시작하면 반영됩니다."));
        }
        catch (Exception ex)
        {
            Log.Error($"{Id} 적용 실패", ex);
            return Task.FromResult(TweakResult.Failed(Id, ex.Message));
        }
    }

    public Task<TweakResult> RevertAsync(TweakContext context, CancellationToken ct = default)
    {
        try
        {
            using var baseKey = RegistryValueCodec.OpenBase(_hive);
            var entries = context.Journal.FindAll(Id).ToList();

            if (entries.Count == 0)
            {
                baseKey.DeleteSubKeyTree(_keyPath, throwOnMissingSubKey: false);
                return Task.FromResult(TweakResult.Success(Id, "Windows 기본값(키 없음)으로 되돌렸습니다."));
            }

            var entry = entries[0];
            if (entry.ExistedBefore)
            {
                // 예전 기록은 원래 기본값을 저장하지 않았으므로 건드리지 않는다.
                if (string.Equals(entry.ValueType, "REG_KEY", StringComparison.Ordinal))
                {
                    context.Journal.Remove(entry);
                    context.Journal.Save();
                    return Task.FromResult(TweakResult.Skipped(Id,
                        "적용 전에도 존재하던 키라 그대로 두었습니다."));
                }

                using (var key = baseKey.OpenSubKey(_keyPath, writable: true))
                {
                    if (key is not null)
                    {
                        if (entry.OriginalValue is null)
                        {
                            key.DeleteValue(string.Empty, throwOnMissingValue: false);
                        }
                        else
                        {
                            var kind = RegistryValueCodec.KindFromName(entry.ValueType);
                            var original = RegistryValueCodec.Decode(entry.ValueType, entry.OriginalValue);
                            key.SetValue(string.Empty, original, kind);
                        }
                    }
                }

                context.Journal.Remove(entry);
                context.Journal.Save();
                return Task.FromResult(TweakResult.Success(Id,
                    "적용 전 기본값으로 되돌렸습니다. 탐색기를 다시 시작하면 반영됩니다."));
            }

            baseKey.DeleteSubKeyTree(_keyPath, throwOnMissingSubKey: false);
            context.Journal.Remove(entry);
            context.Journal.Save();

            return Task.FromResult(TweakResult.Success(Id, "원래 상태로 되돌렸습니다. 탐색기를 다시 시작하면 반영됩니다."));
        }
        catch (Exception ex)
        {
            Log.Error($"{Id} 복원 실패", ex);
            return Task.FromResult(TweakResult.Failed(Id, ex.Message));
        }
    }
}
