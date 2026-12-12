using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Data;
using System.Windows.Input;
using Optimizer.Core.Cleanup;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Tweaks;
using Optimizer.Infrastructure;
using Optimizer.Views;

namespace Optimizer.ViewModels;

public sealed class CleanupViewModel : ObservableObject, IRunningWorkSource
{
    private readonly CleanupEngine _engine = new();
    private readonly LoadedCleanupDefinitions _definitions = CleanupDefinitions.Current;
    private readonly HashSet<string> _failedTargetIds = new(StringComparer.OrdinalIgnoreCase);
    private bool _isBusy;
    private string _statusMessage = "‘정크 파일 스캔’을 눌러 정리 가능한 용량을 확인하세요.";
    private string _lastResult = string.Empty;
    private double _driveUsedPercent;
    private string _driveFreeText = "-";
    private string _driveTotalText = "-";
    private string _driveName = "C:";
    private double _progressPercent;
    private string _progressText = string.Empty;
    private string _scanButtonText = "정크 파일 스캔";
    private string _skipDetail = string.Empty;
    private bool _showAvailableOnly = true;
    private bool _showSelectedOnly;
    private int _availabilityVersion;
    private CancellationTokenSource? _scanCts;
    private CancellationTokenSource? _cleanCts;
    private bool _isScanning;
    private bool _isCleaning;
    private string _categoryFilter = "All";
    private string? _selectedPreset;
    private bool _applyingPreset;
    private string _searchText = string.Empty;

    public CleanupViewModel()
    {
        var targets = CleanupCatalog.CreateAll();
        Items = new ObservableCollection<CleanupItemViewModel>(
            targets.Select(t => new CleanupItemViewModel(t)));

        foreach (var item in Items)
        {
            item.PropertyChanged += OnItemPropertyChanged;
        }

        _ = Task.WhenAll(Items.Select(item => item.LoadIconAsync()));

        ItemsView = CollectionViewSource.GetDefaultView(Items);
        ItemsView.Filter = o => o is CleanupItemViewModel item && Matches(item);

        ScanCommand = new AsyncRelayCommand(ScanAsync, () => !IsBusy);
        CancelScanCommand = new RelayCommand(CancelScan, () => IsCancellable);
        CleanCommand = new AsyncRelayCommand(CleanAsync, () => !IsBusy && CleanableCount > 0);
        RetryFailedCommand = new AsyncRelayCommand(RetryFailedAsync, () => !IsBusy && HasRetryTargets);
        SelectPresetCommand = new RelayCommand<string>(SelectPreset, _ => !IsBusy);
        CategoryCommand = new RelayCommand<string>(SetCategory, _ => !IsBusy);
        ToggleAvailableCommand = new AsyncRelayCommand(ToggleAvailableOnlyAsync, () => !IsBusy);
        ToggleSelectedCommand = new RelayCommand(ToggleSelectedOnly, () => !IsBusy);
        OpenLogFolderCommand = new RelayCommand(OpenLogFolder);
        OpenDefinitionsCommand = new RelayCommand(OpenDefinitions);
        ResetDefinitionsCommand = new RelayCommand(ResetDefinitions, () => !IsBusy && HasUserDefinitions);
        ClearSearchCommand = new RelayCommand(() => SearchText = string.Empty);

        UpdateAdminAvailability();
        RefreshDriveInfo();
        ThemeManager.ThemeChanged += OnThemeChanged;
        _ = RefreshAvailabilityAsync();
    }

    public ObservableCollection<CleanupItemViewModel> Items { get; }

    public ICollectionView ItemsView { get; }

    public string DefinitionsVersionText =>
        CleanupDefinitions.Describe(_definitions.Version, _definitions.Source, HasUserDefinitions);

    /// <summary>사용자 정의 파일이 있어 '기본 정의로 되돌리기'를 제공할 수 있는지.</summary>
    public bool HasUserDefinitions => File.Exists(AppPaths.CleanupDefinitions);

    public bool HasDefinitionsWarning => _definitions.Warning is not null;

    public string DefinitionsWarning => _definitions.Warning ?? string.Empty;

    /// <summary>이 PC에 실제 경로가 있는 항목만 표시.</summary>
    public bool ShowAvailableOnly => _showAvailableOnly;

    /// <summary>선택한 항목만 표시.</summary>
    public bool ShowSelectedOnly => _showSelectedOnly;

    /// <summary>분류 필터 (All / Temp / Cache / Recycle).</summary>
    public string CategoryFilter => _categoryFilter;

