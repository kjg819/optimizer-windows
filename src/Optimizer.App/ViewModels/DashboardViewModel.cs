using System.Windows.Input;
using System.Windows.Threading;
using Optimizer.Core.Checks;
using Optimizer.Core.Diagnostics;
using Optimizer.Core.GameMode;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Journal;
using Optimizer.Core.Monitoring;
using Optimizer.Core.Tweaks;
using Optimizer.Infrastructure;

namespace Optimizer.ViewModels;

public sealed class DashboardViewModel : ObservableObject, IDisposable
{
    private const int HistoryLength = 60;

    private readonly SystemMonitor _monitor = new();
    private readonly NetworkSpeedMonitor _network = new();
    private readonly CrashAnalyzer _crashAnalyzer = new();
    private readonly JournalStore _journal = new(AppPaths.Journal);
    private readonly int _totalTweaks = TweakCatalog.CreateAll().Count;
    private readonly DispatcherTimer _timer;
    private readonly List<double> _cpuHistory = new(HistoryLength);
    private readonly SystemProfile _profile = SystemInfoProvider.Read();
    private readonly MonitorMetrics _monitorInfo = MonitorLayout.Get(null);

    /// <summary>저널이 손상되어 복원 목록을 읽지 못했을 때의 안내 문구.</summary>
    private readonly string? _journalWarning;

    private double _cpuPercent;
    private double _memoryPercent;
    private double _diskFreePercent;
    private string _cpuText = "0%";
    private string _memoryText = "-";
    private string _diskFreeText = "-";
    private string _diskDetail = "-";
    private string _uptimeText = "-";
    private string _networkDownText = "↓ 0 bps";
    private string _networkUpText = "↑ 0 bps";
    private string _systemDriveDetail = "-";
    private string _copyHint = string.Empty;
    private double[] _cpuHistorySnapshot = Array.Empty<double>();
    private int _lastAppliedCount = -1;
    private int _ticks;
    private bool? _maintenanceEnabled;

    private IReadOnlyList<CrashEvent> _crashEvents = Array.Empty<CrashEvent>();
    private string _crashHeadline = "최근 크래시 확인 중…";
    private string _crashDetail = "이벤트 로그를 읽는 중입니다.";
    private bool _crashBusy;
    private bool _isVisible;
    private readonly GameModeService _gameMode = new();
    private bool _gameModeBusy;
    private string _gameModeStatus = string.Empty;
    private bool _gameModeFailed;

    public DashboardViewModel()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _timer.Tick += (_, _) => Refresh();

        CopyInfoCommand = new RelayCommand(CopySystemInfo);
        ToggleGameModeCommand = new AsyncRelayCommand(ToggleGameModeAsync, () => !_gameModeBusy);
        _gameModeStatus = _gameMode.IsActive ? "게임 모드가 실행 중입니다." : string.Empty;
        _journalWarning = _journal.LoadFailed
            ? "저널 파일이 손상되어 복원 기록을 읽지 못했습니다. 손상된 파일은 journal.json.corrupt 로 보관했습니다. 이후에 적용한 항목만 복원할 수 있습니다."
            : null;

        RefreshMaintenance();
        Refresh();
        SeedHistory();
        _ = RefreshCrashAsync();

