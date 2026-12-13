using System.Security;
using System.Text.Json;
using Microsoft.Win32;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Journal;
using Optimizer.Core.Settings;

namespace Optimizer.Core.Tweaks;

/// <summary>우클릭 메뉴에 붙일 대상(어느 위치의 메뉴인지).</summary>
public sealed record ShellVerbTarget(string ParentPath, string ArgumentToken);

/// <summary>
/// 탐색기 우클릭 메뉴에 명령 항목을 등록/제거한다.
/// 값이 여러 개인 키를 만들기 때문에 RegistryTweak 대신 별도 구현을 쓴다.
/// </summary>
public sealed class ShellCommandTweak : ITweak
{
    private readonly IReadOnlyList<ShellVerbTarget> _targets;
    private readonly string _verbName;
    private readonly IReadOnlyList<KeyValuePair<string, string>> _values;
    private readonly string _commandTemplate;

    public ShellCommandTweak(
        string id,
        string title,
        string description,
        string verbName,
        IReadOnlyList<ShellVerbTarget> targets,
        IReadOnlyList<KeyValuePair<string, string>> values,
        string commandTemplate,
        RiskLevel risk = RiskLevel.Low,
        TweakRestart restart = TweakRestart.Explorer,
        string? effectNote = null)
    {
        Id = id;
        Title = title;
        Description = description;
        _verbName = verbName;
        _targets = targets;
        _values = values;
        _commandTemplate = commandTemplate;
        Risk = risk;
        Restart = restart;
        EffectNote = effectNote;
    }

    public string Id { get; }
    public string Title { get; }
    public string Description { get; }
    public TweakCategory Category => TweakCategory.Registry;
    public RiskLevel Risk { get; }
    public bool RequiresAdmin => false;
    public bool RequiresReboot => false;
    public TweakRestart Restart { get; }
    public string? EffectNote { get; }

    /// <summary>기록이 없어도 이 앱이 등록한 셸 메뉴 키를 지워 되돌릴 수 있다.</summary>
    public bool CanRevertWithoutJournal => true;

    private string VerbPath(ShellVerbTarget target) => $@"Software\Classes\{target.ParentPath}\{_verbName}";

    private string TargetPath(ShellVerbTarget target) =>
        $"{RegistryValueCodec.HiveName(RegistryHive.CurrentUser)}\\{VerbPath(target)}";

    private string CommandFor(ShellVerbTarget target) =>
        string.Format(_commandTemplate, target.ArgumentToken);

