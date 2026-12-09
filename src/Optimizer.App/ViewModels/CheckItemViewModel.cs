using Optimizer.Core.Checks;
using Optimizer.Core.Infrastructure;
using Optimizer.Infrastructure;

namespace Optimizer.ViewModels;

public sealed class CheckItemViewModel : ObservableObject
{
    private CheckStatus? _status;
    private string _evidence = string.Empty;
    private string? _advice;
    private bool _isBusy;
    private bool _isFixing;
    private string? _fixNotice;
    private bool _fixFailed;
    private bool _hasRevert;
    private bool _fixSupported = true;

    public CheckItemViewModel(SystemCheck check)
    {
        Check = check;
    }

    public SystemCheck Check { get; }

    public string Title => Check.Title;

    public string Description => Check.Description;

    public CheckStatus? Status => _status;

    public bool IsBusy => _isBusy;

    public bool IsChecked => _status is not null;

    public string StatusKey => _isBusy
        ? "Running"
        : _status is null
            ? "Pending"
            : CheckLabels.StatusKey(_status.Value);

    public string StatusText => _isBusy
        ? "검사 중…"
        : _status is null
            ? "대기"
            : CheckLabels.Status(_status.Value);

    public string Evidence => _evidence;

    public bool HasEvidence => !string.IsNullOrWhiteSpace(_evidence);

    public string? Advice => _advice;

    public bool HasAdvice => !string.IsNullOrWhiteSpace(_advice);

    // ===== 수정 동작 =====

    public bool HasFix => Check.HasFix;

    public string FixLabel => Check.Fix?.Label ?? string.Empty;

    public string FixDescription => Check.Fix?.Description ?? string.Empty;

    public bool FixRequiresAdmin => Check.Fix?.RequiresAdmin ?? false;

    /// <summary>문제·권장 상태일 때만 고치기 버튼을 보여준다. 이 PC에 해당되지 않는 항목은 숨긴다.</summary>
    public bool IsFixAvailable => HasFix && _fixSupported && _status is CheckStatus.Warn or CheckStatus.Fail;

    public bool IsFixing => _isFixing;

    public bool CanFix => IsFixAvailable
        && !_isBusy
        && !_isFixing
        && (AdminGuard.IsElevated || !FixRequiresAdmin);

    public string FixToolTip
    {
        get
        {
            if (!HasFix)
            {
                return string.Empty;
            }

            var parts = new List<string> { FixDescription };

            if (!_fixSupported)
            {
                parts.Add("이 PC에서는 해당되지 않아 버튼을 숨겼습니다.");
            }

            if (FixRequiresAdmin && !AdminGuard.IsElevated)
            {
                parts.Add("관리자 권한이 필요합니다.");
            }

            if (!IsFixAvailable)
            {
                parts.Add("문제·권장 상태일 때 사용할 수 있습니다.");
            }

            return string.Join(" ", parts);
        }
    }

    /// <summary>이 PC에 해당되는 동작인지. 예: TRIM은 HDD에서 의미가 없다.</summary>
    public void SetFixSupported(bool supported)
    {
        if (_fixSupported == supported)
        {
            return;
        }

        _fixSupported = supported;
        RaiseFixState();
    }

    public string? FixNotice => _fixNotice;

    public bool HasFixNotice => !string.IsNullOrWhiteSpace(_fixNotice);

    public bool FixFailed => _fixFailed;

    /// <summary>저널에 되돌릴 기록이 있는 항목.</summary>
    public bool HasRevert => HasFix && (Check.Fix?.Reversible ?? false) && _hasRevert;

    public bool CanRevert => HasRevert && !_isBusy && !_isFixing;

    public void SetBusy(bool busy)
    {
        if (!SetProperty(ref _isBusy, busy, nameof(IsBusy)))
        {
            return;
        }

        OnPropertyChanged(nameof(StatusKey));
        OnPropertyChanged(nameof(StatusText));
        RaiseFixState();
    }

    public void SetFixing(bool fixing)
    {
        if (SetProperty(ref _isFixing, fixing, nameof(IsFixing)))
        {
            RaiseFixState();
        }
    }

    public void SetFixNotice(string? message, bool failed)
    {
        _fixNotice = message;
        _fixFailed = failed;

        OnPropertyChanged(nameof(FixNotice));
        OnPropertyChanged(nameof(HasFixNotice));
        OnPropertyChanged(nameof(FixFailed));
    }

    public void SetHasRevert(bool value)
    {
        if (SetProperty(ref _hasRevert, value, nameof(HasRevert)))
        {
            OnPropertyChanged(nameof(CanRevert));
        }
    }

    public void Apply(CheckResult result)
    {
        _status = result.Status;
        _evidence = result.Evidence;
        _advice = result.Advice;

        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(IsChecked));
        OnPropertyChanged(nameof(StatusKey));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(Evidence));
        OnPropertyChanged(nameof(HasEvidence));
        OnPropertyChanged(nameof(Advice));
        OnPropertyChanged(nameof(HasAdvice));
        RaiseFixState();
    }

    public void ReportFailure(string message)
    {
        Apply(CheckResult.Unavailable(message));
    }

    /// <summary>이전 검사 결과를 지우고 대기 상태로 되돌린다.</summary>
    public void Reset()
    {
        _status = null;
        _evidence = string.Empty;
        _advice = null;
        _fixNotice = null;
        _fixFailed = false;

        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(IsChecked));
        OnPropertyChanged(nameof(StatusKey));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(Evidence));
        OnPropertyChanged(nameof(HasEvidence));
        OnPropertyChanged(nameof(Advice));
        OnPropertyChanged(nameof(HasAdvice));
        OnPropertyChanged(nameof(FixNotice));
        OnPropertyChanged(nameof(HasFixNotice));
        OnPropertyChanged(nameof(FixFailed));
        RaiseFixState();
    }

    private void RaiseFixState()
    {
        OnPropertyChanged(nameof(IsFixAvailable));
        OnPropertyChanged(nameof(CanFix));
        OnPropertyChanged(nameof(CanRevert));
        OnPropertyChanged(nameof(FixToolTip));
    }
}
