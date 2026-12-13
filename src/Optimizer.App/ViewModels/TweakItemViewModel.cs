using Optimizer.Core.Tweaks;
using Optimizer.Infrastructure;

namespace Optimizer.ViewModels;

public sealed class TweakItemViewModel : ObservableObject
{
    private TweakState _state = TweakState.Unknown;
    private bool _isBusy;
    private string? _lastMessage;

    public TweakItemViewModel(ITweak tweak)
    {
        Tweak = tweak;
    }

    public ITweak Tweak { get; }

    public string Title => Tweak.Title;

    public string Description => Tweak.Description;

    public string CategoryLabel => TweakLabels.Category(Tweak.Category);

    public int CategoryOrder => (int)Tweak.Category;

    /// <summary>카테고리 내 원래 순서 유지용.</summary>
    public int SortIndex { get; init; }

    public RiskLevel Risk => Tweak.Risk;

    /// <summary>권장 / 주의 / 위험.</summary>
    public string SafetyLabel => TweakLabels.Safety(Tweak.Risk);

    public string SafetyHint => TweakLabels.SafetyHint(Tweak.Risk);

    public string RiskKey => Tweak.Risk switch
    {
        RiskLevel.Low => "Low",
        RiskLevel.Medium => "Medium",
        _ => "High"
    };

    public bool IsRecommended => Tweak.Risk == RiskLevel.Low;

    public bool IsCaution => Tweak.Risk == RiskLevel.Medium;

    public bool IsDanger => Tweak.Risk == RiskLevel.High;

    public string? EffectNote => Tweak.EffectNote;

    public bool HasEffectNote => !string.IsNullOrWhiteSpace(Tweak.EffectNote);

    public TweakRestart Restart => Tweak.Restart;

    public string RestartLabel => TweakLabels.Restart(Tweak.Restart);

    public bool NeedsRestart => Tweak.Restart != TweakRestart.None;

    public bool RequiresAdmin => Tweak.RequiresAdmin;

    public TweakState State => _state;

    public bool IsBusy => _isBusy;

    public bool IsApplied => _state == TweakState.Applied;

    public bool IsAvailable => _state != TweakState.Unavailable;

    public string StateText => _isBusy ? "처리 중…" : TweakLabels.State(_state);

    public string StateKey => _isBusy
        ? "Busy"
        : _state switch
        {
            TweakState.Applied => "Applied",
            TweakState.NotApplied => "NotApplied",
            TweakState.Unknown => "Unknown",
            _ => "Unavailable"
        };

    public string ActionText => IsApplied ? "복원" : "적용";

    public string RestoreHint => Tweak.CanRevertWithoutJournal
        ? "복원 기록이 있으면 원래 값으로, 없으면 Windows 기본값으로 되돌립니다."
        : "복원 기록이 없으면 원래 값을 알 수 없어 되돌릴 수 없습니다. Windows 설정에서 직접 변경하세요.";

    public bool CanToggle => !_isBusy && IsAvailable;

    public string? LastMessage
    {
        get => _lastMessage;
        private set => SetProperty(ref _lastMessage, value);
    }

    public void SetState(TweakState state)
    {
        if (!SetProperty(ref _state, state, nameof(State)))
        {
            return;
        }

        OnPropertyChanged(nameof(IsApplied));
        OnPropertyChanged(nameof(IsAvailable));
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(StateKey));
        OnPropertyChanged(nameof(ActionText));
    }

    public void SetBusy(bool busy)
    {
        if (!SetProperty(ref _isBusy, busy, nameof(IsBusy)))
        {
            return;
        }

        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(StateKey));
        OnPropertyChanged(nameof(CanToggle));
    }

    public void Report(string? message) => LastMessage = message;
}
