using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Input;
using System.Windows.Threading;
using Optimizer.Core.Checks;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Journal;
using Optimizer.Core.Maintenance;
using Optimizer.Infrastructure;
using Optimizer.Views;

namespace Optimizer.ViewModels;

public sealed class ChecksViewModel : ObservableObject, IRunningWorkSource
{
    private readonly List<CheckItemViewModel> _items;
    private readonly JournalStore _journal = JournalStore.Shared;
    private readonly Dictionary<string, CheckFixContext> _fixContexts = new(StringComparer.Ordinal);
    private bool _isBusy;
    private bool _hasRun;
    private bool _isScanning;
    private int _completed;
    private string _filter = "All";
    private string _searchText = string.Empty;
    private string _statusMessage = "‘검사 시작’을 눌러 시스템 상태를 점검하세요. 고칠 수 있는 항목은 카드에서 확인 후 고칠 수 있습니다.";
    private CancellationTokenSource? _scanCts;
    private bool _isToolRunning;
    private string _toolStatusMessage = string.Empty;
    private bool _toolStatusFailed;
    private bool _isRepairRunning;
    private string _repairStatus = string.Empty;
    private bool _repairFailed;
    private string _repairElapsed = string.Empty;
    private CancellationTokenSource? _repairCts;
    private DispatcherTimer? _repairTimer;

    public ChecksViewModel()
    {
        _items = SystemCheckCatalog.CreateAll()
            .Select(c => new CheckItemViewModel(c))
            .ToList();

        foreach (var item in _items)
        {
            _fixContexts[item.Check.Id] = new CheckFixContext(item.Check.Id, _journal);
        }

        Groups = new ObservableCollection<CheckGroupViewModel>(
            _items
                .GroupBy(i => i.Check.Category)
                .Select(g => new CheckGroupViewModel(g.Key, g)));

        RunAllCommand = new AsyncRelayCommand(RunAllAsync, () => !IsBusy);
        CancelScanCommand = new RelayCommand(CancelScan, () => IsScanning);
        FilterCommand = new RelayCommand<string>(SetFilter);
        ClearSearchCommand = new RelayCommand(() => SearchText = string.Empty);
        CopyReportCommand = new RelayCommand(CopyReport);
        SaveReportCommand = new RelayCommand(SaveReport);
        RunFixCommand = new AsyncRelayCommand<CheckItemViewModel>(RunFixAsync, item => item.CanFix);
        RevertFixCommand = new AsyncRelayCommand<CheckItemViewModel>(RevertFixAsync, item => item.CanRevert);
        FlushDnsCommand = new AsyncRelayCommand(FlushDnsAsync, () => CanRunTools);
        ResetStoreCacheCommand = new AsyncRelayCommand(ResetStoreCacheAsync, () => CanRunTools);
        RunDismCommand = new AsyncRelayCommand(() => RunRepairAsync(dism: true), () => CanRunRepair);
        RunSfcCommand = new AsyncRelayCommand(() => RunRepairAsync(dism: false), () => CanRunRepair);
        ElevateCommand = new RelayCommand(RestartElevated);

        RefreshRevertStates();
    }