    /// <summary>항목 검색어. 이름·설명으로 찾는다.</summary>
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
            OnPropertyChanged(nameof(HasNoItems));
            ItemsView.Refresh();
            RaiseCategoryCounts();
        }
    }

    public bool HasSearch => !string.IsNullOrWhiteSpace(_searchText);

    /// <summary>검색·필터 결과가 하나도 없는지.</summary>
    public bool HasNoItems => Items.Count(Matches) == 0;

    public string AllChipText => $"전체 {CountCategory(null)}";

    public string TempChipText => $"임시 파일 {CountCategory(CleanupCategory.Temp)}";

    public string CacheChipText => $"캐시 {CountCategory(CleanupCategory.Cache)}";

    public string RecycleChipText => $"휴지통 {CountCategory(CleanupCategory.RecycleBin)}";

    public string VisibleCountText => $"{Items.Count(Matches)} / {Items.Count}개 표시";

    /// <summary>모든 고정·이동식 드라이브 사용량 (시스템 드라이브 우선).</summary>
    public ObservableCollection<DriveUsageItem> Drives { get; } = new();

    public bool HasMultipleDrives => Drives.Count > 1;

    public bool IsElevated => AdminGuard.IsElevated;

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

    /// <summary>스캔·정리 진행률 (0~100).</summary>
    public double ProgressPercent
    {
        get => _progressPercent;
        private set => SetProperty(ref _progressPercent, value);
    }

    /// <summary>예: "7 / 20".</summary>
    public string ProgressText
    {
        get => _progressText;
        private set => SetProperty(ref _progressText, value);
    }

    /// <summary>스캔 중에는 "스캔 중…"으로 바뀐다.</summary>
    public string ScanButtonText
    {
        get => _scanButtonText;
        private set => SetProperty(ref _scanButtonText, value);
    }

    /// <summary>스캔 진행 중에만 true (취소 버튼 표시용).</summary>
    public bool IsScanning
    {
        get => _isScanning;
        private set
        {
            if (SetProperty(ref _isScanning, value))
            {
                OnPropertyChanged(nameof(IsCancellable));
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    /// <summary>정리 실행 중에만 true.</summary>
    public bool IsCleaning
    {
        get => _isCleaning;
        private set
        {
            if (SetProperty(ref _isCleaning, value))
            {
                OnPropertyChanged(nameof(IsCancellable));
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    /// <summary>스캔 또는 정리를 취소할 수 있는 상태.</summary>
    public bool IsCancellable => _isScanning || _isCleaning;

    /// <summary>마지막으로 누른 프리셋 (Safe / Standard / Max). 직접 선택을 바꾸면 null.</summary>
    public string? SelectedPreset
    {
        get => _selectedPreset;
        private set => SetProperty(ref _selectedPreset, value);
    }

    /// <summary>건너뛴 파일 수·용량·사유를 쉬운 말로 안내한다. 없으면 빈 문자열.</summary>
    public string SkipDetail
    {
        get => _skipDetail;
        private set
        {
            if (SetProperty(ref _skipDetail, value))
            {
                OnPropertyChanged(nameof(HasSkipDetail));
            }
        }
    }

    public bool HasSkipDetail => !string.IsNullOrWhiteSpace(_skipDetail);

    /// <summary>다시 시도할 수 있는 실패 항목이 있는지.</summary>
    public bool HasRetryTargets => _failedTargetIds.Count > 0;

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public string LastResult
    {
        get => _lastResult;
        private set
        {
            if (SetProperty(ref _lastResult, value))
            {
                OnPropertyChanged(nameof(HasLastResult));
            }
        }
    }

    public bool HasLastResult => !string.IsNullOrWhiteSpace(_lastResult);

    public double DriveUsedPercent
    {
        get => _driveUsedPercent;
        private set => SetProperty(ref _driveUsedPercent, value);
    }

    public string DriveFreeText
    {
        get => _driveFreeText;
        private set => SetProperty(ref _driveFreeText, value);
    }

    public string DriveTotalText
    {
        get => _driveTotalText;
        private set => SetProperty(ref _driveTotalText, value);
    }

    public string DriveName
    {
        get => _driveName;
        private set => SetProperty(ref _driveName, value);
    }

    public int SelectedCount => Summary.SelectedCount;

    /// <summary>실제로 정리할 수 있는 항목 = 선택 + 경로 있음 + 이번 스캔에서 확인됨.</summary>
    public int CleanableCount => Summary.CleanableCount;

    /// <summary>선택했지만 스캔에서 확인하지 못한 항목(정리 제외).</summary>
    public int UnscannedSelectedCount => Summary.UnscannedSelectedCount;

    public long SelectedBytes => Summary.SelectedBytes;

    private CleanupSelectionSummary Summary => CleanupSelection.Summarize(Items.Select(i => new CleanupItemState(
        i.IsSelected,
        i.IsAvailable,
        i.IsScanned,
        i.Bytes,
        i.Target.DefaultEnabled,
        i.Risk == RiskLevel.Low)));

    public string SelectedSizeText => Format.Bytes(SelectedBytes);

    public string SelectedCountText
    {
        get
        {
            var text = $"{SelectedCount}개 항목 선택";

            if (HiddenSelectedCount > 0)
            {
                text += $" · 현재 보기 밖 {HiddenSelectedCount}개";
            }

            if (UnscannedSelectedCount > 0)
            {
                text += $" · 미확인 {UnscannedSelectedCount}개 제외";
            }

            return text;
        }
    }

    /// <summary>현재 분류 필터에서 보이는 선택 항목 수.</summary>
    public int VisibleSelectedCount => Items.Count(i => i.IsSelected && i.IsAvailable && MatchesCategory(i));

    /// <summary>선택됐지만 현재 분류 필터 밖에 있는 항목 수.</summary>
    public int HiddenSelectedCount => SelectedCount - VisibleSelectedCount;

    public int ScannedCount => Items.Count(i => i.IsAvailable && i.IsScanned);

    public int AvailableCount => Items.Count(i => i.IsAvailable);

    /// <summary>일부만 확인된 상태(스캔 중 취소 등)인지.</summary>
    public bool HasPartialScan => ScannedCount > 0 && ScannedCount < AvailableCount;

    public string ScanScopeText => HasPartialScan
        ? $"확인된 {ScannedCount} / {AvailableCount}개 항목 기준"
        : string.Empty;

    public string ScannedSizeText => Format.Bytes(Items.Sum(i => i.Bytes));

    public ICommand ScanCommand { get; }
    public ICommand CancelScanCommand { get; }
    public ICommand CleanCommand { get; }
    public ICommand RetryFailedCommand { get; }
    public ICommand SelectPresetCommand { get; }
    public ICommand CategoryCommand { get; }
    public ICommand ToggleAvailableCommand { get; }

    /// <summary>선택한 항목만 보기 토글.</summary>
    public ICommand ToggleSelectedCommand { get; }
    public ICommand OpenLogFolderCommand { get; }

    public ICommand OpenDefinitionsCommand { get; }

    /// <summary>검색어 지우기.</summary>
    public ICommand ClearSearchCommand { get; }

    /// <summary>사용자 정의 파일을 백업하고 삭제한다. 다시 시작하면 기본 정의가 적용된다.</summary>
    public ICommand ResetDefinitionsCommand { get; }

    /// <summary>로그 폴더 경로 (실패 사유 확인용).</summary>
    public string LogFolder => AppPaths.Logs;

    /// <summary>로그 폴더 안내 (보관 기간·용량).</summary>
    public string LogFolderHint =>
        $"{AppPaths.Logs}{Environment.NewLine}" +
        $"최근 {Log.DefaultKeepDays}일 로그만 보관합니다. (최대 {Log.DefaultMaxBytes / 1024 / 1024} MB)";

    /// <summary>개발/검증용: 스캔을 즉시 실행하고 완료를 기다린다.</summary>
    public Task ScanNowAsync() => ScanAsync();

    private async Task ScanAsync()
    {
        IsBusy = true;
        IsScanning = true;
        LastResult = string.Empty;
        SkipDetail = string.Empty;
        _failedTargetIds.Clear();
        OnPropertyChanged(nameof(HasRetryTargets));
        ScanButtonText = "스캔 중…";
        ProgressPercent = 0;
        ProgressText = string.Empty;

        using var cts = new CancellationTokenSource();
        _scanCts = cts;

        try
        {
            // 이전 스캔 수치는 지우고, 이번 스캔에서 실제로 확인한 항목만 '확인됨'으로 남긴다.
            // 중간에 취소하면 아직 확인하지 못한 항목은 '미확인'으로 남고 정리 대상에서 빠진다.
            foreach (var item in Items)
            {
                item.ResetScan();
            }

            RefreshSelectionSummary();

            // 앱을 켠 뒤에 생긴 경로(새로 설치·실행한 프로그램의 캐시 등)도 이번 스캔에서 잡는다.
            await RefreshAvailabilityAsync();

            var total = Items.Count;
            var processed = 0;

            foreach (var item in Items)
            {
                cts.Token.ThrowIfCancellationRequested();

                processed++;
                ProgressPercent = total == 0 ? 0 : processed * 100.0 / total;
                ProgressText = $"{processed} / {total}";
                StatusMessage = $"스캔 중… {item.Name}";

                if (!item.Target.IsAvailable)
                {
                    item.ResetScan();
                    item.Report("이 PC에 해당 경로가 없습니다.");
                    continue;
                }

                item.SetBusy(true);
                item.Report("스캔 중…");

                var result = await _engine.ScanAsync(item.Target, cts.Token);
                item.SetScanResult(result.TotalBytes, result.FileCount);
                item.SetBusy(false);
                item.Report(null);
            }

            RefreshSelectionSummary();
            RefreshDriveInfo();

            ProgressPercent = 100;
            ProgressText = $"{total} / {total}";
            StatusMessage = $"스캔 완료 · 정리 가능 {ScannedSizeText}";
        }
        catch (OperationCanceledException)
        {
            Log.Info("정리 스캔 취소됨");
            RefreshSelectionSummary();
            StatusMessage = ScannedCount == 0
                ? "스캔을 취소했습니다. 확인된 항목이 없습니다."
                : $"스캔을 취소했습니다. 확인된 {ScannedCount}개 항목만 정리할 수 있습니다.";
        }
        catch (Exception ex)
        {
            Log.Error("정리 스캔 실패", ex);
            StatusMessage = $"스캔 중 오류: {ex.Message}";
        }
        finally
        {
            foreach (var item in Items)
            {
                if (item.IsBusy)
                {
                    item.SetBusy(false);
                    item.Report(null);
                }
            }

            _scanCts = null;
            IsScanning = false;
            IsBusy = false;
            ScanButtonText = "정크 파일 스캔";
        }
    }

    private void CancelScan()
    {
        var scanning = _scanCts is { IsCancellationRequested: false };
        var cleaning = _cleanCts is { IsCancellationRequested: false };

        if (!scanning && !cleaning)
        {
            return;
        }

        _scanCts?.Cancel();
        _cleanCts?.Cancel();
        StatusMessage = cleaning ? "정리를 취소하는 중…" : "스캔을 취소하는 중…";
    }

    /// <summary>창을 닫을 때 진행 중인 스캔·정리를 취소한다.</summary>
    public void CancelRunningWork() => CancelScan();

    private async Task RetryFailedAsync()
    {
        var targets = Items
            .Where(item => _failedTargetIds.Contains(item.Target.Id) && item.IsAvailable)
            .ToList();

        if (targets.Count == 0)
        {
            StatusMessage = "다시 시도할 항목이 없습니다.";
            RefreshFailureSummary();
            return;
        }

        var names = string.Join(", ", targets.Select(item => item.Name).Take(5));
        var more = targets.Count > 5 ? $" 외 {targets.Count - 5}개" : string.Empty;
        var adminNote = targets.Any(item => item.RequiresAdmin) && !IsElevated
            ? Environment.NewLine + "관리자 권한이 필요한 항목은 앱을 관리자 권한으로 다시 실행한 뒤 시도하세요."
            : string.Empty;

        var confirm = ConfirmSafe(
            "다시 시도",
            $"{targets.Count}개 항목의 건너뛴 파일을 다시 정리합니다.\n\n" +
            "사용 중인 프로그램을 닫은 뒤 시도하세요.",
            $"대상: {names}{more}{adminNote}",
            danger: true,
            yesText: "다시 시도");

        if (!confirm)
        {
            return;
        }

        IsBusy = true;
        LastResult = string.Empty;
        ScanButtonText = "다시 시도 중…";
        ProgressPercent = 0;
        ProgressText = string.Empty;

        using var cleanCts = new CancellationTokenSource();
        _cleanCts = cleanCts;
        IsCleaning = true;

        var totals = new CleanupRunTotals();

        try
        {
            await ExecuteTargetsAsync(targets, isRetry: true, totals, cleanCts.Token);
            RefreshSelectionSummary();
            RefreshDriveInfo();
            RefreshFailureSummary();

            LastResult = $"{Format.Bytes(totals.FreedBytes)} 추가 확보 · " +
                         $"파일 {totals.DeletedFiles:N0}개 삭제 · 건너뜀 {totals.SkippedFiles:N0}개";

            var remainingFiles = Items.Sum(item => item.FailureTotal);
            StatusMessage = totals.Canceled
                ? "다시 시도를 취소했습니다. 이미 삭제된 파일은 복구되지 않습니다."
                : remainingFiles == 0
                    ? "다시 시도 완료 · 남은 파일이 없습니다."
                    : "다시 시도 완료 · 아직 건너뛴 파일이 있습니다.";

            foreach (var failure in totals.Failures)
            {
                Log.Warn($"다시 시도 실패 → {failure}");
            }
        }
        catch (OperationCanceledException)
        {
            Log.Info("다시 시도 취소됨");
            RefreshSelectionSummary();
            RefreshDriveInfo();
            RefreshFailureSummary();
            LastResult = $"{Format.Bytes(totals.FreedBytes)} 추가 확보 · " +
                         $"파일 {totals.DeletedFiles:N0}개 삭제 (취소됨)";
            StatusMessage = "다시 시도를 취소했습니다. 이미 삭제된 파일은 복구되지 않습니다.";
        }
        catch (Exception ex)
        {
            Log.Error("다시 시도 실패", ex);
            RefreshFailureSummary();
            StatusMessage = $"다시 시도 중 오류: {ex.Message}";
        }
        finally
        {
            foreach (var item in Items)
            {
                item.SetBusy(false);
            }

            _cleanCts = null;
            IsCleaning = false;
            IsBusy = false;
            ScanButtonText = "정크 파일 스캔";
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private async Task ExecuteTargetsAsync(
        IReadOnlyList<CleanupItemViewModel> targets,
        bool isRetry,
        CleanupRunTotals totals,
        CancellationToken ct)
    {
        var index = 0;

        foreach (var item in targets)
        {
            ct.ThrowIfCancellationRequested();
            index++;

            ProgressPercent = index * 100.0 / targets.Count;
            ProgressText = $"{index} / {targets.Count}";
            StatusMessage = isRetry ? $"다시 시도 중… {item.Name}" : $"정리 중… {item.Name}";

            if (item.RequiresAdmin && !IsElevated)
            {
                item.SetAdminSkipped();
                item.Report("관리자 권한이 없어 건너뛰었습니다.");
                totals.SkippedFiles += item.FailureTotal;
                totals.SkippedBytes += item.SkippedBytes;
                totals.DeniedFiles += item.FailureTotal;

                if (item.FailureTotal > 0)
                {
                    _failedTargetIds.Add(item.Target.Id);
                }

                continue;
            }

            item.SetBusy(true);
            item.Report(isRetry ? "다시 시도 중…" : "정리 중…");

            try
            {
                var result = await _engine.ExecuteAsync(item.Target, null, ct);
                item.SetCleanupResult(result);

                totals.FreedBytes += result.FreedBytes;
                totals.DeletedFiles += result.DeletedFiles;
                totals.SkippedFiles += result.SkippedFiles;
                totals.SkippedBytes += result.SkippedBytes;
                totals.InUseFiles += result.InUseFiles;
                totals.DeniedFiles += result.DeniedFiles;
                totals.ErrorCount += result.Errors.Count;
                totals.Canceled |= result.Canceled;

                if (result.Canceled)
                {
                    break;
                }

                var retryable = result.InUseFiles > 0 ||
                                result.DeniedFiles > 0 ||
                                result.Errors.Count > 0 ||
                                result.FailedFiles.Any(failure =>
                                    failure.Reason == CleanupFailureReason.Other);

                if (retryable)
                {
                    _failedTargetIds.Add(item.Target.Id);
                }
                else
                {
                    _failedTargetIds.Remove(item.Target.Id);
                }

                foreach (var error in result.Errors.Take(3))
                {
                    totals.Failures.Add($"{item.Name}: {error}");
                }

                var itemMessage = result.DeletedFiles > 0
                    ? result.SkippedFiles > 0
                        ? $"{Format.Bytes(result.FreedBytes)} 정리됨 · {result.SkippedFiles:N0}개 건너뜀"
                        : $"{Format.Bytes(result.FreedBytes)} 정리됨"
                    : result.SkippedFiles > 0
                        ? "일부 파일을 건너뛰었습니다."
                        : "삭제할 파일이 없습니다.";
                item.Report(itemMessage);
            }
            finally
            {
                item.SetBusy(false);
            }
        }
    }

    private void RefreshFailureSummary()
    {
        var skipped = Items.Sum(item => item.FailureTotal);
        var bytes = Items.Sum(item => item.SkippedBytes);
        var inUse = Items.Sum(item => item.InUseCount);
        var denied = Items.Sum(item => item.DeniedCount);
        var errors = Items.Sum(item => item.ErrorCount);

        SkipDetail = CleanupSummary.BuildSkipExplanation(skipped, bytes, inUse, denied, errors);
        OnPropertyChanged(nameof(HasRetryTargets));
        CommandManager.InvalidateRequerySuggested();
    }

    private sealed class CleanupRunTotals
    {
        public long FreedBytes;
        public int DeletedFiles;
        public int SkippedFiles;
        public long SkippedBytes;
        public int InUseFiles;
        public int DeniedFiles;
        public int ErrorCount;
        public bool Canceled;
        public List<string> Failures { get; } = new();
    }

    private async Task CleanAsync()
    {
        var targets = Items.Where(i => i.IsSelected && i.IsAvailable && i.IsScanned).ToList();
        if (targets.Count == 0)
        {
            StatusMessage = "스캔에서 확인된 선택 항목이 없습니다. 먼저 스캔하세요.";
            return;
        }

        var blocked = targets.Where(i => i.RequiresAdmin && !IsElevated).ToList();
        if (blocked.Count > 0)
        {
            var names = string.Join(", ", blocked.Select(b => b.Name));
            var proceed = ConfirmSafe(
                "관리자 권한 필요",
                "관리자 권한이 필요한 항목이 포함되어 있습니다.\n해당 항목은 건너뛰고 나머지만 정리할까요?",
                $"제외할 항목: {names}",
                danger: false,
                yesText: "계속");
            if (!proceed)
            {
                return;
            }
        }

        var unscanned = Items.Count(i => i.IsSelected && i.IsAvailable && !i.IsScanned);
        var unscannedNote = unscanned == 0 ? string.Empty : $"\n미확인 {unscanned}개 항목은 제외됩니다.";

        var categoryText = string.Join(" · ", targets
            .GroupBy(t => t.Category)
            .OrderBy(g => g.Key)
            .Select(g => $"{CleanupCategories.Label(g.Key)} {g.Count()}"));

        var hiddenTargets = targets.Count(t => !MatchesCategory(t));
        var hiddenNote = hiddenTargets == 0
            ? string.Empty
            : $"\n현재 보기 밖 {hiddenTargets}개 항목도 포함됩니다.";

        var recycleTargets = targets
            .Where(t => t.Target.Kind == CleanupKind.RecycleBin)
            .ToList();
        var recycleWarning = CleanupSummary.BuildRecycleBinWarning(
            recycleTargets.Count > 0,
            recycleTargets.Sum(t => t.Bytes),
            recycleTargets.Sum(t => t.FileCount));

        var confirmMessage =
            $"{targets.Count}개 항목, 약 {Format.Bytes(targets.Sum(t => t.Bytes))}를 삭제합니다.\n\n" +
            "삭제한 파일은 복구할 수 없습니다. 계속할까요?";

        if (recycleWarning.Length > 0)
        {
            confirmMessage += Environment.NewLine + Environment.NewLine + recycleWarning;
        }

        var confirm = ConfirmSafe(
            "정리 확인",
            confirmMessage,
            $"분류: {categoryText}{hiddenNote}{unscannedNote}",
            danger: true,
            yesText: recycleWarning.Length > 0 ? "휴지통 포함 삭제" : "삭제");
        if (!confirm)
        {
            return;
        }

        IsBusy = true;
        LastResult = string.Empty;
        SkipDetail = string.Empty;
        ScanButtonText = "정리 중…";
        ProgressPercent = 0;
        ProgressText = string.Empty;

        using var cleanCts = new CancellationTokenSource();
        _cleanCts = cleanCts;
        IsCleaning = true;

        var totals = new CleanupRunTotals();

        try
        {
            await ExecuteTargetsAsync(targets, isRetry: false, totals, cleanCts.Token);

            RefreshSelectionSummary();
            RefreshDriveInfo();
            RefreshFailureSummary();

            LastResult = $"{Format.Bytes(totals.FreedBytes)} 확보 · " +
                         $"파일 {totals.DeletedFiles:N0}개 삭제 · 건너뜀 {totals.SkippedFiles:N0}개";
            StatusMessage = totals.Canceled
                ? "정리를 취소했습니다. 이미 삭제된 파일은 복구되지 않습니다."
                : totals.SkippedFiles > 0 || totals.ErrorCount > 0
                    ? "정리 완료 · 일부 파일은 건너뛰었습니다. 아래 안내를 확인하세요."
                    : "정리 완료";

            foreach (var failure in totals.Failures)
            {
                Log.Warn($"정리 실패 → {failure}");
            }
        }
        catch (OperationCanceledException)
        {
            Log.Info("정리 취소됨");

            RefreshSelectionSummary();
            RefreshDriveInfo();
            RefreshFailureSummary();

            LastResult = $"{Format.Bytes(totals.FreedBytes)} 확보 · " +
                         $"파일 {totals.DeletedFiles:N0}개 삭제 (취소됨)";
            StatusMessage = "정리를 취소했습니다. 이미 삭제된 파일은 복구되지 않습니다.";
        }
        catch (Exception ex)
        {
            Log.Error("정리 실행 실패", ex);
            RefreshFailureSummary();
            StatusMessage = $"정리 중 오류: {ex.Message}";
        }
        finally
        {
            foreach (var item in Items)
            {
                item.SetBusy(false);
            }

            _cleanCts = null;
            IsCleaning = false;
            IsBusy = false;
            ScanButtonText = "정크 파일 스캔";
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private void OpenLogFolder()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = AppPaths.Logs,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Log.Error("로그 폴더 열기 실패", ex);
            StatusMessage = $"로그 폴더를 열지 못했습니다: {AppPaths.Logs}";
        }
    }

    private void ResetDefinitions()
    {
        if (!HasUserDefinitions)
        {
            return;
        }

        var confirm = ConfirmSafe(
            "기본 정의로 되돌리기",
            "사용자 정의 파일을 백업하고 삭제합니다.\n앱을 다시 시작하면 기본 정의가 적용됩니다.",
            $"{AppPaths.CleanupDefinitions}{Environment.NewLine}백업: 같은 폴더의 .bak 파일",
            danger: false,
            yesText: "되돌리기");

        if (!confirm)
        {
            return;
        }

        try
        {
            var backup = CleanupDefinitions.ResetOverride();
            OnPropertyChanged(nameof(HasUserDefinitions));
            OnPropertyChanged(nameof(DefinitionsVersionText));
            CommandManager.InvalidateRequerySuggested();

            StatusMessage = backup is null
                ? "사용자 정의 파일이 없습니다."
                : $"기본 정의로 되돌렸습니다. 백업: {backup}\n앱을 다시 시작하면 기본 정의가 적용됩니다.";
            Log.Info($"정리 정의 되돌리기 완료: {backup ?? "사용자 정의 없음"}");
        }
        catch (Exception ex)
        {
            Log.Error("정의 파일 되돌리기 실패", ex);
            StatusMessage = $"정의 파일을 되돌리지 못했습니다: {ex.Message}";
        }
    }

    private void OpenDefinitions()
    {
        try
        {
            var created = CleanupDefinitions.EnsureOverrideTemplate();
            OnPropertyChanged(nameof(HasUserDefinitions));
            OnPropertyChanged(nameof(DefinitionsVersionText));
            CommandManager.InvalidateRequerySuggested();

            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{AppPaths.CleanupDefinitions}\"")
            {
                UseShellExecute = true
            });

            StatusMessage = created
                ? "기본 정의 파일을 만들었습니다. 수정한 뒤 앱을 다시 시작하면 적용됩니다."
                : "정의 파일을 열었습니다. 수정한 뒤 앱을 다시 시작하면 적용됩니다.";
        }
        catch (Exception ex)
        {
            Log.Error("정의 파일 열기 실패", ex);
            StatusMessage = $"정의 파일을 열지 못했습니다: {ex.Message}";
        }
    }

    private bool Matches(CleanupItemViewModel item) =>
        MatchesAvailability(item) && MatchesCategory(item) && MatchesSearch(item) &&
        (!_showSelectedOnly || item.IsSelected);

    private bool MatchesSearch(CleanupItemViewModel item)
    {
        if (string.IsNullOrWhiteSpace(_searchText))
        {
            return true;
        }

        var query = _searchText.Trim();

        return item.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
               item.Description.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private bool MatchesAvailability(CleanupItemViewModel item) =>
        !_showAvailableOnly || item.IsAvailable;

    private bool MatchesCategory(CleanupItemViewModel item) => _categoryFilter switch
    {
        "Temp" => item.Category == CleanupCategory.Temp,
        "Cache" => item.Category == CleanupCategory.Cache,
        "Recycle" => item.Category == CleanupCategory.RecycleBin,
        _ => true
    };

    private int CountCategory(CleanupCategory? category) =>
        Items.Count(i => MatchesAvailability(i) &&
                         MatchesSearch(i) &&
                         (category is null || i.Category == category));

    private void RaiseCategoryCounts()
    {
        OnPropertyChanged(nameof(AllChipText));
        OnPropertyChanged(nameof(TempChipText));
        OnPropertyChanged(nameof(CacheChipText));
        OnPropertyChanged(nameof(RecycleChipText));
    }

    private void SetCategory(string key)
    {
        if (string.Equals(_categoryFilter, key, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _categoryFilter = key;
        SelectedPreset = null;
        OnPropertyChanged(nameof(CategoryFilter));
        OnPropertyChanged(nameof(VisibleCountText));
        ItemsView.Refresh();
        RaiseCategoryCounts();
        ScrollToTopRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>분류를 바꿀 때 목록을 맨 위로 올리도록 뷰에 알린다.</summary>
    public event EventHandler? ScrollToTopRequested;

    private async Task ToggleAvailableOnlyAsync()
    {
        _showAvailableOnly = !_showAvailableOnly;

        if (_showAvailableOnly)
        {
            // 필터를 켤 때 경로를 다시 확인해, 그 사이 생긴 항목도 보이게 한다.
            await RefreshAvailabilityAsync();
        }

        OnPropertyChanged(nameof(ShowAvailableOnly));
        OnPropertyChanged(nameof(VisibleCountText));
        OnPropertyChanged(nameof(HasNoItems));
        ItemsView.Refresh();
        RaiseCategoryCounts();
    }

    private void ToggleSelectedOnly()
    {
        _showSelectedOnly = !_showSelectedOnly;

        OnPropertyChanged(nameof(ShowSelectedOnly));
        OnPropertyChanged(nameof(VisibleCountText));
        OnPropertyChanged(nameof(HasNoItems));
        ItemsView.Refresh();
        RaiseCategoryCounts();
    }

    /// <summary>경로 확인(Directory.Exists)을 UI 스레드 밖에서 실행한다. (네트워크·외장 드라이브 대비)</summary>
    private async Task RefreshAvailabilityAsync()
    {
        var version = ++_availabilityVersion;
        List<(CleanupItemViewModel Item, bool Available)> results;

        try
        {
            results = await Task.Run(() =>
                Items.Select(item => (Item: item, Available: item.Target.IsAvailable)).ToList());
        }
        catch (Exception ex)
        {
            Log.Warn($"정리 경로 확인 실패: {ex.Message}");
            return;
        }

        // 더 새로운 확인 요청이 시작됐다면 이 결과는 버린다.
        if (version != _availabilityVersion || ItemsView is null)
        {
            return;
        }

        var changed = false;
        foreach (var (item, available) in results)
        {
            changed |= item.SetAvailable(available);
        }

        if (!changed)
        {
            return;
        }

        ItemsView.Refresh();
        OnPropertyChanged(nameof(VisibleCountText));
        RefreshSelectionSummary();
    }

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        // 브랜드 아이콘은 테마에 맞는 색으로 다시 그린다.
        _ = Task.WhenAll(Items.Select(item => item.LoadIconAsync()));
    }

    private void SelectPreset(string key)
    {
        _applyingPreset = true;

        try
        {
            // 현재 화면에 보이는 항목에만 프리셋을 적용한다.
            // (분류 필터를 켜 둔 채 '최대'를 눌러 보이지 않는 항목까지 선택되는 것을 막는다)
            var preset = CleanupSelection.Parse(key);

            foreach (var item in Items.Where(Matches))
            {
                item.IsSelected = CleanupSelection.ShouldSelect(
                    preset,
                    item.Target.DefaultEnabled,
                    item.Risk == RiskLevel.Low,
                    item.CanSelect,
                    item.IsAvailable);
            }
        }
        finally
        {
            _applyingPreset = false;
        }

        SelectedPreset = key;
        RefreshSelectionSummary();
        StatusMessage = key switch
        {
            "Safe" => $"안전 프리셋 · {SelectedCount}개 항목 선택",
            "Max" => $"최대 프리셋 · {SelectedCount}개 항목 선택",
            _ => $"표준 프리셋 · {SelectedCount}개 항목 선택"
        };
    }

    private void UpdateAdminAvailability()
    {
        foreach (var item in Items)
        {
            item.CanSelect = IsElevated || !item.RequiresAdmin;
        }
    }

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CleanupItemViewModel.IsSelected)
            or nameof(CleanupItemViewModel.Bytes)
            or nameof(CleanupItemViewModel.IsScanned))
        {
            // 사용자가 항목을 직접 바꾸면 프리셋 강조를 해제한다.
            if (!_applyingPreset && e.PropertyName == nameof(CleanupItemViewModel.IsSelected))
            {
                SelectedPreset = null;
            }

            // '선택한 항목만 보기' 중에는 선택이 바뀔 때 목록도 갱신해야 한다.
            if (_showSelectedOnly && e.PropertyName == nameof(CleanupItemViewModel.IsSelected))
            {
                OnPropertyChanged(nameof(VisibleCountText));
                OnPropertyChanged(nameof(HasNoItems));
                ItemsView.Refresh();
                RaiseCategoryCounts();
            }

            RefreshSelectionSummary();
        }
    }

    private void RefreshSelectionSummary()
    {
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(CleanableCount));
        OnPropertyChanged(nameof(UnscannedSelectedCount));
        OnPropertyChanged(nameof(SelectedBytes));
        OnPropertyChanged(nameof(SelectedSizeText));
        OnPropertyChanged(nameof(SelectedCountText));
        OnPropertyChanged(nameof(VisibleSelectedCount));
        OnPropertyChanged(nameof(HiddenSelectedCount));
        OnPropertyChanged(nameof(ScannedCount));
        OnPropertyChanged(nameof(AvailableCount));
        OnPropertyChanged(nameof(HasPartialScan));
        OnPropertyChanged(nameof(ScanScopeText));
        OnPropertyChanged(nameof(ScannedSizeText));
        RaiseCategoryCounts();
        CommandManager.InvalidateRequerySuggested();
    }

    private void RefreshDriveInfo()
    {
        try
        {
            var root = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            var drive = new DriveInfo(root);

            if (!drive.IsReady)
            {
                return;
            }

            DriveName = drive.Name.TrimEnd('\\');
            DriveUsedPercent = drive.TotalSize == 0
                ? 0
                : (drive.TotalSize - drive.TotalFreeSpace) * 100.0 / drive.TotalSize;
            DriveFreeText = $"{Format.Bytes(drive.TotalFreeSpace)} 여유";
            DriveTotalText = $"전체 {Format.Bytes(drive.TotalSize)}";

            RebuildDriveList(root);
            _ = RefreshRecycleUsageAsync();
        }
        catch (Exception ex)
        {
            Log.Warn($"드라이브 정보 조회 실패: {ex.Message}");
        }
    }

    private void RebuildDriveList(string systemRoot)
    {
        try
        {
            Drives.Clear();

            var drives = DriveInfo.GetDrives()
                .Where(d => d.IsReady && d.DriveType is DriveType.Fixed or DriveType.Removable)
                .OrderByDescending(d => string.Equals(d.RootDirectory.FullName, systemRoot, StringComparison.OrdinalIgnoreCase))
                .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase);

            foreach (var drive in drives)
            {
                var used = drive.TotalSize == 0
                    ? 0
                    : (drive.TotalSize - drive.TotalFreeSpace) * 100.0 / drive.TotalSize;

                Drives.Add(new DriveUsageItem(
                    drive.Name.TrimEnd('\\'),
                    string.Equals(drive.RootDirectory.FullName, systemRoot, StringComparison.OrdinalIgnoreCase),
                    used,
                    drive.TotalFreeSpace,
                    drive.TotalSize));
            }

            OnPropertyChanged(nameof(HasMultipleDrives));
        }
        catch (Exception ex)
        {
            Log.Warn($"드라이브 목록 조회 실패: {ex.Message}");
        }
    }

    private async Task RefreshRecycleUsageAsync()
    {
        try
        {
            var usage = await Task.Run(() => CleanupEngine.MeasureRecycleBins());

            foreach (var item in Drives)
            {
                var match = usage.FirstOrDefault(u =>
                    string.Equals(u.Root.TrimEnd(Path.DirectorySeparatorChar), item.Name,
                        StringComparison.OrdinalIgnoreCase));

                item.RecycleText = match is null
                    ? "휴지통 없음"
                    : match.Files == 0
                        ? "휴지통 비어 있음"
                        : $"휴지통 {Format.Bytes(match.Bytes)}";
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"휴지통 사용량 조회 실패: {ex.Message}");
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
}
