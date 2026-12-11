using System.Collections.ObjectModel;
using System.Windows.Input;
using Optimizer.Core.Checks;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Journal;
using Optimizer.Core.RestorePoint;
using Optimizer.Core.Tweaks;
using Optimizer.Infrastructure;
using Optimizer.Views;

namespace Optimizer.ViewModels;

/// <summary>시스템 복원 지점 생성·조회·삭제.</summary>
public sealed class RestorePointViewModel : ObservableObject, IRunningWorkSource
{
    private readonly IRestorePointService _service;
    private readonly JournalStore _journal;
    private readonly TweakContext _context;
    private readonly IReadOnlyDictionary<string, ITweak> _tweaks;
    private readonly IReadOnlyDictionary<string, string> _checkTitles;

    private bool _isBusy;
    private bool _initialized;
    private string _statusMessage = "복원 지점 상태를 확인하는 중…";
    private string _description = "Optimizer 수동 복원 지점";
    private bool _needsElevation;
    private bool _isDisabled;
    private RestorePointInfo? _selected;

    public RestorePointViewModel() : this(new RestorePointServiceAdapter(), JournalStore.Shared)
    {
    }

    internal RestorePointViewModel(IRestorePointService service, JournalStore journal)
    {
        _service = service;
        _journal = journal;
        _context = new TweakContext(_journal);
        _tweaks = TweakCatalog.CreateAll().ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
        _checkTitles = SystemCheckCatalog.CreateAll()
            .ToDictionary(c => c.Id, c => c.Title, StringComparer.OrdinalIgnoreCase);

        RefreshCommand = new AsyncRelayCommand(() => RefreshAsync(true), () => !IsBusy);
        CreateCommand = new AsyncRelayCommand(CreateAsync, () => !IsBusy && !IsReadOnly);
        DeleteAllCommand = new AsyncRelayCommand(DeleteAllAsync, () => !IsBusy && !IsReadOnly);
        EnableCommand = new AsyncRelayCommand(EnableAsync, () => !IsBusy && !IsReadOnly);
        ElevateCommand = new RelayCommand(RestartElevated);
        RevertChangeCommand = new AsyncRelayCommand<JournalRowViewModel>(
            RevertChangeAsync,
            row => row.CanRevert && !IsBusy);

        RefreshChanges();
    }

    public ObservableCollection<RestorePointInfo> Points { get; } = new();

    public ObservableCollection<JournalRowViewModel> Changes { get; } = new();

    public bool HasChanges => Changes.Count > 0;

    public string ChangeCountText => Changes.Count == 0 ? "변경 없음" : $"{Changes.Count}개 항목";

    public string JournalNote => IsReadOnly
        ? "되돌리려면 관리자 권한으로 다시 실행하세요."
        : "이 앱으로 변경한 값만 표시됩니다. 검사 항목은 시스템 검사에서 관리합니다.";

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
    public ICommand RevertChangeCommand { get; }

    public async Task ActivateAsync()
    {
        RefreshChanges();

        if (_initialized)
        {
            await RefreshAsync(announce: false);
            return;
        }

        _initialized = true;
        await RefreshAsync(announce: false);
    }

    /// <summary>저널의 변경 기록을 항목(TweakId)별로 묶어 목록을 다시 만든다.</summary>
    private void RefreshChanges()
    {
        _journal.Reload();
        Changes.Clear();

        foreach (var group in _journal.Entries
                     .GroupBy(e => e.TweakId, StringComparer.OrdinalIgnoreCase)
                     .OrderByDescending(g => g.Max(e => e.AppliedAt)))
        {
            var entries = group.OrderByDescending(e => e.AppliedAt).ToList();
            var first = entries[0];
            var isCheck = string.Equals(first.Adapter, "check", StringComparison.OrdinalIgnoreCase);

            string title;
            if (isCheck)
            {
                title = _checkTitles.TryGetValue(group.Key, out var checkTitle) ? checkTitle : group.Key;
            }
            else
            {
                title = _tweaks.TryGetValue(group.Key, out var tweak) ? tweak.Title : group.Key;
            }

            var canRevert = !isCheck && _tweaks.ContainsKey(group.Key) && IsElevated;
            Changes.Add(new JournalRowViewModel(entries, title, canRevert));
        }

        OnPropertyChanged(nameof(HasChanges));
        OnPropertyChanged(nameof(ChangeCountText));
        CommandManager.InvalidateRequerySuggested();
    }

