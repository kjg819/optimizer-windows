using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Data;
using System.Windows.Input;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Journal;
using Optimizer.Core.RestorePoint;
using Optimizer.Core.Tweaks;
using Optimizer.Infrastructure;

namespace Optimizer.ViewModels;

public sealed class OptimizeViewModel : ObservableObject
{
    private sealed class TweakSortComparer : System.Collections.IComparer
    {
        public int Compare(object? x, object? y)
        {
            if (x is not TweakItemViewModel left || y is not TweakItemViewModel right)
            {
                return 0;
            }

            var category = left.CategoryOrder.CompareTo(right.CategoryOrder);
            return category != 0 ? category : left.SortIndex.CompareTo(right.SortIndex);
        }
    }

    private readonly JournalStore _journal = new(AppPaths.Journal);
    private readonly TweakContext _context;
    private readonly IReadOnlyList<ITweak> _tweaks;
    private bool _isBusy;
    private bool _initialized;
    private string _statusMessage = "항목 상태를 확인하는 중…";
    private bool _createRestorePoint;
    private string _filter = "All";
    private string _searchText = string.Empty;
    private bool _showRestartSummary;
    private string _restartSummary = string.Empty;
    private readonly HashSet<string> _appliedThisSession = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 표준 프리셋에서 제외하는 항목. 효과 근거가 약해 기본 적용에서 빼고,
    /// 사용자가 직접 켜거나 '전체 적용'으로만 포함되게 한다.
    /// </summary>
    private static readonly HashSet<string> StandardPresetExclusions = new(StringComparer.OrdinalIgnoreCase)
    {
        "reg.netthrottling",
        "net.nagle",
        "reg.win32priority"
    };

