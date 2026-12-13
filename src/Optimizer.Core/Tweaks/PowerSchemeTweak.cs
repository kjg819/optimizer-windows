using System.Text.RegularExpressions;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Journal;

namespace Optimizer.Core.Tweaks;

/// <summary>활성 전원 관리 옵션을 변경하는 항목.</summary>
public sealed partial class PowerSchemeTweak : ITweak
{
    private static readonly Guid BalancedScheme = new("381b4222-f694-41f0-9685-ff5bb260df2e");

    private readonly Guid _scheme;
    private readonly string _schemeName;

    public PowerSchemeTweak(
        string id,
        string title,
        string description,
        Guid scheme,
        string schemeName,
        RiskLevel risk = RiskLevel.Low,
        string? effectNote = null)
    {
        Id = id;
        Title = title;
        Description = description;
        _scheme = scheme;
        _schemeName = schemeName;
        Risk = risk;
        EffectNote = effectNote;
    }

    public string Id { get; }
    public string Title { get; }
    public string Description { get; }
    public TweakCategory Category => TweakCategory.Power;
    public RiskLevel Risk { get; }
    public string? EffectNote { get; }
    public bool RequiresAdmin => false;
    public bool RequiresReboot => false;

    public TweakRestart Restart => TweakRestart.None;

    /// <summary>기록이 없어도 Windows 기본 전원 관리 옵션(균형 조정)으로 되돌릴 수 있다.</summary>
    public bool CanRevertWithoutJournal => true;

    public Task<TweakState> CheckAsync(CancellationToken ct = default)
    {
        var active = GetActiveScheme();
        if (active is null)
        {
            return Task.FromResult(TweakState.Unknown);
        }

        return Task.FromResult(active == _scheme ? TweakState.Applied : TweakState.NotApplied);
    }

    public Task<IReadOnlyList<TweakChange>> PreviewAsync(CancellationToken ct = default)
    {
        var active = GetActiveScheme();
        IReadOnlyList<TweakChange> changes = active == _scheme
            ? Array.Empty<TweakChange>()
            : new[] { new TweakChange("활성 전원 관리 옵션", SchemeText(active), _schemeName) };

        return Task.FromResult(changes);
    }

    public Task<TweakResult> ApplyAsync(TweakContext context, CancellationToken ct = default)
    {
        var active = GetActiveScheme();
        if (active == _scheme)
        {
            return Task.FromResult(TweakResult.Skipped(Id, "이미 적용되어 있습니다."));
        }

        var entry = new JournalEntry
        {
            TweakId = Id,
            Adapter = "power",
            Target = "powercfg:/setactive",
            ExistedBefore = active is not null,
            ValueType = "GUID",
            OriginalValue = active?.ToString(),
            AppliedValue = _scheme.ToString()
        };

        if (!context.TryRecord(entry))
        {
            return Task.FromResult(TweakResult.Failed(Id,
                "복원 기록을 저장하지 못해 적용하지 않았습니다. 디스크 공간과 권한을 확인하세요."));
        }

        var result = ProcessRunner.RunOem("powercfg.exe", $"/setactive {_scheme}");

        return Task.FromResult(result.IsSuccess
            ? TweakResult.Success(Id, $"전원 관리 옵션을 '{_schemeName}'(으)로 변경했습니다.")
            : TweakResult.Failed(Id, result.Output));
    }

    public Task<TweakResult> RevertAsync(TweakContext context, CancellationToken ct = default)
    {
        var entry = context.Journal.Find(Id, "powercfg:/setactive");
        var target = entry?.OriginalValue;

        if (!Guid.TryParse(target, out var scheme))
        {
            scheme = BalancedScheme;
        }

        var result = ProcessRunner.RunOem("powercfg.exe", $"/setactive {scheme}");
        if (!result.IsSuccess)
        {
            return Task.FromResult(TweakResult.Failed(Id, result.Output));
        }

        if (entry is not null)
        {
            context.Journal.Remove(entry);
            context.Journal.Save();
        }

        return Task.FromResult(TweakResult.Success(Id, $"전원 관리 옵션을 '{SchemeText(scheme)}'(으)로 복원했습니다."));
    }

    internal static Guid? GetActiveScheme()
    {
        var result = ProcessRunner.RunOem("powercfg.exe", "/getactivescheme", 8000);
        if (!result.IsSuccess)
        {
            return null;
        }

        var match = GuidPattern().Match(result.Output);
        return match.Success && Guid.TryParse(match.Value, out var guid) ? guid : null;
    }

    private static string SchemeText(Guid? guid)
    {
        if (guid is null)
        {
            return "(알 수 없음)";
        }

        var value = guid.Value;

        if (value == BalancedScheme)
        {
            return "균형 조정";
        }

        if (value == new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"))
        {
            return "고성능";
        }

        return $"사용자 지정 ({value.ToString()[..8]}…)";
    }

    [GeneratedRegex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex GuidPattern();
}