    private async Task RevertChangeAsync(JournalRowViewModel row)
    {
        if (!row.CanRevert || !_tweaks.TryGetValue(row.TweakId, out var tweak))
        {
            return;
        }

        var confirm = System.Windows.MessageBox.Show(
            $"'{row.Title}' 항목을 적용 전 값으로 되돌립니다.\n\n{row.ValueText}\n\n계속할까요?",
            "변경 되돌리기",
            System.Windows.MessageBoxButton.YesNo,
            System.Windows.MessageBoxImage.Question, System.Windows.MessageBoxResult.No);

        if (confirm != System.Windows.MessageBoxResult.Yes)
        {
            return;
        }

        IsBusy = true;

        try
        {
            StatusMessage = $"{row.Title}: 되돌리는 중…";
            var result = await Task.Run(() => tweak.RevertAsync(_context));
            StatusMessage = $"{row.Title}: {result.Message}";
            Log.Info($"변경 이력 되돌리기({row.TweakId}): {result.Message}");
        }
        catch (Exception ex)
        {
            Log.Error("변경 이력 되돌리기 실패", ex);
            StatusMessage = $"되돌리지 못했습니다: {ex.Message}";
        }
        finally
        {
            _journal.Reload();
            RefreshChanges();
            IsBusy = false;
        }
    }

    private async Task RefreshAsync(bool announce)
    {
        IsBusy = true;

        try
        {
            var result = await _service.ListAsync();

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

        var confirm = ConfirmSafe(
            "복원 지점 만들기",
            $"'{name}' 이름으로 시스템 복원 지점을 만듭니다.",
            "Windows는 24시간에 1회만 허용하므로, 이미 오늘 만든 적이 있으면 실패할 수 있습니다.",
            danger: false,
            yesText: "만들기");

        if (!confirm)
        {
            return;
        }

        IsBusy = true;

        try
        {
            StatusMessage = "복원 지점을 만드는 중… (수십 초 걸릴 수 있습니다)";
            var (success, message) = await _service.TryCreateAsync(name);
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
        var confirm = ConfirmSafe(
            "복원 지점 모두 삭제",
            "저장된 복원 지점을 모두 삭제합니다.",
            "삭제한 복원 지점으로는 되돌릴 수 없습니다. 시스템 보호를 잠시 껐다가 다시 켜는 방식이라 시간이 걸릴 수 있습니다.",
            danger: true,
            yesText: "모두 삭제");

        if (!confirm)
        {
            return;
        }

        IsBusy = true;

        try
        {
            StatusMessage = "복원 지점을 삭제하는 중…";
            var (success, message) = await _service.DeleteAllAsync();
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
            var (success, message) = await _service.EnableAsync();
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

    private static bool ConfirmSafe(
        string title,
        string message,
        string? detail = null,
        bool danger = true,
        string yesText = "예")
    {
        var dialog = new ConfirmDialog(title, message, detail, danger, yesText)
        {
            Owner = System.Windows.Application.Current?.MainWindow
        };

        return dialog.ShowDialog() == true;
    }

    private void RestartElevated() => ElevationService.RestartElevated();

    private void RaiseSummary()
    {
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(LatestText));
        OnPropertyChanged(nameof(HasPoints));
        OnPropertyChanged(nameof(ShowEmptyNote));
        CommandManager.InvalidateRequerySuggested();
    }
}