    public Task<TweakState> CheckAsync(CancellationToken ct = default)
    {
        try
        {
            using var baseKey = RegistryValueCodec.OpenBase(RegistryHive.CurrentUser);
            var found = 0;

            foreach (var target in _targets)
            {
                using var key = baseKey.OpenSubKey(VerbPath(target) + @"\command", writable: false);
                if (key is null)
                {
                    continue;
                }

                var command = key.GetValue(string.Empty) as string;
                if (string.Equals(command, CommandFor(target), StringComparison.OrdinalIgnoreCase))
                {
                    found++;
                }
            }

            return Task.FromResult(found == _targets.Count ? TweakState.Applied : TweakState.NotApplied);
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
        var changes = new List<TweakChange>();

        try
        {
            using var baseKey = RegistryValueCodec.OpenBase(RegistryHive.CurrentUser);

            foreach (var target in _targets)
            {
                using var key = baseKey.OpenSubKey(VerbPath(target), writable: false);
                if (key is null)
                {
                    changes.Add(new TweakChange(TargetPath(target), "(메뉴 없음)", "(메뉴 추가)"));
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"{Id} 미리보기 실패: {ex.Message}");
        }

        return Task.FromResult<IReadOnlyList<TweakChange>>(changes);
    }

    public Task<TweakResult> ApplyAsync(TweakContext context, CancellationToken ct = default)
    {
        var created = 0;

        if (string.Equals(Id, "set.context.takeownership", StringComparison.OrdinalIgnoreCase))
        {
            OwnershipScript.Ensure();
        }

        try
        {
            using var baseKey = RegistryValueCodec.OpenBase(RegistryHive.CurrentUser);

            foreach (var target in _targets)
            {
                var verbPath = VerbPath(target);

                using (var existing = baseKey.OpenSubKey(verbPath, writable: false))
                {
                    var existed = existing is not null;

                    var entry = new JournalEntry
                    {
                        TweakId = Id,
                        Adapter = "registry-key",
                        Target = TargetPath(target),
                        ExistedBefore = existed,
                        // 이미 있던 메뉴는 값까지 통째로 저장해 두었다가 그대로 되돌린다.
                        ValueType = existed ? SnapshotType : "REG_KEY",
                        OriginalValue = existed ? CaptureSnapshot(baseKey, verbPath) : null,
                        AppliedValue = "shell-verb"
                    };

                    if (!context.TryRecord(entry))
                    {
                        return Task.FromResult(TweakResult.Failed(Id,
                            "복원 기록을 저장하지 못해 적용하지 않았습니다. 디스크 공간과 권한을 확인하세요."));
                    }
                }

                using var verbKey = baseKey.CreateSubKey(verbPath, writable: true);
                if (verbKey is null)
                {
                    continue;
                }

                foreach (var pair in _values)
                {
                    verbKey.SetValue(pair.Key, pair.Value, RegistryValueKind.String);
                }

                using var commandKey = verbKey.CreateSubKey("command", writable: true);
                commandKey?.SetValue(string.Empty, CommandFor(target), RegistryValueKind.String);
                created++;
            }

            return Task.FromResult(created == 0
                ? TweakResult.Failed(Id, "우클릭 메뉴를 등록하지 못했습니다.")
                : TweakResult.Success(Id, $"우클릭 메뉴 {created}곳에 추가했습니다. 탐색기를 다시 시작하면 반영됩니다."));
        }
        catch (Exception ex)
        {
            Log.Error($"{Id} 적용 실패", ex);
            return Task.FromResult(TweakResult.Failed(Id, ex.Message));
        }
    }

    public Task<TweakResult> RevertAsync(TweakContext context, CancellationToken ct = default)
    {
        var removed = 0;
        var restored = 0;

        try
        {
            using var baseKey = RegistryValueCodec.OpenBase(RegistryHive.CurrentUser);

            foreach (var target in _targets)
            {
                var verbPath = VerbPath(target);
                var entry = context.Journal.Find(Id, TargetPath(target));

                if (entry is not null && entry.ExistedBefore)
                {
                    if (entry.ValueType == SnapshotType &&
                        !string.IsNullOrWhiteSpace(entry.OriginalValue) &&
                        RestoreSnapshot(baseKey, verbPath, entry.OriginalValue))
                    {
                        restored++;
                    }

                    context.Journal.Remove(entry);
                    continue;
                }

                baseKey.DeleteSubKeyTree(verbPath, throwOnMissingSubKey: false);
                removed++;

                if (entry is not null)
                {
                    context.Journal.Remove(entry);
                }
            }

            context.Journal.Save();

            return Task.FromResult(TweakResult.Success(Id,
                removed == 0 && restored == 0
                    ? "등록된 메뉴가 없습니다."
                    : "우클릭 메뉴를 원래 상태로 되돌렸습니다. 탐색기를 다시 시작하면 반영됩니다."));
        }
        catch (Exception ex)
        {
            Log.Error($"{Id} 복원 실패", ex);
            return Task.FromResult(TweakResult.Failed(Id, ex.Message));
        }
    }

    private const string SnapshotType = "REG_KEY_SNAPSHOT";

    private sealed record ValueSnapshot(string Kind, string? Raw);

    private sealed record KeySnapshot(
        Dictionary<string, ValueSnapshot> Values,
        Dictionary<string, KeySnapshot> SubKeys);

    private sealed record VerbSnapshot(
        Dictionary<string, ValueSnapshot> Values,
        Dictionary<string, ValueSnapshot> Command,
        Dictionary<string, KeySnapshot>? SubKeys);

    /// <summary>이미 존재하던 메뉴 키의 값과 하위 키 전체를 JSON으로 저장한다.</summary>
    private static string? CaptureSnapshot(RegistryKey baseKey, string verbPath)
    {
        try
        {
            using var verb = baseKey.OpenSubKey(verbPath, writable: false);
            if (verb is null)
            {
                return null;
            }

            var values = CaptureValues(verb);
            var command = new Dictionary<string, ValueSnapshot>(StringComparer.OrdinalIgnoreCase);
            var subKeys = new Dictionary<string, KeySnapshot>(StringComparer.OrdinalIgnoreCase);

            foreach (var name in verb.GetSubKeyNames())
            {
                using var child = verb.OpenSubKey(name, writable: false);
                if (child is null)
                {
                    continue;
                }

                // command는 기존 형식과의 호환을 위해 따로 저장한다.
                if (string.Equals(name, "command", StringComparison.OrdinalIgnoreCase))
                {
                    command = CaptureValues(child);
                }
                else
                {
                    subKeys[name] = CaptureKey(child);
                }
            }

            return JsonSerializer.Serialize(new VerbSnapshot(values, command, subKeys));
        }
        catch (Exception ex)
        {
            Log.Warn($"{verbPath} 원래 값 저장 실패: {ex.Message}");
            return null;
        }
    }

    private static KeySnapshot CaptureKey(RegistryKey key)
    {
        var values = CaptureValues(key);
        var subKeys = new Dictionary<string, KeySnapshot>(StringComparer.OrdinalIgnoreCase);

        foreach (var name in key.GetSubKeyNames())
        {
            using var child = key.OpenSubKey(name, writable: false);
            if (child is not null)
            {
                subKeys[name] = CaptureKey(child);
            }
        }

        return new KeySnapshot(values, subKeys);
    }

    private static Dictionary<string, ValueSnapshot> CaptureValues(RegistryKey key)
    {
        var values = new Dictionary<string, ValueSnapshot>(StringComparer.OrdinalIgnoreCase);

        foreach (var name in key.GetValueNames())
        {
            var value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            values[name] = new ValueSnapshot(
                RegistryValueCodec.KindName(key.GetValueKind(name)),
                RegistryValueCodec.Raw(value));
        }

        return values;
    }

    /// <summary>저장해 둔 원래 값으로 키를 되돌린다.</summary>
    private static bool RestoreSnapshot(RegistryKey baseKey, string verbPath, string json)
    {
        try
        {
            var snapshot = JsonSerializer.Deserialize<VerbSnapshot>(json);
            if (snapshot is null)
            {
                return false;
            }

            baseKey.DeleteSubKeyTree(verbPath, throwOnMissingSubKey: false);

            using var verb = baseKey.CreateSubKey(verbPath, writable: true);
            if (verb is null)
            {
                return false;
            }

            WriteValues(verb, snapshot.Values);

            using var commandKey = verb.CreateSubKey("command", writable: true);
            if (commandKey is not null)
            {
                WriteValues(commandKey, snapshot.Command);
            }

            RestoreSubKeys(verb, snapshot.SubKeys);

            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"{verbPath} 원래 값 복원 실패: {ex.Message}");
            return false;
        }
    }

    private static void RestoreSubKeys(RegistryKey parent, Dictionary<string, KeySnapshot>? subKeys)
    {
        if (subKeys is null)
        {
            return;
        }

        foreach (var (name, snapshot) in subKeys)
        {
            using var child = parent.CreateSubKey(name, writable: true);
            if (child is null)
            {
                continue;
            }

            WriteValues(child, snapshot.Values);
            RestoreSubKeys(child, snapshot.SubKeys);
        }
    }

    private static void WriteValues(RegistryKey key, Dictionary<string, ValueSnapshot> values)
    {
        foreach (var (name, snapshot) in values)
        {
            var kind = RegistryValueCodec.KindFromName(snapshot.Kind);
            var value = RegistryValueCodec.Decode(snapshot.Kind, snapshot.Raw);
            key.SetValue(name, value ?? string.Empty, kind);
        }
    }
}
