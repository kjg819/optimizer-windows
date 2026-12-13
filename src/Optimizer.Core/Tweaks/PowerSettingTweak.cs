using System.Globalization;
using System.Text.RegularExpressions;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Journal;

namespace Optimizer.Core.Tweaks;

/// <summary>
/// 전원 관리 옵션의 개별 설정(코어 파킹, PCIe ASPM 등)을 변경한다.
/// powercfg /query 로 현재 값을 읽고 /setacvalueindex 로 적용한다.
/// </summary>
public sealed partial class PowerSettingTweak : ITweak
{
    private const string SchemeCurrent = "SCHEME_CURRENT";

    private readonly Guid _subgroup;
    private readonly Guid _setting;
    private readonly uint _desired;
    private readonly string _settingLabel;
    private readonly uint? _defaultAc;
    private readonly uint? _defaultDc;

    public PowerSettingTweak(
        string id,
        string title,
        string description,
        Guid subgroup,
        Guid setting,
        string settingLabel,
        uint desired,
        RiskLevel risk = RiskLevel.Medium,
        bool requiresReboot = false,
        string? effectNote = null,
        uint? defaultAc = null,
        uint? defaultDc = null)
    {
        Id = id;
        Title = title;
        Description = description;
        _subgroup = subgroup;
        _setting = setting;
        _settingLabel = settingLabel;
        _desired = desired;
        Risk = risk;
        RequiresReboot = requiresReboot;
        EffectNote = effectNote;
        _defaultAc = defaultAc;
        _defaultDc = defaultDc;
    }

    public string Id { get; }
    public string Title { get; }
    public string Description { get; }
    public TweakCategory Category => TweakCategory.Power;
    public RiskLevel Risk { get; }
    public string? EffectNote { get; }
    public bool RequiresAdmin => true;
    public bool RequiresReboot { get; }

    public TweakRestart Restart => TweakRestart.None;

    /// <summary>기록이 없어도 일반 기본값(AC/DC)으로 되돌릴 수 있는지.</summary>
    public bool CanRevertWithoutJournal => _defaultAc is not null;

    private string TargetPath => $"powercfg:{_subgroup}/{_setting}";

    public Task<TweakState> CheckAsync(CancellationToken ct = default)
    {
        var (ac, _) = ReadCurrent();
        if (ac is null)
        {
            return Task.FromResult(TweakState.Unavailable);
        }

        return Task.FromResult(ac.Value == _desired ? TweakState.Applied : TweakState.NotApplied);
    }

    public Task<IReadOnlyList<TweakChange>> PreviewAsync(CancellationToken ct = default)
    {
        IReadOnlyList<TweakChange> changes = Array.Empty<TweakChange>();
        var (ac, _) = ReadCurrent();

        if (ac is not null && ac.Value != _desired)
        {
            changes = new[]
            {
                new TweakChange(_settingLabel,
                    $"{ac.Value}", $"{_desired}")
            };
        }

        return Task.FromResult(changes);
    }

    public Task<TweakResult> ApplyAsync(TweakContext context, CancellationToken ct = default)
    {
        var (ac, dc) = ReadCurrent();
        if (ac is null)
        {
            return Task.FromResult(TweakResult.Failed(Id, "전원 설정을 읽지 못했습니다."));
        }

        if (ac.Value == _desired)
        {
            return Task.FromResult(TweakResult.Skipped(Id, "이미 적용되어 있습니다."));
        }

        var scheme = PowerSchemeTweak.GetActiveScheme()?.ToString("D") ?? SchemeCurrent;

        var entry = new JournalEntry
        {
            TweakId = Id,
            Adapter = "power-setting",
            Target = TargetPath,
            ExistedBefore = true,
            ValueType = "INT",
            OriginalValue = $"{scheme};" +
                            $"{ac.Value};{dc?.ToString(CultureInfo.InvariantCulture) ?? string.Empty}",
            AppliedValue = _desired.ToString(CultureInfo.InvariantCulture),
            RebootRequired = RequiresReboot
        };

        if (!context.TryRecord(entry))
        {
            return Task.FromResult(TweakResult.Failed(Id,
                "복원 기록을 저장하지 못해 적용하지 않았습니다. 디스크 공간과 권한을 확인하세요."));
        }

        // 적용 시점의 전원 계획 GUID를 함께 기록해, 나중에 다른 계획으로 바꿔도
        // 원래 계획의 값만 복원할 수 있게 한다.
        var setAc = ProcessRunner.RunOem("powercfg.exe",
            $"/setacvalueindex {scheme} {_subgroup} {_setting} {_desired}");
        var setDc = ProcessRunner.RunOem("powercfg.exe",
            $"/setdcvalueindex {scheme} {_subgroup} {_setting} {_desired}");
        var activate = ProcessRunner.RunOem("powercfg.exe", $"/setactive {scheme}");

        if (!setAc.IsSuccess || !setDc.IsSuccess || !activate.IsSuccess)
        {
            var message = string.Join(" / ", new[] { setAc, setDc, activate }
                .Where(r => !r.IsSuccess)
                .Select(r => r.Output));
            return Task.FromResult(TweakResult.Failed(Id, message));
        }

        return Task.FromResult(TweakResult.Success(Id, $"'{_settingLabel}' 값을 {_desired}(으)로 변경했습니다.", RequiresReboot));
    }