        // 타이머는 화면에 보일 때(Loaded)만 시작한다. 여기서 켜면 숨은 뒤에도 계속 돈다.
    }

    /// <summary>대시보드가 화면에 보일 때만 1초 갱신을 켠다.</summary>
    public void StartLiveUpdates()
    {
        _isVisible = true;

        if (_timer.IsEnabled)
        {
            return;
        }

        // 설정에서 끄면 페이지에 들어올 때 한 번만 갱신하고 멈춘다.
        Refresh();

        var enabled = AppSettings.Load().DashboardLiveUpdates;
        Log.Info($"dashboard live updates: {(enabled ? "on" : "off")}");
        OnPropertyChanged(nameof(LiveUpdateHint));

        if (enabled)
        {
            _timer.Start();
        }
    }

    /// <summary>설정에 따라 달라지는 대시보드 안내 문구.</summary>
    public string LiveUpdateHint => AppSettings.Load().DashboardLiveUpdates
        ? "실시간 사용률 · 1초 갱신"
        : "갱신 꺼짐 · 설정에서 켜기";

    /// <summary>다른 페이지로 이동하면 갱신을 멈춘다. (숨은 화면을 계속 새로 고치지 않음)</summary>
    public void StopLiveUpdates()
    {
        _isVisible = false;
        _timer.Stop();
    }

    /// <summary>설정에서 실시간 갱신을 바꿨을 때 즉시 반영한다.</summary>
    public void ApplyLiveUpdateSetting()
    {
        var enabled = AppSettings.Load().DashboardLiveUpdates;
        Log.Info($"dashboard live updates changed: {(enabled ? "on" : "off")} (visible: {_isVisible})");
        OnPropertyChanged(nameof(LiveUpdateHint));

        if (_isVisible && enabled)
        {
            Refresh();
            _timer.Start();
            return;
        }

        _timer.Stop();
    }

    private void SeedHistory()
    {
        // 시작 직후 차트가 비어 보이지 않도록 현재 값으로 채운다.
        while (_cpuHistory.Count < HistoryLength - 1)
        {
            _cpuHistory.Insert(0, _cpuPercent);
        }

        _cpuHistorySnapshot = _cpuHistory.ToArray();
        OnPropertyChanged(nameof(CpuHistory));
    }

    public bool IsElevated => AdminGuard.IsElevated;

    public string CpuText => Format.Percent(_cpuPercent);

    public double CpuPercent => _cpuPercent;

    public double MemoryPercent => _memoryPercent;

    public string MemoryPercentText => Format.Percent(_memoryPercent);

    public double DiskFreePercent => _diskFreePercent;

    public string MemoryText => _memoryText;

    public string DiskFreeText => _diskFreeText;

    public string DiskDetail => _diskDetail;

    public string UptimeText => _uptimeText;

    public string NetworkDownText => _networkDownText;

    public string NetworkUpText => _networkUpText;

    public string SystemDriveDetail => _systemDriveDetail;

    public string CopyHint => _copyHint;

    public bool HasCopyHint => _copyHint.Length > 0;

    public ICommand CopyInfoCommand { get; }

    /// <summary>게임 모드 켜기/끄기. 켜는 동안만 적용하고 끄면 원래 값으로 되돌린다.</summary>
    public ICommand ToggleGameModeCommand { get; }

    public bool IsGameModeActive => _gameMode.IsActive;

    public string GameModeButtonText => IsGameModeActive ? "게임 모드 끄기" : "게임 모드 켜기";

    public string GameModeBadgeText => IsGameModeActive ? "실행 중" : "꺼짐";

    public string GameModeStatus
    {
        get => _gameModeStatus;
        private set
        {
            if (SetProperty(ref _gameModeStatus, value))
            {
                OnPropertyChanged(nameof(HasGameModeStatus));
            }
        }
    }

    public bool HasGameModeStatus => !string.IsNullOrWhiteSpace(_gameModeStatus);

    public bool GameModeFailed
    {
        get => _gameModeFailed;
        private set => SetProperty(ref _gameModeFailed, value);
    }

    private async Task ToggleGameModeAsync()
    {
        if (_gameModeBusy)
        {
            return;
        }

        _gameModeBusy = true;
        GameModeFailed = false;
        GameModeStatus = IsGameModeActive ? "게임 모드를 끄는 중…" : "게임 모드를 켜는 중…";

        try
        {
            var result = IsGameModeActive
                ? await _gameMode.DisableAsync()
                : await _gameMode.EnableAsync();

            GameModeFailed = !result.Success;
            GameModeStatus = result.Message;
            RaiseGameModeState();
        }
        catch (Exception ex)
        {
            Log.Error("게임 모드 전환 실패", ex);
            GameModeFailed = true;
            GameModeStatus = $"게임 모드를 전환하지 못했습니다: {ex.Message}";
        }
        finally
        {
            _gameModeBusy = false;
        }
    }

    private void RaiseGameModeState()
    {
        OnPropertyChanged(nameof(IsGameModeActive));
        OnPropertyChanged(nameof(GameModeButtonText));
        OnPropertyChanged(nameof(GameModeBadgeText));
        CommandManager.InvalidateRequerySuggested();
    }

    public IReadOnlyList<double> CpuHistory => _cpuHistorySnapshot;

    public string OsName => _profile.OsName;

    public string CpuName => _profile.CpuName;

    public string GpuName => _profile.GpuName;

    public string MonitorText =>
        $"{_monitorInfo.PixelWidth:N0} × {_monitorInfo.PixelHeight:N0} · " +
        $"작업 영역 {_monitorInfo.WorkArea.Width:0} × {_monitorInfo.WorkArea.Height:0}";

    public string MachineName => _profile.MachineName;

    public string SystemDrive => _monitor.SystemDrive;

    public string LastOptimizedText
    {
        get
        {
            var latest = _journal.Entries
                // 검사 카드의 고치기 기록은 '최적화'가 아니므로 제외한다.
                .Where(e => !string.Equals(e.Adapter, "check", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(e => e.AppliedAt)
                .FirstOrDefault();

            return latest is null ? "아직 없음" : latest.AppliedAt.ToString("M월 d일 HH:mm");
        }
    }

    public int AppliedCount => _journal.Entries
        // 검사 카드의 고치기 기록(Adapter=check)은 최적화 항목 수에 포함하지 않는다.
        .Where(e => !string.Equals(e.Adapter, "check", StringComparison.OrdinalIgnoreCase))
        .Select(e => e.TweakId)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Count();

    public int TotalCount => _totalTweaks;

    public string OptimizationDetail => AppliedCount == 0
        ? "아직 적용한 항목이 없습니다. '성능 최적화'에서 시작하세요."
        : $"{TotalCount}개 항목 중 {AppliedCount}개를 이 앱으로 변경했습니다.";

    public double OptimizationPercent => TotalCount == 0 ? 0 : AppliedCount * 100.0 / TotalCount;

    // ===== 저널 손상 안내 =====

    public bool HasJournalWarning => _journalWarning is not null;

    public string JournalWarning => _journalWarning ?? string.Empty;

    // ===== 최근 크래시 (Crash Analyzer) =====

    public string CrashHeadline => _crashHeadline;

    public string CrashDetail => _crashDetail;

    public IReadOnlyList<CrashEvent> CrashEvents => _crashEvents;

    public bool HasCrashEvents => _crashEvents.Count > 0;

    private async Task RefreshCrashAsync()
    {
        if (_crashBusy)
        {
            return;
        }

        _crashBusy = true;

        try
        {
            var report = await _crashAnalyzer.AnalyzeAsync(TimeSpan.FromDays(7), 30);
            _crashEvents = report.Events;
            _crashHeadline = report.Headline;
            _crashDetail = report.Detail;
        }
        catch (Exception ex)
        {
            Log.Error("크래시 요약 실패", ex);
            _crashHeadline = "크래시 기록을 확인하지 못했습니다.";
            _crashDetail = ex.Message;
        }
        finally
        {
            _crashBusy = false;
            OnPropertyChanged(nameof(CrashHeadline));
            OnPropertyChanged(nameof(CrashDetail));
            OnPropertyChanged(nameof(CrashEvents));
            OnPropertyChanged(nameof(HasCrashEvents));
        }
    }

    // ===== Windows 자동 유지 관리 =====

    /// <summary>true = 켜짐, false = 꺼짐, null = 확인 불가.</summary>
    public bool? MaintenanceEnabled => _maintenanceEnabled;

    public string MaintenanceStateText => _maintenanceEnabled switch
    {
        true => "켜짐",
        false => "꺼짐",
        _ => "확인 불가"
    };

    public string MaintenanceDetail => _maintenanceEnabled switch
    {
        true => "Windows가 유휴 시간에 스스로 정리·점검합니다. 이 기능은 끄지 마세요.",
        false => "꺼져 있습니다. 시스템 검사에서 '자동 유지 관리 켜기'로 다시 켜세요.",
        _ => "설정 값을 읽지 못했습니다. 시스템 검사에서 상태를 다시 확인하세요."
    };

    private void RefreshMaintenance()
    {
        var next = MaintenanceStatus.IsEnabled();
        if (next == _maintenanceEnabled)
        {
            return;
        }

        _maintenanceEnabled = next;
        OnPropertyChanged(nameof(MaintenanceEnabled));
        OnPropertyChanged(nameof(MaintenanceStateText));
        OnPropertyChanged(nameof(MaintenanceDetail));
    }

    private void CopySystemInfo()
    {
        try
        {
            var lines = new[]
            {
                "Optimizer 시스템 정보",
                $"운영체제: {OsName}",
                $"CPU: {CpuName}",
                $"GPU: {GpuName}",
                $"메모리: {MemoryText}",
                $"모니터: {MonitorText}",
                $"시스템 드라이브: {SystemDriveDetail}",
                $"컴퓨터: {MachineName}",
                $"부팅 후: {UptimeText}"
            };

            System.Windows.Clipboard.SetText(string.Join(Environment.NewLine, lines));
            SetCopyHint("시스템 정보를 클립보드에 복사했습니다.");
        }
        catch (Exception ex)
        {
            Log.Error("시스템 정보 복사 실패", ex);
            SetCopyHint($"복사하지 못했습니다: {ex.Message}");
        }
    }

    private void SetCopyHint(string message)
    {
        _copyHint = message;
        OnPropertyChanged(nameof(CopyHint));
        OnPropertyChanged(nameof(HasCopyHint));
    }

    private void Refresh()
    {
        var metrics = _monitor.Sample();

        _cpuPercent = metrics.CpuPercent;
        _memoryPercent = metrics.MemoryPercent;

        _cpuHistory.Add(_cpuPercent);
        if (_cpuHistory.Count > HistoryLength)
        {
            _cpuHistory.RemoveAt(0);
        }

        _cpuHistorySnapshot = _cpuHistory.ToArray();
        _diskFreePercent = metrics.DiskFreePercent;

        _cpuText = Format.Percent(_cpuPercent);
        _memoryText = $"{Format.Bytes(metrics.MemoryUsedBytes)} / {Format.Bytes(metrics.MemoryTotalBytes)}";
        _diskFreeText = $"{Format.Bytes(metrics.DiskFreeBytes)} 여유";
        _diskDetail = $"{_monitor.SystemDrive.TrimEnd('\\')} {Format.Percent(100 - metrics.DiskFreePercent)} 사용";
        _systemDriveDetail = $"{_monitor.SystemDrive.TrimEnd('\\')} · {Format.Bytes(metrics.DiskFreeBytes)} 여유 / {Format.Bytes(metrics.DiskTotalBytes)}";
        _uptimeText = SystemInfoProvider.FormatUptime(TimeSpan.FromMilliseconds(Environment.TickCount64));

        var network = _network.Sample();
        _networkDownText = "↓ " + Format.BitRate(network.DownBytesPerSecond);
        _networkUpText = "↑ " + Format.BitRate(network.UpBytesPerSecond);

        OnPropertyChanged(nameof(CpuPercent));
        OnPropertyChanged(nameof(CpuText));
        OnPropertyChanged(nameof(CpuHistory));
        OnPropertyChanged(nameof(MemoryPercent));
        OnPropertyChanged(nameof(MemoryPercentText));
        OnPropertyChanged(nameof(MemoryText));
        OnPropertyChanged(nameof(DiskFreePercent));
        OnPropertyChanged(nameof(DiskFreeText));
        OnPropertyChanged(nameof(DiskDetail));
        OnPropertyChanged(nameof(SystemDriveDetail));
        OnPropertyChanged(nameof(UptimeText));
        OnPropertyChanged(nameof(NetworkDownText));
        OnPropertyChanged(nameof(NetworkUpText));

        _ticks++;
        if (_ticks % 3 == 0)
        {
            _journal.Reload();
        }

        if (_ticks % 30 == 0)
        {
            RefreshMaintenance();
        }

        if (_ticks % 300 == 0)
        {
            _ = RefreshCrashAsync();
        }

        var applied = AppliedCount;
        if (applied != _lastAppliedCount)
        {
            _lastAppliedCount = applied;
            OnPropertyChanged(nameof(AppliedCount));
            OnPropertyChanged(nameof(OptimizationDetail));
            OnPropertyChanged(nameof(OptimizationPercent));
            OnPropertyChanged(nameof(LastOptimizedText));
        }
    }

    public void Dispose()
    {
        _timer.Stop();
    }
}