    public ObservableCollection<CheckGroupViewModel> Groups { get; }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!SetProperty(ref _isBusy, value))
            {
                return;
            }

            OnPropertyChanged(nameof(CanRun));
            OnPropertyChanged(nameof(CanRunTools));
            OnPropertyChanged(nameof(CanRunRepair));
            OnPropertyChanged(nameof(ButtonText));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool CanRun => !IsBusy;

    /// <summary>DNS·Store 도구를 실행할 수 있는 상태. 두 도구 모두 관리자 권한이 필요하다.</summary>
    public bool CanRunTools => IsElevated && !IsBusy && !_isToolRunning;

    /// <summary>도구를 쓰려면 관리자 권한이 필요한 상태인지 (안내 문구 표시용).</summary>
    public bool ToolsNeedElevation => !IsElevated;

    public bool IsToolRunning
    {
        get => _isToolRunning;
        private set
        {
            if (!SetProperty(ref _isToolRunning, value))
            {
                return;
            }

            OnPropertyChanged(nameof(CanRunTools));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>도구 실행 결과·진행 안내. 검사 상태 메시지와 별도로 표시한다.</summary>
    public string ToolStatusMessage
    {
        get => _toolStatusMessage;
        private set
        {
            if (SetProperty(ref _toolStatusMessage, value))
            {
                OnPropertyChanged(nameof(HasToolStatus));
            }
        }
    }

    public bool HasToolStatus => !string.IsNullOrWhiteSpace(_toolStatusMessage);

    public bool ToolStatusFailed
    {
        get => _toolStatusFailed;
        private set => SetProperty(ref _toolStatusFailed, value);
    }

    /// <summary>DISM·SFC 복구 진행 중.</summary>
    public bool IsRepairRunning
    {
        get => _isRepairRunning;
        private set
        {
            if (!SetProperty(ref _isRepairRunning, value))
            {
                return;
            }

            OnPropertyChanged(nameof(CanRunRepair));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>복구 진행 문구 또는 결과 요약.</summary>
    public string RepairStatus
    {
        get => _repairStatus;
        private set
        {
            if (SetProperty(ref _repairStatus, value))
            {
                OnPropertyChanged(nameof(HasRepairStatus));
            }
        }
    }

    public bool HasRepairStatus => !string.IsNullOrWhiteSpace(_repairStatus);

    public bool RepairFailed
    {
        get => _repairFailed;
        private set => SetProperty(ref _repairFailed, value);
    }

    /// <summary>경과 시간 (예: "3분 12초 경과").</summary>
    public string RepairElapsed
    {
        get => _repairElapsed;
        private set
        {
            if (SetProperty(ref _repairElapsed, value))
            {
                OnPropertyChanged(nameof(HasRepairElapsed));
            }
        }
    }

    public bool HasRepairElapsed => !string.IsNullOrWhiteSpace(_repairElapsed);

    /// <summary>복구를 시작할 수 있는 상태.</summary>
    public bool CanRunRepair => IsElevated && !IsRepairRunning && !IsBusy;

    /// <summary>검사 진행 중에만 true (취소 버튼 표시용).</summary>
    public bool IsScanning
    {
        get => _isScanning;
        private set
        {
            if (SetProperty(ref _isScanning, value))
            {
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public string ButtonText => IsBusy ? "검사 중…" : _hasRun ? "다시 검사" : "검사 시작";

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public double ProgressPercent => _items.Count == 0 ? 0 : _completed * 100.0 / _items.Count;

    public string ProgressText => _completed == 0
        ? $"{_items.Count}개 항목"
        : $"{_completed} / {_items.Count}";

    public int PassCount => _items.Count(i => i.Status == CheckStatus.Pass);

    public int WarnCount => _items.Count(i => i.Status == CheckStatus.Warn);

    public int FailCount => _items.Count(i => i.Status == CheckStatus.Fail);

    public int InfoCount => _items.Count(i => i.Status == CheckStatus.Info);

    public int UnavailableCount => _items.Count(i => i.Status == CheckStatus.Unavailable);

    public string SummaryText
    {
        get
        {
            if (_items.All(i => !i.IsChecked))
            {
                return "아직 검사하지 않았습니다.";
            }

            if (FailCount > 0)
            {
                return $"문제 {FailCount}개를 먼저 해결하세요.";
            }

            if (WarnCount > 0)
            {
                return FixableCount > 0
                    ? $"개선 권장 {WarnCount}개 · 바로 고칠 수 있는 항목 {FixableCount}개"
                    : $"개선 권장 {WarnCount}개가 있습니다.";
            }

            return "확인한 항목에서 문제를 찾지 못했습니다.";
        }
    }

    public ICommand RunAllCommand { get; }

    public ICommand CancelScanCommand { get; }

    /// <summary>All / Issues.</summary>
    public string Filter => _filter;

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
            RebuildGroups();
        }
    }

    public bool HasSearch => !string.IsNullOrWhiteSpace(_searchText);

    /// <summary>검색·필터 결과가 하나도 없는지.</summary>
    public bool HasNoResults => Groups.Count == 0;

    public string IssuesFilterText => $"문제·권장 {WarnCount + FailCount}";

    public ICommand FilterCommand { get; }
    public ICommand ClearSearchCommand { get; }

    public ICommand CopyReportCommand { get; }

    public ICommand SaveReportCommand { get; }

    /// <summary>DNS 캐시 비우기. 시스템 설정은 바꾸지 않는다.</summary>
    public ICommand FlushDnsCommand { get; }

    /// <summary>Microsoft Store 캐시 초기화. 설치한 앱·설정은 유지된다.</summary>
    public ICommand ResetStoreCacheCommand { get; }

    /// <summary>DISM /RestoreHealth.</summary>
    public ICommand RunDismCommand { get; }

    /// <summary>SFC /scannow.</summary>
    public ICommand RunSfcCommand { get; }

    /// <summary>검사 카드의 고치기 버튼.</summary>
    public ICommand RunFixCommand { get; }

    /// <summary>저널에 기록된 원래 값으로 되돌리기.</summary>
    public ICommand RevertFixCommand { get; }

    public ICommand ElevateCommand { get; }

    public bool IsElevated => AdminGuard.IsElevated;

    public bool NeedsElevation => !IsElevated;

    /// <summary>지금 바로 고칠 수 있는 항목 수.</summary>
    public int FixableCount => _items.Count(i => i.IsFixAvailable);

    public bool HasFixable => FixableCount > 0;

    public string FixableText => $"바로 고칠 수 있음 {FixableCount}";

    private void SetFilter(string key)
    {
        var next = key == "Issues" ? "Issues" : "All";
        if (_filter == next)
        {
            return;
        }

        _filter = next;
        RebuildGroups();

        OnPropertyChanged(nameof(Filter));
        OnPropertyChanged(nameof(IssuesFilterText));
    }

    private void RebuildGroups()
    {
        Groups.Clear();
        foreach (var group in _items.Where(MatchesFilter).GroupBy(i => i.Check.Category))
        {
            Groups.Add(new CheckGroupViewModel(group.Key, group));
        }

        OnPropertyChanged(nameof(HasNoResults));
    }

    private bool MatchesFilter(CheckItemViewModel item) =>
        (_filter == "All" || item.Status is CheckStatus.Warn or CheckStatus.Fail) &&
        MatchesSearch(item);

    private bool MatchesSearch(CheckItemViewModel item)
    {
        if (string.IsNullOrWhiteSpace(_searchText))
        {
            return true;
        }

        var query = _searchText.Trim();

        return Contains(item.Title) ||
               Contains(item.Description) ||
               Contains(item.Evidence) ||
               Contains(item.Advice) ||
               Contains(item.StatusText) ||
               Contains(item.Check.CategoryLabel);

        bool Contains(string? text) =>
            text?.Contains(query, StringComparison.OrdinalIgnoreCase) == true;
    }

    private void CopyReport()
    {
        if (!_hasRun)
        {
            StatusMessage = "먼저 검사를 실행하세요.";
            return;
        }

        try
        {
            System.Windows.Clipboard.SetText(BuildReport());
            StatusMessage = "검사 결과를 클립보드에 복사했습니다.";
        }
        catch (Exception ex)
        {
            Log.Error("검사 결과 복사 실패", ex);
            StatusMessage = $"결과를 복사하지 못했습니다: {ex.Message}";
        }
    }

    private void SaveReport()
    {
        if (!_hasRun)
        {
            StatusMessage = "먼저 검사를 실행하세요.";
            return;
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "검사 결과 저장",
            Filter = "텍스트 파일 (*.txt)|*.txt|모든 파일 (*.*)|*.*",
            DefaultExt = ".txt",
            FileName = $"Optimizer-검사-{DateTime.Now:yyyyMMdd-HHmm}.txt"
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            File.WriteAllText(dialog.FileName, BuildReport(), new UTF8Encoding(true));
            StatusMessage = $"검사 결과를 저장했습니다: {dialog.FileName}";
        }
        catch (Exception ex)
        {
            Log.Error("검사 결과 저장 실패", ex);
            StatusMessage = $"결과를 저장하지 못했습니다: {ex.Message}";
        }
    }

    private string BuildReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Optimizer · 시스템 검사 {DateTime.Now:yyyy-MM-dd HH:mm}");
        sb.AppendLine($"정상 {PassCount} · 권장 {WarnCount} · 문제 {FailCount} · 참고 {InfoCount} · 확인 불가 {UnavailableCount}");
        sb.AppendLine();

        foreach (var group in _items.GroupBy(i => i.Check.Category))
        {
            sb.AppendLine($"[{CheckLabels.Category(group.Key)}]");
            foreach (var item in group)
            {
                var status = item.Status is null ? "미확인" : CheckLabels.Status(item.Status.Value);
                sb.AppendLine($"· [{status}] {item.Title}");
                if (item.HasEvidence)
                {
                    sb.AppendLine($"    현재: {item.Evidence}");
                }

                if (item.HasAdvice)
                {
                    sb.AppendLine($"    조치: {item.Advice}");
                }

                if (item.IsFixAvailable)
                {
                    sb.AppendLine($"    고치기: {item.FixLabel} (앱에서 확인 후 실행 가능)");
                }
            }

            sb.AppendLine();
        }

        return sb.ToString();
    }

    public async Task ActivateAsync()
    {
        if (!_hasRun && !IsBusy)
        {
            await RunAllAsync();
        }
    }

    private async Task RunAllAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        IsScanning = true;
        _hasRun = true;
        _completed = 0;

        foreach (var item in _items)
        {
            item.Reset();
        }

        RaiseProgress();

        using var cts = new CancellationTokenSource();
        _scanCts = cts;

        try
        {
            StatusMessage = "검사 중…";

            // 서로 독립적인 검사는 최대 4개까지 동시에 실행한다.
            // (순차 실행 시 DISM·PowerShell 검사 하나가 오래 걸리면 전체가 멈춘 것처럼 보였다)
            using var gate = new SemaphoreSlim(4);

            var tasks = _items.Select(async item =>
            {
                await gate.WaitAsync(cts.Token);

                try
                {
                    item.SetBusy(true);
                    var result = await Task.Run(() => item.Check.RunAsync(cts.Token), cts.Token);
                    item.Apply(result);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    Log.Error($"{item.Title} 검사 실패", ex);
                    item.ReportFailure($"검사 중 오류: {ex.Message}");
                }
                finally
                {
                    item.SetBusy(false);
                    Interlocked.Increment(ref _completed);
                    RaiseProgress();
                    gate.Release();
                }
            }).ToList();

            await Task.WhenAll(tasks);

            StatusMessage = $"검사 완료 · {_completed}개 항목 확인";

            if (_filter != "All" || HasSearch)
            {
                RebuildGroups();
            }
        }
        catch (OperationCanceledException)
        {
            Log.Info($"시스템 검사 취소됨 ({_completed}/{_items.Count})");
            StatusMessage = $"검사를 취소했습니다. {_completed} / {_items.Count} 항목까지 확인했습니다.";
        }
        finally
        {
            foreach (var item in _items)
            {
                item.SetBusy(false);
            }

            _scanCts = null;
            IsScanning = false;
            IsBusy = false;
            ApplyStorageGate();
            RefreshRevertStates();
            RaiseCounts();
        }
    }

    /// <summary>검사 카드의 고치기 버튼. 성공하면 해당 항목만 다시 검사한다.</summary>
    private async Task RunFixAsync(CheckItemViewModel item)
    {
        if (item.Check.Fix is null || !_fixContexts.TryGetValue(item.Check.Id, out var context))
        {
            return;
        }

        if (!ConfirmFix(item))
        {
            return;
        }

        var fix = item.Check.Fix;
        item.SetFixing(true);
        item.SetFixNotice(null, false);
        StatusMessage = $"{item.Title} · {fix.Label} 실행 중…";

        try
        {
            var result = await fix.ApplyAsync(context);

            item.SetFixNotice(result.Message, !result.Success);
            StatusMessage = result.Success ? result.Message : $"실패: {result.Message}";
            Log.Info($"검사 수정 {(result.Success ? "완료" : "실패")}: {item.Check.Id} · {fix.Label} · {result.Message}");

            await RecheckAsync(item);
            item.SetHasRevert(context.FindAll().Count > 0);
        }
        catch (Exception ex)
        {
            Log.Error($"{item.Title} 수정 실행 실패", ex);
            item.SetFixNotice($"실행 중 오류: {ex.Message}", true);
            StatusMessage = "수정 동작을 실행하지 못했습니다.";
        }
        finally
        {
            item.SetFixing(false);
        }
    }

    /// <summary>검사 카드의 고치기 실행 전에 변경 내용을 확인한다. 기본 버튼은 '취소'.</summary>
    private static bool ConfirmFix(CheckItemViewModel item)
    {
        var prompt = CheckFixPrompt.For(item.Check, item.StatusText, item.Evidence, item.Advice);

        var dialog = new ConfirmDialog(
            prompt.Title,
            prompt.Message,
            prompt.Detail,
            prompt.Danger,
            prompt.YesText,
            prompt.NoText)
        {
            Owner = System.Windows.Application.Current?.MainWindow
        };

        return dialog.ShowDialog() == true;
    }

    private async Task RevertFixAsync(CheckItemViewModel item)
    {
        if (item.Check.Fix is null || !_fixContexts.TryGetValue(item.Check.Id, out var context))
        {
            return;
        }

        item.SetFixing(true);
        item.SetFixNotice(null, false);
        StatusMessage = $"{item.Title} · 되돌리는 중…";

        try
        {
            var result = await item.Check.Fix.RevertAsync(context);

            item.SetFixNotice(result.Message, !result.Success);
            StatusMessage = result.Success ? result.Message : $"실패: {result.Message}";
            Log.Info($"검사 수정 되돌리기 {(result.Success ? "완료" : "실패")}: {item.Check.Id} · {result.Message}");

            await RecheckAsync(item);
            item.SetHasRevert(context.FindAll().Count > 0);
        }
        catch (Exception ex)
        {
            Log.Error($"{item.Title} 되돌리기 실패", ex);
            item.SetFixNotice($"실행 중 오류: {ex.Message}", true);
            StatusMessage = "되돌리기를 실행하지 못했습니다.";
        }
        finally
        {
            item.SetFixing(false);
        }
    }

    private async Task RecheckAsync(CheckItemViewModel item)
    {
        item.SetBusy(true);

        try
        {
            item.Apply(await Task.Run(() => item.Check.RunAsync()));
        }
        catch (Exception ex)
        {
            Log.Error($"{item.Title} 재검사 실패", ex);
            item.ReportFailure($"재검사 중 오류: {ex.Message}");
        }
        finally
        {
            item.SetBusy(false);
        }

        ApplyStorageGate();
        RaiseProgress();
    }

    /// <summary>
    /// TRIM은 SSD에서만 의미가 있다. 시스템 디스크가 HDD로 확인되면 버튼을 숨긴다.
    /// 확인하지 못했을 때는 그대로 둔다(검사 결과만으로 판단).
    /// </summary>
    private void ApplyStorageGate()
    {
        var diskType = _items.FirstOrDefault(i => i.Check.Id == "storage.disk.type");
        var trim = _items.FirstOrDefault(i => i.Check.Id == "storage.trim");

        if (diskType is null || trim is null)
        {
            return;
        }

        var isHdd = diskType.Status == CheckStatus.Warn &&
                    diskType.Evidence.Contains("HDD", StringComparison.OrdinalIgnoreCase);

        trim.SetFixSupported(!isHdd);
    }

    private void RefreshRevertStates()
    {
        foreach (var item in _items)
        {
            if (_fixContexts.TryGetValue(item.Check.Id, out var context))
            {
                item.SetHasRevert(context.FindAll().Count > 0);
            }
        }
    }

    private async Task FlushDnsAsync()
    {
        if (!ConfirmTool(
                "DNS 캐시 비우기",
                "DNS 확인자 캐시를 비웁니다. 저장된 주소만 지우며, 다음 접속 때 다시 확인합니다.",
                "인터넷 연결이 끊기지는 않습니다. 진행할까요?",
                "비우기"))
        {
            return;
        }

        await RunToolAsync(
            "DNS 캐시를 비우는 중…",
            () => MaintenanceTools.FlushDns(),
            "DNS 캐시 비우기");
    }

    private async Task ResetStoreCacheAsync()
    {
        if (!ConfirmTool(
                "Microsoft Store 캐시 초기화",
                "Microsoft Store 캐시를 초기화합니다. 설치한 앱과 설정은 유지됩니다.",
                "잠시 Store 창이 열릴 수 있습니다. 창이 열리면 닫아도 됩니다.",
                "초기화"))
        {
            return;
        }

        await RunToolAsync(
            "Store 캐시를 초기화하는 중…",
            () => MaintenanceTools.ResetStoreCache(),
            "Store 캐시 초기화");
    }

    /// <summary>도구를 백그라운드에서 실행하고 결과를 도구 카드에 표시한다.</summary>
    private async Task RunToolAsync(string runningMessage, Func<MaintenanceResult> run, string logName)
    {
        IsToolRunning = true;
        ToolStatusFailed = false;
        ToolStatusMessage = runningMessage;

        try
        {
            var result = await Task.Run(run);

            ToolStatusFailed = !result.Success;
            ToolStatusMessage = result.Message;

            if (!string.IsNullOrWhiteSpace(result.Output))
            {
                Log.Info($"{logName} 출력: {result.Output}");
            }

            Log.Info($"{logName} {(result.Success ? "완료" : "실패")}: {result.Message}");
        }
        catch (Exception ex)
        {
            Log.Error($"{logName} 실행 실패", ex);
            ToolStatusFailed = true;
            ToolStatusMessage = $"{logName} 실행 중 오류가 발생했습니다: {ex.Message}";
        }
        finally
        {
            IsToolRunning = false;
        }
    }

    /// <summary>네트워크 공유 진단을 실행하고 결과를 돌려준다. (읽기 전용)</summary>
    public async Task<ShareDiagnosticReport?> RunShareDiagnosticsAsync()
    {
        if (IsBusy || _isToolRunning)
        {
            return null;
        }

        IsToolRunning = true;
        ToolStatusFailed = false;
        ToolStatusMessage = "네트워크 공유 상태를 확인하는 중…";

        try
        {
            var report = await ShareDiagnostics.RunAsync();

            if (report.Error is { Length: > 0 })
            {
                ToolStatusFailed = true;
                ToolStatusMessage = report.Error;
                return report;
            }

            var problems = report.Items.Count(item => item.IsProblem);
            ToolStatusFailed = problems > 0;
            ToolStatusMessage = problems > 0
                ? $"네트워크 공유: 확인이 필요한 항목 {problems}개"
                : "네트워크 공유: 모든 항목 정상";

            Log.Info($"네트워크 공유 진단: 항목 {report.Items.Count}개 · 확인 필요 {problems}개");
            return report;
        }
        catch (Exception ex)
        {
            Log.Error("네트워크 공유 진단 실패", ex);
            ToolStatusFailed = true;
            ToolStatusMessage = $"진단 중 오류가 발생했습니다: {ex.Message}";
            return null;
        }
        finally
        {
            IsToolRunning = false;
        }
    }

    /// <summary>도구 실행 전 확인. 기본 버튼은 '아니요'.</summary>
    private static bool ConfirmTool(string title, string message, string detail, string yesText)
    {
        var dialog = new ConfirmDialog(
            title,
            message,
            detail,
            danger: false,
            yesText,
            "아니요")
        {
            Owner = System.Windows.Application.Current?.MainWindow
        };

        return dialog.ShowDialog() == true;
    }

    /// <summary>DISM·SFC는 오래 걸리고 중간에 끊으면 안 되므로 경고를 함께 보여준다.</summary>
    private async Task RunRepairAsync(bool dism)
    {
        var name = dism ? "DISM" : "SFC";
        var dialog = new ConfirmDialog(
            "시스템 파일 복구",
            dism
                ? "Windows 구성 요소 저장소를 검사하고, 손상되었으면 복구합니다."
                : "Windows 시스템 파일을 검사하고, 손상되었으면 복구합니다.",
            "5~30분 걸릴 수 있습니다. 진행 중에는 PC를 끄거나 전원을 차단하지 마세요.",
            danger: true,
            yesText: "시작",
            "취소")
        {
            Owner = System.Windows.Application.Current?.MainWindow
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        IsRepairRunning = true;
        RepairFailed = false;
        RepairStatus = $"{name}을(를) 시작하는 중…";
        RepairElapsed = "0초 경과";

        var stopwatch = Stopwatch.StartNew();
        _repairTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _repairTimer.Tick += (_, _) => RepairElapsed = $"{FormatElapsed(stopwatch.Elapsed)} 경과";
        _repairTimer.Start();

        _repairCts = new CancellationTokenSource();
        var progress = new Progress<string>(line => RepairStatus = line);

        try
        {
            var result = dism
                ? await SystemFileRepair.RunDismAsync(progress, _repairCts.Token)
                : await SystemFileRepair.RunSfcAsync(progress, _repairCts.Token);

            RepairFailed = !result.Success;
            RepairStatus = result.Summary;
            SaveRepairLog(name, result);

            Log.Info($"{name} 복구 {(result.Success ? "완료" : "실패")}: {result.Summary} " +
                     $"({result.Elapsed.TotalMinutes:0.0}분)");
        }
        catch (OperationCanceledException)
        {
            RepairFailed = true;
            RepairStatus = $"{name}을(를) 취소했습니다. 이미 진행된 변경은 되돌려지지 않습니다.";
        }
        catch (Exception ex)
        {
            Log.Error($"{name} 복구 실행 실패", ex);
            RepairFailed = true;
            RepairStatus = $"{name} 실행 중 오류가 발생했습니다: {ex.Message}";
        }
        finally
        {
            _repairTimer?.Stop();
            _repairTimer = null;
            _repairCts?.Dispose();
            _repairCts = null;
            IsRepairRunning = false;
            RepairElapsed = string.Empty;
        }
    }

    private static string FormatElapsed(TimeSpan elapsed) =>
        elapsed.TotalMinutes >= 1
            ? $"{(int)elapsed.TotalMinutes}분 {elapsed.Seconds}초"
            : $"{elapsed.Seconds}초";

    /// <summary>원본 출력을 로그 폴더에 남긴다. (결과 요약만으로는 원인을 알기 어려움)</summary>
    private static void SaveRepairLog(string name, SystemRepairResult result)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.Logs);
            var path = Path.Combine(AppPaths.Logs,
                $"repair-{name.ToLowerInvariant()}-{DateTime.Now:yyyyMMdd-HHmmss}.log");

            File.WriteAllText(path,
                $"{name} · {(result.Success ? "성공" : "실패")} · {result.Elapsed.TotalSeconds:0.0}초{Environment.NewLine}" +
                $"{result.Summary}{Environment.NewLine}{Environment.NewLine}{result.Output}",
                new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            Log.Warn($"{name} 로그 저장 실패: {ex.Message}");
        }
    }

    private void RestartElevated() => ElevationService.RestartElevated();

    private void CancelScan()
    {
        if (_scanCts is null || _scanCts.IsCancellationRequested)
        {
            return;
        }

        _scanCts.Cancel();
        StatusMessage = "검사를 취소하는 중…";
    }

    /// <summary>창을 닫을 때 진행 중인 검사·복구를 취소한다.</summary>
    public void CancelRunningWork()
    {
        _scanCts?.Cancel();
        _repairCts?.Cancel();
    }

    private void RaiseProgress()
    {
        OnPropertyChanged(nameof(ProgressPercent));
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(PassCount));
        OnPropertyChanged(nameof(WarnCount));
        OnPropertyChanged(nameof(FailCount));
        OnPropertyChanged(nameof(InfoCount));
        OnPropertyChanged(nameof(UnavailableCount));
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(IssuesFilterText));
        OnPropertyChanged(nameof(FixableCount));
        OnPropertyChanged(nameof(HasFixable));
        OnPropertyChanged(nameof(FixableText));

        foreach (var group in Groups)
        {
            group.RaiseCounts();
        }
    }

    private void RaiseCounts()
    {
        RaiseProgress();
        OnPropertyChanged(nameof(ButtonText));
    }
}