    public OptimizeViewModel()
    {
        _context = new TweakContext(_journal);
        _tweaks = TweakCatalog.CreateAll();
        _createRestorePoint = AppSettings.Load().CreateRestorePointBeforeApply;

        var index = 0;
        Items = new ObservableCollection<TweakItemViewModel>(
            _tweaks
                .Where(t => !TweakCatalog.HiddenIds.Contains(t.Id))
                .Select(t => new TweakItemViewModel(t) { SortIndex = index++ }));

        ItemsView = CollectionViewSource.GetDefaultView(Items);
        ItemsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(TweakItemViewModel.CategoryLabel)));
        ItemsView.Filter = o => o is TweakItemViewModel item && Matches(item);

        if (ItemsView is ListCollectionView listView)
        {
            listView.CustomSort = new TweakSortComparer();
        }

        RefreshCommand = new AsyncRelayCommand(() => RefreshStatesAsync(true));
        ApplyAllCommand = new AsyncRelayCommand(() => ApplyPresetAsync(_ => true, "전체 적용"));
        ApplyRecommendedCommand = new AsyncRelayCommand(
            () => ApplyPresetAsync(i => i.Risk == RiskLevel.Low, "권장 항목 적용"));
        ApplyStandardCommand = new AsyncRelayCommand(
            () => ApplyPresetAsync(i => i.Risk != RiskLevel.High && !StandardPresetExclusions.Contains(i.Tweak.Id),
                "표준 항목 적용"));
        RestoreAllCommand = new AsyncRelayCommand(RestoreAllAsync);
        ToggleCommand = new AsyncRelayCommand<TweakItemViewModel>(ToggleAsync, item => item.CanToggle && !IsBusy);
        ResetDefaultsCommand = new AsyncRelayCommand(ResetDefaultsAsync, () => !IsBusy);
        ElevateCommand = new RelayCommand(RestartElevated);
        FilterCommand = new RelayCommand<string>(SetFilter);
        ClearSearchCommand = new RelayCommand(() => SearchText = string.Empty);
        RestartCommand = new RelayCommand(RestartComputer);
        LogoffCommand = new RelayCommand(LogoffComputer);
        RestartExplorerCommand = new AsyncRelayCommand(RestartExplorerAsync);
        DismissRestartCommand = new RelayCommand(DismissRestartSummary);
    }

    /// <summary>미리보기 확인 대화상자. 뷰에서 주입한다.</summary>
    public Func<IReadOnlyList<TweakChange>, Task<bool>>? PreviewConfirmer { get; set; }

    public ObservableCollection<TweakItemViewModel> Items { get; }
    public ICollectionView ItemsView { get; }

    public bool IsElevated => AdminGuard.IsElevated;

    public bool IsReadOnly => !IsElevated;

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

    public bool CreateRestorePoint
    {
        get => _createRestorePoint;
        set
        {
            if (SetProperty(ref _createRestorePoint, value))
            {
                AppSettings.Update(s => s.CreateRestorePointBeforeApply = value);
            }
        }
    }

    public int AppliedCount => Items.Count(i => i.IsApplied);

    public int TotalCount => Items.Count;

    public int RecommendedCount => Items.Count(i => i.Risk == RiskLevel.Low);

    public int CautionCount => Items.Count(i => i.Risk == RiskLevel.Medium);

    public int DangerCount => Items.Count(i => i.Risk == RiskLevel.High);

    public string AppliedText => $"{AppliedCount} / {TotalCount} 적용";

    /// <summary>All / Low / Medium / High.</summary>
    public string Filter => _filter;

    public string AllFilterText => $"전체 {TotalCount}";

    public string RecommendedFilterText => $"권장 {RecommendedCount}";

    public string CautionFilterText => $"주의 {CautionCount}";

    public string DangerFilterText => $"위험 {DangerCount}";

    public string VisibleCountText
    {
        get
        {
            var visible = Items.Count(Matches);

            return HasSearch || _filter != "All"
                ? $"{visible}개 표시 · 전체 {TotalCount}개"
                : $"전체 {TotalCount}개 항목";
        }
    }

    /// <summary>항목 이름·설명·분류 검색어.</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (!SetProperty(ref _searchText, value))
            {
                return;
            }

            OnPropertyChanged(nameof(HasSearch));
            OnPropertyChanged(nameof(VisibleCountText));
            OnPropertyChanged(nameof(HasVisibleItems));
            ItemsView.Refresh();
        }
    }

    public bool HasSearch => !string.IsNullOrWhiteSpace(_searchText);

    public bool HasVisibleItems => Items.Any(Matches);

    public bool ShowRestartSummary => _showRestartSummary;

    public bool RestartAfterApply => _showRestartSummary && RebootNeededCount > 0;

    public bool LogoffAfterApply => _showRestartSummary && LogoffNeededCount > 0;

    public bool ExplorerAfterApply => _showRestartSummary && ExplorerNeededCount > 0;

    public string RestartSummary => _restartSummary;

    public int RebootNeededCount => Items.Count(i =>
        i.IsApplied && i.Restart == TweakRestart.Boot &&
        (_appliedThisSession.Contains(i.Tweak.Id) || AppliedAfterBoot(i.Tweak.Id)));

    public int LogoffNeededCount => Items.Count(i =>
        i.IsApplied && i.Restart == TweakRestart.Logoff && _appliedThisSession.Contains(i.Tweak.Id));

    public int ExplorerNeededCount => Items.Count(i =>
        i.IsApplied && i.Restart == TweakRestart.Explorer && _appliedThisSession.Contains(i.Tweak.Id));

    public int ShutdownNeededCount => Items.Count(i =>
        i.IsApplied && i.Restart == TweakRestart.Shutdown &&
        (_appliedThisSession.Contains(i.Tweak.Id) || AppliedAfterBoot(i.Tweak.Id)));

    public double AppliedPercent => TotalCount == 0 ? 0 : AppliedCount * 100.0 / TotalCount;

    public ICommand RefreshCommand { get; }
    public ICommand ApplyAllCommand { get; }
    public ICommand ApplyRecommendedCommand { get; }
    public ICommand ApplyStandardCommand { get; }
    public ICommand RestoreAllCommand { get; }
    public ICommand ToggleCommand { get; }
    public ICommand ResetDefaultsCommand { get; }
    public ICommand ElevateCommand { get; }

    /// <summary>안전 등급 필터 (All/Low/Medium/High).</summary>
    public ICommand FilterCommand { get; }

    public ICommand ClearSearchCommand { get; }

    public ICommand RestartCommand { get; }

    public ICommand LogoffCommand { get; }

    public ICommand RestartExplorerCommand { get; }

    public ICommand DismissRestartCommand { get; }

    private bool Matches(TweakItemViewModel item)
    {
        if (_filter != "All" && item.RiskKey != _filter)
        {
            return false;
        }

        if (!HasSearch)
        {
            return true;
        }

        var query = _searchText.Trim();

        return item.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase)
               || item.Description.Contains(query, StringComparison.CurrentCultureIgnoreCase)
               || item.CategoryLabel.Contains(query, StringComparison.CurrentCultureIgnoreCase);
    }

    private void SetFilter(string key)
    {
        if (_filter == key)
        {
            return;
        }

        var known = key is "All" or "Low" or "Medium" or "High";
        _filter = known ? key : "All";

        OnPropertyChanged(nameof(Filter));
        OnPropertyChanged(nameof(VisibleCountText));
        OnPropertyChanged(nameof(HasVisibleItems));
        ItemsView.Refresh();
    }

    public async Task ActivateAsync()
    {
        if (IsBusy)
        {
            return;
        }

        if (!_initialized)
        {
            _initialized = true;
            await RefreshStatesAsync(announce: false);
            return;
        }

        await RefreshStatesAsync(announce: false);
    }

    private static DateTime BootTime =>
        DateTime.Now - TimeSpan.FromMilliseconds(Environment.TickCount64);

    private bool AppliedAfterBoot(string tweakId)
    {
        var latest = _journal.Entries
            .Where(entry => string.Equals(entry.TweakId, tweakId, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(entry => entry.AppliedAt)
            .FirstOrDefault();

        return latest is not null && latest.AppliedAt > BootTime;
    }

    private void UpdateRestartSummary()
    {
        var reboot = RebootNeededCount;
        var logoff = LogoffNeededCount;
        var explorer = ExplorerNeededCount;
        var shutdown = ShutdownNeededCount;

        var parts = new List<string>();
        if (reboot > 0) parts.Add($"재부팅 필요 {reboot}개");
        if (logoff > 0) parts.Add($"로그오프 필요 {logoff}개");
        if (explorer > 0) parts.Add($"탐색기 재시작 필요 {explorer}개");
        if (shutdown > 0) parts.Add($"다음 종료 후 적용 {shutdown}개");

        _showRestartSummary = parts.Count > 0;
        _restartSummary = string.Join(" · ", parts);

        OnPropertyChanged(nameof(ShowRestartSummary));
        OnPropertyChanged(nameof(RestartAfterApply));
        OnPropertyChanged(nameof(LogoffAfterApply));
        OnPropertyChanged(nameof(ExplorerAfterApply));
        OnPropertyChanged(nameof(RestartSummary));
        OnPropertyChanged(nameof(RebootNeededCount));
        OnPropertyChanged(nameof(LogoffNeededCount));
        OnPropertyChanged(nameof(ExplorerNeededCount));
        OnPropertyChanged(nameof(ShutdownNeededCount));
    }

    private void DismissRestartSummary()
    {
        _showRestartSummary = false;
        OnPropertyChanged(nameof(ShowRestartSummary));
        OnPropertyChanged(nameof(RestartAfterApply));
        OnPropertyChanged(nameof(LogoffAfterApply));
        OnPropertyChanged(nameof(ExplorerAfterApply));
    }

    private void RestartComputer()
    {
        var confirm = System.Windows.MessageBox.Show(
            "재부팅하면 실행 중인 프로그램이 닫힙니다.\n저장하지 않은 작업이 없는지 확인하세요.\n\n지금 재부팅할까요?",
            "재부팅",
            System.Windows.MessageBoxButton.YesNo,
            System.Windows.MessageBoxImage.Warning, System.Windows.MessageBoxResult.No) == System.Windows.MessageBoxResult.Yes;

        if (!confirm)
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(
                "shutdown.exe",
                "/r /t 10 /c \"Optimizer: 설정 적용을 위해 재부팅합니다.\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            });

            StatusMessage = "10초 후 재부팅합니다. 취소하려면 'shutdown /a'를 실행하세요.";
        }
        catch (Exception ex)
        {
            Log.Error("재부팅 예약 실패", ex);
            StatusMessage = $"재부팅을 예약하지 못했습니다: {ex.Message}";
        }
    }

    private void LogoffComputer()
    {
        var confirm = System.Windows.MessageBox.Show(
            "로그오프하면 실행 중인 프로그램이 닫힙니다.\n\n지금 로그오프할까요?",
            "로그오프",
            System.Windows.MessageBoxButton.YesNo,
            System.Windows.MessageBoxImage.Warning, System.Windows.MessageBoxResult.No) == System.Windows.MessageBoxResult.Yes;

        if (!confirm)
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo("shutdown.exe", "/l")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            });

            StatusMessage = "곧 로그오프합니다.";
        }
        catch (Exception ex)
        {
            Log.Error("로그오프 실패", ex);
            StatusMessage = $"로그오프하지 못했습니다: {ex.Message}";
        }
    }

    private async Task RestartExplorerAsync()
    {
        var confirm = System.Windows.MessageBox.Show(
            "탐색기를 재시작하면 열린 폴더 창이 닫히고 작업 표시줄이 잠시 사라집니다.\n\n지금 재시작할까요?",
            "탐색기 재시작",
            System.Windows.MessageBoxButton.YesNo,
            System.Windows.MessageBoxImage.Question, System.Windows.MessageBoxResult.No) == System.Windows.MessageBoxResult.Yes;

        if (!confirm)
        {
            return;
        }

        try
        {
            foreach (var process in Process.GetProcessesByName("explorer"))
            {
                try
                {
                    process.Kill();
                }
                catch
                {
                    // 종료할 수 없는 프로세스는 건너뛴다.
                }
            }

            // UI 스레드를 멈추지 않고 탐색기 종료를 기다린다.
            await Task.Delay(400);

            Process.Start(new ProcessStartInfo("explorer.exe")
            {
                UseShellExecute = true
            });

            foreach (var item in Items.Where(i => i.Restart == TweakRestart.Explorer))
            {
                _appliedThisSession.Remove(item.Tweak.Id);
            }

            UpdateRestartSummary();
            StatusMessage = "탐색기를 재시작했습니다. 적용된 UI 설정이 반영됩니다.";
        }
        catch (Exception ex)
        {
            Log.Error("탐색기 재시작 실패", ex);
            StatusMessage = $"탐색기를 재시작하지 못했습니다: {ex.Message}";
        }
    }

    private async Task RefreshStatesAsync(bool announce)
    {
        IsBusy = true;
        try
        {
            StatusMessage = "항목 상태를 확인하는 중…";

            var started = DateTime.UtcNow;
            await TweakStateLoader.LoadAsync(Items, onItemUpdated: RaiseCounts);

            RaiseCounts();
            StatusMessage = announce
                ? $"상태를 새로 고쳤습니다. {AppliedText}."
                : $"{AppliedText} · 항목을 선택해 적용하거나 전체 적용을 실행하세요.";

            var elapsed = (int)(DateTime.UtcNow - started).TotalMilliseconds;
            Log.Info($"최적화 상태 확인 완료: {Items.Count}개, {elapsed}ms");
        }
        catch (Exception ex)
        {
            Log.Error("상태 확인 실패", ex);
            StatusMessage = $"상태 확인 중 오류: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ToggleAsync(TweakItemViewModel item)
    {
        if (!EnsureElevated())
        {
            return;
        }

        if (item.IsApplied && !HasJournal(item.Tweak.Id))
        {
            item.Report("복원 기록이 없습니다.");
            StatusMessage = $"{item.Title}: 이 항목은 이 앱으로 적용한 기록이 없어 되돌릴 값이 없습니다.";
            return;
        }

        IsBusy = true;
        item.SetBusy(true);

        try
        {
            var result = item.IsApplied
                ? await Task.Run(() => item.Tweak.RevertAsync(_context))
                : await Task.Run(() => item.Tweak.ApplyAsync(_context));

            item.Report(result.Message);
            StatusMessage = $"{item.Title}: {result.Message}";

            if (!result.IsSuccess)
            {
                MessageBoxSafe($"{item.Title}\n\n{result.Message}", "적용 실패");
            }

            var state = await Task.Run(() => item.Tweak.CheckAsync());
            item.SetState(state);

            if (item.IsApplied)
            {
                _appliedThisSession.Add(item.Tweak.Id);
            }
            else
            {
                _appliedThisSession.Remove(item.Tweak.Id);
            }

            RaiseCounts();
        }
        catch (Exception ex)
        {
            Log.Error($"{item.Title} 처리 실패", ex);
            StatusMessage = $"{item.Title}: {ex.Message}";
        }
        finally
        {
            item.SetBusy(false);
            UpdateRestartSummary();
            IsBusy = false;
        }
    }

    private async Task ApplyPresetAsync(Func<TweakItemViewModel, bool> predicate, string label)
    {
        if (!EnsureElevated())
        {
            return;
        }

        var targets = Items.Where(i => !i.IsApplied && i.IsAvailable && predicate(i)).ToList();
        if (targets.Count == 0)
        {
            StatusMessage = $"{label}: 적용할 항목이 없습니다.";
            return;
        }

        IsBusy = true;
        try
        {
            var changes = new List<TweakChange>();
            foreach (var item in targets)
            {
                changes.AddRange(await Task.Run(() => item.Tweak.PreviewAsync()));
            }

            if (PreviewConfirmer is not null && changes.Count > 0)
            {
                var confirmed = await PreviewConfirmer(changes);
                if (!confirmed)
                {
                    StatusMessage = $"{label}을 취소했습니다.";
                    return;
                }
            }

            var failed = new List<string>();
            var index = 0;
            var restorePointFailed = false;

            if (CreateRestorePoint)
            {
                StatusMessage = "시스템 복원 지점을 만드는 중… (최대 2분)";
                var (success, message) = await RestorePointService.TryCreateAsync();
                StatusMessage = message;
                if (!success)
                {
                    restorePointFailed = true;
                    Log.Warn(message);
                }
            }

            foreach (var item in targets)
            {
                index++;
                item.SetBusy(true);
                StatusMessage = $"({index}/{targets.Count}) {item.Title} 적용 중…";

                var result = await Task.Run(() => item.Tweak.ApplyAsync(_context));
                item.Report(result.Message);

                if (!result.IsSuccess)
                {
                    failed.Add($"{item.Title}: {result.Message}");
                }

                var state = await Task.Run(() => item.Tweak.CheckAsync());
                item.SetState(state);
                item.SetBusy(false);

                if (item.IsApplied)
                {
                    _appliedThisSession.Add(item.Tweak.Id);
                }

                RaiseCounts();
            }

            var note = restorePointFailed ? " 복원 지점 생성에 실패했습니다." : string.Empty;

            StatusMessage = failed.Count == 0
                ? $"{label} 완료. {AppliedText}.{note}"
                : $"{label} 일부 실패({failed.Count}개). {AppliedText}.{note} 자세한 내용은 로그를 확인하세요.";

            foreach (var failure in failed)
            {
                Log.Warn($"적용 실패 → {failure}");
            }
        }
        catch (Exception ex)
        {
            Log.Error($"{label} 실패", ex);
            StatusMessage = $"{label} 중 오류: {ex.Message}";
        }
        finally
        {
            UpdateRestartSummary();
            IsBusy = false;
        }
    }

    private async Task RestoreAllAsync()
    {
        if (!EnsureElevated())
        {
            return;
        }

        var applied = Items.Where(i => i.IsApplied).ToList();
        var targets = applied.Where(i => HasJournal(i.Tweak.Id)).ToList();
        var untracked = applied.Count - targets.Count;

        // 숨긴 중복 항목도 저널 기록이 있으면 함께 복원한다.
        var hiddenTargets = _tweaks
            .Where(t => TweakCatalog.HiddenIds.Contains(t.Id) && HasJournal(t.Id))
            .ToList();

        if (targets.Count == 0 && hiddenTargets.Count == 0)
        {
            StatusMessage = untracked > 0
                ? "복원할 기록이 없습니다. 이 앱으로 적용한 항목이 없습니다."
                : "복원할 항목이 없습니다.";
            return;
        }

        var restoreTotal = targets.Count + hiddenTargets.Count;
        var confirmRestore = MessageBoxAsk(
            $"{restoreTotal}개 항목을 원래 값으로 복원합니다.\n" +
            "복원 기록이 없는 항목은 그대로 둡니다.\n\n계속할까요?",
            "전체 복원");

        if (!confirmRestore)
        {
            StatusMessage = "전체 복원을 취소했습니다.";
            return;
        }

        IsBusy = true;
        try
        {
            var failed = new List<string>();
            var index = 0;

            foreach (var item in targets)
            {
                index++;
                item.SetBusy(true);
                StatusMessage = $"({index}/{targets.Count}) {item.Title} 복원 중…";

                var result = await Task.Run(() => item.Tweak.RevertAsync(_context));
                item.Report(result.Message);

                if (!result.IsSuccess)
                {
                    failed.Add($"{item.Title}: {result.Message}");
                }

                var state = await Task.Run(() => item.Tweak.CheckAsync());
                item.SetState(state);
                item.SetBusy(false);

                if (!item.IsApplied)
                {
                    _appliedThisSession.Remove(item.Tweak.Id);
                }

                RaiseCounts();
            }

            foreach (var tweak in hiddenTargets)
            {
                var result = await Task.Run(() => tweak.RevertAsync(_context));
                if (!result.IsSuccess)
                {
                    failed.Add($"{tweak.Title}: {result.Message}");
                }
            }

            StatusMessage = failed.Count == 0
                ? untracked > 0
                    ? $"전체 복원 완료. {AppliedText}. 복원 기록이 없는 {untracked}개 항목은 그대로 두었습니다."
                    : $"전체 복원 완료. {AppliedText}."
                : $"일부 항목 복원 실패({failed.Count}개). 로그를 확인하세요.";

            foreach (var failure in failed)
            {
                Log.Warn($"복원 실패 → {failure}");
            }
        }
        catch (Exception ex)
        {
            Log.Error("전체 복원 실패", ex);
            StatusMessage = $"전체 복원 중 오류: {ex.Message}";
        }
        finally
        {
            UpdateRestartSummary();
            IsBusy = false;
        }
    }

    private async Task ResetDefaultsAsync()
    {
        if (!EnsureElevated())
        {
            return;
        }

        var targets = Items.Where(i => i.IsAvailable).ToList();
        var confirm = MessageBoxAsk(
            "모든 항목을 Windows 기본값으로 되돌립니다.\n" +
            "이 앱으로 적용한 기록이 있으면 기록된 원래 값으로 복원됩니다.\n\n계속할까요?",
            "Windows 기본값으로 초기화");

        if (!confirm)
        {
            return;
        }

        IsBusy = true;
        var failed = 0;

        try
        {
            var index = 0;
            foreach (var item in targets)
            {
                index++;
                item.SetBusy(true);
                StatusMessage = $"({index}/{targets.Count}) {item.Title} 초기화 중…";

                var result = await Task.Run(() => item.Tweak.RevertAsync(_context));
                item.Report(result.Message);

                if (!result.IsSuccess)
                {
                    failed++;
                }

                item.SetState(await Task.Run(() => item.Tweak.CheckAsync()));
                item.SetBusy(false);

                if (!item.IsApplied)
                {
                    _appliedThisSession.Remove(item.Tweak.Id);
                }

                RaiseCounts();
            }

            StatusMessage = failed == 0
                ? $"Windows 기본값으로 초기화했습니다. {AppliedText}."
                : $"일부 항목을 초기화하지 못했습니다({failed}개). 로그를 확인하세요.";
        }
        catch (Exception ex)
        {
            Log.Error("기본값 초기화 실패", ex);
            StatusMessage = $"초기화 중 오류: {ex.Message}";
        }
        finally
        {
            UpdateRestartSummary();
            IsBusy = false;
        }
    }

    private void RestartElevated()
    {
        if (Elevation.TryRestartElevated())
        {
            System.Windows.Application.Current.Shutdown();
            return;
        }

        StatusMessage = "관리자 권한 요청이 취소되었습니다.";
    }

    private bool HasJournal(string tweakId) => _journal.FindAll(tweakId).Any();

    private bool EnsureElevated()
    {
        if (IsElevated)
        {
            return true;
        }

        StatusMessage = "시스템 설정을 바꾸려면 관리자 권한이 필요합니다. 위의 '관리자 권한으로 재시작'을 눌러주세요.";
        return false;
    }

    private void RaiseCounts()
    {
        OnPropertyChanged(nameof(AppliedCount));
        OnPropertyChanged(nameof(AppliedText));
        OnPropertyChanged(nameof(AppliedPercent));
    }

    private static void MessageBoxSafe(string message, string title) =>
        System.Windows.MessageBox.Show(message, title,
            System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);

    private static bool MessageBoxAsk(string message, string title) =>
        System.Windows.MessageBox.Show(message, title,
            System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question,
            System.Windows.MessageBoxResult.No) ==
        System.Windows.MessageBoxResult.Yes;
}
