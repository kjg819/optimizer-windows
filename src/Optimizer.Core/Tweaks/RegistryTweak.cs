using System.Security;
using Microsoft.Win32;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Journal;

namespace Optimizer.Core.Tweaks;

/// <summary>레지스트리 값 한 개를 적용/복원하는 항목.</summary>
public sealed class RegistryTweak : ITweak
{
    private readonly RegistryHive _hive;
    private readonly string _keyPath;
    private readonly string _valueName;
    private readonly RegistryValueKind _kind;
    private readonly object _desired;
    private readonly object? _windowsDefault;

    public RegistryTweak(
        string id,
        string title,
        string description,
        RegistryHive hive,
        string keyPath,
        string valueName,
        RegistryValueKind kind,
        object desiredValue,
        object? windowsDefault,
        TweakCategory category = TweakCategory.Registry,
        RiskLevel risk = RiskLevel.Low,
        string? effectNote = null,
        bool requiresReboot = false,
        TweakRestart restart = TweakRestart.None)
    {
        Id = id;
        Title = title;
        Description = description;
        _hive = hive;
        _keyPath = keyPath;
        _valueName = valueName;
        _kind = kind;
        _desired = desiredValue;
        _windowsDefault = windowsDefault;
        Category = category;
        Risk = risk;
        EffectNote = effectNote;
        RequiresReboot = requiresReboot;
        Restart = restart;
    }

    public string Id { get; }
    public string Title { get; }
    public string Description { get; }
    public TweakCategory Category { get; }
    public RiskLevel Risk { get; }
    public string? EffectNote { get; }
    public bool RequiresAdmin => _hive is RegistryHive.LocalMachine;
    public bool RequiresReboot { get; }
    public TweakRestart Restart { get; }

    /// <summary>기록이 없어도 Windows 기본값(또는 값 없음)으로 되돌릴 수 있다.</summary>
    public bool CanRevertWithoutJournal => true;

    internal string TargetPath => $"{RegistryValueCodec.HiveName(_hive)}\\{_keyPath}\\{_valueName}";