    public Task<TweakResult> RevertAsync(TweakContext context, CancellationToken ct = default)
    {
        var entry = context.Journal.Find(Id, TargetPath);

        if (entry is null || string.IsNullOrWhiteSpace(entry.OriginalValue))
        {
            // 기록이 없을 때는 이 항목에 정의된 일반 기본값으로 되돌린다.
            if (_defaultAc is not { } defaultAc)
            {
                return Task.FromResult(TweakResult.Skipped(Id, "복원할 기록이 없습니다."));
            }

            var active = PowerSchemeTweak.GetActiveScheme();
            var fallbackScheme = active?.ToString("D") ?? SchemeCurrent;

            var setDefaultAc = ProcessRunner.RunOem("powercfg.exe",
                $"/setacvalueindex {fallbackScheme} {_subgroup} {_setting} {defaultAc}");

            ProcessOutput? setDefaultDc = null;
            if (_defaultDc is { } defaultDc)
            {
                setDefaultDc = ProcessRunner.RunOem("powercfg.exe",
                    $"/setdcvalueindex {fallbackScheme} {_subgroup} {_setting} {defaultDc}");
            }

            ProcessOutput? activate = null;
            if (active is not null)
            {
                activate = ProcessRunner.RunOem("powercfg.exe", $"/setactive {fallbackScheme}");
            }

            var failures = new List<string>();
            if (!setDefaultAc.IsSuccess) failures.Add(setDefaultAc.Output);
            if (setDefaultDc is { IsSuccess: false } dcFailure) failures.Add(dcFailure.Output);
            if (activate is { IsSuccess: false } activateFailure) failures.Add(activateFailure.Output);

            if (failures.Count > 0)
            {
                return Task.FromResult(TweakResult.Failed(Id, string.Join(" / ", failures)));
            }

            if (entry is not null)
            {
                context.Journal.Remove(entry);
                context.Journal.Save();
            }

            var dcText = _defaultDc?.ToString(CultureInfo.InvariantCulture) ?? "변경 안 함";
            return Task.FromResult(TweakResult.Success(Id,
                $"복원 기록이 없어 일반 기본값(AC {defaultAc}% / DC {dcText}%)으로 되돌렸습니다."));
        }

        if (!TryParseOriginalValue(entry.OriginalValue, out var scheme, out var ac, out var dc))
        {
            return Task.FromResult(TweakResult.Failed(Id, "저장된 원래 값을 해석하지 못했습니다."));
        }

        var setAc = ProcessRunner.RunOem("powercfg.exe",
            $"/setacvalueindex {scheme} {_subgroup} {_setting} {ac}");

        ProcessOutput? setDc = null;
        if (dc is { } dcValue)
        {
            setDc = ProcessRunner.RunOem("powercfg.exe",
                $"/setdcvalueindex {scheme} {_subgroup} {_setting} {dcValue}");
        }

        // 복원할 때는 활성 계획을 바꾸지 않는다. 기록된 계획의 값만 되돌린다.
        if (!setAc.IsSuccess || setDc is { IsSuccess: false })
        {
            return Task.FromResult(TweakResult.Failed(Id,
                setAc.Output + (setDc?.Output ?? string.Empty)));
        }

        context.Journal.Remove(entry);
        context.Journal.Save();

        return Task.FromResult(TweakResult.Success(Id, "원래 전원 설정 값으로 되돌렸습니다."));
    }

    /// <summary>저장된 원래 값("계획 GUID;AC;DC" 또는 예전 "AC;DC")을 해석한다.</summary>
    internal static bool TryParseOriginalValue(
        string? raw,
        out string scheme,
        out uint ac,
        out uint? dc)
    {
        scheme = SchemeCurrent;
        ac = 0;
        dc = null;

        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var parts = raw.Split(';');
        var index = 0;

        if (parts.Length >= 3 &&
            (Guid.TryParse(parts[0], out _) ||
             string.Equals(parts[0], SchemeCurrent, StringComparison.OrdinalIgnoreCase)))
        {
            scheme = parts[0];
            index = 1;
        }

        if (!uint.TryParse(parts[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out ac))
        {
            return false;
        }

        if (parts.Length > index + 1 &&
            uint.TryParse(parts[index + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedDc))
        {
            dc = parsedDc;
        }

        return true;
    }

    private (uint? Ac, uint? Dc) ReadCurrent()    {
        var result = ProcessRunner.RunOem("powercfg.exe",
            $"/query {SchemeCurrent} {_subgroup} {_setting}", 8000);

        if (!result.IsSuccess)
        {
            Log.Warn($"{Id} 전원 설정 조회 실패: {result.Output}");
            return (null, null);
        }

        return (ParseIndex(result.Output, "AC"), ParseIndex(result.Output, "DC"));
    }

    private static uint? ParseIndex(string output, string kind)
    {
        // powercfg 출력은 OS 언어에 따라 번역되지만 AC/DC 토큰과 16진수 값은 유지된다.
        foreach (var line in output.Split('\n'))
        {
            if (!Regex.IsMatch(line, $@"\b{kind}\b"))
            {
                continue;
            }

            var hex = Regex.Match(line, @"0x([0-9a-fA-F]+)");
            if (hex.Success && uint.TryParse(hex.Groups[1].Value,
                NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value))
            {
                return value;
            }
        }

        return null;
    }
}
