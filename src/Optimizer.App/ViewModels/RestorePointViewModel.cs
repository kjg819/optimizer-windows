using System.Collections.ObjectModel;
using System.Windows.Input;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.RestorePoint;
using Optimizer.Infrastructure;

namespace Optimizer.ViewModels;

/// <summary>시스템 복원 지점 생성·조회·삭제.</summary>
public sealed class RestorePointViewModel : ObservableObject
{
    private bool _isBusy;
    private bool _initialized;
    private string _statusMessage = "복원 지점 상태를 확인하는 중…";
    private string _description = "Optimizer 수동 복원 지점";
    private bool _needsElevation;
    private bool _isDisabled;
    private RestorePointInfo? _selected;

    public RestorePointViewModel()
    {
        RefreshCommand = new AsyncRelayCommand(() => RefreshAsync(true), () => !IsBusy);
        CreateCommand = new AsyncRelayCommand(CreateAsync, () => !IsBusy && !IsReadOnly);
        DeleteAllCommand = new AsyncRelayCommand(DeleteAllAsync, () => !IsBusy && !IsReadOnly);
        EnableCommand = new AsyncRelayCommand(EnableAsync, () => !IsBusy && !IsReadOnly);
        ElevateCommand = new RelayCommand(RestartElevated);
    }

    public ObservableCollection<RestorePointInfo> Points { get; } = new();

    public bool IsElevated => AdminGuard.IsElevated;

    public bool IsReadOnly => !IsElevated;

    public bool NeedsElevation
    {
        get => _needsElevation;
        private set
        {
            if (SetProperty(ref _needsElevation, value))
            {
                OnPropertyChanged(nameof(ShowEmptyNote));
                OnPropertyChanged(nameof(ShowPointList));
            }
        }
    }

    public bool IsDisabled
    {
        get => _isDisabled;
        private set => SetProperty(ref _isDisabled, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!SetProperty(ref _isBusy, value))
            {
                return;
            }

            OnPropertyChanged(nameof(CanInteract));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool CanInteract => !IsBusy;

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public string Description
    {
        get => _description;
        set => SetProperty(ref _description, value);
    }

    public RestorePointInfo? Selected
    {
        get => _selected;
        set => SetProperty(ref _selected, value);
    }

    public string CountText => NeedsElevation
        ? "확인 불가"
        : Points.Count == 0 ? "복원 지점 없음" : $"복원 지점 {Points.Count}개";

    public string LatestText
    {
        get
        {
            if (NeedsElevation)
            {
                return "관리자 권한 필요";
            }

            var latest = Points.FirstOrDefault();
            return latest is null ? "기록 없음" : $"{latest.CreatedText} · {latest.Description}";
        }
    }

    public bool HasPoints => Points.Count > 0;

    /// <summary>목록이 비어 있고, 권한 문제로 읽지 못한 것도 아닐 때만 안내 문구를 보여준다.</summary>
    public bool ShowEmptyNote => !HasPoints && !NeedsElevation;

    /// <summary>권한이 없으면 목록 카드 자체를 숨긴다.</summary>
    public bool ShowPointList => !NeedsElevation;

    public string AutoNote =>
        "성능 최적화의 '적용 전 복원 지점 만들기' 옵션이 켜져 있으면 프리셋을 적용할 때 자동으로 생성합니다.";

    public ICommand RefreshCommand { get; }
    public ICommand CreateCommand { get; }
    public ICommand DeleteAllCommand { get; }
    public ICommand EnableCommand { get; }
    public ICommand ElevateCommand { get; }

    public async Task ActivateAsync()
    {
        if (_initialized)
        {
            await RefreshAsync(announce: false);
            return;
        }

        _initialized = true;
        await RefreshAsync(announce: false);
    }

    private async Task RefreshAsync(bool announce)
    {
        IsBusy = true;

        try
        {
            var result = await RestorePointService.ListAsync();

            Points.Clear();
            foreach (var point in result.Points)
            {
                Points.Add(point);
            }

            NeedsElevation = result.NeedsElevation;
            IsDisabled = result.IsDisabled;
            StatusMessage = result.Message;
            RaiseSummary();

            if (announce)
            {
                StatusMessage = result.Message;
            }
        }
        catch (Exception ex)
        {
            Log.Error("복원 지점 조회 실패", ex);
            StatusMessage = $"조회 중 오류: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task CreateAsync()
    {
        var name = string.IsNullOrWhiteSpace(Description) ? "Optimizer 복원 지점" : Description.Trim();

        var confirm = System.Windows.MessageBox.Show(
            $"'{name}' 이름으로 시스템 복원 지점을 만듭니다.\n" +
            "Windows는 24시간에 1회만 허용하므로, 이미 오늘 만든 적이 있으면 실패할 수 있습니다.\n\n계속할까요?",
            "복원 지점 만들기",
            System.Windows.MessageBoxButton.YesNo,
            System.Windows.MessageBoxImage.Question, System.Windows.MessageBoxResult.No);

        if (confirm != System.Windows.MessageBoxResult.Yes)
        {
            return;
        }

        IsBusy = true;

        try
        {
            StatusMessage = "복원 지점을 만드는 중… (수십 초 걸릴 수 있습니다)";
            var (success, message) = await RestorePointService.TryCreateAsync(name);
            StatusMessage = message;

            if (success)
            {
                await RefreshAsync(announce: false);
            }
        }
        catch (Exception ex)
        {
            Log.Error("복원 지점 생성 실패", ex);
            StatusMessage = $"생성 중 오류: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task DeleteAllAsync()
    {
        var confirm = System.Windows.MessageBox.Show(
            "저장된 복원 지점을 모두 삭제합니다.\n" +
            "삭제한 복원 지점으로는 되돌릴 수 없으며, 이후 Windows가 새로 만든 복원 지점만 남습니다.\n" +
            "(시스템 보호를 잠시 껐다가 다시 켜는 방식이라 시간이 걸릴 수 있습니다.)\n\n계속할까요?",
            "복원 지점 모두 삭제",
            System.Windows.MessageBoxButton.YesNo,
            System.Windows.MessageBoxImage.Warning, System.Windows.MessageBoxResult.No);

        if (confirm != System.Windows.MessageBoxResult.Yes)
        {
            return;
        }

        IsBusy = true;

        try
        {
            StatusMessage = "복원 지점을 삭제하는 중…";
            var (success, message) = await RestorePointService.DeleteAllAsync();
            StatusMessage = message;

            if (success)
            {
                await RefreshAsync(announce: false);
            }
        }
        catch (Exception ex)
        {
            Log.Error("복원 지점 삭제 실패", ex);
            StatusMessage = $"삭제 중 오류: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task EnableAsync()
    {
        IsBusy = true;

        try
        {
            var (success, message) = await RestorePointService.EnableAsync();
            StatusMessage = message;

            if (success)
            {
                await RefreshAsync(announce: false);
            }
        }
        catch (Exception ex)
        {
            Log.Error("시스템 보호 켜기 실패", ex);
            StatusMessage = $"시스템 보호를 켜지 못했습니다: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void RestartElevated()
    {
        if (Elevation.TryRestartElevated())
        {
            System.Windows.Application.Current.Shutdown();
        }
    }

    private void RaiseSummary()
    {
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(LatestText));
        OnPropertyChanged(nameof(HasPoints));
        OnPropertyChanged(nameof(ShowEmptyNote));
        CommandManager.InvalidateRequerySuggested();
    }
}