    /// <summary>저널 항목의 대상 경로로 복원용 트윅을 재구성한다. (적용 시점에만 있던 대상)</summary>
    internal static RegistryTweak? FromJournalEntry(JournalEntry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.Target))
        {
            return null;
        }

        var parts = entry.Target.Split('\\');
        if (parts.Length < 3)
        {
            return null;
        }

        RegistryHive? hive = parts[0] switch
        {
            "HKLM" => RegistryHive.LocalMachine,
            "HKCU" => RegistryHive.CurrentUser,
            "HKCR" => RegistryHive.ClassesRoot,
            "HKU" => RegistryHive.Users,
            _ => null
        };

        if (hive is null)
        {
            return null;
        }

        var valueName = parts[^1];
        var keyPath = string.Join("\\", parts[1..^1]);
        var kind = RegistryValueCodec.KindFromName(entry.ValueType);
        var original = RegistryValueCodec.Decode(entry.ValueType, entry.OriginalValue);

        return new RegistryTweak(
            entry.TweakId,
            valueName,
            "저널 복원",
            hive.Value,
            keyPath,
            valueName,
            kind,
            original,
            null);
    }

    public Task<TweakState> CheckAsync(CancellationToken ct = default)
    {
        try
        {
            using var baseKey = RegistryValueCodec.OpenBase(_hive);
            using var key = baseKey.OpenSubKey(_keyPath, writable: false);
            if (key is null)
            {
                return Task.FromResult(TweakState.NotApplied);
            }

            var value = key.GetValue(_valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (value is null)
            {
                return Task.FromResult(TweakState.NotApplied);
            }

            return Task.FromResult(RegistryValueCodec.AreEqual(value, _desired)
                ? TweakState.Applied
                : TweakState.NotApplied);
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
            object? current = null;
            using var baseKey = RegistryValueCodec.OpenBase(_hive);
            using var key = baseKey.OpenSubKey(_keyPath, writable: false);
            if (key is not null)
            {
                current = key.GetValue(_valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            }

            if (!RegistryValueCodec.AreEqual(current, _desired))
            {
                changes = new[] { new TweakChange(TargetPath, RegistryValueCodec.Text(current), RegistryValueCodec.Text(_desired)) };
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
            using var existingKey = baseKey.OpenSubKey(_keyPath, writable: false);
            var keyExisted = existingKey is not null;
            existingKey?.Dispose();

            using var key = baseKey.CreateSubKey(_keyPath, writable: true);
            if (key is null)
            {
                return Task.FromResult(TweakResult.Failed(Id, $"키를 열 수 없습니다: {TargetPath}"));
            }

            var existed = Array.Exists(key.GetValueNames(),
                n => string.Equals(n, _valueName, StringComparison.OrdinalIgnoreCase));

            var original = existed
                ? key.GetValue(_valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames)
                : null;
            var originalKind = existed ? key.GetValueKind(_valueName) : _kind;

            var entry = new JournalEntry
            {
                TweakId = Id,
                Adapter = "registry",
                Target = TargetPath,
                ExistedBefore = existed,
                KeyExistedBefore = keyExisted,
                ValueType = RegistryValueCodec.KindName(originalKind),
                OriginalValue = RegistryValueCodec.Raw(original),
                AppliedValue = RegistryValueCodec.Raw(_desired),
                RebootRequired = RequiresReboot
            };

            if (!context.TryRecord(entry))
            {
                return Task.FromResult(TweakResult.Failed(Id,
                    "복원 기록을 저장하지 못해 적용하지 않았습니다. 디스크 공간과 권한을 확인하세요."));
            }

            key.SetValue(_valueName, _desired, _kind);
            return Task.FromResult(TweakResult.Success(Id, "적용했습니다."));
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
            using var baseKey = RegistryValueCodec.OpenBase(_hive);
            using var key = baseKey.OpenSubKey(_keyPath, writable: true);

            if (entry is null)
            {
                if (key is null)
                {
                    return Task.FromResult(TweakResult.Skipped(Id, "복원할 기록이 없습니다."));
                }

                if (_windowsDefault is null)
                {
                    key.DeleteValue(_valueName, throwOnMissingValue: false);
                    return Task.FromResult(TweakResult.Success(Id, "Windows 기본값(값 없음)으로 되돌렸습니다."));
                }

                key.SetValue(_valueName, _windowsDefault, _kind);
                return Task.FromResult(TweakResult.Success(Id, "Windows 기본값으로 되돌렸습니다."));
            }

            if (key is null)
            {
                return Task.FromResult(TweakResult.Failed(Id, "키를 열 수 없습니다."));
            }

            if (!entry.ExistedBefore)
            {
                key.DeleteValue(_valueName, throwOnMissingValue: false);
            }
            else
            {
                var kind = RegistryValueCodec.KindFromName(entry.ValueType);
                var original = RegistryValueCodec.Decode(entry.ValueType, entry.OriginalValue);
                key.SetValue(_valueName, original, kind);
            }

            // 적용하면서 새로 만든 키는 빈 키로 남기지 않는다.
            if (entry.KeyExistedBefore == false &&
                key.ValueCount == 0 &&
                key.SubKeyCount == 0)
            {
                key.Dispose();
                baseKey.DeleteSubKey(_keyPath, throwOnMissingSubKey: false);
            }

            context.Journal.Remove(entry);
            context.Journal.Save();

            return Task.FromResult(TweakResult.Success(Id, "원래 값으로 복원했습니다."));
        }
        catch (Exception ex)
        {
            Log.Error($"{Id} 복원 실패", ex);
            return Task.FromResult(TweakResult.Failed(Id, ex.Message));
        }
    }
}
